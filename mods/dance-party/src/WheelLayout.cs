namespace MeowSci.DanceParty;

internal static class WheelLayout
{
    public const int Slots = 6;
    public const float Inner = 65, Outer = 176, Gap = 3;
    public static float Angle(int slot) => slot * MathF.Tau / Slots - MathF.PI / 2;
    public static float HalfArc(float radius) => MathF.PI / Slots - MathF.Asin(Gap / radius);
    public static int Pages(int count) => (count + Slots - 1) / Slots;

    public static int Hit(float x, float y)
    {
        float r = MathF.Sqrt(x*x + y*y);
        if (r < Inner || r > Outer) return -1;
        float threshold = r * MathF.Cos(HalfArc(r));
        for (int i = 0; i < Slots; i++)
            if (x * MathF.Cos(Angle(i)) + y * MathF.Sin(Angle(i)) >= threshold) return i;
        return -1;
    }
}
