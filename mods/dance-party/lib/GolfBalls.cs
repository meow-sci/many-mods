using Brutal.Numerics;
using KSA;

namespace MeowSci.DancePartyLib;

/// <summary>Ownership ends at release. Cancelling, switching or looping leaves shots in flight.</summary>
public static class GolfBalls
{
    private static readonly List<(Vehicle Ball, double Until)> Live = [];
    public static int Count => Live.Count;
    public static int Shots { get; private set; }
    public static Vehicle? Latest => Live.Count == 0 ? null : Live[^1].Ball;
    public static double ReleaseSpeed { get; private set; }

    internal static void Launch(KittenEva owner, float3 center, float3 velocity, float3 spin, floatQuat orientation)
    {
        if (Live.Count >= 16 || !float.IsFinite(center.Length()) || !float.IsFinite(velocity.Length())) return;
        var template = ModLibrary.Get<PartTemplate>("DanceParty_Ball")
            ?? throw new InvalidOperationException("Moon Shot ball is missing.");
        var seed = new Part("MoonShot", template)
        {
            PositionParentAsmb = double3.Unpack(center),
            Asmb2ParentAsmb = doubleQuat.Unpack(orientation)
        };
        Vehicle? ball = null;
        try
        {
            // SpawnSubPartDebris copies the template, applies the owner's position,
            // velocity and angular lever arm, and registers a separate debris vehicle.
            // It takes box dimensions for inertia. Match a sphere: L²/6 = 2r²/5.
            var side = .032 * Math.Sqrt(12.0 / 5);
            ball = owner.SpawnSubPartDebris(seed, double3.One * side, .046f, 0);
            if (ball == null) return;
            var state = ball.GetPhysicsStatesMutable();
            var frame = owner.GetPhysicsStates().Kinematic.Body2Phys;
            var inherited = state.Kinematic.VelocityPhys;
            state.Kinematic.VelocityPhys += double3.Unpack(velocity).Transform(frame);
            state.Kinematic.AngularVelocityPhys += double3.Unpack(spin).Transform(frame);
            ball.SetFlightPlan(new FlightPlan(state.ComputeOrbit(ball.OrbitColor), ball.Hash));
            ball.UpdatePerFrameData();
            ReleaseSpeed = (state.Kinematic.VelocityPhys - inherited).Length();
            Live.Add((ball, Universe.GetElapsedTime().Seconds() + 60));
            Shots++;
        }
        catch
        {
            if (ball is { IsDisposed: false }) Universe.DestroyVehicle(ball);
            throw;
        }
        finally { seed.Dispose(); }
    }

    public static void Collect()
    {
        for (int i = Live.Count - 1; i >= 0; i--)
        {
            var (ball, until) = Live[i];
            if (!ball.IsDisposed && ReferenceEquals(ball.System, Universe.CurrentSystem))
            {
                if (Universe.GetElapsedTime().Seconds() < until || Program.ControlledVehicle == ball) continue;
                Universe.DestroyVehicle(ball);
            }
            Live.RemoveAt(i);
        }
    }

    public static void Forget()
    {
        Live.Clear();
        Shots = 0;
        ReleaseSpeed = 0;
    }
}
