using System.Numerics;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Lab;

/// <summary>A solid rock of a course: a convex hull (vertices in its own axes) at a place, fixed to the ground.</summary>
public sealed record Rock(Vector3 Position, Vector3[] Vertices, float Radius);

/// <summary>
/// A headless host, as the game will be: keeps the rover's pose in a world frame (+X up, +Y north, +Z east), fills a
/// ground patch and the nearest rocks relative to the centre of mass each step, steps the solver and then adds gravity
/// and integrates the body as the game does.
/// </summary>
public sealed class LabHost
{
    public const int Cells = 24;
    public const float Spacing = 0.5f;

    public readonly RoverSolver Solver;
    public readonly StepReport Report;
    public readonly GroundPatch Patch = new();
    public readonly ObstacleSet Obstacles = new();
    public readonly Func<float, float, float> Height;
    public readonly IReadOnlyList<Rock> Rocks;
    public Vector3 Position, Velocity, AngularVelocity;
    public Quaternion Orientation = Quaternion.Identity;
    public readonly float Gravity;
    public float Time, Dt = 1 / 60f;
    public int Failures;

    /// <summary>Stopwatch ticks and bytes allocated inside the solver's own steps, summed.</summary>
    public long SolverTicks, SolverBytes;
    public static readonly Vector3 Up = Vector3.UnitX;

    private readonly (float Distance, int Rock)[] _nearest;

    public LabHost(RoverSolver solver, Func<float, float, float> height, IReadOnlyList<Rock> rocks, float gravity)
    {
        Solver = solver;
        Report = new StepReport(solver.Rig);
        Height = height;
        Rocks = rocks;
        Gravity = gravity;
        _nearest = new (float, int)[rocks.Count];
    }

    /// <summary>
    /// Puts the rover at (<paramref name="east"/>, <paramref name="north"/>) heading east, its lowest tread
    /// <paramref name="gap"/> above the ground, rolling forward at <paramref name="speed"/>.
    /// </summary>
    public void Place(float east, float north, float speed, float gap = 0.01f)
    {
        Solver.State.Reset();
        Orientation = Quaternion.Identity;
        Position = new Vector3(0, north, east);
        var rig = Solver.Rig;
        float lowest = float.MaxValue;
        for (int i = 0; i < rig.WheelCount; i++)
        {
            var w = rig.Wheels[i];
            Vector3 hub = Position + w.Hub;
            float ground = Height(hub.Z, hub.Y);
            Vector3 down = Vector3.Dot(Up, w.Axle) * w.Axle - Up;
            float reach = down.Length() * w.Wheel.Radius + MathF.Abs(Vector3.Dot(Up, w.Axle)) * 0.5f * w.Wheel.Width;
            lowest = MathF.Min(lowest, hub.X - reach - ground);
            // Rolling without slip at the start: the hub moves along axle x up at spin R.
            float way = Vector3.Dot(Vector3.Cross(w.Axle, Up), Vector3.UnitZ);
            Solver.State.Spin[i] = MathF.Abs(way) > 0.1f ? MathF.Sign(way) * speed / w.Wheel.Radius : 0;
        }
        Position.X += gap - lowest;
        Velocity = new Vector3(0, 0, speed);
        AngularVelocity = default;
        Time = 0;
    }

