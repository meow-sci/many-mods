using MeowSci.ConductorLib;
using MeowSci.Conductor;
using MeowSci.RadialMenu;

var wheel = new RadialMenu<int>("test", new("Panels", [0, 1, 2, 3])) { Scale = .75f, TextScale = 1 };
var normal = new RadialMenu<int>("default", new("Tools", [0]));
var smallText = new RadialMenu<int>("smallText", new("Tools", [0])) { TextScale = .8f };
var (scale, textScale) = wheel.Fit(20, 960, 540);
if (scale != .9375f || textScale != 1.25f || normal.Fit(20, 960, 540) != (1.25f, 1.25f)
    || smallText.Fit(20, 960, 540) != (1.25f, 1f)
    || wheel.Fit(20, 960, 390) != (.75f, 1f)
    || RadialLayout.FitScale(20, 960, 390, 2) != 1
    || RadialLayout.Hit(0, -113 / scale, 4) != 0 || RadialLayout.Hit(113 / scale, 0, 4) != 1
    || RadialLayout.Hit(0, 113 / scale, 4) != 2 || RadialLayout.Hit(-113 / scale, 0, 4) != 3
    || RadialLayout.Hit(0, 180 / scale, 4) != RadialLayout.Outside)
    throw new Exception("Wheel scaling or hit targets changed.");
Console.WriteLine("Conductor radial menu scale checks passed.");

if (EngineRules.SequenceReached(0, 0) || EngineRules.SequenceReached(1, 0) || EngineRules.SequenceReached(3, 2)
    || !EngineRules.SequenceReached(1, 2) || !EngineRules.SequenceReached(2, 2))
    throw new Exception("Stage gate does not match the sequence list.");

foreach (int percent in new[] { 0, 1, 37, 75, 99, 100 })
{
    float throttle = .8f;
    double duration = .05;
    EngineRules.Limit(ref throttle, ref duration, percent/100f);
    if (Math.Abs(throttle - Math.Min(.8, .01 * percent)) > 1e-6 || duration != (percent == 0 ? 0 : .05))
        throw new Exception($"Bad command at {percent}%");
}
if (EngineRules.Cap(.9f, .2f, .6f) != .6f || EngineRules.Cap(.01f,.2f,.6f) != .2f ||
    EngineRules.Cap(0,.2f,.6f) != 0 || EngineRules.Cap(1,.7f,.6f) != .6f ||
    EngineRules.Effective(.6f, EngineRules.Linked) != .6f || EngineRules.Limits(EngineRules.Linked) ||
    EngineRules.Limits(1) || !EngineRules.Limits(0) || EngineRules.Cap(.6f,0,.6f) == EngineRules.Linked)
    throw new Exception("Bad master ceiling, minimum, zero cut or link.");
float saved = EngineRules.Cap(.6f, .1f, .8f);
if (EngineRules.Effective(.3f, saved) != .3f || EngineRules.Effective(1, saved) != .6f)
    throw new Exception("Lowering the master must preserve the cap.");
Console.WriteLine("Conductor stage and limiter checks passed.");

if (Brightness.Default != 100 || Brightness.Position(Brightness.Default) != .5f)
    throw new Exception("The master brightness must start at the 100% midpoint.");
if (Brightness.FromPosition(-1) != 0 || Brightness.FromPosition(.5f) != 100 || Brightness.FromPosition(2) != 500)
    throw new Exception("Bad brightness bounds.");
for (int i=0; i<=500; ++i)
    if (Brightness.FromPosition(Brightness.Position(i)) != i) throw new Exception($"Bad brightness {i}");
foreach (int master in new[] { 0, 50, 100, 300, 500 })
    if (Brightness.Effective(Brightness.Linked,master) != master)
        throw new Exception($"Linked brightness does not follow {master}%");
foreach (int setting in new[] { 0, 40, 100, 260, 500 })
    foreach (int master in new[] { 0, 50, 100, 300, 500 })
        if (Brightness.Effective(setting,master) != (setting < master ? setting : master))
            throw new Exception($"Bad brightness cap at {setting}% under {master}%");
Console.WriteLine("Conductor brightness checks passed.");

if (HudLayout.Resize(1, 400, 300, 100, 75) != 1.25f ||
    HudLayout.Resize(1, 400, 300, 30, -40) != 1 ||
    HudLayout.Resize(1, 400, 300, 1000, 0) != 1.8f ||
    HudLayout.Resize(1, 400, 300, 0, -900) != .6f ||
    HudLayout.ClampScale(float.NaN) != 1)
    throw new Exception("Unexpected scale for diagonal, perpendicular or clamped drag.");
var moved = HudLayout.Default.Move(40, 180, 160, 240);
if (moved != new HudLayout(.25f,.75f,1) || moved.Move(-30,600,160,240) != new HudLayout(0,1,1))
    throw new Exception("Bad relative HUD placement.");
var narrow = HudLayout.Default.ResizeWidth(370,-30);
var minimum = HudLayout.Default.ResizeWidth(370,-40);
var smaller = HudLayout.Default.ResizeWidth(370,-73);
if (narrow.Trim != 3 || narrow.Scale != 1 || narrow.Move(1,2,3,4).Trim != 3
    || minimum.Trim != HudLayout.MaxTrim || minimum.Scale != 1
    || smaller.Trim != HudLayout.MaxTrim || Math.Abs(smaller.Scale - .9f) > .0001f
    || narrow.ResizeWidth(340,30) != HudLayout.Default
    || minimum.ResizeWidth(330,-300).Scale != .6f || HudLayout.Default.ResizeWidth(370,500).Scale != 1.8f)
    throw new Exception("Engine sliders must shorten before scaling the whole HUD.");
Console.WriteLine("Conductor HUD placement, width and scale checks passed.");
