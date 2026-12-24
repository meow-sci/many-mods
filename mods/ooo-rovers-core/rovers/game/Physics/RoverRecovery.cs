using System.Numerics;
using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Recovers an isolated rover or pauses after KSA rejects a rover physics step.</summary>
internal sealed class RoverRecovery
{
    private const string NativeNaN = "Encountered NaN kinematic states from Bepu";
    private const double CheckpointSpacing = 2;
    private const double MaxDistance = 40;
    private const double MaxAge = 60;
    private const double RetryWindow = 10;
    private static Vehicle? _pendingSharedFault;
    private static Vehicle? _reportedSharedFault;

    private readonly record struct Checkpoint(Celestial Body, double3 PositionCcf, double3 NoseCcf, double3 DownCcf, double Time);
    private Checkpoint? _latest, _previous;
    private long _lastCapturedStep = -1;
    private double _lastRecovery = double.NegativeInfinity;
    private int _pending;
    private bool _skipCapture;
    private bool _awaitingPlayer;

    internal int Recovered { get; private set; }
    internal int ManualResets { get; private set; }
    internal bool HasCheckpoint => _latest.HasValue;
    internal bool AwaitingPlayer => _awaitingPlayer;

    internal bool CanReset(RoverInstance rover) =>
        !rover.Vehicle.IsDisposed && rover.Vehicle.Parent is Celestial && rover.Rig != null
        && !rover.Aloft && (rover.NearGround || rover.Vehicle.Situation.HasTerrainContact() || _awaitingPlayer);

    internal void Reset(RoverInstance rover, int forwardStep, int rightStep, float dropHeight, float distance)
    {
        Vehicle vehicle = rover.Vehicle;
        if (!CanReset(rover) || vehicle.Parent is not Celestial body || rover.Rig is not { } rig
            || rover.RigLayout is not { } layout) return;
        try
        {
            var state = vehicle.Orbit.StateVectors;
            var cci2Ccf = body.GetCci2Ccf(state.StateTime);
            double3 position = state.PositionCci.Transform(cci2Ccf);
            double radius = position.Length();
            if (!double.IsFinite(radius) || radius <= 0)
                throw new InvalidOperationException("KSA has no usable rover position.");

            double3 up = position / radius;
            var forwardBody = Vector3.Transform(Vector3.UnitZ, layout.Frame);
            var body2Ccf = doubleQuat.Concatenate(vehicle.GetBody2Cci(), cci2Ccf);
            double3 forward = new double3(forwardBody.X, forwardBody.Y, forwardBody.Z).Transform(body2Ccf);
            forward -= up * double3.Dot(forward, up);
            double length = forward.Length();
            forward = double.IsFinite(length) && length > 0.001 ? forward / length : RoverPlacement.North(up);

            if (distance > 0 && (forwardStep != 0 || rightStep != 0))
            {
                double3 right = double3.Cross(forward, up);
                double3 offset = (forward * forwardStep + right * rightStep).Normalized();
                up = (position + offset * distance).Normalized();
                forward = (forward - up * double3.Dot(forward, up)).Normalized();
            }

            // Keep the current deck or ground beneath the rover. The terrain height supplies a lower bound if it sank.
            var pose = RoverPlacement.OnWheels(vehicle, rig, layout.Frame, body, up, forward, dropHeight,
                minimumCentreHeight: radius - body.MeanRadius);
            if (!Teleport(pose)) throw new InvalidOperationException("KSA refused the new rover pose.");
            rover.ResetPhysics();
            vehicle.TakeOffRails();
            KeyHooks.Clear();
            RoverHud.Clicked = null;
            Interlocked.Exchange(ref _pending, 0);
            _awaitingPlayer = false;
            _lastRecovery = double.NegativeInfinity;
            _latest = _previous = null;
            _skipCapture = true;
            ManualResets++;
        }
        catch (Exception ex)
        {
            TimedAlert.CreateWarning($"Could not reset {vehicle.Id}. {ex.Message}");
        }
    }

