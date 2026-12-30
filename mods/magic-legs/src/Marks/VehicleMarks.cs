using System.Numerics;
using System.Text.Json.Nodes;
using System.Runtime.CompilerServices;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.CollisionDetection;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.SurfaceMarks;
using static MeowSci.SurfaceMarks.MarkLayer;

namespace MeowSci.MagicLegs;

internal static class VehicleMarks
{
    private readonly record struct Hit(VehicleUpdateState State, Vector3 Position, Vector3 Normal,
        Vector3 Velocity, bool Pad, float Load, float Depth);

    // Each physics bubble owns its pass. KSA dispatches manifold reports from
    // several workers. Keep only the deepest sample per part, preferring a
    // loaded shoe to its incidental hard stop. Never retain handles after a step.
    private sealed class Pass
    {
        public ConstraintSim? Simulation;
        public readonly Dictionary<Part,Hit> Hits = new(ReferenceEqualityComparer.Instance);

        public void Offer(Part part, in Hit hit)
        {
            lock (Hits)
            {
                if (!Hits.TryGetValue(part, out var old) || hit.Depth > old.Depth) Hits[part] = hit;
            }
        }
    }

    private sealed class Follower { public ContactTrail Trace = new(); }
    private static readonly ConditionalWeakTable<PartContactLoad,Pass> Passes = new();
    private static readonly ConditionalWeakTable<Part,Follower> Followers = new();
    private static readonly Print[] Pending = new Print[512];
    private static int _waiting, _pads, _gouges, _scrapes, _linked, _dropped;
    internal static bool Active => Enabled && _vehicleError == null;
    private static HarmonyMethod Hook(string name) => new(typeof(VehicleMarks),name);

    private static void Reset()
    {
        Passes.Clear();
        Followers.Clear();
        Array.Clear(Pending,0,_waiting);
        _waiting = _pads = _gouges = _scrapes = _linked = _dropped = 0;
    }

    [AgentCommand("marks.state", Summary = "Read terrain mark counts and renderer health.", Params = ["clear:bool"])]
    internal static string InspectState(string parameters)
    {
        var args = JsonNode.Parse(parameters)!;
        if (args["clear"]?.GetValue<bool>() == true) Clear();
        var state = MarkLayer.State();
        state["pads"] = _pads;
        state["gouges"] = _gouges;
        state["scrapes"] = _scrapes;
        state["linked"] = _linked;
        state["dropped"] = _dropped;
        state["vehicleFault"] = _vehicleError?.Message;
        return state.ToJsonString();
    }

    [AgentCommand("marks.inspect", Summary = "Frame a vehicle contact on the current celestial body.",
        Params = ["back:int", "fov:float", "through:int", "height:float", "offset:float"])]
    internal static string Inspect(string parameters)
    {
        var args = JsonNode.Parse(parameters)!;
        if (Program.ControlledVehicle is not { Parent: Celestial body } craft)
            throw new ArgumentException("No controlled vehicle");
        int back = args["back"]?.GetValue<int>() ?? 0;
        if (!TryGetPose(back,body.Id,out var point,out var normal,out var forward,out int tile))
            throw new ArgumentException("No such vehicle mark");
        double tilt = 1.2;
        if (args["through"] is JsonNode through)
        {
            if (!TryGetPose(through.GetValue<int>(),body.Id,out var other,out _,out _,out _))
                throw new ArgumentException("Missing second mark");
            point = (point+other)*.5;
            tilt = 0;
        }
        double height = Math.Clamp(args["height"]?.GetValue<float>() ?? 2.5f, .5f, 60f);
        tilt = Math.Clamp(args["offset"]?.GetValue<float>() ?? (float)tilt, 0, 60);
        var viewport = Program.MainViewport;
        viewport.SetCameraMode(CameraMode.Free);
        var camera = viewport.BaseCamera;
        doubleQuat q = body.GetCcf2Cce();
        double3 up = normal.Transform(q);
        double3 along = forward.Transform(q);
        camera.PositionCce = point.Transform(q) - craft.GetPositionCce() + up*height - along*tilt;
        camera.LocalRotation = Camera.LookAtRotation(along*tilt-up*height,along);
        viewport.FlyController.CacheOffset();
        camera.SetFieldOfView(Math.Clamp(args["fov"]?.GetValue<float>() ?? 24, 2, 80));
        return new JsonObject { ["tile"] = tile }.ToJsonString();
    }

    private static Exception? _vehicleError;

    internal static void StartContacts()
    {
        _vehicleError = null;
        try
        {
            MarkLayer.Configure(Default,Default);
            MarkLayer.Start(Reset);
            var start = Hook(nameof(BeginContacts));
            start.before = ["MeowSci.MagicLegs"];
            MarkLayer.Patches.Patch(AccessTools.DeclaredMethod(typeof(ConstraintSim), nameof(ConstraintSim.Simulate)),
                prefix: start, postfix: Hook(nameof(EndContacts)));
            MarkLayer.Patches.Patch(AccessTools.DeclaredMethod(typeof(PartContactLoad), nameof(PartContactLoad.Report)),
                postfix: Hook(nameof(NativeContact)));
            MarkLayer.Patches.Patch(AccessTools.DeclaredMethod(typeof(Universe), nameof(Universe.ApplyVehicleSolvers)),
                postfix: Hook(nameof(CommitContacts)));
        }
        catch (Exception ex) { ContactFault(ex); }
    }

