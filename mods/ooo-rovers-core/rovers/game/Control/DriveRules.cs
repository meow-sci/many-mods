namespace MeowSci.OutOfOptions.Rovers;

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

    /// <summary>
    /// Whether the controlled rover takes the keys: it has a core and a rig, the game calls it controllable (power, crew or
    /// signal), it is switched on with power, and it stands on its wheels. Parked, asleep, on rails or just loaded changes none
    /// of these (on rails <see cref="OnWheels"/> keeps its answer).
    /// </summary>
    public static bool TakesKeys(bool mine, bool hasCore, bool rigged, bool controllable, bool on, bool onWheels) =>
        mine && hasCore && rigged && controllable && on && onWheels;

    /// <summary>
    /// Whether the controlled craft shows the driving HUD: it has a rover core and a rig, and it is a rover. That is a craft
    /// only rover parts control, or one that has <paramref name="stood"/> on its own wheels, and it stays one however long and
    /// high it flies. A craft with a command pod or probe core that carries a rover shows it near the ground only.
    /// </summary>
    public static bool ShowsHud(bool mine, bool hasCore, bool rigged, bool otherControl, bool stood, bool nearGround) =>
        mine && hasCore && rigged && (!otherControl || stood || nearGround);

    /// <summary>
    /// Whether a rover on rails in a bubble is taken off rails this frame: keys driving, a kept set speed, or a test command.
    /// A scripted drive counts too: a rover told to drive that the game put on rails would otherwise never step again.
    /// </summary>
    public static bool WakeFromRails(bool onRails, bool inBubble, bool keysDrive, bool cruising, bool driven) =>
        onRails && inBubble && (keysDrive || cruising || driven);

    /// <summary>
    /// Whether the rover is parked rather than stepping. On a planet that is the game's flag. On a floor in orbit
    /// (integration.md, "Floors in orbit") it is parked when the floor's craft holds it (<paramref name="held"/>), and awake,
    /// whatever the flag says, while its steps come.
    /// </summary>
    public static bool OnRails(bool flagged, bool held, bool lastStepAloft, bool steppedLately) =>
        held || (flagged && !(lastStepAloft && steppedLately));

    /// <summary>Real seconds since the rover's last step; a rover not stepped yet counts from when it was first seen.</summary>
    public static double SinceStep(ref double seenStepReal, double real)
    {
        if (double.IsNegativeInfinity(seenStepReal)) seenStepReal = real;
        return real - seenStepReal;
    }

    /// <summary>How far above the ground a rover still needs the contact step: 5 m and twice its travel in the step to come.</summary>
    public static float ContactReach(float speed, float stepSeconds) => 5 + 2 * speed * stepSeconds;
}