    // Worker thread. Leave the exception with KSA so it aborts the invalid step.
    internal static void ObserveReadback(VehicleUpdateState vehicleState, Exception? __exception)
    {
        if (__exception?.Message != NativeNaN) return;
        Vehicle vehicle = vehicleState.ReadOnlyVehicle;
        var bubble = vehicleState.Bubble;
        if (bubble?.ConstraintSim is { } sim)
            NativeRoverTrace.Sample(sim, NativeRoverTrace.Point.FailedReadback,
                sim.SimStep.PreviousTime.Seconds(), sim.SimStep.DeltaTime, vehicleState);
        bool sharesRoverBubble = false;
        foreach (RoverInstance rover in RoverRegistry.Published)
        {
            if (ReferenceEquals(rover.Vehicle, vehicle))
            {
                if (bubble?.NumVehicles == 1)
                {
                    Interlocked.Exchange(ref rover.Recovery._pending, 1);
                    return;
                }
                sharesRoverBubble = true;
                break;
            }
            sharesRoverBubble |= bubble != null && ReferenceEquals(rover.UpdateState?.Bubble, bubble);
        }
        if (sharesRoverBubble) Interlocked.CompareExchange(ref _pendingSharedFault, vehicle, null);
    }

    // Main thread. The other body may be stock, debris or an EVA kitten.
    internal static void ApplySharedFault()
    {
        if (_reportedSharedFault?.IsDisposed == true) _reportedSharedFault = null;
        var vehicle = Interlocked.Exchange(ref _pendingSharedFault, null);
        if (vehicle == null || vehicle.IsDisposed) return;

        Universe.SetSimulationSpeed(0);
        if (ReferenceEquals(_reportedSharedFault, vehicle)) return;
        _reportedSharedFault = vehicle;
        Console.WriteLine($"ooo-rovers-core: paused after a shared rover physics step failed while reading {vehicle.Id}.");
        ConfirmActionPopup.Create(null, "SHARED PHYSICS ERROR",
            $"A shared physics step failed while reading {vehicle.Id}. The game is paused. Close this message to use Reset on your rover, or load a save to restore the group.");
    }

    internal static void ClearSharedFault()
    {
        Interlocked.Exchange(ref _pendingSharedFault, null);
        _reportedSharedFault = null;
    }

    // Main thread, after KSA applies the solver results and before the next worker dispatch.
    internal void Capture(RoverInstance rover)
    {
        if (_skipCapture)
        {
            _skipCapture = false;
            if (rover.Latest is { } skipped) _lastCapturedStep = skipped.Step;
            return;
        }
        if (_awaitingPlayer || rover.Aloft || rover.Vehicle.Parent is not Celestial body || rover.RigLayout is not { } layout
            || rover.Latest is not { Solved: true, WheelsTouching: > 0 } snapshot || snapshot.Step == _lastCapturedStep)
            return;
        _lastCapturedStep = snapshot.Step;
        if (snapshot.WheelsTouching != snapshot.Wheels.Length || rover.ChassisTouchedLastStep) return;
        foreach (ref readonly var wheel in snapshot.Wheels.AsSpan())
            if (wheel.TouchingRock) return;

        var state = rover.Vehicle.Orbit.StateVectors;
        var cci2Ccf = body.GetCci2Ccf(state.StateTime);
        double3 position = state.PositionCci.Transform(cci2Ccf);
        double radius = position.Length();
        if (!double.IsFinite(radius) || radius <= 0) return;
        var body2Ccf = doubleQuat.Concatenate(rover.Vehicle.GetBody2Cci(), cci2Ccf);
        var upBody = Vector3.Transform(Vector3.UnitX, layout.Frame);
        double3 up = new double3(upBody.X, upBody.Y, upBody.Z).Transform(body2Ccf);
        if (!(double3.Dot(up, position / radius) >= 0.94)) return;

        double now = Universe.GetElapsedSeconds();
        if (_latest is { } latest && latest.Body == body && now >= latest.Time && now - latest.Time < MaxAge)
        {
            if ((latest.PositionCcf - position).Length() < CheckpointSpacing) return;
            _previous = latest;
        }
        else _previous = null;
        _latest = new Checkpoint(body, position, double3.UnitX.Transform(body2Ccf), double3.UnitZ.Transform(body2Ccf), now);
    }

