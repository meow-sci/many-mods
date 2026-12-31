using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.Trees;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.MagicLegs.Physics;
using Contact = MeowSci.MagicLegs.Physics.Contact;

namespace MeowSci.MagicLegs;

[HarmonyPatch]
internal static partial class Gear
{
    internal const string Stock = "CoreLandingA_Prefab_MediumLandingLegA";
    private static readonly ConditionalWeakTable<Part, Leg> Legs = new();
    private static readonly ConditionalWeakTable<Vehicle, Rig> Rigs = new();
    // ConditionalWeakTable's enumerator allocates. Track deployment changes instead and
    // compact dead entries on the joined thread without keeping old saves or stages alive.
    private static readonly List<WeakReference<Leg>> Deployed = [];
    private static volatile bool _hasLegs;

    // KSA owns deployment. Capture its absolute end pose, including the foot socket's
    // rotation, so repeated physics and render steps never integrate a visual offset.
    [HarmonyPostfix, HarmonyPatch(typeof(KeyframeAnimationModule), nameof(KeyframeAnimationModule.ApplyAnimationTransforms))]
    private static void Animation(KeyframeAnimationModule __instance, float time)
    {
        try
        {
            Part parent = __instance.Parent;
            if (__instance.TemplateId != "LandingLegAnimation" || parent.Template.Id != Stock) return;
            if (Legs.TryGetValue(parent, out var prior))
            {
                prior.Retired = true;
                Legs.Remove(parent);
            }
            if (time <= 0 || time < __instance.Shared.Duration - 0.0001f) return;
            Part? piston = null, foot = null;
            foreach (Part sub in parent.SubParts)
            {
                if (sub.Id == "CoreLandingA_Subpart_MediumFootA1") foot = sub;
                if (sub.Id == "CoreLandingA_Subpart_MediumPistonA1") piston = sub;
            }
            if (piston == null || foot == null) return;
            var leg = new Leg(parent, piston, foot);
            Legs.Add(parent, leg);
            lock (Deployed)
            {
                Deployed.Add(new(leg));
                _hasLegs = true;
            }
        }
        catch (Exception ex) { Mod.Fault(ex); }
    }

    private sealed class Master
    {
        public Trim Values = Trim.Nominal;
    }
    private static readonly ConditionalWeakTable<Vehicle, Master> Masters = new();
    private static Trim VesselValues(Vehicle? v) =>
        v != null && Masters.TryGetValue(v, out var master) ? master.Values : Trim.Nominal;

    private sealed class Adjustment
    {
        public Trim Requested = Trim.Follow;
        public Trim Effective = Trim.Unity;
        public void Publish(Vehicle? owner) => Effective = Requested.Resolve(VesselValues(owner));
    }

    private static readonly ConditionalWeakTable<Part, Adjustment> Adjustments = new();
    private static Vehicle? _wake;

    internal static void WakeLander()
    {
        if (KSA.Program.ControlledVehicle is not { IsDisposed: false } v || !v.Situation.IsAsleepOnTerrain()) return;
        foreach (var part in v.Parts.Parts)
            if (Legs.TryGetValue(part, out _)) { v.TakeOffRails(); break; }
    }

    private sealed class Leg(Part mount, Part piston, Part foot)
    {
        public readonly Adjustment Control = Adjustments.GetValue(mount, static _ => new Adjustment());
        public bool Retired;
        public Vehicle? Owner => mount.Tree?.OwningVehicle;
        public double3 Pad => foot.PositionVehicleAsmb;
        private readonly double3 _piston = piston.PositionParentAsmb;
        private readonly double3 _foot = foot.PositionParentAsmb;
        private readonly double3 _axis = double3.UnitX.Transform(piston.Asmb2ParentAsmb);
        public float Travel, Peak, Load, PeakLoad, Shown, StepLoad, StepPeak;
        public int Steps;
        public bool Pending;
        public Vector3 SupportCentre;
        public bool OnTerrain;

