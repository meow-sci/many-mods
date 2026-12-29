namespace MeowSci.ConductorLib;

public static class EngineRules
{
    public static bool SequenceReached(int sequence, int activeSequence) => sequence > 0 && sequence <= activeSequence;

    // Zero is a real cut. A cap equal to the master is still an explicit override.
    public const float Linked = -1;
    public static bool Limits(float cap) => cap >= 0 && cap < 1;
    public static float Effective(float command, float cap) => cap < 0 ? command : Math.Min(command, cap);

    public static float Cap(float request, float minimum, float master) =>
        request <= 0 ? 0 : Math.Min(master, Math.Max(minimum, request));

    public static void Limit(ref float throttle, ref double burnTime, float cap)
    {
        throttle = Effective(throttle, cap);
        // Rocket.ApplyCommand clamps even zero up to MinimumThrottle before checking the duration.
        if (cap == 0) burnTime = 0;
    }
}