    internal void Apply(RoverInstance rover)
    {
        int pending = Interlocked.Exchange(ref _pending, 0);
        Vehicle vehicle = rover.Vehicle;
        if (pending == 0 || vehicle.IsDisposed) return;
        _skipCapture = true;
        rover.EndScript();
        rover.Keys.Reset();
        rover.Parking.Reset();
        rover.PowerOn = false;

        bool restored = false;
        double now = Universe.GetElapsedSeconds();
        try
        {
            if (pending == 1 && !_awaitingPlayer && now - _lastRecovery >= RetryWindow)
                restored = Restore(vehicle);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ooo-rovers-core: recovery for {vehicle.Id} failed: {ex.Message}");
        }
        _latest = _previous = null;
        if (restored)
        {
            rover.ResetPhysics();
            _lastRecovery = now;
            Recovered++;
            string message = $"{vehicle.Id} hit a physics error and was moved back to firm ground. Press T to restore drive power.";
            Console.WriteLine("ooo-rovers-core: " + message);
            TimedAlert.CreateWarning(message, 8);
            return;
        }

        Universe.SetSimulationSpeed(0);
        if (_awaitingPlayer) return;
        _awaitingPlayer = true;
        Console.WriteLine($"ooo-rovers-core: paused after Bepu rejected {vehicle.Id}.");
        ConfirmActionPopup.Create(() =>
        {
            if (!vehicle.IsDisposed) InputEvents.VehicleDestroyBuffer.Add(new InputEvents.VehicleDestroyData { Vehicle = vehicle, Recovered = true });
        }, "ROVER PHYSICS ERROR",
            $"{vehicle.Id} could not be moved to a clear checkpoint. Confirm to recover it, or cancel to use Reset in the rover HUD or load a save. The game is paused.");
    }

    private bool Restore(Vehicle vehicle)
    {
        if (vehicle.Parent is not Celestial body || _latest is not { } latest || latest.Body != body) return false;
        var state = vehicle.Orbit.StateVectors;
        double3 current = state.PositionCci.Transform(body.GetCci2Ccf(state.StateTime));
        double now = Universe.GetElapsedSeconds();
        Checkpoint checkpoint = latest;
        if ((latest.PositionCcf - current).Length() < vehicle.BoundingSphereRadiusBody
            && _previous is { } previous && IsNear(previous, body, current, now))
            checkpoint = previous;
        if (!IsNear(checkpoint, body, current, now)) return false;

        double3 ccf = checkpoint.PositionCcf + checkpoint.PositionCcf.Normalized() * 0.10;
        if (Universe.CurrentSystem is not { } system) return false;
        foreach (var item in system.All.OfType<Vehicle>())
        {
            if (item == vehicle || item.IsDisposed || item.Parent != body) continue;
            var other = item.Orbit.StateVectors;
            double3 otherCcf = other.PositionCci.Transform(body.GetCci2Ccf(other.StateTime));
            double clearance = item.BoundingSphereRadiusBody + vehicle.BoundingSphereRadiusBody + 0.25;
            if ((otherCcf - ccf).Length() < clearance) return false;
        }
        return Teleport(RoverPlacement.AtPose(vehicle, body, ccf, checkpoint.NoseCcf, checkpoint.DownCcf));
    }

    private static bool Teleport(InputEvents.TeleportInputData pose)
    {
        var vehicle = pose.Vehicle;
        var previous = vehicle.FlightPlan;
        vehicle.Teleport(pose.Orbit, pose.Body2Cce, pose.BodyRates);
        return !ReferenceEquals(vehicle.FlightPlan, previous) && !vehicle.HasPhysicsBubble;
    }

    private static bool IsNear(Checkpoint point, Celestial body, double3 current, double now) =>
        point.Body == body && now >= point.Time && now - point.Time <= MaxAge
        && (point.PositionCcf - current).Length() <= MaxDistance;
}
