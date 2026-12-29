namespace MeowSci.ConductorLib;

public static class Brightness
{
    public const int Maximum = 500;
    public static int Effective(int setting, int master) => Math.Min(setting,master);

    // Give the full dimming range half the travel and snap the midpoint to stock.
    public static int FromPosition(float x) => x <= .5f
        ? Math.Clamp((int)MathF.Round(x*200),0,100)
        : Math.Clamp(100+(int)MathF.Round((x-.5f)*800),100,Maximum);

    public static float Position(int percent) => percent <= 100 ? percent/200f : .5f+(percent-100)/800f;
}