        public void Draw(float stroke)
        {
            double3 delta = _axis * stroke;
            piston.PositionParentAsmb = _piston + delta;
            foot.PositionParentAsmb = _foot + delta;
            _ = piston.PositionVehicleAsmb;
            _ = foot.PositionVehicleAsmb;
            Shown = stroke;
            Pending = false;
        }

        public bool Probe(ConstraintSim sim, VehicleUpdateState state, in RigidPose pose, float reach, out Contact contact)
        {
#if MAGIC_LEGS_PROFILE
            using var measurement = new Perf.Scope(Perf.Phase.Probe);
#endif
            contact = default;
            float scale = (float)mount.Scale.X;
            if (!(scale > 0) || !float.IsFinite(scale)) return false;
            Vector3 axis = Vector3.Transform(_axis.Transform(mount.Asmb2VehicleAsmb).ToBepu(), pose.Orientation);
            Vector3 inward = Vector3.Transform(double3.UnitX.Transform(foot.Asmb2VehicleAsmb).ToBepu(), pose.Orientation);
            Vector3 cross = Vector3.Transform(double3.UnitY.Transform(foot.Asmb2VehicleAsmb).ToBepu(), pose.Orientation);
            Vector3 side = Vector3.Cross(inward, cross);
            Vector3 rest = _foot.Transform(mount.MatrixAsmb2VehicleAsmb).ToBepu() - state.BepuHandles.CenterOfMassAsmb.ToBepu();
            Vector3 centre = Vector3.Transform(rest, pose.Orientation);
            float travel = Mod.Tuning.TravelM * scale;
            float lift = travel + 0.20f * scale;
            // One swept box finds candidate statics for the entire pad. The narrow phase
            // still tests the centre and eight rim points against the actual KSA shapes.
            Vector3 start = pose.Position + centre + lift * axis;
            Vector3 end = pose.Position + centre - reach * axis;
            var margin = new Vector3(.29f * scale + .001f); // encloses sqrt(.10625² + .2611²)
            var pad = new PadQuery(sim, state, axis, pose.Position, lift + reach,
                centre - inward * (.1705f * scale), centre - inward * (.10625f * scale),
                cross * (.2611f * scale), side * (.2611f * scale), lift);
            sim.Simulation.BroadPhase.GetOverlaps(Vector3.Min(start, end) - margin,
                Vector3.Max(start, end) + margin, sim.BufferPool, ref pad);
            if (!float.IsFinite(pad.Best.Distance)) return false;
            float depth = lift - pad.Best.Distance;
            OnTerrain = sim.IsTerrainStatic(pad.Surface);
            if (VehicleMarks.Active)
            {
                // Project the disc centre onto the winning sample's tangent plane.
                // A rim hit on a slope should not displace the shoe by its radius.
                Vector3 disc = centre - inward * (.10625f * scale);
                SupportCentre = pose.Position + disc + axis * depth
                    + pad.Best.Normal * Vector3.Dot(pad.Arm - disc, pad.Best.Normal);
            }
            contact = new Contact { Arm = pad.Arm + axis * depth, Normal = pad.Best.Normal, Axis = axis,
                Stroke = depth, Scale = scale, PerLeg = Control.Effective };
            return true;
        }

        // Only in the simulation compound. Render poses, templates and editor geometry stay
        // separate. KSA can rebuild the compound after fuel burn, staging or animation.
        public bool SetStop(ConstraintSim sim, VehicleUpdateState state, ref BigCompound compound, bool supported)
        {
#if MAGIC_LEGS_PROFILE
            using var measurement = new Perf.Scope(Perf.Phase.Stop);
#endif
            Span<ColliderModule> colliders = state.ReadOnlyVehicle.Parts.Modules.Get<ColliderModule>();
            bool changed = false;
            for (int i = 0; i < colliders.Length; ++i)
            {
                ColliderModule c = colliders[i];
                if (c.Parent != foot && c.Parent != piston) continue;
                double3 local = (c.Parent == foot ? _foot : _piston) + _axis * (supported ? Mod.Tuning.TravelM : 0);
                double3 point = local.Transform(mount.MatrixAsmb2VehicleAsmb) + c.PositionPartAsmb.Transform(c.Parent.Asmb2VehicleAsmb);
                Vector3 position = point.ToBepu() - state.BepuHandles.CenterOfMassAsmb.ToBepu();
                ref CompoundChild child = ref compound.Children[i];
                if (child.LocalPosition == position) continue;
                child.LocalPosition = position;
                sim.Simulation.Shapes.UpdateBounds(child.AsPose(), child.ShapeIndex, out var bounds);
                TreeLeafBoundsWriter.Set(ref compound, i, in bounds.Min, in bounds.Max);
                changed = true;
            }
            return changed;
        }
    }