    /// <summary>Fills the patch and the nearest rocks relative to the centre of mass, as the adapter does.</summary>
    public void Prepare()
    {
        float half = (Cells - 1) * Spacing / 2;
        float e0 = MathF.Floor((Position.Z - half) / Spacing) * Spacing;
        float n0 = MathF.Floor((Position.Y - half) / Spacing) * Spacing;
        Patch.Reset(new Vector3(-Position.X, n0 - Position.Y, e0 - Position.Z), Vector3.UnitZ, Vector3.UnitY, Up, Spacing, Cells, Cells);
        Patch.MapOrigin = new Vector2(e0, n0);
        var heights = Patch.Heights;
        for (int r = 0; r < Cells; r++)
        for (int c = 0; c < Cells; c++)
            heights[c + r * Cells] = Height(e0 + c * Spacing, n0 + r * Spacing);
        Obstacles.Clear();
        int count = 0;
        for (int k = 0; k < Rocks.Count; k++)
        {
            float d = Vector3.Distance(Rocks[k].Position, Position) - Rocks[k].Radius;
            if (d < 8) _nearest[count++] = (d, k);
        }
        Array.Sort(_nearest, 0, count, Comparer<(float, int)>.Default);
        for (int j = 0; j < count && j < ObstacleSet.MaxObstacles; j++)
        {
            var rock = Rocks[_nearest[j].Rock];
            int first = Obstacles.AddVertices(rock.Vertices);
            Obstacles.TryAdd(new ConvexShape
            {
                Kind = ShapeKind.Hull, FirstVertex = first, VertexCount = rock.Vertices.Length, Position = rock.Position - Position,
                Orientation = Quaternion.Identity, Grip = 1, Id = _nearest[j].Rock + 1,
            });
        }
    }

    public void Step(in DriveCommand command)
    {
        Prepare();
        var input = new StepInput
        {
            Dt = Dt, Velocity = Velocity, AngularVelocity = AngularVelocity, Orientation = Orientation,
            Acceleration = -Gravity * Up, Up = Up, Gravity = Gravity,
        };
        long bytes = GC.GetAllocatedBytesForCurrentThread(), ticks = System.Diagnostics.Stopwatch.GetTimestamp();
        Solver.Step(input, Patch, Obstacles, command, Report);
        SolverTicks += System.Diagnostics.Stopwatch.GetTimestamp() - ticks;
        SolverBytes += GC.GetAllocatedBytesForCurrentThread() - bytes;
        if (Report.Failed) Failures++;
        Velocity = Report.Velocity + input.Acceleration * Dt;
        AngularVelocity = Report.AngularVelocity;
        Position += Velocity * Dt;
        // As the game turns a body: the pose by the rate, then the gyroscopic step at the new pose (HostPose).
        Orientation = HostPose.Turn(Orientation, AngularVelocity, Dt);
        AngularVelocity = HostPose.Gyro(Orientation, AngularVelocity, Solver.Rig.TotalInertia, Dt);
        Time += Dt;
    }

    public bool AllFinite => float.IsFinite(Position.X + Position.Y + Position.Z + Velocity.X + Velocity.Y + Velocity.Z
        + AngularVelocity.X + AngularVelocity.Y + AngularVelocity.Z);

    public Vector3 Forward => Vector3.Transform(Vector3.UnitZ, Orientation);
    public Vector3 Right => Vector3.Transform(Vector3.UnitY, Orientation);
    public Vector3 RoverUp => Vector3.Transform(Vector3.UnitX, Orientation);

    /// <summary>Nose up is positive, rad.</summary>
    public float Pitch => MathF.Asin(Math.Clamp(Vector3.Dot(Forward, Up), -1, 1));

    /// <summary>Right side up is positive, rad.</summary>
    public float Roll => MathF.Asin(Math.Clamp(Vector3.Dot(Right, Up), -1, 1));

    /// <summary>Heading from east toward north, rad.</summary>
    public float Heading => MathF.Atan2(Forward.Y, Forward.Z);

    /// <summary>How far the rover's up leans from the world's, rad.</summary>
    public float Tilt => MathF.Acos(Math.Clamp(Vector3.Dot(RoverUp, Up), -1, 1));

    /// <summary>Speed along the rover's forward, m/s.</summary>
    public float Speed => Vector3.Dot(Velocity, Forward);

    /// <summary>Velocity in the rover frame.</summary>
    public Vector3 RoverVelocity => Vector3.Transform(Velocity, Quaternion.Conjugate(Orientation));

    public Vector3 Hub(int wheel) => Position + Vector3.Transform(Solver.Rig.Wheels[wheel].Hub, Orientation);

    public void Momentum(out Vector3 linear, out Vector3 angular)
    {
        Solver.Measure(Velocity, AngularVelocity, Orientation, out linear, out Vector3 aboutCentre, out _, out _);
        angular = aboutCentre + Vector3.Cross(Position, linear);
    }
}
