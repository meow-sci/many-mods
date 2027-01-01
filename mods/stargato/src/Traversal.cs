using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;

namespace Stargato;

/// <summary>Run on the main thread after ApplyVehicleSolvers, before the next PrepareWorker.</summary>
internal sealed class Traversal
{
    private readonly Crossing _crossing = new();
    private IParentBody? _parent;
    internal double RelativeIn { get; private set; }
    internal double RelativeOut { get; private set; }

    private static bool CanMove(Vehicle actor) =>
        !actor.IsDisposed && actor.HasPhysicsBubble &&
        actor.BubbleOrigin.Parent == actor.Parent &&
        actor is not KittenEva { LocomotionState.Mode: LocomotionMode.Ladder or LocomotionMode.Swimming };

    internal int Step(Vehicle actor, ReadOnlySpan<Link> links, ReadOnlySpan<(Surface Solid, Surface Dashed)> ends)
    {
        if (!CanMove(actor))
        {
            _crossing.Reset();
            return 0;
        }
        if (_parent != actor.Parent)
        {
            _crossing.Reset();
            _parent = actor.Parent;
        }

        var state = actor.GetPhysicsStatesMutable();
        state.GetStatesCcf(out var point, out var velocity, out var attitude);
        int hit = _crossing.Step(point, links, out var destination, out var entry, out var exit);
        if (hit == 0) return 0;
        var pair = ends[_crossing.LinkIndex];
        var (start, finish) = hit == 1 ? pair : (pair.Dashed, pair.Solid);
        var turn = entry.RotationTo(exit);
        var speed = entry.MapDirection(velocity - start.SpeedAt(point), exit) + finish.SpeedAt(destination);
        var newAttitude = doubleQuat.Normalize(doubleQuat.Concatenate(attitude, turn));
        var spin = state.GetBodyRates().Transform(attitude) - start.Body.GetBodyRates();
        var newSpin = entry.MapDirection(spin - start.Spin, exit) + finish.Spin;
        var oldFrame = state.Origin.GetBub2Cce();
        var worldTurn = doubleQuat.Concatenate(start.Body.GetCce2Ccf(),
            doubleQuat.Concatenate(turn, finish.Body.GetCcf2Cce()));

        if (start.Body != finish.Body)
        {
            // KSA owns the bubble change. Never write coordinates from another
            // planet into the current bubble or sweep the interplanetary jump.
            var body = finish.Body;
            var q = body.GetCcf2Cci(state.Origin.Time);
            VehicleReferenceFrameEx.CcfStatesToCci(q, body.GetBodyRates(), destination, speed, out var p, out var v);
            var orbit = Orbit.CreateFromStateCci(body, state.Origin.Time, p, v, actor.OrbitColor);
            var rates = (newSpin + body.GetBodyRates()).Transform(newAttitude.Inverse());
            actor.Teleport(orbit, doubleQuat.Concatenate(newAttitude, body.GetCcf2Cce()), rates);
            _crossing.Reset();
            if (actor.Parent != body) return 0;
            actor.UpdatePerFrameData();
        }
        else
        {
            var motion = state.Kinematic;
            if (state.Origin.BubFrame == BubbleFrame.Cci)
            {
                var q = finish.Body.GetCcf2Cci(state.Origin.Time);
                var rotation = finish.Body.GetBodyRates();
                VehicleReferenceFrameEx.CcfStatesToCci(q, rotation, destination, speed, out destination, out speed);
                newAttitude = doubleQuat.Concatenate(newAttitude, q);
                newSpin = newSpin.Transform(q) + rotation;
            }
            motion.PositionPhys = destination - state.Origin.PositionBub;
            motion.Body2Phys = newAttitude;
            motion.AngularVelocityPhys = newSpin;
            Commit(actor, state, motion, speed);
        }
        // Compare the two actual physics states relative to the moving surfaces.
        actor.GetPhysicsStates().GetStatesCcf(out var arrival, out var actual, out _);
        RelativeIn = (velocity - start.SpeedAt(point)).Length();
        RelativeOut = (actual - finish.SpeedAt(arrival)).Length();
        PortalAudio.Transit(start, finish, RelativeIn);
        RotateView(actor, worldTurn);
        if (actor is not KittenEva kitten) return hit;
        turn = doubleQuat.Concatenate(oldFrame, doubleQuat.Concatenate(worldTurn, actor.BubbleOrigin.GetBub2Cce().Inverse()));

        // PrepareCharacterFromVehicle copies controls but keeps its own servo
        // state across frames. Rotate its targets, keeping jump timers intact.
        ref LocomotionState locomotion = ref Worker(kitten).LocomotionState;
        locomotion.FacingDirPhys = float3.Pack(double3.Transform(double3.Unpack(locomotion.FacingDirPhys), turn));
        locomotion.UprightDirPhys = float3.Pack(double3.Transform(double3.Unpack(locomotion.UprightDirPhys), turn));
        return hit;
    }

    /// <summary>Inject a surface-relative launch velocity for the scripted crossing checks.</summary>
    internal static bool Launch(KittenEva kitten, double3 velocityCcf)
    {
        if (!CanMove(kitten) || !double.IsFinite(velocityCcf.LengthSquared())) return false;
        var state = kitten.GetPhysicsStatesMutable();
        if (state.Origin.BubFrame == BubbleFrame.Cci)
        {
            state.GetStatesCcf(out var pos, out _, out _);
            var body = (Celestial)state.Origin.Parent;
            VehicleReferenceFrameEx.CcfStatesToCci(body.GetCcf2Cci(state.Origin.Time), body.GetBodyRates(),
                pos, velocityCcf, out _, out velocityCcf);
        }
        Commit(kitten, state, state.Kinematic, velocityCcf);
        return true;
    }

    private static void Commit(Vehicle actor, PhysicsStates state, KinematicStates motion, double3 velocityBub)
    {
        motion.VelocityPhys = velocityBub - state.Origin.VelocityBub;
        // Build the replacement plan before touching live state. The game
        // samples analytic data for rendering and copies kinematics for Bepu.
        var orbit = PhysicsStates.ComputeOrbit(in state.Origin, in motion, actor.OrbitColor);
        actor.SetFlightPlan(new FlightPlan(orbit, actor.Hash));
        state.Kinematic = motion;
        state.Props.SetOnRails(false);
        SetBody2Cce(actor, state.GetBody2Cce());
        SetBodyRates(actor, state.GetBodyRates());
        if (actor is KittenEva) Worker(actor).KittenSurfaceVelocity = velocityBub;
        actor.UpdatePerFrameData();
    }

    private static void RotateView(Vehicle actor, doubleQuat worldTurn)
    {
        var viewport = Program.MainViewport;
        var camera = Program.GetMainCamera();
        if (viewport.Mode != CameraMode.Orbit || camera.Following != actor) return;
        var controller = viewport.OrbitController;
        if (controller.View is not { } view) return;

        // PrepareWorker reads the camera before OrbitController.OnFrame. Set both
        // the current orientation and the controller's smoothed aim in its own frame.
        camera.WorldRotation = doubleQuat.Normalize(doubleQuat.Concatenate(camera.WorldRotation, worldTurn));
        var frame = FrameToEcl(controller, actor, view.ReferenceFrame);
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
