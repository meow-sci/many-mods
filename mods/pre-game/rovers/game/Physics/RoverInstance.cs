using System.Diagnostics;
using System.Numerics;
using BepuPhysics;
using Brutal.Numerics;
using KSA;
using MeowSci.PreGame.Rovers.Physics;

namespace MeowSci.PreGame.Rovers;

/// <summary>
/// One vehicle with wheels: its parts as read on the main thread, and what its wheels sense in each physics step
/// (docs/rovers/integration.md, "One step" 1 to 4). Built by <see cref="RoverRegistry"/> on the main thread; then
/// written only by the step of the one bubble the vehicle is in. Steps 5 and 6 (the solver, velocities back to the
/// body) and the postfix join here when the solver exists.
/// </summary>
internal sealed class RoverInstance
{
    /// <summary>Spacing of the height grid, metres (settled in the game: integration.md, "One step" 3).</summary>
    public const float DefaultSpacing = 0.5f;

    /// <summary>Distance of the lowest wheel from the ground that counts as near: 5 m plus twice a step's travel.</summary>
    public const float NearGroundMetres = 5;

    // Room around the hubs for suspension travel and a step's motion before something counts as in a wheel's way.
    private const float TravelMargin = 0.3f;

    private Vector3[] _hubPhys = [], _hubNext = [];
    private float _reachOfBody;
    private Celestial? _body;

    public RoverInstance(Vehicle vehicle, RoverLayout layout, long signature, float spacing)
    {
        Vehicle = vehicle;
        Tiles = new HeightTiles(spacing);
        Apply(layout, signature);
    }

    public Vehicle Vehicle { get; }
    public RoverLayout Layout { get; private set; } = null!;
    public long Signature { get; private set; }

    /// <summary>The game's per-vehicle worker state, looked up at every refresh (main thread).</summary>
    public VehicleUpdateState? UpdateState { get; set; }

    public HeightTiles Tiles { get; private set; }
    public GroundPatch Patch { get; } = new();
    public ObstacleSet Obstacles { get; } = new();
    public ObstacleGather Gather { get; } = new();

    // Diagnostics written by the step, read by the main thread for reports only (a torn read there is harmless).
    public bool NearGround;
    public float LowestWheelClearance = float.NaN;
    public long Steps, SkippedOnRails, SkippedFar, Sensed;
    public double GroundMicros, ObstacleMicros, GroundMicrosMax, ObstacleMicrosMax, GroundMicrosSum, ObstacleMicrosSum;
    public int Faults;
    public string? LastFault;

    /// <summary>Extra metres around each wheel for a probe that wants to see obstacles further out; 0 in play.</summary>
    public float ProbeReach;

    /// <summary>Takes a new layout after the part tree changed; keeps the height cache.</summary>
    public void Apply(RoverLayout layout, long signature)
    {
        Layout = layout;
        Signature = signature;
        int wheels = Math.Min(layout.Wheels.Length, ObstacleGather.MaxWheels);
        _hubPhys = new Vector3[wheels];
        _hubNext = new Vector3[wheels];
        // Until the first step measures it from the centre of mass, from the vehicle's origin plus a metre.
        _reachOfBody = 1;
        foreach (RoverWheel wheel in layout.Wheels) _reachOfBody = MathF.Max(_reachOfBody, wheel.Hub.Length() + wheel.Radius + TravelMargin + 1);
    }

    /// <summary>Main thread at the simulation point only: a new spacing empties the cache.</summary>
    public void SetSpacing(float spacing)
    {
        if (spacing != Tiles.Spacing) Tiles = new HeightTiles(spacing);
    }

    /// <summary>
    /// Fills the ground patch and the obstacle set for one step of <paramref name="sim"/>, unless the rover is on rails or
    /// far from anything; true when it is near ground. Worker thread (or the main thread at the simulation point):
    /// never throws, allocates nothing. <paramref name="evenOnRails"/> is for a probe of a rover standing parked.
    /// </summary>
    public bool Sense(ConstraintSim sim, VehicleUpdateState state, double dt, bool evenOnRails = false)
    {
        Steps++;
        try
        {
            NearGround = SenseCore(sim, state, (float)dt, evenOnRails);
        }
        catch (Exception ex)
        {
            // Never out of the physics step: a throw there freezes every vehicle in the bubble.
            Faults++;
            LastFault = ex.GetType().Name;
            NearGround = false;
        }
        return NearGround;
    }