    internal static void ContactFault(Exception ex)
    {
        if (Interlocked.CompareExchange(ref _vehicleError,ex,null) == null) Log("vehicle marks disabled",ex);
    }

    private static void BeginContacts(ConstraintSim __instance)
    {
        if (!Enabled || _vehicleError != null) return;
        var pass = Passes.GetValue(__instance.PartContactLoad, static _ => new Pass());
        pass.Hits.Clear();
        pass.Simulation = __instance;
    }

    internal static void Supported(ConstraintSim sim, VehicleUpdateState state, Part part,
        Vector3 centre, Vector3 normal, Vector3 velocity, float load)
    {
        if (Passes.TryGetValue(sim.PartContactLoad,out var pass) && pass.Simulation == sim)
            pass.Offer(part,new(state,centre,normal,velocity,true,load,float.PositiveInfinity));
    }

    private static void NativeContact(PartContactLoad __instance, CollidablePair pair, BodyHandle body,
        int subShapeIdx, float summedDepth, Vector3 pointBody, Vector3 normalBody)
    {
        if (!(summedDepth > 0) || !Passes.TryGetValue(__instance,out var pass)
            || pass.Simulation is not { } sim) return;
        try
        {
            var ground = pair.A.Mobility == CollidableMobility.Static ? pair.A : pair.B;
            if (ground.Mobility != CollidableMobility.Static || !sim.IsTerrainStatic(ground.StaticHandle)
                || !sim.HandleToState.TryGetValue(body,out var state) || state.IsKitten
                || (uint)subShapeIdx >= state.BepuHandles.NumColliderParts) return;
            Part collider = state.BepuHandles.ColliderParts[subShapeIdx];
            var native = sim.Simulation.Bodies[body];
            var pose = native.Pose;
            Vector3 arm = Vector3.Transform(pointBody,pose.Orientation);
            Vector3 normal = Vector3.Transform(normalBody,pose.Orientation);
            Vector3 velocity = native.Velocity.Linear + Vector3.Cross(native.Velocity.Angular,arm);
            bool pad = collider.Id == "CoreLandingA_Subpart_MediumFootA1";
            if (pad)
            {
                // The ball and the disc can both hit different triangles. Use
                // the centre of the shoe projected onto this contact plane.
                Vector3 centre = Vector3.Transform(collider.PositionVehicleAsmb.ToBepu()
                    - state.BepuHandles.CenterOfMassAsmb.ToBepu(),pose.Orientation);
                arm = centre + normal * Vector3.Dot(arm-centre,normal);
            }
            pass.Offer(collider.FullPart,new(state,pose.Position+arm,normal,velocity,pad,0,summedDepth));
        }
        catch (Exception ex) { ContactFault(ex); }
    }

    private static bool IsRover(Vehicle vehicle)
    {
        // Same criterion as PartScan.Scan, including third-party wheel packs.
        foreach (var part in vehicle.Parts.Parts)
            foreach (var component in part.Template.Components)
                if (ContactPolicy.IsWheel(component.GetType().Name)) return true;
        return false;
    }

    private static void EndContacts(ConstraintSim __instance)
    {
        if (!Passes.TryGetValue(__instance.PartContactLoad,out var pass) || pass.Simulation == null) return;
        pass.Simulation = null;
        if (pass.Hits.Count == 0) return;
        try
        {
            double time = __instance.SimStep.NextTime.Seconds();
            Vehicle? last = null;
            bool rover = false;
            foreach (var (part,hit) in pass.Hits)
            {
                var state = hit.State;
                if (!state.Origin.BubFrame.IsCcf() || state.GetReadOnlyProps().Situation.IsOnRails()
                    || state.GetReadOnlyEnvironment().ClosestParent is not Celestial body) continue;
                var pos = state.Origin.PositionBub + Double3Ex.FromBepu(hit.Position);
                Point point = new(pos.X,pos.Y,pos.Z);
                var follower = Followers.GetValue(part,static _ => new Follower());
                if (!follower.Trace.Sample(body.Id,point,hit.Normal,hit.Velocity,hit.Pad,
                    (float)part.Scale.X,hit.Load,time,out Print mark)) continue;
                if (last != state.ReadOnlyVehicle)
                {
                    last = state.ReadOnlyVehicle;
                    rover = IsRover(last);
                }
                if (ContactPolicy.Owner(state.IsKitten,rover) != MarkOwner.Vehicle) continue;
                lock (Pending)
                {
                    if (_waiting == Pending.Length) _dropped++;
                    else Pending[_waiting++] = mark;
                }
            }
        }
        catch (Exception ex) { ContactFault(ex); }
        finally { pass.Hits.Clear(); }
    }

    // The same join used for the landing gear visuals. No worker accesses the
    // ring, overlap index, scene depth or Vulkan upload buffers.
    private static void CommitContacts()
    {
        if (_waiting == 0) return;
        try
        {
            if (!Enabled || Program.EditorFlag) return;
            using var cpu = Profile.Cpu(0);
            CheckWorld();
            for (int i=0; i<_waiting; i++)
            {
                ref readonly var mark = ref Pending[i];
                MarkLayer.Add(mark);
                if (mark.Tile < ContactTrail.Gouge) _pads++;
                else if (mark.Tile < ContactTrail.Scrape) _gouges++;
                else { _scrapes++; if (mark.Chain) _linked++; }
            }
        }
        catch (Exception ex) { ContactFault(ex); }
        finally { Array.Clear(Pending,0,_waiting); _waiting = 0; }
    }
}