    // Bepu's usual Simulation.RayCast performs a broad-phase traversal for EACH ray.
    // Dispatch the same shape tests directly after filtering the shared overlap query.
    private struct PadQuery(ConstraintSim sim, VehicleUpdateState state, Vector3 axis, Vector3 origin,
        float length, Vector3 tip, Vector3 rim, Vector3 x, Vector3 y, float lift)
        : BepuUtilities.IBreakableForEach<CollidableReference>
    {
        public Ground Best = new(axis);
        public Vector3 Arm;
        public StaticHandle Surface;

        public bool LoopBody(CollidableReference c)
        {
            if (c.Mobility != CollidableMobility.Static || !sim.IsGroundSurfaceFor(state, c.StaticHandle)) return true;
            var surface = sim.Simulation.Statics[c.StaticHandle];
            var shape = surface.Shape;
            var batch = sim.Simulation.Shapes[shape.Type];
            var ray = new RayData { Direction = -axis };
            var dx = (x + y) * .70710678f;
            var dy = (y - x) * .70710678f;
            for (int i = 0; i < 9; i++)
            {
                Vector3 point = i switch
                {
                    0 => tip, 1 => rim + x, 2 => rim + dx, 3 => rim + y, 4 => rim + dy,
                    5 => rim - x, 6 => rim - dx, 7 => rim - y, _ => rim - dy
                };
                ray.Origin = origin + (point + lift * axis);
                float previous = Best.Distance;
                float maximum = Math.Min(length, previous);
                batch.RayTest(shape.Index, in surface.Pose, in ray, ref maximum, sim.BufferPool, ref Best);
                if (Best.Distance < previous) { Arm = point; Surface = c.StaticHandle; }
            }
            return true;
        }
    }

