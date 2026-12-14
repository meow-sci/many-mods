using System.Numerics;

namespace SkyFawkes.Gpu;

/// <summary>
/// How much faster than usual the gas of a craft is to be solved because the craft turns. At the usual pace the gas
/// crosses its box in a second. In flight it takes a thousandth, so the gas always has the shape that belongs to the
/// attitude of the moment; at the usual pace the ends of a craft that tumbles at 2 rad/s move faster than the gas, which
/// then hangs in the air where the hull was. The pace rises with the rate of the turn instead, so that the gas stays
/// several times faster than the hull. A faster pace is paid for with a coarser box (<see cref="DetailPlanner.Hurried"/>).
/// </summary>
public struct Haste
{
    /// <summary>Turning this fast against the airflow (rad/s) and slower, a craft has its gas solved at the usual pace.</summary>
    public const float CalmRate = 0.5f;

    public const float Most = 8f;

    /// <summary>How fast the pace follows a turn that gets faster, s, and one that gets slower: a tumble slows down and
    /// speeds up against the airflow twice a turn, and the box is not to change its size with that.</summary>
    public const float RiseSeconds = 0.15f, FallSeconds = 2f;

    /// <summary>A change of the airflow larger than this in one frame (rad) is a craft put somewhere else.</summary>
    public const float LargestTurn = 0.5f;

    private Vector3 _flow;
    private float _more;

    /// <summary>Times the usual pace, 1 to <see cref="Most"/>.</summary>
    public readonly float Pace => 1f + _more;

    /// <summary>Notes this frame's airflow.</summary>
    /// <param name="flow">Unit, in the craft's axes. A roll about the airflow does not change it, and takes the box of
    /// gas along (<c>FlowFrame.Follow</c>).</param>
    public void Observe(Vector3 flow, double seconds)
    {
        if (!(seconds > 0.0)) return;
        float turn = MathF.Atan2(Vector3.Cross(_flow, flow).Length(), Vector3.Dot(_flow, flow));
        bool placed = _flow == default || !(turn <= LargestTurn);
        _flow = flow;
        float wanted = placed ? 0f : Math.Clamp(turn / (float)seconds / CalmRate, 1f, Most) - 1f;
        _more += (wanted - _more) * (1f - MathF.Exp(-(float)seconds / (wanted > _more ? RiseSeconds : FallSeconds)));
        if (_more < 0.01f) _more = 0f;
    }
}
