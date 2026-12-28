using MeowSci.DanceParty;
using MeowSci.DancePartyLib;
using static MeowSci.DanceParty.WheelLayout;

static void Check(bool condition)
{
    if (!condition) throw new Exception("Dance Party check failed.");
}

var clock = new Playback(5);
clock.Advance(4.75f);
clock.Advance(.25f);
Check(clock.Phase == 0 && clock.Loops == 1);
clock.Advance(10.125f);
clock.Advance(float.NaN);
clock.Advance(-1);
Check(clock.Phase == .125f && clock.Loops == 3);
Check(Pages(1) == 1 && Pages(6) == 1 && Pages(7) == 2 && Pages(19) == 4);
Check(Hit(0, 0) == -1 && Hit(0, -120) == 0 && Hit(0, -180) == -1);
for (int i = 0; i < Slots; i++)
{
    var a = Angle(i);
    Check(Hit(120 * MathF.Cos(a), 120 * MathF.Sin(a)) == i);
    a += MathF.PI / Slots;
    Check(Hit(120 * MathF.Cos(a), 120 * MathF.Sin(a)) == -1);
}
Console.WriteLine("Passed loop, page, wedge, gap and dead-zone checks.");
