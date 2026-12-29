namespace MeowSci.ConductorLib;

public static class Brightness
{
    // A deliberate 100% cap must stay distinct from following a 100% master.
    public const int Linked = -1;
    public const int Default = 100;
    public const int Maximum = 500;
    public static int Effective(int cap, int master) => cap == Linked ? master : Math.Min(cap,master);

    // Give the full dimming range half the travel and snap the midpoint to stock.
    public static int FromPosition(float x) => x <= .5f
        ? Math.Clamp((int)MathF.Round(x*200),0,100)
        : Math.Clamp(100+(int)MathF.Round((x-.5f)*800),100,Maximum);

    public static float Position(int percent) => percent <= 100 ? percent/200f : .5f+(percent-100)/800f;
}
