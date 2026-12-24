using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;

namespace Foldpaw;

/// <summary>Run on the main thread after ApplyVehicleSolvers, before the next PrepareWorker.</summary>
internal sealed class Traversal
{
    private readonly Crossing _crossing = new();
    private KittenEva? _kitten;

    internal void Reset()
    {
        _kitten = null;
        _crossing.Reset();
    }

    // This is a surface device. In a CCF bubble both kinematic offsets are
    // expressed in the gate basis even as the floating origin recentres.
    private static bool CanMove(KittenEva kitten) =>
        !kitten.IsDisposed && kitten.HasPhysicsBubble &&
        kitten.BubbleOrigin.BubFrame == BubbleFrame.Ccf && kitten.BubbleOrigin.Parent == kitten.Parent &&
        kitten.LocomotionState.Mode is not (LocomotionMode.Ladder or LocomotionMode.Swimming);

    internal int Step(KittenEva kitten, Gate first, Gate second)
    {
        if (!CanMove(kitten))
        {
            Reset();
            return 0;
        }
        if (_kitten != kitten)
        {
            Reset();
            _kitten = kitten;
        }

        var state = kitten.GetPhysicsStatesMutable();
        int hit = _crossing.Step(state.GetPositionBub(), first, second, out var destination);
        if (hit == 0) return 0;
        Gate entry = hit == 1 ? first : second;
        Gate exit = hit == 1 ? second : first;
        doubleQuat turn = entry.RotationTo(exit);
        var motion = state.Kinematic;
        motion.PositionPhys = destination - state.Origin.PositionBub;
        motion.Body2Phys = doubleQuat.Normalize(doubleQuat.Concatenate(motion.Body2Phys, turn));
        motion.AngularVelocityPhys = double3.Transform(motion.AngularVelocityPhys, turn);
        Commit(kitten, state, motion, entry.MapDirection(state.GetVelocityBub(), exit));

        // PrepareCharacterFromVehicle copies controls but keeps its own servo
        // state across frames. Rotate its targets, keeping jump timers intact.
        ref LocomotionState locomotion = ref Worker(kitten).LocomotionState;
        locomotion.FacingDirPhys = float3.Pack(double3.Transform(double3.Unpack(locomotion.FacingDirPhys), turn));
        locomotion.UprightDirPhys = float3.Pack(double3.Transform(double3.Unpack(locomotion.UprightDirPhys), turn));
        RotateView(kitten, turn, state.Origin.GetBub2Cce());
        return hit;
    }

    /// <summary>Inject a surface-relative launch velocity for the scripted crossing checks.</summary>
    internal static bool Launch(KittenEva kitten, double3 velocityCcf)
    {
        if (!CanMove(kitten) || !double.IsFinite(velocityCcf.LengthSquared())) return false;
        var state = kitten.GetPhysicsStatesMutable();
        Commit(kitten, state, state.Kinematic, velocityCcf);
        return true;
    }

    private static void Commit(KittenEva kitten, PhysicsStates state, KinematicStates motion, double3 velocityCcf)
    {
        motion.VelocityPhys = velocityCcf - state.Origin.VelocityBub;
        // Build the replacement plan before touching live state. The game
        // samples analytic data for rendering and copies kinematics for Bepu.
        var orbit = PhysicsStates.ComputeOrbit(in state.Origin, in motion, kitten.OrbitColor);
        kitten.SetFlightPlan(new FlightPlan(orbit, kitten.Hash));
        state.Kinematic = motion;
        state.Props.SetOnRails(false);
        SetBody2Cce(kitten, state.GetBody2Cce());
        SetBodyRates(kitten, state.GetBodyRates());
        Worker(kitten).KittenSurfaceVelocity = velocityCcf;
        kitten.UpdatePerFrameData();
    }

    private static void RotateView(KittenEva kitten, doubleQuat turn, doubleQuat ccf2Cce)
    {
        var viewport = Program.MainViewport;
        var camera = Program.GetMainCamera();
        if (viewport.Mode != CameraMode.Orbit || camera.Following != kitten) return;
        var controller = viewport.OrbitController;
        if (controller.View is not { } view) return;

        // PrepareWorker reads the camera before OrbitController.OnFrame. Set both
        // the current orientation and the controller's smoothed aim in its own frame.
        var worldTurn = doubleQuat.Concatenate(doubleQuat.Inverse(ccf2Cce), doubleQuat.Concatenate(turn, ccf2Cce));
        camera.WorldRotation = doubleQuat.Normalize(doubleQuat.Concatenate(camera.WorldRotation, worldTurn));
        var frame = FrameToEcl(controller, kitten, view.ReferenceFrame);
        var forward = double3.Transform(camera.GetForwardEcl(), doubleQuat.Inverse(frame));
        double yaw = Math.Atan2(forward.Y, forward.X);
        double pitch = Math.Asin(Math.Clamp(forward.Z, -1, 1));
        double delta = Math.IEEERemainder(yaw - controller.Azimuth, Math.Tau);
        controller.Azimuth += delta;
        view.Azimuth += delta;
        PreviousYaw(controller) += delta;
        double tilt = pitch - controller.Elevation;
        controller.Elevation = pitch;
        view.Elevation = Math.Clamp(view.Elevation + tilt, -Math.PI / 2, Math.PI / 2);
        PreviousPitch(controller) += tilt;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_threadWorkerUpdateState")]
    private static extern ref VehicleUpdateState Worker(Vehicle vehicle);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_Body2Cce")]
    private static extern void SetBody2Cce(Vehicle vehicle, doubleQuat value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_BodyRates")]
    private static extern void SetBodyRates(Vehicle vehicle, double3 value);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "GetFrame2Ecl")]
    private static extern doubleQuat FrameToEcl(OrbitController controller, IFollowable target, CameraReferenceFrame frame);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_prevViewAzimuth")]
    private static extern ref double PreviousYaw(OrbitController controller);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_prevViewElevation")]
    private static extern ref double PreviousPitch(OrbitController controller);
}