    private bool SenseCore(ConstraintSim sim, VehicleUpdateState state, float dt, bool evenOnRails)
    {
        if (!evenOnRails && state.GetReadOnlyProps().Situation.IsOnRails())
        {
            SkippedOnRails++;
            return false;
        }
        if (state.Origin.Parent is not Celestial body || _hubPhys.Length == 0) return false;

        BodyReference rover = sim.Simulation.Bodies[state.BepuHandles.Body];
        RigidPose pose = rover.Pose;
        BodyVelocity velocity = rover.Velocity;
        float speed = velocity.Linear.Length();
        float nearLimit = NearGroundMetres + 2 * speed * dt;

        // The bubble's frame is the body's fixed frame on the ground, its inertial frame higher up.
        bool fixedFrame = state.Origin.BubFrame == BubbleFrame.Ccf;
        doubleQuat bubToCcf = fixedFrame ? doubleQuat.Identity : body.GetCci2Ccf(state.Origin.Time);
        Quaternion ccfToPhys = fixedFrame ? Quaternion.Identity : Quaternion.Normalize(bubToCcf.Inverse().ToBepu());
        double3 origin = state.Origin.PositionBub;
        Vec3d roverCcf = ToCcf(origin, pose.Position, bubToCcf, fixedFrame);

        // Far above the highest ground of the body: nothing else is looked at.
        double clearance = roverCcf.Length() - body.MaxTerrainRadius - _reachOfBody;
        if (clearance > nearLimit + 1)
        {
            SkippedFar++;
            LowestWheelClearance = float.NaN;
            return false;
        }

        long t0 = Stopwatch.GetTimestamp();
        if (body != _body)
        {
            Tiles.Reset();
            _body = body;
        }
        Vector3 com = state.GetReadOnlyProps().CenterOfMassAsmb.ToBepu();
        RoverWheel[] wheels = Layout.Wheels;
        float reachOfBody = 0;
        Gather.BeginWheels();
        for (int i = 0; i < _hubPhys.Length; i++)
        {
            Vector3 arm = Vector3.Transform(wheels[i].Hub - com, pose.Orientation);
            _hubPhys[i] = pose.Position + arm;
            _hubNext[i] = _hubPhys[i] + (velocity.Linear + Vector3.Cross(velocity.Angular, arm)) * dt;
            float reach = wheels[i].Radius + TravelMargin + ProbeReach;
            Gather.AddWheel(_hubPhys[i], _hubNext[i], reach);
            reachOfBody = MathF.Max(reachOfBody, arm.Length() + reach);
        }
        _reachOfBody = reachOfBody;

        // Ground: the map under the rover, a patch over every wheel's reach and a step's travel, then ahead of travel.
        Tiles.BeginStep();
        Tiles.EnsureAnchor(roverCcf);
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        for (int i = 0; i < _hubPhys.Length; i++)
        {
            float pad = wheels[i].Radius + TravelMargin + speed * dt;
            Tiles.ToMap(ToCcf(origin, _hubPhys[i], bubToCcf, fixedFrame), out double x, out double y, out _);
            x0 = Math.Min(x0, x - pad);
            y0 = Math.Min(y0, y - pad);
            x1 = Math.Max(x1, x + pad);
            y1 = Math.Max(y1, y + pad);
        }
        var terrain = new CelestialRadius(body);
        Tiles.FillPatch(Patch, x0, y0, x1, y1, roverCcf, ccfToPhys, terrain);
        Vec3d velocityCcf = fixedFrame ? new Vec3d(velocity.Linear.X, velocity.Linear.Y, velocity.Linear.Z)
            : new Vec3d(velocity.Linear.X, velocity.Linear.Y, velocity.Linear.Z).Rotate(Quaternion.Inverse(ccfToPhys));
        const double lookAhead = 0.5;
        Tiles.FillAhead(x0, y0, x1, y1, Vec3d.Dot(velocityCcf, Tiles.East) * lookAhead, Vec3d.Dot(velocityCcf, Tiles.North) * lookAhead, terrain);

        float lowest = float.MaxValue;
        for (int i = 0; i < _hubPhys.Length; i++)
            lowest = MathF.Min(lowest, Patch.Sample(_hubPhys[i] - pose.Position, out _) - wheels[i].Radius);
        LowestWheelClearance = lowest;
        long t1 = Stopwatch.GetTimestamp();

        // Obstacles in the wheels' swept boxes.
        Gather.Gather(sim, state, pose.Position, Obstacles);
        long t2 = Stopwatch.GetTimestamp();

        double ground = (t1 - t0) * 1e6 / Stopwatch.Frequency, obstacles = (t2 - t1) * 1e6 / Stopwatch.Frequency;
        GroundMicros = ground;
        ObstacleMicros = obstacles;
        GroundMicrosMax = Math.Max(GroundMicrosMax, ground);
        ObstacleMicrosMax = Math.Max(ObstacleMicrosMax, obstacles);
        GroundMicrosSum += ground;
        ObstacleMicrosSum += obstacles;
        Sensed++;
        return lowest <= nearLimit || Gather.Found > 0;
    }

    /// <summary>Hub positions of the last step in the physics frame (absolute), for reports.</summary>
    public ReadOnlySpan<Vector3> Hubs => _hubPhys;

    private static Vec3d ToCcf(double3 originBub, Vector3 phys, doubleQuat bubToCcf, bool fixedFrame)
    {
        double3 p = originBub + new double3(phys.X, phys.Y, phys.Z);
        if (!fixedFrame) p = p.Transform(bubToCcf);
        return new Vec3d(p.X, p.Y, p.Z);
    }
}
