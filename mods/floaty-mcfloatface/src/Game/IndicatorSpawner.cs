using System;
using System.Collections.Generic;
using System.Reflection;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.FloatyMcFloatface.Core;

namespace MeowSci.FloatyMcFloatface.Game;

/// <summary>
/// Spawns and removes loose zero-g indicators (tins of Dean's sardines, yarn balls, plushies): one-part debris
/// vehicles released inside a Floaty pod's cabin, moving with the pod plus a gentle random drift and tumble. Can
/// also keep them and their pod off rails so the physics step (and its contacts) runs for them.
/// </summary>
/// <remarks>
/// <para>The window and the harness only queue requests. They run in a prefix on
/// <c>Universe.ExecuteNextVehicleSolvers</c>: on the main thread, after the last physics step was applied and
/// before the next one takes its snapshot, the one window in a frame where new vehicles and state writes stick
/// (the game adds its own debris at the same point of the frame).</para>
/// <para>The tin is built the way <c>Vehicle.SpawnSubPartDebris</c> builds shed debris: a fresh <see cref="Part"/>
/// of the tin template in its own <see cref="PartTree"/>, <c>Vehicle.CreateVehicle</c> in the pod's orbit, added to
/// the pod's physics bubble, its kinematic state set from the pod's, off rails, and marked as debris (no flight
/// plan upkeep, no g-load break-up; a vessel without a command module, which the game may clear when the pod is
/// recovered).</para>
/// </remarks>
internal sealed class IndicatorSpawner
{
    /// <summary>How close (metres, centre to centre) a spawn point may be to a tin already floating there.</summary>
    private const double MinSeparation = 0.32;

    /// <summary>Tins further than this from every pod are not counted as any pod's.</summary>
    public const double PodReach = 25.0;

    private static readonly FieldInfo? WorkerState =
        typeof(Vehicle).GetField("_threadWorkerUpdateState", BindingFlags.Instance | BindingFlags.NonPublic);

    private static MethodInfo? _target;
    private static IndicatorSpawner? _instance;
    private static bool _faultLogged;

    private readonly Queue<Request> _requests = new();
    private readonly List<Vehicle> _pods = new();
    private readonly List<Vehicle> _sardines = new();
    private readonly Random _random = new();
    private int _spawnCursor;

    private enum Kind { Spawn, Clear }

    private readonly record struct Request(Kind Kind, Vehicle? Pod, Indicator? Indicator, int Count, double3? At = null,
        bool Still = false, double Size = 1.0);

    private double _size = 1.0;

    /// <summary>The window's Size slider: what the next press scales an indicator's default size by (0.1 to 3).</summary>
    public double Size
    {
        get => _size;
        set => _size = CabinLayout.ClampIndicatorSize(value);
    }

    /// <summary>
    /// Keep tins and the pods holding them off rails while the game runs at normal speed. Off by default: in testing
    /// the physics engine woke a resting pod on contact by itself and no tin left the cabin (docs/overview.md).
    /// </summary>
    public bool KeepAwake { get; set; }

    /// <summary>The last request's outcome, for the window's footer and the harness.</summary>
    public string Status { get; private set; } = "";

    public bool StatusIsError { get; private set; }

    /// <summary>When <see cref="Status"/> was last set (<see cref="Environment.TickCount64"/>); the window shows it for
    /// a short while after.</summary>
    public long StatusTicks { get; private set; }

    /// <summary>Tins spawned since the game started (for the harness).</summary>
    public int SpawnedTotal { get; private set; }

    /// <summary>How many requests wait for the next physics step.</summary>
    public int Pending => _requests.Count;

    /// <summary>Frames in which a tin or its pod was taken off rails, for the harness.</summary>
    public long WakeCount { get; private set; }

    public void Apply(Harmony harmony)
    {
        _target = AccessTools.Method(typeof(Universe), nameof(Universe.ExecuteNextVehicleSolvers))
                  ?? throw new MissingMethodException("KSA.Universe.ExecuteNextVehicleSolvers not found");
        harmony.Patch(_target, prefix: new HarmonyMethod(typeof(IndicatorSpawner), nameof(BeforeVehicleSolvers)));
        _instance = this;
    }

