using System.Numerics;

namespace SkyFawkes.Gpu;

/// <summary>
/// Decides when a craft's gas is solved. Once it has settled it stays as it is until the airflow, the speed or the
/// craft changes: the drawing moves on its own, so a settled box costs nothing to solve.
/// </summary>
public struct SolveClock
{
    /// <summary>Steps that settle new gas, per cell across the box: about two crossings of the box at a quarter of a
    /// cell a step, which also blows away what an earlier attitude left behind the craft.</summary>
    public const float SettlePerCell = 16f;

    /// <summary>A turn this large (as |difference| of unit vectors, 6 degrees) settles anew; a smaller one needs
    /// fewer steps, down to <see cref="LeastShare"/>. Turns add up: a large one arrives over several frames.</summary>
    public const float FullTurn = 0.105f;

    public const float LeastShare = 0.15f;

    /// <summary>Turns under 0.2 degrees and Mach changes under 3% are not solved again.</summary>
    public const float LeastTurn = 0.0035f;

    public const float LeastMachChange = 0.03f;

    /// <summary>The most steps in one frame at the usual pace, however long it took.</summary>
    public const int MaxSteps = 16;

    private Vector3 _flow;
    private float _mach, _owed;

    /// <summary>Steps still to make until the gas counts as settled.</summary>
    public float Remaining { get; private set; }

    public readonly bool Settled => Remaining <= 0f;

    /// <summary>The gas starts over, or its craft changed shape.</summary>
    public void Restart(int cells) => Remaining = SettlePerCell * cells;

    /// <summary>Notes this frame's airflow.</summary>
    /// <returns>Whether it differs enough from the one last solved for that the gas has to follow.</returns>
    public bool Observe(Vector3 flow, float mach, int cells)
    {
        float turn = Vector3.Distance(flow, _flow);
        if (turn < LeastTurn && MathF.Abs(mach - _mach) < LeastMachChange * mach) return false;
        (_flow, _mach) = (flow, mach);
        float share = Math.Clamp(turn / FullTurn, LeastShare, 1f);
        Remaining = MathF.Min(Remaining + SettlePerCell * cells * share, SettlePerCell * cells);
        return true;
    }

    /// <summary>The steps to make in a frame of <paramref name="seconds"/>.</summary>
    /// <param name="pace">How much faster the gas of a turning craft is solved (<see cref="Haste"/>), 1 for the usual pace.</param>
    /// <param name="always">Solve on although the gas has settled.</param>
    public int Take(int cells, double seconds, float speed, bool always, float pace = 1f)
    {
        if (Settled && !always)
        {
            _owed = 0f;
            return 0;
        }

        _owed = MathF.Min(_owed + DetailPlanner.StepsPerFrame(cells) * speed * pace * (float)(Math.Clamp(seconds, 0.0, 0.1) * 60.0), MaxSteps * pace);
        int steps = (int)_owed;
        _owed -= steps;
        Remaining = MathF.Max(Remaining - steps, 0f);
        return steps;
    }
}
