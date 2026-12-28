using MeowSci.ConductorLib;
using MeowSci.Conductor;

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

if (HudLayout.Resize(1, 400, 300, 100, 75) != 1.25f ||
    HudLayout.Resize(1, 400, 300, 30, -40) != 1 ||
    HudLayout.Resize(1, 400, 300, 1000, 0) != 1.8f ||
    HudLayout.Resize(1, 400, 300, 0, -900) != .6f ||
    HudLayout.ClampScale(float.NaN) != 1)
    throw new Exception("Unexpected scale for diagonal, perpendicular or clamped drag.");
var moved = HudLayout.Default.Move(40, 180, 160, 240);
if (moved != new HudLayout(.25f,.75f,1) || moved.Move(-30,600,160,240) != new HudLayout(0,1,1))
    throw new Exception("Bad relative HUD placement.");
Console.WriteLine("Conductor HUD placement and scale checks passed.");