    public void Remove(Harmony harmony)
    {
        if (_target != null)
            harmony.Unpatch(_target, HarmonyPatchType.Prefix, harmony.Id);
        _target = null;
        _instance = null;
        _requests.Clear();
    }

    /// <summary>Queues one press of <paramref name="indicator"/> for <paramref name="pod"/>: one part, or
    /// <paramref name="count"/> of it (the harness fills the cabin that way).</summary>
    /// <remarks>For the harness only: <paramref name="at"/> places them at that point of the pod's frame instead
    /// (then 0.3 m apart along Y), anywhere, even outside the pod; <paramref name="still"/> leaves out the drift.</remarks>
    public void RequestSpawn(Vehicle pod, Indicator indicator, int count = 0, double3? at = null, bool still = false,
        double? size = null)
    {
        if (count <= 0)
            count = 1;
        _requests.Enqueue(new Request(Kind.Spawn, pod, indicator, Math.Clamp(count, 1, CabinLayout.SpawnPoints.Length),
            at, still, CabinLayout.ClampIndicatorSize(size ?? Size)));
        SetStatus($"Releasing {indicator.Name}...", false);
    }

    /// <summary>Queues removing the indicators near <paramref name="pod"/>, or every one when it is null.</summary>
    public void RequestClear(Vehicle? pod) => _requests.Enqueue(new Request(Kind.Clear, pod, null, 0));

    private static void BeforeVehicleSolvers()
    {
        var spawner = _instance;
        if (spawner == null)
            return;
        try
        {
            spawner.Step();
        }
        catch (Exception ex)
        {
            spawner._requests.Clear();
            spawner.SetStatus("Failed: " + ex.Message, true);
            if (_faultLogged)
                return;
            _faultLogged = true;
            Console.WriteLine($"floaty-mcfloatface: physics-step hook failed (logged once): {ex}");
        }
    }

    private void Step()
    {
        if (Universe.CurrentSystem == null)
        {
            _requests.Clear();
            return;
        }
        if (_requests.Count == 0 && !KeepAwake)
            return;
        Pods.Collect(_pods, _sardines);
        while (_requests.TryDequeue(out var request))
        {
            if (request.Kind == Kind.Spawn)
                Spawn(request.Pod, request.Indicator!, request.Count, request.At, request.Still, request.Size);
            else
                Clear(request.Pod);
        }
        if (KeepAwake && _sardines.Count > 0 && Universe.SimulationSpeed <= 1.0)
            WakeTinsAndPods();
    }

    // ---- spawning ---------------------------------------------------------------------------------

