namespace MeowSci.ConductorLib;

public static class EngineRules
{
    public static bool Staged(int sequence, int activeSequence) => sequence > 0 && sequence <= activeSequence;

    public static void Limit(ref float throttle, ref double burnTime, int percent)
    {
        if (percent == 100) return;
        throttle *= percent / 100f;
        // Rocket.ApplyCommand clamps even zero up to MinimumThrottle before checking the duration.
        if (percent == 0) burnTime = 0;
    }
}
