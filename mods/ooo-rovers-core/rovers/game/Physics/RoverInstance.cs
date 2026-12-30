using System.Diagnostics;
using System.Numerics;
using BepuPhysics;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// One vehicle with wheels: its parts as read on the main thread, what its wheels sense in each physics step
/// (docs/rovers/integration.md, "One step" 1 to 4), and the solver that steps it (5 and 6, in RoverInstance.Solve.cs).
/// Built by <see cref="RoverRegistry"/> on the main thread; then written only by the step of the one bubble the
/// vehicle is in.
/// </summary>
internal sealed partial class RoverInstance
{
    /// <summary>Spacing of the height grid, metres (settled in the game: integration.md, "One step" 3).</summary>
    public const float DefaultSpacing = 0.5f;

    /// <summary>Distance of the lowest wheel from the ground that counts as near: 5 m plus twice a step's travel.</summary>
    public const float NearGroundMetres = 5;

    /// <summary>
    /// Furthest a hub is taken to move in one step when the ground under it is laid out: 150 m/s at 60 steps a second.
    /// The patch's buffer is sized for it on the main thread, so a faster craft never makes the worker allocate; its
    /// wheels then find the edge of the patch continued flat.
    /// </summary>
    public const float MaxStepTravel = 2.5f;

    // Room around the hubs for suspension travel before something counts as in a wheel's way, and around the patch.
    private const float TravelMargin = 0.3f;
    private float _travelMargin = TravelMargin;

    // Above the near-ground limit by less than this, a rover coming down fills the ground it will land on, in budget.
    private const float ApproachMetres = 30;

    private const double LookAheadSeconds = 0.5;

    private Vector3[] _hubPhys = [], _hubNext = [];
    private Vec3d[] _hubsCcf = [];
    private float[] _needPad = [];
    private float _reachOfBody;
    private Celestial? _body;
    private int _patchCapacity;

    // The pose the step was sensed at (the body's, unless a probe moved it).
    private RigidPose _pose;
    private BodyVelocity _velocity;
    private Vector3 _upPhys;

    public RoverInstance(Vehicle vehicle, RoverLayout layout, long signature, float spacing)
    {
        Vehicle = vehicle;
        Ground = new GroundMaps(spacing);
        Apply(layout, signature);
        // A rescan, dock or core change on an existing vehicle must not reapply launch defaults.
        if (layout.Core >= 0 && RoverCoreModule.Find(vehicle.Parts.Parts[layout.Core]) is { } core)
            ApplyControls(core.Defaults, 0);
    }

    internal RoverControls Controls => new()
    {
        Power = PowerOn, Mode = DriveMode, Steering = SteerKeys, Assists = Assists,
        SpeedLimit = Keys.Limit, RideHeight = Keys.RideHeight,
    };

    internal void ApplyControls(RoverControls controls, float target)
    {
        PowerOn = controls.Power;
        DriveMode = controls.Mode;
        SteerKeys = controls.Steering;
        Assists = controls.Assists;
        Keys.Limit = controls.SpeedLimit;
        Keys.Restore(target, controls.RideHeight);
    }

    public Vehicle Vehicle { get; }
    public RoverLayout Layout { get; private set; } = null!;
    public long Signature { get; private set; }

    /// <summary>The game's per-vehicle worker state, looked up at every refresh (main thread).</summary>
    public VehicleUpdateState? UpdateState { get; set; }
    internal RoverRecovery Recovery { get; } = new();

    public GroundMaps Ground { get; private set; }
    public HeightTiles Tiles => Ground.Current;
    public GroundPatch Patch { get; } = new();
    public ObstacleSet Obstacles { get; } = new();
    public ObstacleGather Gather { get; } = new();

    // Diagnostics written by the step, read by the main thread for reports only (a torn read there is harmless).
    public bool NearGround;
    public float LowestWheelClearance = float.NaN;
    public long Steps, SkippedOnRails, SkippedFar, SkippedAboveTerrain, OnFloor, Approaching, Sensed;
    public double GroundMicros, ObstacleMicros, GroundMicrosMax, ObstacleMicrosMax, GroundMicrosSum, ObstacleMicrosSum;
    public double FirstStepMicros = double.NaN, LastCheckMicros;
    public int SlowestStepSamples, LastStepSamples, MostStepSamples;
    public int Faults;
    public string? LastFault;

    /// <summary>Extra metres around each wheel for a probe that wants to see obstacles further out; 0 in play.</summary>
    public float ProbeReach;

