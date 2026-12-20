using KSA;
using MeowSci.OutOfOptions.Contracts;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// <see cref="IRoverService"/> for the rest of the mod (docs/contracts.md): rovers by vehicle id, their status, power, and
/// parked / started-moving events, raised on the main thread from the drive frame.
/// </summary>
internal sealed class RoverService(RoverRegistry registry) : IRoverService, IRoverDesignService
{
    public const float MovingSpeed = 0.05f;

    private readonly Dictionary<string, bool> _moving = new(StringComparer.Ordinal);

    public event Action<string>? Parked;
    public event Action<string>? StartedMoving;

    public IReadOnlyList<RoverDesignChoice> Designs()
    {
        var designs = new List<RoverDesignChoice>();
        foreach (string name in RoverWindow.ReadyMade()) designs.Add(new RoverDesignChoice(name, null, RoverWindow.Catalog.Label(name)));
        foreach (var (name, why) in RoverWindow.NotOffered()) designs.Add(new RoverDesignChoice(name, why, RoverWindow.Catalog.Label(name)));
        return designs;
    }

    public bool TryLoad(string name, out string message)
    {
        if (!RoverWindow.ReadyMade().Contains(name, StringComparer.Ordinal))
        {
            message = $"{name} is no longer available as a ready-made rover.";
            return false;
        }
        try { return RoverWindow.TryLoadReadyMade(name, out message); }
        catch (Exception ex)
        {
            message = ex.Message;
            return false;
        }
    }

    public void OpenSetup() => RoverWindow.OpenSetup();

    private RoverInstance? Find(string vehicleId)
    {
        foreach (RoverInstance r in registry.Rovers)
            if (!r.Vehicle.IsDisposed && r.Vehicle.Id == vehicleId) return r;
        return null;
    }

    public bool IsRover(string vehicleId) => Find(vehicleId) != null;

    public bool TryGetStatus(string vehicleId, out RoverStatus status)
    {
        status = default;
        if (Find(vehicleId) is not { } r) return false;
        RoverSnapshot? snap = r.Latest;
        float speed = snap?.ForwardSpeed ?? 0;
        int touching = snap?.WheelsTouching ?? 0;
        float battery = RoverControl.PowerOfRover(r)?.Charge ?? float.NaN;
        status = new RoverStatus(r.Vehicle.Id, r.PowerOn ? RoverPower.On : RoverPower.Off, MathF.Abs(speed) > MovingSpeed, touching > 0,
            r.Layout.Wheels.Length, touching, MathF.Abs(speed), r.Distance, battery, (r.Vehicle.Parent as Celestial)?.Id);
        return true;
    }

    public int CopyRoverIds(Span<string?> destination)
    {
        int n = 0;
        foreach (RoverInstance r in registry.Rovers)
        {
            if (r.Vehicle.IsDisposed) continue;
            if (n < destination.Length) destination[n] = r.Vehicle.Id;
            n++;
        }
        return n;
    }

    public bool TrySetPower(string vehicleId, RoverPower power)
    {
        if (Find(vehicleId) is not { } r || r.Layout.Core < 0) return false;
        r.PowerOn = power == RoverPower.On;
        if (r.PowerOn) r.ClearFault();
        else r.Keys.Zero();
        return true;
    }

    /// <summary>Raises the events for changes since the last frame. Main thread.</summary>
    public void Frame()
    {
        foreach (RoverInstance r in registry.Rovers)
        {
            if (r.Vehicle.IsDisposed) continue;
            bool moving = MathF.Abs(r.Latest?.ForwardSpeed ?? 0) > MovingSpeed;
            string id = r.Vehicle.Id;
            if (_moving.TryGetValue(id, out bool was) && was != moving)
            {
                try { (moving ? StartedMoving : Parked)?.Invoke(id); }
                catch (Exception ex) { RoverControl.Fault(ex); }
            }
            _moving[id] = moving;
        }
        // Forget rovers that are gone (review 13).
        if (_moving.Count > registry.Rovers.Length)
        {
            _seen.Clear();
            foreach (RoverInstance r in registry.Rovers) _seen.Add(r.Vehicle.Id);
            _drop.Clear();
            foreach (string id in _moving.Keys) if (!_seen.Contains(id)) _drop.Add(id);
            foreach (string id in _drop) _moving.Remove(id);
        }
    }

    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly List<string> _drop = [];
}
