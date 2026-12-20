using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The motors' electricity through the game's own power system (docs/rovers/integration.md, "Power"): each motor part's
/// <c>PowerConsumer</c> is a relay that draws, every frame, its share of what the solver says the motors took in the
/// last step, so the game's batteries, circuits and forecasts do the rest. With no charge left the motors get none
/// (<see cref="Out"/>) until it returns. Main thread.
/// </summary>
internal sealed class DrivePower
{
    private Vehicle? _vehicle;
    private long _signature = long.MinValue;
    private PowerConsumer?[] _consumers = [];
    private float[] _watts = [], _draw = [];

    /// <summary>No charge reaches the motors: they are dead and the set speed goes to zero.</summary>
    public bool Out { get; private set; }

    /// <summary>What the motors draw now, W, and the share of the rover's battery charge left (NaN without batteries).</summary>
    public float Watts { get; private set; }
    public float Charge { get; private set; } = float.NaN;

    /// <summary>Charge left in the rover's batteries, J (NaN without batteries).</summary>
    public double Energy { get; private set; } = double.NaN;

    private const double FreshSeconds = 0.5;
    private long _lastStep = -1;
    private double _lastStepAt = double.NegativeInfinity;

    /// <summary>Motors that have a consumer to draw through.</summary>
    public int Consumers { get; private set; }

    public void Frame(RoverInstance rover)
    {
        Vehicle vehicle = rover.Vehicle;
        if (vehicle.IsDisposed) return;
        if (!ReferenceEquals(vehicle, _vehicle) || rover.Signature != _signature || _consumers.Length != (rover.RigLayout?.MotorParts.Length ?? 0))
            Find(rover);
        PartTree tree = vehicle.Parts;
        Charge = ChargeOf(tree, out double energy);
        Energy = energy;

        RoverSnapshot? snap = rover.Latest;
        // Only a snapshot of a step taken lately draws: a rover no longer stepped (on rails, left the ground) draws nothing (review 10).
        double now = Universe.GetElapsedSeconds();
        if (snap != null && snap.Step != _lastStep)
        {
            _lastStep = snap.Step;
            _lastStepAt = now;
        }
        if (snap != null && !(now - _lastStepAt <= FreshSeconds)) snap = null;
        for (int i = 0; i < _watts.Length; i++) _watts[i] = snap != null && i < snap.Wheels.Length && rover.PowerOn ? snap.Wheels[i].Power : 0;
        Watts = PowerSplit.Share(_watts, _draw);

        bool available = true;
        ReadOnlySpan<BatteryState> batteries = tree.Batteries.States;
        for (int i = 0; i < _consumers.Length; i++)
        {
            if (_consumers[i] is not { } consumer) continue;
            consumer.RelaySwitch = true;
            consumer.IsRelaying = _draw[i] > 0;
            consumer.Consumed = new KSA.Watts(_draw[i]);
            available &= consumer.PowerManager.ResourceAvailable(batteries);
        }
        Out = Consumers > 0 && !available;
    }

    /// <summary>Gives the consumers back to the game as they were (system stopped, rover gone).</summary>
    public void Release()
    {
        foreach (PowerConsumer? consumer in _consumers)
        {
            if (consumer == null) continue;
            consumer.IsRelaying = false;
            consumer.Consumed = KSA.Watts.Zero;
        }
    }

    private void Find(RoverInstance rover)
    {
        Release();
        _vehicle = rover.Vehicle;
        _signature = rover.Signature;
        int[] motors = rover.RigLayout?.MotorParts ?? [];
        _consumers = new PowerConsumer?[motors.Length];
        _watts = new float[motors.Length];
        _draw = new float[motors.Length];
        Consumers = 0;
        ReadOnlySpan<Part> parts = rover.Vehicle.Parts.Parts;
        for (int i = 0; i < motors.Length; i++)
        {
            if ((uint)motors[i] >= (uint)parts.Length) continue;
            Span<PowerConsumer> found = parts[motors[i]].Modules.Get<PowerConsumer>();
            if (found.Length == 0) continue;
            _consumers[i] = found[0];
            Consumers++;
        }
    }

    private static float ChargeOf(PartTree tree, out double energy)
    {
        double charge = 0, capacity = 0;
        ReadOnlySpan<Battery> modules = tree.Batteries.Modules;
        ReadOnlySpan<BatteryState> states = tree.Batteries.States;
        for (int i = 0; i < modules.Length && i < states.Length; i++)
        {
            charge += states[i].Charge.Value();
            capacity += modules[i].MaximumCapacity.Value();
        }
        energy = capacity > 0 ? charge : double.NaN;
        return capacity > 0 ? (float)(charge / capacity) : float.NaN;
    }
}