    /// <summary>For a probe only: the rover taken as if moved by this much (body's fixed frame) and moving at this
    /// velocity, to measure what the checks cost in places a test cannot put it.</summary>
    public Vec3d ProbeOffsetCcf;
    public Vec3d? ProbeVelocityCcf;

    /// <summary>Takes a new layout after the part tree changed; keeps the height cache. Main thread.</summary>
    public void Apply(RoverLayout layout, long signature)
    {
        Layout = layout;
        Signature = signature;
        Stood = OnWheels;
        Voice.Chassis = null;
        _travelMargin = TravelMargin * layout.TravelScale;
        int wheels = Math.Min(layout.Wheels.Length, ObstacleGather.MaxWheels);
        _hubPhys = new Vector3[wheels];
        _hubNext = new Vector3[wheels];
        _hubsCcf = new Vec3d[2 * wheels];
        _needPad = new float[2 * wheels];
        // Until the first step measures it from the centre of mass, from the vehicle's origin plus a metre.
        _reachOfBody = 1;
        foreach (RoverWheel wheel in layout.Wheels) _reachOfBody = MathF.Max(_reachOfBody, wheel.Hub.Length() + wheel.Radius + _travelMargin + 1);
        SizePatch();
        RigWanted();
    }

    /// <summary>Main thread at the simulation point only: a new spacing empties the cache.</summary>
    public void SetSpacing(float spacing)
    {
        if (spacing == Ground.Spacing) return;
        Ground = new GroundMaps(spacing);
        SizePatch();
    }

    /// <summary>
    /// For a probe that moves the rover where it is not (main thread at the simulation point): the maps it reads and
    /// fills instead of the rover's own, which stay as they were. Gives back the maps that were in use.
    /// </summary>
    public GroundMaps SwapGround(GroundMaps maps)
    {
        GroundMaps old = Ground;
        Ground = maps;
        return old;
    }

    // The patch's buffer grows only here, on the main thread: the widest wheel footprint plus a step each way and margins.
    // FillPatch keeps a patch within max(MaxPatchSide, the ground under the wheels), and the hubs' travel is capped, so
    // this is the most a step can ask for.
    private void SizePatch()
    {
        float span = 0;
        foreach (RoverWheel a in Layout.Wheels)
        foreach (RoverWheel b in Layout.Wheels)
            span = MathF.Max(span, Vector3.Distance(a.Hub, b.Hub) + a.Radius + b.Radius);
        int side = Math.Max(HeightTiles.MaxPatchSide, (int)MathF.Ceiling((span + 2 * MaxStepTravel + 2 + 2 * (_travelMargin - TravelMargin)) / Ground.Spacing) + 4);
        _patchCapacity = side * side;
        Patch.Reset(Vector3.Zero, Vector3.UnitZ, Vector3.UnitY, Vector3.UnitX, Ground.Spacing, side, side);
    }

    /// <summary>Points the patch buffer holds without growing (checks).</summary>
    public int PatchCapacity => _patchCapacity;

    /// <summary>
    /// Fills the ground patch and the obstacle set for one step of <paramref name="sim"/>, unless the rover is on rails or
    /// far from anything; true when it is near ground. Worker thread (or the main thread at the simulation point):
    /// never throws, allocates nothing. <paramref name="evenOnRails"/> is for a probe of a rover standing parked.
    /// </summary>
    public bool Sense(ConstraintSim sim, VehicleUpdateState state, double dt, bool evenOnRails = false)
    {
        Steps++;
        long start = Stopwatch.GetTimestamp();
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
        LastCheckMicros = (Stopwatch.GetTimestamp() - start) * 1e6 / Stopwatch.Frequency;
        return NearGround;
    }

