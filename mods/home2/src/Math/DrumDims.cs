using System;
using System.Text.Json;

namespace MeowSci.Home2.Core;

/// <summary>A rectangle in the (axial position, radius) half-plane; swept round the axis it is a ring, a disc or a tube.</summary>
internal readonly record struct ProfileRect(double MinX, double MaxX, double MinR, double MaxR)
{
    /// <summary>Distance from a point of the half-plane to the rectangle, 0 inside it.</summary>
    public double Distance(double x, double r)
    {
        double dx = Math.Max(Math.Max(MinX - x, x - MaxX), 0.0);
        double dr = Math.Max(Math.Max(MinR - r, r - MaxR), 0.0);
        return Math.Sqrt(dx * dx + dr * dr);
    }
}

/// <summary>
/// The drum's dimensions, read from <c>assets/home2-dims.json</c> (shipped at the mod root), which the asset tools read
/// too: nothing else in the code holds a length or a mass. +X is the spin axis, the origin the centre of the cylinder.
/// </summary>
internal sealed record DrumDims
{
    /// <summary>Half the tangential width of a floor box (tools/gen_drum.py). Its outer corners stand out past the shell radius.</summary>
    public const double FloorBoxHalfWidthM = 5.0;

    /// <summary>How far the docking ports stand out from the hub's faces, with room to spare.</summary>
    private const double PortReachM = 1.0;

    public required string PartId { get; init; }
    public required string DesignId { get; init; }
    public required double FloorRadiusM { get; init; }
    public required double LengthM { get; init; }
    public required int FloorFacets { get; init; }
    public required double FloorFacetPhaseDeg { get; init; }
    public required double ShellThicknessM { get; init; }
    public required double LipHeightM { get; init; }
    public required double LipThicknessM { get; init; }
    public required int LipFacets { get; init; }
    public required int SpokeCount { get; init; }
    public required double SpokePhaseDeg { get; init; }
    public required double SpokeWidthM { get; init; }
    public required double SpokeSlabMinX { get; init; }
    public required double SpokeSlabMaxX { get; init; }
    public required double HubRadiusM { get; init; }
    public required double NominalRpm { get; init; }
    public required double MassKg { get; init; }
    public required double IxxPerKg { get; init; }
    public required double IyyPerKg { get; init; }
    public required double IzzPerKg { get; init; }
    public required double BoundingRadiusM { get; init; }

    private ProfileRect[]? _profile;

    /// <summary>The solid as a body of revolution: shell, spoke slab, hub with its ports, lip.</summary>
    public ProfileRect[] Profile => _profile ??= BuildProfile();

    public static double RpmToOmega(double rpm) => rpm * Math.PI / 30.0;

    public static double OmegaToRpm(double omega) => omega * 30.0 / Math.PI;

    public static DrumDims Parse(string json)
        => JsonSerializer.Deserialize<DrumDims>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))
           ?? throw new FormatException("the drum's dimensions file is empty");

    private ProfileRect[] BuildProfile()
    {
        double half = LengthM / 2.0;
        double outer = FloorRadiusM + ShellThicknessM;
        // Flat boxes: the inner faces touch the floor radius in the middle, the outer corners lie a little further out.
        double outerCorner = Math.Sqrt(outer * outer + FloorBoxHalfWidthM * FloorBoxHalfWidthM);
        return
        [
            new ProfileRect(-half, half, FloorRadiusM, outerCorner),
            new ProfileRect(SpokeSlabMinX, SpokeSlabMaxX, 0.0, FloorRadiusM),
            new ProfileRect(SpokeSlabMinX - PortReachM, SpokeSlabMaxX + PortReachM, 0.0, HubRadiusM),
            new ProfileRect(half - LipThicknessM, half, FloorRadiusM - LipHeightM, FloorRadiusM),
        ];
    }
}
