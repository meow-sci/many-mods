namespace MeowSci.PreGame.Rovers;

/// <summary>
/// The game-free rules of who takes the keys and when a set speed ends (docs/rovers/integration.md, "Keys"), so they are
/// checked headless. A rover takes the keys and keeps a set speed only while it stands on its own wheels.
/// </summary>
internal static class DriveRules
{
    /// <summary>Game seconds without a touching wheel after which a rover no longer stands on its wheels (a jump is shorter).</summary>
    public const double AirGrace = 5;

    /// <summary>
    /// Standing on its wheels after one frame. <paramref name="touching"/>: wheels touching in a step new this frame, or -1
    /// for no new step. <paramref name="airSince"/>: game time of the first step without a touching wheel (NaN while
    /// touching), updated here. On rails the answer stays as it was (parked on the ground or carried, it does not change).
    /// </summary>
    public static bool OnWheels(bool onWheels, int touching, ref double airSince, double now, bool onRails, double realSinceStep, bool nearGround)
    {
        if (touching > 0)
        {
            airSince = double.NaN;
            return true;
        }
        if (touching == 0 && double.IsNaN(airSince)) airSince = now;
        if (onRails) return onWheels;
        if (!double.IsNaN(airSince) && now - airSince > AirGrace) return false;
        if (realSinceStep > AirGrace && !nearGround) return false;
        return onWheels;
    }

    /// <summary>
    /// Whether the set speed goes to zero: the rover is off or out of power, lost control, or no longer stands on its
    /// wheels. A rover without a rig yet (just loaded, no bubble) keeps it, so saved settings survive until it is built.
    /// </summary>
    public static bool ResetSetSpeed(bool on, bool lostControl, bool onWheels, bool rigged) => !on || lostControl || (rigged && !onWheels);

    /// <summary>How far above the ground a rover still needs the contact step: 5 m and twice its travel in the step to come.</summary>
    public static float ContactReach(float speed, float stepSeconds) => 5 + 2 * speed * stepSeconds;
}