    private bool SenseCore(ConstraintSim sim, VehicleUpdateState state, float dt, bool evenOnRails)
    {
        Aloft = HeldAloft = false;
        // In orbit the game puts every coasting body on rails anew each step, also one that rides on a floor there.
        bool railed = !evenOnRails && state.GetReadOnlyProps().Situation.IsOnRails();
        if (railed && state.Origin.BubFrame == BubbleFrame.Ccf)
        {
            SkippedOnRails++;
            return false;
        }
        if (state.Origin.Parent is not Celestial body || _hubPhys.Length == 0) return false;

        BodyReference rover = sim.Simulation.Bodies[state.BepuHandles.Body];
        RigidPose pose = rover.Pose;
        BodyVelocity velocity = rover.Velocity;

        // The bubble's frame is the body's fixed frame on the ground, its inertial frame higher up.
        bool fixedFrame = state.Origin.BubFrame == BubbleFrame.Ccf;
        doubleQuat bubToCcf = fixedFrame ? doubleQuat.Identity : body.GetCci2Ccf(state.Origin.Time);
        Quaternion ccfToPhys = fixedFrame ? Quaternion.Identity : Quaternion.Normalize(bubToCcf.Inverse().ToBepu());
        double3 origin = state.Origin.PositionBub;
        if (ProbeOffsetCcf != default) pose.Position += ProbeOffsetCcf.Rotate(ccfToPhys).ToFloat();
        if (ProbeVelocityCcf is { } probeVelocity) velocity.Linear = probeVelocity.Rotate(ccfToPhys).ToFloat();
        _pose = pose;
        _velocity = velocity;
        float speed = velocity.Linear.Length();
        float nearLimit = NearGroundMetres + 2 * speed * dt;
        Vec3d roverCcf = ToCcf(origin, pose.Position, bubToCcf, fixedFrame);
        double distance = roverCcf.Length();
        _upPhys = (roverCcf * (1 / distance)).Rotate(ccfToPhys).ToFloat();

        // Far above the highest ground of the body: only the floor of a heavy craft that turns is looked at.
        bool far = distance - body.MaxTerrainRadius - _reachOfBody > nearLimit + 1;
        if (far && SenseAloft(sim, state, pose, velocity, dt)) return true;
        if (far || railed)
        {
            if (railed) SkippedOnRails++;
            else SkippedFar++;
            LowestWheelClearance = float.NaN;
            return false;
        }

        // One sample of the ground under the craft. Far above it, only a floor, deck or bridge in the wheels' way
        // (boxes grown by the same margin) makes it worth going on.
        var terrain = new CelestialRadius(body);
        double aboveTerrain = distance - terrain.RadiusAt(roverCcf * (1 / distance)) - _reachOfBody;
        Vector3 com = state.GetReadOnlyProps().CenterOfMassAsmb.ToBepu();
        RoverWheel[] wheels = Layout.Wheels;
        bool terrainFar = aboveTerrain > nearLimit;
        if (body != _body)
        {
            Ground.Reset();
            _body = body;
        }
        PlaceWheels(pose, velocity, com, wheels, dt, terrainFar ? nearLimit : 0);
        if (terrainFar)
        {
            Gather.Gather(sim, state, pose.Position, Obstacles, dt);
            if (Gather.Found == 0)
            {
                SkippedAboveTerrain++;
                LowestWheelClearance = float.NaN;
                // Coming down: use the time to fill the ground under the craft, within the lookahead budget.
                if (aboveTerrain < nearLimit + ApproachMetres)
                {
                    Approaching++;
                    StepGround(origin, bubToCcf, fixedFrame, ccfToPhys, velocity, roverCcf, terrain, fillPatch: false);
                }
                return false;
            }
            OnFloor++;
            PlaceWheels(pose, velocity, com, wheels, dt, 0);
        }

        long t0 = Stopwatch.GetTimestamp();
        StepGround(origin, bubToCcf, fixedFrame, ccfToPhys, velocity, roverCcf, terrain, fillPatch: true);
        float lowest = float.MaxValue;
        for (int i = 0; i < _hubPhys.Length; i++)
            lowest = MathF.Min(lowest, Patch.Sample(_hubPhys[i] - pose.Position, out _) - wheels[i].Radius);
        LowestWheelClearance = lowest;
        long t1 = Stopwatch.GetTimestamp();

        // Obstacles in the wheels' swept boxes.
        Gather.Gather(sim, state, pose.Position, Obstacles, dt);
        long t2 = Stopwatch.GetTimestamp();

        double ground = (t1 - t0) * 1e6 / Stopwatch.Frequency, obstacles = (t2 - t1) * 1e6 / Stopwatch.Frequency;
        int samples = Ground.SamplesThisStep;
        if (Sensed == 0) FirstStepMicros = ground + obstacles;
        GroundMicros = ground;
        ObstacleMicros = obstacles;
        LastStepSamples = samples;
        MostStepSamples = Math.Max(MostStepSamples, samples);
        if (ground > GroundMicrosMax) SlowestStepSamples = samples;
        GroundMicrosMax = Math.Max(GroundMicrosMax, ground);
        ObstacleMicrosMax = Math.Max(ObstacleMicrosMax, obstacles);
        GroundMicrosSum += ground;
        ObstacleMicrosSum += obstacles;
        Sensed++;
        return lowest <= nearLimit || Gather.Found > 0;
    }

