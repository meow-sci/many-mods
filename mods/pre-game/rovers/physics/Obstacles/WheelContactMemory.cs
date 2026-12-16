using System.Numerics;

namespace MeowSci.PreGame.Rovers.Physics;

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
    private readonly Vector3[] _axes = new Vector3[Slots], _hubs = new Vector3[Slots];

    /// <summary>
    /// The remembered side of a plate counts only if the hub moved less than this (m, in the shape's axes) since: a
    /// step of a wheel pressed through it, not a jump to another pose, after which the least way out decides.
    /// </summary>
    public const float Step = 0.01f;
    private readonly uint[] _used = new uint[Slots];
    private uint _clock;

    /// <summary>Forgets everything, for a wheel that was teleported or a new set of shapes.</summary>
    public void Clear()
    {
        Array.Clear(_used);
        _clock = 0;
    }

    /// <summary>Takes over what <paramref name="other"/> remembers; allocates nothing.</summary>
    public void CopyFrom(WheelContactMemory other)
    {
        Array.Copy(other._ids, _ids, Slots);
        Array.Copy(other._axes, _axes, Slots);
        Array.Copy(other._hubs, _hubs, Slots);
        Array.Copy(other._used, _used, Slots);
        _clock = other._clock;
    }

    internal bool TryGet(int id, out Vector3 axis, out Vector3 hub)
    {
        for (int i = 0; i < Slots; i++)
        {
            if (_used[i] != 0 && _ids[i] == id)
            {
                _used[i] = ++_clock;
                axis = _axes[i];
                hub = _hubs[i];
                return true;
            }
        }
        axis = hub = default;
        return false;
    }

    /// <summary>Keeps the axis and the hub (shape axes) for the shape; a new shape takes the slot used longest ago.</summary>
    internal void Store(int id, Vector3 axis, Vector3 hub)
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
        _used[slot] = ++_clock;
    }
}
