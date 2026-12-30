namespace MeowSci.RadialMenu;

public static class RadialLayout
{
    // Both rims and the hit test use the same constant-width gaps.
    public const int Hub = -2, Outside = -1;
    public const float HubRadius = 59, Inner = 65, Outer = 176, Gap = 3;
    public static float Angle(int slot, int count) => slot * MathF.Tau / count - MathF.PI / 2;
    public static float HalfArc(float radius, int count) => MathF.PI / count - MathF.Asin(Gap / radius);

    public static float FitScale(float fontSize, float width, float height, float scale = 1)
    {
        float maximum = Math.Min(width, height) / 390;
        float normal = Math.Min(Math.Clamp(fontSize / 16, .85f, 2.5f), maximum);
        return float.IsFinite(scale) && scale > 0 ? Math.Min(normal * scale, maximum) : normal;
    }

    public static int Hit(float x, float y, int count)
    {
        float r = MathF.Sqrt(x*x + y*y);
        if (r <= HubRadius) return Hub;
        if (r < Inner || r > Outer) return Outside;
        float threshold = r * MathF.Cos(HalfArc(r, count));
        for (int i = 0; i < count; i++)
            if (x * MathF.Cos(Angle(i, count)) + y * MathF.Sin(Angle(i, count)) >= threshold) return i;
        return Outside;
    }
}