    /// <summary>
    /// Whether the rover needs the game's contact step (the postfix on <c>UpdateIsAnyConstrained</c>): not on rails and
    /// near ground by the cheap tests of <see cref="SenseCore"/> (the highest terrain, then one sample), or near
    /// a solid surface, including a raised floor that has not been sensed yet. <paramref name="dt"/> is the length of the step to come. Without it a rover whose wheels hold it off the ground has no Bepu contact,
    /// the game skips the contact step and the rover is never sensed. Never throws.
    /// </summary>
    public bool WantsContactStep(ConstraintSim sim, VehicleUpdateState state, float dt)
    {
        try
        {
            if (!CanSolve || state.Origin.Parent is not Celestial body) return false;
            bool railed = state.GetReadOnlyProps().Situation.IsOnRails();
            if (railed && state.Origin.BubFrame == BubbleFrame.Ccf) return false;
            if (NearGround && (Aloft || !railed)) return true;
            BodyReference rover = sim.Simulation.Bodies[state.BepuHandles.Body];
            bool fixedFrame = state.Origin.BubFrame == BubbleFrame.Ccf;
            doubleQuat bubToCcf = fixedFrame ? doubleQuat.Identity : body.GetCci2Ccf(state.Origin.Time);
            Vec3d roverCcf = ToCcf(state.Origin.PositionBub, rover.Pose.Position, bubToCcf, fixedFrame);
            double distance = roverCcf.Length();
            float nearLimit = DriveRules.ContactReach(rover.Velocity.Linear.Length(), dt);   // dt: the step to come
            if (distance - body.MaxTerrainRadius - _reachOfBody > nearLimit + 1)
                return FindFloor(sim, state, rover.Pose, rover.Velocity, dt);
            if (railed) return false;
            if (distance - new CelestialRadius(body).RadiusAt(roverCcf * (1 / distance)) - _reachOfBody <= nearLimit)
                return true;

            // A vehicle released from rails above terrain can already be within reach of a deck or bridge.
            // Ask for contact before its chassis falls onto the deck while the wheel solver is idle.
            Vector3 com = state.GetReadOnlyProps().CenterOfMassAsmb.ToBepu();
            PlaceWheels(rover.Pose, rover.Velocity, com, Layout.Wheels, dt, 0);
            Gather.Gather(sim, state, rover.Pose.Position, Obstacles, dt);
            return Gather.Found > 0;
        }
        catch (Exception ex)
        {
            Faults++;
            LastFault = ex.GetType().Name;
            return false;
        }
    }

    // Hubs now and after the step, their swept boxes (grown by extra metres for the far check), and their reach.
    private void PlaceWheels(in RigidPose pose, in BodyVelocity velocity, Vector3 com, RoverWheel[] wheels, float dt, float extra)
    {
        float reachOfBody = 0;
        Gather.BeginWheels();
        for (int i = 0; i < _hubPhys.Length; i++)
        {
            Vector3 arm = Vector3.Transform(wheels[i].Hub - com, pose.Orientation);
            _hubPhys[i] = pose.Position + arm;
            _hubNext[i] = _hubPhys[i] + (velocity.Linear + Vector3.Cross(velocity.Angular, arm)) * dt;
            float reach = wheels[i].Radius + _travelMargin + ProbeReach;
            Gather.AddWheel(_hubPhys[i], _hubNext[i], reach + extra);
            reachOfBody = MathF.Max(reachOfBody, arm.Length() + reach);
        }
        _reachOfBody = reachOfBody;
    }

    // The ground under the wheels now and at the end of the step (never cut), a margin around it, and the lookahead.
    private void StepGround(double3 origin, doubleQuat bubToCcf, bool fixedFrame, Quaternion ccfToPhys, in BodyVelocity velocity,
        Vec3d roverCcf, CelestialRadius terrain, bool fillPatch)
    {
        RoverWheel[] wheels = Layout.Wheels;
        for (int i = 0; i < _hubPhys.Length; i++)
        {
            Vector3 travel = _hubNext[i] - _hubPhys[i];
            float length = travel.Length();
            if (length > MaxStepTravel) travel *= MaxStepTravel / length;
            _hubsCcf[2 * i] = ToCcf(origin, _hubPhys[i], bubToCcf, fixedFrame);
            _hubsCcf[2 * i + 1] = ToCcf(origin, _hubPhys[i] + travel, bubToCcf, fixedFrame);
            _needPad[2 * i] = _needPad[2 * i + 1] = wheels[i].Radius;
        }
        Vec3d velocityCcf = new Vec3d(velocity.Linear.X, velocity.Linear.Y, velocity.Linear.Z).Rotate(Quaternion.Inverse(ccfToPhys));
        Ground.Step(Patch, _hubsCcf, _needPad, _travelMargin, roverCcf, velocityCcf, LookAheadSeconds, ccfToPhys, terrain, fillPatch);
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
