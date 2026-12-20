using System.Numerics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.Constraints.Contact;
using BepuUtilities;
using HarmonyLib;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Opt-in snapshots between collision detection, velocity solve and integration. No worker logging or allocation.</summary>
internal static class NativeContactTrace
{
    private const int Capacity = 128;
    private static Capture? _capture;
    private static bool _installed;

    internal static void CheckedManifold(bool convex)
    {
        if (Volatile.Read(ref _capture) is not { Frozen: 0 } capture) return;
        if (convex) Interlocked.Increment(ref capture.CheckedConvex);
        else Interlocked.Increment(ref capture.CheckedNonconvex);
    }

    internal static void Install(Harmony harmony, Action<MethodBase, MethodInfo> remember)
    {
        var target = AccessTools.Method(typeof(Simulation), nameof(Simulation.Solve), [typeof(float), typeof(IThreadDispatcher)]);
        var patch = AccessTools.Method(typeof(NativeContactTrace), nameof(TraceStages));
        harmony.Patch(target, transpiler: new HarmonyMethod(patch));
        remember(target, patch);
        _installed = true;
    }

    // The solver and integrator have generic implementations. Both calls in Simulation.Solve are on the
    // bubble owner and return after all workers have joined. Check their order before enabling the trace.
    private static IEnumerable<CodeInstruction> TraceStages(IEnumerable<CodeInstruction> instructions)
    {
        var solve = AccessTools.Method(typeof(Solver), nameof(Solver.Solve), [typeof(float), typeof(IThreadDispatcher)]);
        var integrate = AccessTools.Method(typeof(IPoseIntegrator), nameof(IPoseIntegrator.IntegrateAfterSubstepping));
        var sample = AccessTools.Method(typeof(NativeContactTrace), nameof(Sample));
        int stage = 0;
        foreach (var code in instructions)
        {
            if (stage == 0 || code.Calls(solve) || code.Calls(integrate))
            {
                if (stage != 0)
                {
                    if (stage > 2 || !code.Calls(stage == 1 ? solve : integrate))
                        throw new InvalidOperationException("Unexpected Bepu solve order");
                    yield return code;
                }
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Ldc_I4, stage++);
                yield return new CodeInstruction(OpCodes.Call, sample);
                if (stage > 1) continue;
            }
            yield return code;
        }
        if (stage != 3) throw new InvalidOperationException("Missing Bepu solve stage");
    }

    private sealed class Capture
    {
        public readonly Frame[] Frames = new Frame[Capacity];
        public int Count, Errors, Frozen, FailedBubble, CheckedConvex, CheckedNonconvex;
        public Capture()
        {
            for (int i = 0; i < Frames.Length; i++) Frames[i] = new();
        }
    }

    private sealed class Frame
    {
        public readonly Body[] Bodies = new Body[24];
        public readonly Contact[] Contacts = new Contact[128];
        public int Number, Bubble, Stage, BodyCount, ContactCount, BadBodies, BadContacts, InvalidHandles, PairCount;
        public double Time;
        public float Dt;
    }

    private readonly record struct VehicleInput(BodyInertia Inertia, Vector3 Force, Vector3 Torque, Vector3 Accel, float TerrainImpulse);

    private readonly record struct Child(int Index, int ShapeType, int ShapeIndex, Vector3 Position, Quaternion Rotation);

    private readonly record struct Body(string? Id, int Handle, Vector3 Position, Quaternion Rotation, Vector3 Velocity,
        Vector3 Spin, BodyInertia Local, BodyInertia World, VehicleInput? Input, int Constraints, bool Invalid,
        int ShapeType, int ShapeIndex, Vector3 Min, Vector3 Max, int ChildCount, int BadChildren, Child? FirstBadChild);

    private readonly record struct Contact(int A, int B, string Other, int ShapeType, int ShapeIndex,
        int Handle, int Batch, int Type, int Index, Vector3 Normal, Vector3 Offset, float Depth,
        float Impulse, Vector2 Tangent, float Twist, bool Invalid);

    private static void Sample(Simulation simulation, float dt, int stage)
    {
        if (Volatile.Read(ref _capture) is not { Frozen: 0 } capture) return;
        try
        {
            foreach (var rover in RoverRegistry.Published)
            {
                if (rover.UpdateState?.Bubble?.ConstraintSim is not { } sim || !ReferenceEquals(sim.Simulation, simulation)) continue;
                int number = Interlocked.Increment(ref capture.Count);
                Frame frame = capture.Frames[(number - 1) % Capacity];
                frame.Number = 0;
                frame.Bubble = RuntimeHelpers.GetHashCode(sim);
                frame.Time = sim.SimStep.PreviousTime.Seconds();
                frame.Dt = dt;
                frame.Stage = stage;
                frame.BodyCount = frame.ContactCount = frame.BadBodies = frame.BadContacts = frame.InvalidHandles = 0;
                ReadBodies(sim, frame);
                ReadContacts(sim, frame);
                Volatile.Write(ref frame.Number, number);
                if ((frame.BadBodies | frame.BadContacts | frame.InvalidHandles) != 0
                    && Interlocked.CompareExchange(ref capture.FailedBubble, frame.Bubble, 0) == 0)
                    Volatile.Write(ref capture.Frozen, 2);
                return;
            }
        }
        catch (Exception)
        {
            Interlocked.Increment(ref capture.Errors);
        }
    }

    private static void ReadBodies(ConstraintSim sim, Frame frame)
    {
        ref var active = ref sim.Simulation.Bodies.ActiveSet;
        for (int i = 0; i < active.Count; i++)
        {
            var handle = active.IndexToHandle[i];
            ref var dynamics = ref active.DynamicsState[i];
            ref var motion = ref dynamics.Motion;
            bool invalid = !Finite(motion.Pose.Position) || !float.IsFinite(motion.Pose.Orientation.LengthSquared())
                || !Finite(motion.Velocity.Linear) || !Finite(motion.Velocity.Angular)
                || !Finite(dynamics.Inertia.Local) || !Finite(dynamics.Inertia.World);
            VehicleInput? input = null;
            if (sim.HandleToState.TryGetValue(handle, out var state))
            {
                ref readonly var props = ref state.GetReadOnlyProps();
                ref var d = ref state.Disturbances[0];
                var inertia = new BodyInertia { InverseMass = props.TotalMassInv, InverseInertiaTensor = props.TotalMassPropsInvAsmb.Props.Inertia };
                var v = new VehicleInput(inertia, d.ForceBody.ToBepu(), d.TorqueBody.ToBepu(), d.AccelPhys.ToBepu(), sim.BodyTerrainAccumulatedImpulse[handle]);
                invalid |= !Finite(inertia) || !Finite(v.Force) || !Finite(v.Torque) || !Finite(v.Accel) || !float.IsFinite(v.TerrainImpulse);
                input = v;
            }
            var body = sim.Simulation.Bodies[handle];
            var shape = body.Collidable.Shape;
            var bounds = body.BoundingBox;
            var shapes = sim.Simulation.Shapes;
            var children = shape.Type == BigCompound.TypeId ? shapes.GetShape<BigCompound>(shape.Index).Children
                : shape.Type == Compound.TypeId ? shapes.GetShape<Compound>(shape.Index).Children : default;
            int badChildren = 0;
            Child? first = null;
            for (int j = 0; j < children.Length; j++)
            {
                ref var child = ref children[j];
                float length = child.LocalOrientation.LengthSquared();
                if (Finite(child.LocalPosition) && length > 0 && float.IsFinite(length)) continue;
                badChildren++;
                first ??= new(j, child.ShapeIndex.Type, child.ShapeIndex.Index, child.LocalPosition, child.LocalOrientation);
            }
            invalid |= badChildren != 0 || !Finite(bounds.Min) || !Finite(bounds.Max);
            if (invalid) frame.BadBodies++;
            int index = frame.BodyCount++;
            if (index >= frame.Bodies.Length && !invalid) continue;
            frame.Bodies[Math.Min(index, frame.Bodies.Length - 1)] = new(state?.ReadOnlyVehicle.Id, handle.Value,
                motion.Pose.Position, motion.Pose.Orientation, motion.Velocity.Linear, motion.Velocity.Angular,
                dynamics.Inertia.Local, dynamics.Inertia.World, input, active.Constraints[i].Count, invalid,
                shape.Type, shape.Index, bounds.Min, bounds.Max, children.Length, badChildren, first);
        }
    }

    private static void ReadContacts(ConstraintSim sim, Frame frame)
    {
        var simulation = sim.Simulation;
        var solver = simulation.Solver;
        var mapping = simulation.NarrowPhase.PairCache.Mapping;
        frame.PairCount = mapping.Count;
        for (int i = 0; i < mapping.Count; i++)
        {
            var pair = mapping.Keys[i];
            var handle = mapping.Values[i].ConstraintHandle;
            if ((uint)handle.Value >= (uint)solver.HandleToConstraint.Length)
            {
                frame.InvalidHandles++;
                continue;
            }
            var location = solver.HandleToConstraint[handle.Value];
            if (location.SetIndex != 0 || !ContactImpulseGuard.IsLive(solver, handle, location))
            {
                frame.InvalidHandles++;
                continue;
            }
            string other = "body";
            TypedIndex shape = default;
            if (pair.B.Mobility == CollidableMobility.Static)
            {
                var h = pair.B.StaticHandle;
                other = sim.IsTerrainStatic(h) ? "terrain" : sim.ClutterStatics?.IsClutterStatic(h) == true ? "clutter" : "static";
                if (simulation.Statics.StaticExists(h)) shape = simulation.Statics[h].Shape;
            }
            var reader = new Reader(frame, pair.A.RawHandleValue, pair.B.RawHandleValue, other, shape, handle.Value, location);
            if (!simulation.NarrowPhase.TryExtractSolverContactPrestepAndImpulses(handle, ref reader)) frame.InvalidHandles++;
        }
    }

    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static bool Finite(in BodyInertia inertia)
    {
        ref readonly var t = ref inertia.InverseInertiaTensor;
        return float.IsFinite(inertia.InverseMass) && float.IsFinite(t.XX) && float.IsFinite(t.YX) && float.IsFinite(t.YY)
            && float.IsFinite(t.ZX) && float.IsFinite(t.ZY) && float.IsFinite(t.ZZ);
    }

    // The extractor supplies offset references with this constraint in lane zero.
    private readonly struct Reader(Frame frame, int a, int b, string other, TypedIndex shape, int handle, ConstraintLocation location)
        : ISolverContactPrestepAndImpulsesExtractor
    {
        private void Add(int index, in Vector3Wide normal, in Vector3Wide offset, float depth, float impulse, in Vector2Wide tangent, float twist)
        {
            Vector3 n = new(normal.X[0], normal.Y[0], normal.Z[0]);
            Vector3 r = new(offset.X[0], offset.Y[0], offset.Z[0]);
            Vector2 t = new(tangent.X[0], tangent.Y[0]);
            bool invalid = !Finite(n) || !Finite(r) || !float.IsFinite(depth) || !float.IsFinite(impulse)
                || !float.IsFinite(t.X) || !float.IsFinite(t.Y) || !float.IsFinite(twist);
            if (invalid) frame.BadContacts++;
            int slot = frame.ContactCount++;
            if (slot >= frame.Contacts.Length && !invalid) return;
            frame.Contacts[Math.Min(slot, frame.Contacts.Length - 1)] = new(a, b, other, shape.Type, shape.Index,
                handle, location.BatchIndex, location.TypeId, index, n, r, depth, impulse, t, twist, invalid);
        }

        public void ConvexOneBody<T, U>(ref T p, ref U impulses)
            where T : struct, IConvexContactPrestep<T> where U : struct, IConvexContactAccumulatedImpulses<U>
        {
            for (int i = 0; i < T.ContactCount; i++)
            {
                ref var c = ref T.GetContact(ref p, i);
                Add(i, T.GetNormal(ref p), c.OffsetA, c.Depth[0], U.GetPenetrationImpulseForContact(ref impulses, i)[0],
                    U.GetTangentFriction(ref impulses), U.GetTwistFriction(ref impulses)[0]);
            }
        }

        public void ConvexTwoBody<T, U>(ref T p, ref U impulses)
            where T : struct, ITwoBodyConvexContactPrestep<T> where U : struct, IConvexContactAccumulatedImpulses<U>
            => ConvexOneBody(ref p, ref impulses);

        public void NonconvexOneBody<T, U>(ref T p, ref U impulses)
            where T : struct, INonconvexContactPrestep<T> where U : struct, INonconvexContactAccumulatedImpulses<U>
        {
            for (int i = 0; i < T.ContactCount; i++)
            {
                ref var c = ref T.GetContact(ref p, i);
                ref var u = ref U.GetImpulsesForContact(ref impulses, i);
                Add(i, c.Normal, c.Offset, c.Depth[0], u.Penetration[0], u.Tangent, 0);
            }
        }

        public void NonconvexTwoBody<T, U>(ref T p, ref U impulses)
            where T : struct, ITwoBodyNonconvexContactPrestep<T> where U : struct, INonconvexContactAccumulatedImpulses<U>
            => NonconvexOneBody(ref p, ref impulses);
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        IncludeFields = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    [AgentCommand("rover.contactTrace",
        Summary = "Capture contact geometry and impulses at three stages in Bepu. Freezes on the first invalid body, contact or cache handle.",
        Params = ["start:bool - arm a fresh capture", "stop:bool - freeze", "tail:int - how many recent stages to return"])]
    internal static string Command(string parameters)
    {
        using var json = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var p = json.RootElement;
        bool guardInstalled = NativeManifoldGuard.Installed;
        int rejectedManifolds = NativeManifoldGuard.RejectedManifolds, rejectedContacts = NativeManifoldGuard.RejectedContacts;
        var capture = Volatile.Read(ref _capture);
        if (_installed && p.TryGetProperty("start", out var start) && start.GetBoolean()) Volatile.Write(ref _capture, capture = new());
        if (capture == null) return JsonSerializer.Serialize(new { installed = _installed, recording = false, samples = 0,
            guardInstalled, checkedManifolds = 0, rejectedManifolds, rejectedContacts }, JsonOptions);
        if (p.TryGetProperty("stop", out var stop) && stop.GetBoolean()) Interlocked.CompareExchange(ref capture.Frozen, 1, 0);
        int tail = p.TryGetProperty("tail", out var count) ? Math.Clamp(count.GetInt32(), 0, Capacity) : 9;
        int high = Volatile.Read(ref capture.Count);
        bool faulted = capture.Frozen == 2;
        var entries = new List<object>();
        for (int n = high; n >= Math.Max(1, high - Capacity + 1) && entries.Count < tail; n--)
        {
            var frame = capture.Frames[(n - 1) % Capacity];
            if (Volatile.Read(ref frame.Number) != n || (faulted && frame.Bubble != capture.FailedBubble)) continue;
            entries.Add(new
            {
                frame.Number, frame.Bubble, frame.Time, frame.Dt,
                point = frame.Stage switch { 0 => "BeforeSolve", 1 => "AfterSolve", _ => "AfterIntegration" },
                frame.BodyCount, frame.ContactCount, frame.PairCount, frame.BadBodies, frame.BadContacts, frame.InvalidHandles,
                bodies = frame.Bodies[..Math.Min(frame.BodyCount, frame.Bodies.Length)],
                contacts = frame.Contacts[..Math.Min(frame.ContactCount, frame.Contacts.Length)],
            });
        }
        entries.Reverse();
        int checkedConvex = Volatile.Read(ref capture.CheckedConvex), checkedNonconvex = Volatile.Read(ref capture.CheckedNonconvex);
        return JsonSerializer.Serialize(new { installed = true, recording = capture.Frozen == 0, samples = high, faulted, capture.Errors,
            guardInstalled, checkedManifolds = checkedConvex + checkedNonconvex, checkedConvex, checkedNonconvex,
            rejectedManifolds, rejectedContacts, tail = entries }, JsonOptions);
    }
}