    private void Spawn(Vehicle? pod, Indicator indicator, int count, double3? at, bool still, double size)
    {
        if (pod is not { IsDisposed: false } || !ReferenceEquals(pod.System, Universe.CurrentSystem))
        {
            SetStatus("That vessel is gone.", true);
            return;
        }
        if (Pods.FindPod(pod) is not { } podPart)
        {
            SetStatus($"{pod.Id} has no Floaty McFloatface pod.", true);
            return;
        }
        if (WorkerState?.GetValue(pod) is not VehicleUpdateState { Bubble: { } bubble })
        {
            SetStatus($"{pod.Id} is not in a physics bubble (fly closer to it).", true);
            return;
        }

        // Points still free of tins floating in this cabin.
        var taken = new List<double3>();
        foreach (var sardine in _sardines)
        {
            if (ReferenceEquals(Pods.NearestPod(sardine, _pods, PodReach), pod))
                taken.Add(Pods.WorldToPod(pod, podPart, sardine));
        }
        var points = new List<double3>();
        for (int i = 0; at is { } fixedPoint && i < count; i++)
            points.Add(fixedPoint + new double3(0, 0.3 * i, 0));
        for (int i = 0; at == null && i < CabinLayout.SpawnPoints.Length && points.Count < count; i++)
        {
            var (x, y, z) = CabinLayout.SpawnPoint(_spawnCursor + i);
            var point = new double3(x, y, z);
            var free = true;
            // A bigger indicator needs more room around it (smaller ones keep the usual spacing).
            foreach (var other in taken)
                free &= (other - point).Length() >= MinSeparation * Math.Max(1.0, size);
            if (free)
                points.Add(point);
        }
        _spawnCursor += count;
        if (points.Count == 0)
        {
            SetStatus("Cabin full: wait, or Clear All.", true);
            return;
        }

        // A pod on rails has no current physics state: bring it up to date and off rails first, as the game does
        // before it sheds debris.
        WakeUp(pod);

        var made = 0;
        string? failure = null;
        for (int i = 0; i < points.Count; i++)
        {
            if (TrySpawnTin(pod, podPart, bubble, indicator.PartId, points[i], still, size, out var error))
                made++;
            else
                failure ??= error;
        }
        SpawnedTotal += made;
        if (failure != null)
            SetStatus($"Released {made} of {indicator.Name}; {failure}", true);
        else
            SetStatus((made == 1 ? $"Released {indicator.Name} in {pod.Id}." : $"Released {indicator.Name} ({made}) in {pod.Id}.") +
                      (made < count ? " (The rest of the cabin is taken.)" : ""), false);
    }

    private bool TrySpawnTin(Vehicle pod, Part podPart, PhysicsBubble bubble, string partId, double3 pointPod,
        bool still, double size, out string error)
    {
        error = "";
        if (Pods.Template(partId) is not { } template)
        {
            error = $"part {partId} is not loaded (is the mod's XML installed?).";
            return false;
        }

        var host = pod.GetPhysicsStates();
        var body2Phys = host.Kinematic.Body2Phys;
        var podToVehicle = podPart.Asmb2VehicleAsmb;

        // Pose: at the spawn point, facing a random way.
        var offsetBody = Pods.PodToBody(pod, podPart, pointPod);
        var tinToVehicle = doubleQuat.Concatenate(still ? doubleQuat.Identity : RandomRotation(), podToVehicle);
        var tinBody2Cce = doubleQuat.Concatenate(tinToVehicle, pod.Body2Cce);
        var tinBody2Phys = doubleQuat.Concatenate(tinToVehicle, body2Phys);

        // Motion: the pod's at that point (its velocity plus its spin carrying the point round), plus a little
        // drift and tumble of the tin's own, both drawn in the pod's frame.
        var drift = still ? double3.Zero : Ball(CabinLayout.MaxDriftSpeed).Transform(podToVehicle).Transform(body2Phys);
        var tumble = still ? double3.Zero : Ball(CabinLayout.MaxTumbleRate).Transform(podToVehicle).Transform(body2Phys);
        var position = host.Kinematic.PositionPhys + offsetBody.Transform(body2Phys);
        var velocity = host.Kinematic.VelocityPhys
                       + double3.Cross(pod.BodyRates, offsetBody).Transform(body2Phys) + drift;
        var angularVelocity = host.Kinematic.AngularVelocityPhys + tumble;
        // Body rates are inertial even in a planet-fixed bubble: derive them from the chosen physics-frame spin.
        var bodyRates = PhysicsStates.GetBodyRates(host.Origin.BubFrame, angularVelocity, tinBody2Phys, pod.Parent);

        Span<char> idBuffer = stackalloc char[256];
        var id = pod.GenerateSplitId(idBuffer).ToString();
        Part? root = null;
        Vehicle? created = null;
        try
        {
            root = new Part(id, template);
            if (size != 1.0)
            {
                // The game's own part scale: meshes, colliders (on the subpart, under its XML scale) and the inert
                // mass (by volume) follow it, and the vessel's save keeps it.
                root.Scale = new double3(size, size, size);
                root.RefreshScale();
                root.UpdateBounds();
            }
            root.Tree = PartTree.CreateFromNewPartTree(root);
            created = Vehicle.CreateVehicle(pod.System, tinBody2Cce, bodyRates, pod.Parent, id, root, pod.Orbit);
            pod.Parent.Children.Add(created);
            created.AddToBubble(bubble);
            var state = created.GetPhysicsStatesMutable();
            state.Kinematic.PositionPhys = position;
            state.Kinematic.VelocityPhys = velocity;
            state.Kinematic.Body2Phys = tinBody2Phys;
            state.Kinematic.AngularVelocityPhys = angularVelocity;
            state.Props.SetOnRails(isOnRails: false);
            created.MarkAsDebris();
            created.SetFlightPlan(new FlightPlan(state.ComputeOrbit(pod.OrbitColor), created.Hash));
            created.UpdatePerFrameData();
            return true;
        }
        catch (Exception ex)
        {
            error = "one failed: " + ex.Message;
            Console.WriteLine($"floaty-mcfloatface: spawning {partId} failed: {ex}");
            try
            {
                if (created is { IsDisposed: false })
                    Universe.DestroyVehicle(created);
                else if (root?.Tree is { IsDisposed: false } tree)
                    tree.Dispose();
            }
            catch (Exception cleanup)
            {
                Console.WriteLine($"floaty-mcfloatface: cleaning up the failed {partId}: {cleanup.Message}");
            }
            return false;
        }
    }

