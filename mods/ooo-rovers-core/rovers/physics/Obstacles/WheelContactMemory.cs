using System.Numerics;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// What one wheel's contact search remembers between calls: per obstacle (by <see cref="ConvexShape.Id"/>) the
/// direction that separated the wheel from it last time, in the shape's own axes (kept through an overlap). It decides
/// where the search starts and which shapes are dropped early as clearly apart, which costs time, never accuracy; and
/// a wheel pushed into a plate thinner than itself leaves on the side it came from.
/// One per wheel, made once; nothing allocates afterwards.
/// </summary>
public sealed class WheelContactMemory
{
    public const int Slots = 8;

    private readonly int[] _ids = new int[Slots];
    private readonly Vector3[] _axes = new Vector3[Slots], _hubs = new Vector3[Slots], _nextHubs = new Vector3[Slots];
    private readonly uint[] _seen = new uint[Slots];
    private uint _sample;

    /// <summary>
    /// For a sample whose continuity the solver cannot directly establish, keep the plate's side within this distance
    /// (m, in the shape's axes) of the preceding hub sample or of the hub predicted by the solver's relative sweep.
    /// </summary>
    public const float Step = 0.01f;
    private readonly uint[] _used = new uint[Slots];
    private uint _clock;

    /// <summary>Forgets everything, for a wheel that was teleported or a new set of shapes.</summary>
    public void Clear()
    {
        Array.Clear(_used);
        _clock = 0;
        _sample = 0;
    }

    /// <summary>Takes over what <paramref name="other"/> remembers; allocates nothing.</summary>
    public void CopyFrom(WheelContactMemory other)
    {
        Array.Copy(other._ids, _ids, Slots);
        Array.Copy(other._axes, _axes, Slots);
        Array.Copy(other._hubs, _hubs, Slots);
        Array.Copy(other._nextHubs, _nextHubs, Slots);
        Array.Copy(other._used, _used, Slots);
        Array.Copy(other._seen, _seen, Slots);
        _clock = other._clock;
        _sample = other._sample;
    }

    internal void NextSample() => _sample++;

    internal Vector3 Recall(int id, Vector3 hub, bool integrated, out bool sided)
    {
        for (int i = 0; i < Slots; i++)
        {
            if (_used[i] != 0 && _ids[i] == id)
            {
                _used[i] = ++_clock;
                sided = _sample - _seen[i] == 1
                    && (integrated || Vector3.DistanceSquared(hub, _hubs[i]) < Step * Step
                        || Vector3.DistanceSquared(hub, _nextHubs[i]) < Step * Step);
                return _axes[i];
            }
        }
        sided = false;
        return default;
    }

    /// <summary>Keeps the axis and the hub's sweep in shape axes; a new shape takes the slot used longest ago.</summary>
    internal void Store(int id, Vector3 axis, Vector3 hub, Vector3 nextHub)
    {
        if (!float.IsFinite(axis.X + axis.Y + axis.Z) || axis == Vector3.Zero) return;
        int slot = 0;
        for (int i = 0; i < Slots; i++)
        {
            if (_used[i] != 0 && _ids[i] == id)
            {
                slot = i;
                break;
            }
            if (_used[i] < _used[slot]) slot = i;
        }
        _ids[slot] = id;
        _axes[slot] = axis;
        _hubs[slot] = hub;
        _nextHubs[slot] = nextHub;
        _used[slot] = ++_clock;
        _seen[slot] = _sample;
    }
}
