using System.Numerics;
using BepuPhysics;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// A rover far from any ground that rides on the floor of a much heavier craft, as in a turning drum
/// (docs/rovers/integration.md, "Floors in orbit"). Everything here is behind the altitude gate of <see cref="SenseCore"/>:
/// a rover on or near a planet never gets here.
/// </summary>
internal sealed partial class RoverInstance
{
    // The floor hardly feels the rover, so its own turning is taken as given for the step.
    private const float HeavierThanRover = 100;

    private FloorFrame _floor;
    private int _floorBody;
    private float _lastAloft;      // length of the step before, if this one follows it on the same floor
    private double _aloftUntil = double.NaN;

    /// <summary>The last sensed step was on, or within reach of, the floor of a heavy turning craft. Worker thread.</summary>
    public bool Aloft { get; private set; }

    /// <summary>The craft within reach holds the rover: the game was told to let the two pass through each other.</summary>
    public bool HeldAloft { get; private set; }

    /// <summary>Steps solved on such a floor (0 for a rover that stayed on planets).</summary>
    public long AloftSteps;

    /// <summary>
    /// Main thread, once a frame by <see cref="RoverControl"/>: the rover is parked and does not step. In orbit the game's own
    /// flag says nothing: it is set anew for every coasting body, stepping or not, and cleared by any contact in the bubble.
    /// </summary>
    public bool OnRails { get; private set; }

    public bool UpdateOnRails(double realSinceStep) =>
        OnRails = DriveRules.OnRails(Vehicle.Situation.IsOnRails(), HeldAloft, Latest is { Aloft: true }, realSinceStep < RoverControl.StepRecent);

    // Finds the floor and lays everything out as seen from it; false where there is none, and the rover is left to the game.
    private bool SenseAloft(ConstraintSim sim, VehicleUpdateState state, in RigidPose pose, in BodyVelocity velocity, float dt)
    {
        if (!FindFloor(sim, state, pose, velocity, dt)) return false;
        Vector3 com = state.GetReadOnlyProps().CenterOfMassAsmb.ToBepu();
        PlaceWheels(pose, velocity, com, Layout.Wheels, dt, 0);
        Gather.Gather(sim, state, pose.Position, Obstacles, dt, skipSuppressed: true, keep: _floorBody);
        for (int o = 0; o < Obstacles.Count; o++)
        {
            ref ConvexShape shape = ref Obstacles[o];
            if (IsFloor(Gather.Info[o])) FloorFrame.CarryOwn(ref shape);
            else _floor.CarryOther(ref shape);
        }
        // No ground: one point far below.
        Vector3 up = Vector3.Normalize(_floor.Acceleration), east = Vector3.Normalize(Vector3.Cross(_floor.Spin, up));
        Patch.Reset(Vector3.Zero, east, Vector3.Cross(up, east), up, 1, 1, 1);
        Patch.Heights[0] = -1e6f;
        _upPhys = up;
        LowestWheelClearance = float.NaN;
        return Aloft = true;
    }

    // The heaviest craft within reach of the wheels, if it is heavy enough and turns.
    private bool FindFloor(ConstraintSim sim, VehicleUpdateState state, in RigidPose pose, in BodyVelocity velocity, float dt)
    {
        HeldAloft = false;
        if (sim.HandleToState.Count < 2 || _hubPhys.Length == 0) return false;
        Vector3 com = state.GetReadOnlyProps().CenterOfMassAsmb.ToBepu();
        PlaceWheels(pose, velocity, com, Layout.Wheels, dt, NearGroundMetres);
        Gather.Gather(sim, state, pose.Position, Obstacles, dt, skipSuppressed: true);
        float own = sim.Simulation.Bodies[state.BepuHandles.Body].LocalInertia.InverseMass;
        int floor = Gather.Heaviest;
        if (floor < 0 || !(Gather.HeaviestInverseMass * HeavierThanRover <= own))
        {
            HeldAloft = Gather.SkippedSuppressed > 0;
            return false;
        }
        BodyReference body = sim.Simulation.Bodies[new BodyHandle(floor)];
        _floorBody = floor;
        _floor = new FloorFrame(pose.Position - body.Pose.Position, body.Velocity.Linear, body.Velocity.Angular, _lastAloft, dt);
        return _floor.Pulls;
    }

    private bool IsFloor(in ObstacleInfo info) => info.Source == ObstacleSource.Vehicle && info.Handle == _floorBody;
}
