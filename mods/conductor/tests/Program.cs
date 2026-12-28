using MeowSci.ConductorLib;

if (EngineRules.Staged(0, 0) || EngineRules.Staged(1, 0) || EngineRules.Staged(3, 2)
    || !EngineRules.Staged(1, 2) || !EngineRules.Staged(2, 2))
    throw new Exception("Stage gate does not match the sequence list.");

foreach (int percent in new[] { 0, 1, 37, 75, 99, 100 })
{
    float throttle = .8f;
    double duration = .05;
    EngineRules.Limit(ref throttle, ref duration, percent);
    if (Math.Abs(throttle - .008 * percent) > 1e-6 || duration != (percent == 0 ? 0 : .05))
        throw new Exception($"Bad command at {percent}%");
}
Console.WriteLine("Conductor stage and limiter checks passed.");