    // ---- clearing ---------------------------------------------------------------------------------

    private void Clear(Vehicle? pod)
    {
        var removed = 0;
        foreach (var sardine in _sardines)
        {
            if (sardine.IsDisposed)
                continue;
            if (pod != null && !ReferenceEquals(Pods.NearestPod(sardine, _pods, PodReach), pod))
                continue;
            Universe.DestroyVehicle(sardine);
            removed++;
        }
        _sardines.RemoveAll(v => v.IsDisposed);
        SetStatus(removed == 0 ? "Nothing loose to clear." : $"Cleared {removed} loose indicator(s).", false);
    }

    // ---- staying off rails ------------------------------------------------------------------------

    /// <summary>
    /// A vehicle coasting on rails is moved along its orbit without the physics step, and so without contacts:
    /// a tin would sail through the cabin wall. Every frame at normal speed, take the tins and every pod holding
    /// one back off rails, the way the game does before shedding debris.
    /// </summary>
    private void WakeTinsAndPods()
    {
        var woke = false;
        foreach (var sardine in _sardines)
        {
            woke |= WakeUp(sardine);
            if (Pods.NearestPod(sardine, _pods, PodReach) is { } pod)
                woke |= WakeUp(pod);
        }
        if (woke)
            WakeCount++;
    }

    /// <summary>Takes a vehicle coasting on rails in free fall off rails; returns whether it was on them.</summary>
    private static bool WakeUp(Vehicle vehicle)
    {
        if (vehicle.IsDisposed || vehicle.Situation != Situation.Freefall)
            return false;
        var orbit = vehicle.Orbit;
        vehicle.GetPhysicsStatesMutable().UpdateFromAnalytic(orbit, in orbit.StateVectors, vehicle.Body2Cce,
            vehicle.BodyRates, Situation.Maneuvering);
        return true;
    }

    // ---- helpers ----------------------------------------------------------------------------------

    private double3 Ball(double radius)
    {
        var (x, y, z) = CabinLayout.RandomInBall(_random, radius);
        return new double3(x, y, z);
    }

    /// <summary>A uniformly random rotation (Shoemake's method).</summary>
    private doubleQuat RandomRotation()
    {
        double u1 = _random.NextDouble(), u2 = _random.NextDouble() * 2 * Math.PI, u3 = _random.NextDouble() * 2 * Math.PI;
        double a = Math.Sqrt(1 - u1), b = Math.Sqrt(u1);
        return doubleQuat.Normalize(new doubleQuat(a * Math.Sin(u2), a * Math.Cos(u2), b * Math.Sin(u3), b * Math.Cos(u3)));
    }

    private void SetStatus(string status, bool isError)
    {
        Status = status;
        StatusIsError = isError;
        StatusTicks = Environment.TickCount64;
    }
}
