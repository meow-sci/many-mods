using System;

namespace MeowSci.Influenced.Core;

/// <summary>The keys that change a logo's pose while placing.</summary>
public enum PlacementKey
{
    /// <summary>A: turn 15° counter-clockwise.</summary>
    RotateLeft,

    /// <summary>D: turn 15° clockwise.</summary>
    RotateRight,

    /// <summary>W: mirror top to bottom.</summary>
    FlipVertical,

    /// <summary>S: mirror left to right.</summary>
    FlipHorizontal,

    /// <summary>E: bigger.</summary>
    Grow,

    /// <summary>Q: smaller.</summary>
    Shrink,

    /// <summary>R: wrap round a curved hull, or project flat.</summary>
    ToggleWrap,
}

/// <summary>
/// The pose a logo is placed with, changed by the placement keys. Game-free so the key rules are
/// checked without the game.
/// </summary>
public sealed partial class PlacementPose
{
    public const double RotateStepDeg = 15.0;
    public const double SizeStep = 1.15;
    public const double MinSize = 0.05;
    public const double MaxSize = 100.0;

    /// <summary>Turn about the hull normal, degrees in [0, 360); positive is counter-clockwise seen from outside.</summary>
    public double RollDeg { get; private set; }

    public bool FlipX { get; private set; }
    public bool FlipY { get; private set; }

    /// <summary>The longer side of the logo, metres.</summary>
    public double Size { get; private set; }

    /// <summary>Laid round a curved hull (tank, fairing, a robot's head) instead of projected flat.</summary>
    public bool WrapAroundHull { get; private set; } = true;

    public PlacementPose(double size) => Size = Math.Clamp(size, MinSize, MaxSize);

    public void Reset(double size, bool wrapAroundHull = true)
    {
        RollDeg = 0;
        FlipX = FlipY = false;
        Size = Math.Clamp(size, MinSize, MaxSize);
        WrapAroundHull = wrapAroundHull;
    }

    /// <summary>Starts from an existing logo's turn, flips, size and wrap (placing it again).</summary>
    public void Set(double rollDeg, bool flipX, bool flipY, double size, bool wrapAroundHull = true)
    {
        RollDeg = Wrap(rollDeg);
        FlipX = flipX;
        FlipY = flipY;
        Size = Math.Clamp(size, MinSize, MaxSize);
        WrapAroundHull = wrapAroundHull;
    }

    public void Apply(PlacementKey key)
    {
        switch (key)
        {
            case PlacementKey.RotateLeft: RollDeg = Wrap(RollDeg + RotateStepDeg); break;
            case PlacementKey.RotateRight: RollDeg = Wrap(RollDeg - RotateStepDeg); break;
            case PlacementKey.FlipVertical: FlipY = !FlipY; break;
            case PlacementKey.FlipHorizontal: FlipX = !FlipX; break;
            case PlacementKey.Grow: Size = Math.Min(MaxSize, Size * SizeStep); break;
            case PlacementKey.Shrink: Size = Math.Max(MinSize, Size / SizeStep); break;
            case PlacementKey.ToggleWrap: WrapAroundHull = !WrapAroundHull; break;
        }
    }

    /// <summary>Width and height in metres for an image of <paramref name="aspect"/> (width / height).</summary>
    public (double Width, double Height) Dimensions(double aspect)
    {
        if (!(aspect > 0) || !double.IsFinite(aspect))
            aspect = 1.0;
        return aspect >= 1 ? (Size, Size / aspect) : (Size * aspect, Size);
    }

    private static double Wrap(double degrees)
    {
        var d = Math.Round(degrees, 6) % 360.0;
        return d < 0 ? d + 360.0 : d;
    }
}
