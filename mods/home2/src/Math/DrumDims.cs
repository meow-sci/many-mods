using System;
using System.Collections.Generic;
using System.Linq;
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
    public required double PortInnerMountX { get; init; }
    public required double NominalRpm { get; init; }
    /// <summary>The fastest that can be asked for, either way round.</summary>
    public required double MaxRpm { get; init; }
    public required double MassKg { get; init; }
    /// <summary>Of the drum without its counterweights: beside the middle, so that with them at rest and both ports on all is centred.</summary>
    public required double MassCentreX { get; init; }
    public required double IxxPerKg { get; init; }
    public required double IyyPerKg { get; init; }
    public required double IzzPerKg { get; init; }
    public required double BoundingRadiusM { get; init; }
    public required WeightSystem Counterweights { get; init; }
    public required SledSystem Sleds { get; init; }

    /// <summary>What the floor pushes with above which small craft standing on it start to break, m/s^2.</summary>
    public const double BreakingG = 50.0 * 9.80665;

    /// <summary>The spin at which the floor reaches it.</summary>
    public double BreakingRpm => OmegaToRpm(Math.Sqrt(BreakingG / FloorRadiusM));

    private ProfileRect[]? _profile;

    /// <summary>The drum without its counterweights, about its centre and in its own frame.</summary>
    public MassSum Hull()
    {
        var hull = new MassSum();
        hull.Add(MassKg, new Vec3(MassCentreX, 0, 0), new Moments(MassKg * IxxPerKg, 0, MassKg * IyyPerKg, 0, 0, MassKg * IzzPerKg));
        return hull;
    }

    /// <summary>The solid as a body of revolution: shell, spoke slab, hub with its ports, lip, and the counterweights' columns and tubes.</summary>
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
        WeightSystem w = Counterweights;
        var solid = new List<ProfileRect>
        {
            new ProfileRect(-half, half, FloorRadiusM, outerCorner),
            new ProfileRect(SpokeSlabMinX, SpokeSlabMaxX, 0.0, FloorRadiusM),
            new ProfileRect(SpokeSlabMinX - PortReachM, SpokeSlabMaxX + PortReachM, 0.0, HubRadiusM),
            new ProfileRect(half - LipThicknessM, half, FloorRadiusM - LipHeightM, FloorRadiusM),
            new ProfileRect(SpokeSlabMaxX, PortInnerMountX + PortReachM, 0.0, w.ColumnWidthM),
            new ProfileRect(w.Cover.MinX, w.Cover.MaxX, FloorRadiusM - w.Cover.RoofHeightM, FloorRadiusM),
        };
        foreach (WeightRod rod in w.Rods)
        {
            if (rod.IsAlongAxis) continue;
            solid.Add(new ProfileRect(rod.X - w.ColumnWidthM / 2.0, rod.X + w.ColumnWidthM / 2.0, Math.Max(rod.MinM - rod.SizeM[1], 0.0), FloorRadiusM));
            solid.Add(new ProfileRect(rod.X - w.ColumnFootWidthM / 2.0, rod.X + w.ColumnFootWidthM / 2.0, FloorRadiusM - w.ColumnFootHeightM, FloorRadiusM));
        }
        return solid.Distinct().ToArray();
    }
}
