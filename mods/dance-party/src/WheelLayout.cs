namespace MeowSci.DanceParty;

internal static class WheelLayout
{
    public const float Inner = 65, Outer = 176, Gap = 3;
    public static float Angle(int slot, int count) => slot * MathF.Tau / count - MathF.PI / 2;
    public static float HalfArc(float radius, int count) => MathF.PI / count - MathF.Asin(Gap / radius);

    public static int Hit(float x, float y, int count)
    {
        float r = MathF.Sqrt(x*x + y*y);
        if (r < Inner || r > Outer) return -1;
        float threshold = r * MathF.Cos(HalfArc(r, count));
        for (int i = 0; i < count; i++)
            if (x * MathF.Cos(Angle(i, count)) + y * MathF.Sin(Angle(i, count)) >= threshold) return i;
        return -1;
    }
}
