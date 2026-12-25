using System;

namespace MeowSci.Home2.Core;

/// <summary>
/// The way a camera looks that follows a kitten. The kitten walks where the camera looks: were the camera fixed to the kitten, each turn of
/// the one would turn the other, for ever. So the view keeps its own heading, which goes with the drum, and swings round behind the kitten
/// while it walks.
/// </summary>
internal sealed class TrailView
{
    /// <summary>The most it swings by, rad/s.</summary>
    public const double SwingRate = 1.6;
    /// <summary>What it lets the kitten look aside before it swings, rad.</summary>
    public const double SlackRad = 0.1;

    /// <summary>Ahead of the view, across <see cref="Up"/>. In the drum's frame.</summary>
    public Vec3 Ahead { get; private set; }
    public Vec3 Up { get; private set; }

    /// <summary>Starts behind the kitten.</summary>
    public void Start(Vec3 up, Vec3 facing)
    {
        Up = up;
        Ahead = Level(facing, up) ?? AnyLevel(up);
    }

    /// <param name="up">Where the kitten's up is now.</param>
    /// <param name="facing">Where it looks.</param>
    /// <param name="aside">How far the player has turned the camera out of <see cref="Ahead"/>, rad about up.</param>
    /// <param name="walks">Standing it can be looked at from every side.</param>
    public void Step(Vec3 up, Vec3 facing, double aside, bool walks, double seconds)
    {
        Up = up;
        Ahead = Level(Ahead, up) ?? Level(facing, up) ?? AnyLevel(up);
        if (!walks || !(seconds > 0.0) || Level(facing, up) is not { } ahead) return;
        double off = Math.IEEERemainder(AngleTo(ahead) - aside, 2.0 * Math.PI);
        // A kitten never looks quite where it walks: following that much would lead the two of them round a wide circle.
        off -= Math.Clamp(off, -SlackRad, SlackRad);
        // Slower the more the kitten comes towards the camera, or walking backwards would never go straight.
        double rate = SwingRate * Math.Sin(off) * (1.0 + Math.Cos(off)) / 2.0, turn = rate * seconds;
        Ahead = Math.Cos(turn) * Ahead + Math.Sin(turn) * Vec3.Cross(up, Ahead);
    }

    /// <summary>From <see cref="Ahead"/> to a level direction, rad about up.</summary>
    public double AngleTo(Vec3 level) => Math.Atan2(Vec3.Dot(Vec3.Cross(Ahead, level), Up), Vec3.Dot(Ahead, level));

    private static Vec3? Level(Vec3 direction, Vec3 up)
    {
        Vec3 level = direction - Vec3.Dot(direction, up) * up;
        double length = level.Length;
        return length > 0.05 ? 1.0 / length * level : null;
    }

    private static Vec3 AnyLevel(Vec3 up)
        => Level(new Vec3(1, 0, 0), up) ?? Level(new Vec3(0, 1, 0), up) ?? new Vec3(0, 0, 1);
}