    private struct Ground(Vector3 axis) : IShapeRayHitHandler
    {
        public float Distance = float.PositiveInfinity;
        public Vector3 Normal;
        public bool AllowTest(int child) => true;
        public void OnRayHit(in RayData ray, ref float maximumT, float t, Vector3 normal, int child)
        {
            if (!(t > 0 && t < Distance && Vector3.Dot(normal, axis) > .35f)) return;
            maximumT = Distance = t;
            Normal = normal;
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ConstraintSim), nameof(ConstraintSim.DetectCollisions))]
    private static void NearGround(ConstraintSim __instance, double dt)
    {
#if MAGIC_LEGS_PROFILE
        using var measurement = new Perf.Scope(Perf.Phase.Detect);
#endif
        try
        {
            if (!_hasLegs || __instance.IsAnyConstrained) return;
            foreach (var (handle, state) in __instance.HandleToState)
            {
                if (state.GetReadOnlyProps().Situation.IsOnRails()) continue;
                var body = __instance.Simulation.Bodies[handle];
                foreach (var animation in state.ReadOnlyVehicle.Parts.Modules.Get<KeyframeAnimationModule>())
                {
                    if (!Legs.TryGetValue(animation.Parent, out Leg? leg)) continue;
                    float reach = 1 + body.Velocity.Linear.Length() * (float)dt;
                    if (leg.Travel == 0 && !leg.Probe(__instance, state, body.Pose, reach, out _)) continue;
                    __instance.IsAnyConstrained = true;
                    return;
                }
            }
        }
        catch (Exception ex) { Mod.Fault(ex); }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ConstraintSim), nameof(ConstraintSim.Simulate))]
    private static void Before(ConstraintSim __instance, ref SimStep simStep)
    {
#if MAGIC_LEGS_PROFILE
        using var measurement = new Perf.Scope(Perf.Phase.Before);
#endif
        if (!_hasLegs) return;
        try
        {
            foreach (var (handle, state) in __instance.HandleToState)
            {
                var vehicle = state.ReadOnlyVehicle;
                var animations = vehicle.Parts.Modules.Get<KeyframeAnimationModule>();
                if (animations.IsEmpty) continue;
                Rig? rig = null;
                foreach (var animation in animations)
                {
                    if (!Legs.TryGetValue(animation.Parent, out var leg)) continue;
                    rig ??= Rigs.GetValue(vehicle, static _ => new Rig());
                    rig.Add(leg, animation.Parent);
                }
                if (rig != null) rig.Step(__instance, state, __instance.Simulation.Bodies[handle], (float)simStep.DeltaTime);
            }
        }
        catch (Exception ex) { Mod.Fault(ex); }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ConstraintSim), nameof(ConstraintSim.Simulate))]
    private static void After(ConstraintSim __instance)
    {
#if MAGIC_LEGS_PROFILE
        using var measurement = new Perf.Scope(Perf.Phase.Report);
#endif
        if (!_hasLegs) return;
        try
        {
            foreach (var state in __instance.HandleToState.Values)
                if (Rigs.TryGetValue(state.ReadOnlyVehicle, out var rig)) rig.Report(__instance, state);
        }
        catch (Exception ex) { Mod.Fault(ex); }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Universe), nameof(Universe.ApplyVehicleSolvers))]
    private static void Frame()
    {
#if MAGIC_LEGS_PROFILE
        using var measurement = new Perf.Scope(Perf.Phase.Publish);
#endif
        try
        {
            Mod.Publish();
            if (_wake != null && _wake == KSA.Program.ControlledVehicle) WakeLander();
            _wake = null;
            if (!_hasLegs) return;
            lock (Deployed)
            {
                for (int i = Deployed.Count - 1; i >= 0; --i)
                {
                    if (!Deployed[i].TryGetTarget(out var leg) || leg.Retired)
                    {
                        Deployed[i] = Deployed[^1];
                        Deployed.RemoveAt(Deployed.Count - 1);
                        continue;
                    }
                    leg.Control.Publish(leg.Owner);
                    leg.Load = leg.StepLoad;
                    leg.PeakLoad = leg.StepPeak;
                    if (leg.Pending) leg.Draw(leg.Travel);
                }
                _hasLegs = Deployed.Count != 0;
            }
        }
        catch (Exception ex) { Mod.Fault(ex); }
    }

    internal static void Reset()
    {
        foreach (var (part, leg) in Legs)
        {
            leg.Draw(0);
            foreach (var c in part.SubtreeModules.Get<ColliderModule>()) c.NeedsColliderUpdate = true;
        }
        _hasLegs = false;
        Deployed.Clear();
        Legs.Clear();
        Rigs.Clear();
        Adjustments.Clear();
        Masters.Clear();
        _wake = null;
    }

    internal static void Readouts()
    {
        int count = 0;
        if (KSA.Program.ControlledVehicle is { } vehicle)
            foreach (Part part in vehicle.Parts.Parts)
                if (Legs.TryGetValue(part, out var leg))
                {
                    float compression = leg.Shown / Mod.Tuning.TravelM;
                    MeowSci.Ui.ConsoleUi.LegTravel(Math.Clamp(compression, 0, 1),
                        $"Leg {++count}    {compression:P0}    {leg.Load / 1000:F1} kN    Peak {leg.PeakLoad / 1000:F1} kN");
                }
        if (count == 0) MeowSci.Ui.ConsoleUi.Hint("Deploy a medium landing leg to see its travel and load.");
    }

    private sealed class Rig
    {
        private (Leg leg, Part part)[] _legs = new (Leg, Part)[4];
        private Contact[] _contacts = new Contact[4];
        private int _count, _solved;
        private Settling _settling;
        private UniverseTime _lastStep;

        public void Add(Leg leg, Part part)
        {
            if (_count == _legs.Length)
            {
                Array.Resize(ref _legs, _count * 2);
                Array.Resize(ref _contacts, _count * 2);
            }
            _legs[_count++] = (leg, part);
        }

        public void Step(ConstraintSim sim, VehicleUpdateState state, BodyReference native, float dt)
        {
            int count = _count;
            _count = _solved = 0;
            var shape = state.BepuHandles.CollisionGeomBody;
            if (shape.Type != BigCompound.TypeId || !native.Awake || dt <= 0 || dt > 0.1f
                || state.GetReadOnlyProps().Situation.IsOnRails()) { Array.Clear(_legs, 0, count); return; }
            ref BigCompound compound = ref sim.Simulation.Shapes.GetShape<BigCompound>(shape.Index);
            if (compound.ChildCount <= 2 || compound.ChildCount != state.ReadOnlyVehicle.Parts.Modules.Get<ColliderModule>().Length)
            {
                Array.Clear(_legs, 0, count);
                return;
            }
            var pose = native.Pose;
            var inertia = native.LocalInertia;
            if (!(inertia.InverseMass > 0)) { Array.Clear(_legs, 0, count); return; }
            PoseIntegration.RotateInverseInertia(in inertia.InverseInertiaTensor, pose.Orientation, out var a);
            var body = new Body
            {
                InverseMass = inertia.InverseMass,
                WorldInverseInertia = new Matrix4x4(a.XX,a.YX,a.ZX,0, a.YX,a.YY,a.ZY,0, a.ZX,a.ZY,a.ZZ,0, 0,0,0,1),
                Linear = native.Velocity.Linear,
                Angular = native.Velocity.Angular
            };
            int hits = 0;
            float reach = .3f + dt * body.Linear.Length();
            bool moved = false;
            for (int i = 0; i < count; ++i)
            {
                var item = _legs[i];
                _legs[i] = default;
                Leg leg = item.leg;
                bool near = leg.Probe(sim, state, pose, reach, out var contact);
                moved |= leg.SetStop(sim, state, ref compound, near);
                leg.StepLoad = 0;
                leg.Travel = near ? Math.Clamp(contact.Stroke / contact.Scale, 0, Mod.Tuning.TravelM) : 0;
                leg.Pending = leg.Travel != leg.Shown;
                leg.Peak = MathF.Max(leg.Peak, leg.Travel);
                if (!near) continue;
                _legs[hits] = item;
                _contacts[hits++] = contact;
            }
            if (moved) compound.Tree.Refit();
            if (hits == 0) return;

            // Include KSA's upcoming kick in the predicted point velocities, then return
            // just our delta. Bepu remains responsible for integrating all disturbances.
            ref var forces = ref state.Disturbances[0];
            body.Linear += dt * (forces.AccelPhys.ToBepu() +
                Vector3.Transform(forces.ForceBody.ToBepu() * body.InverseMass, pose.Orientation));
            body.Angular += dt * Vector3.TransformNormal(Vector3.Transform(forces.TorqueBody.ToBepu(), pose.Orientation), body.WorldInverseInertia);
            Body before = body;
#if MAGIC_LEGS_PROFILE
            using (new Perf.Scope(Perf.Phase.Solve))
#endif
                Contact.Solve(ref body, _contacts.AsSpan(0, hits), Mod.Tuning, dt);
            Vector3 linear = native.Velocity.Linear + (body.Linear - before.Linear);
            Vector3 angular = native.Velocity.Angular + (body.Angular - before.Angular);
            if (!float.IsFinite(linear.LengthSquared() + angular.LengthSquared()))
                throw new ArithmeticException("Nonfinite landing response");
            if (VehicleMarks.Active)
            {
                try
                {
                    for (int i = 0; i < hits; i++)
                    {
                        var (leg, part) = _legs[i];
                        ref var c = ref _contacts[i];
                        if (!leg.OnTerrain || c.Impulse.LengthSquared() <= 0) continue;
                        Vector3 velocity = native.Velocity.Linear + Vector3.Cross(native.Velocity.Angular, c.Arm);
                        VehicleMarks.Supported(sim, state, part, leg.SupportCentre, c.Normal, velocity, c.Impulse.Length() / dt);
                    }
                }
                catch (Exception ex)
                {
                    VehicleMarks.ContactFault(ex);
                }
            }
            native.Velocity.Linear = linear;
            native.Velocity.Angular = angular;
            _solved = hits;
        }

        public void Report(ConstraintSim sim, VehicleUpdateState state)
        {
            int count = _solved;
            _solved = 0;
            ref var handles = ref state.BepuHandles;
            float dt = (float)sim.SimStep.DeltaTime;
            int supports = 0;
            for (int i = 0; i < count; ++i)
            {
                ref var contact = ref _contacts[i];
                var (leg, part) = _legs[i];
                _legs[i] = default;
                float impulseSquared = contact.Impulse.LengthSquared();
                if (impulseSquared <= 0) continue;
                if (leg.OnTerrain && leg.Travel > 0) supports++;
                leg.Steps++;
                leg.StepLoad = MathF.Sqrt(impulseSquared) / dt;
                leg.StepPeak = MathF.Max(leg.StepPeak, leg.StepLoad);
                sim.BodyHasFreshTerrainContact.Add(handles.Body.Value, sim.BufferPool);
                state.TerrainContactNormalSumPhys += Float3Ex.FromBepu(contact.Normal);
                state.TerrainContactNormalCount++;
                // Feed peak strut stress to the same part-failure check as native
                // impacts. Never accumulate static support as repeated crash impulses.
                double peak = contact.Stress(Mod.Tuning, leg.StepLoad) * PartStructuralLimits.ReferenceContactSeconds;
                for (int j = 0; j < handles.NumContactParts; ++j)
                    if (handles.ContactParts[j] == part)
                    {
                        ref double load = ref handles.ContactAccumulators[j];
                        load = Math.Max(load, peak);
                        break;
                    }
            }

            // The pads use impulses, so there may be no Bepu constraint to tell KSA
            // that a sleeping body is supported. Never sleep another connected body.
            if (_lastStep != sim.SimStep.PreviousTime) _settling = default;
            _lastStep = sim.SimStep.NextTime;
            if (supports == 0 || !state.Origin.BubFrame.IsCcf() || state.AnyActuatorActive()
                || state.FlightComputerOutput.AnyActuatorCommanded
                || KeyframeAnimationModule.AnyAnimating(state.ReadOnlyVehicle.Parts.States))
            {
                _settling = default;
                return;
            }
            var native = sim.Simulation.Bodies[handles.Body];
            if (native.Constraints.Count != 0 || !float.IsFinite(native.Pose.Position.LengthSquared())
                || !(native.Pose.Orientation.LengthSquared() is > .99f and < 1.01f))
            {
                _settling = default;
                return;
            }
            if (!_settling.Update(dt, supports, native.Velocity.Linear, native.Velocity.Angular)) return;

            // ReadBackFromSim would take an awake body straight back off rails.
            native.Awake = false;
            native.Velocity = default;
            var states = state.GetNewStates();
            states.StopRelativeToSurface();
            states.Props.MotionlessTime = 1;
            states.Props.Situation = states.Props.Situation.WithTerrainContact(true).WithOnRails(true);
        }
    }

    [AgentCommand("legs.state", Summary = "Suspension status and per-leg stroke (m at scale 1) and force (N) on the controlled vehicle.")]
    internal static string Status(string parameters)
    {
        var legs = new List<object>();
        if (KSA.Program.ControlledVehicle is { } vehicle)
            foreach (Part part in vehicle.Parts.Parts)
                if (Legs.TryGetValue(part, out var leg))
                    legs.Add(new { part.InstanceId, leg.Travel, leg.Shown, leg.Peak, leg.Load, leg.PeakLoad, leg.Steps, trim = leg.Control.Requested, effective = leg.Control.Requested.Resolve(VesselValues(vehicle)) });
        return JsonSerializer.Serialize(new { Mod.Ready, Mod.Error, Mod.Tuning, Mod.Open, Mod.Frames, master = VesselValues(KSA.Program.ControlledVehicle), hud = Hud.State(), count = legs.Count, legs }, JsonSerializerOptions.Web);
    }
}
