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
    /// <summary>The spokes' and hubs' outer faces: at -X the deck that the docking sleds run on.</summary>
    public required double SpokeOuterX { get; init; }
    /// <summary>And their inner faces, where the spine begins. The other end is the mirror image.</summary>
    public required double SpokeInnerX { get; init; }
    public required double HubRadiusM { get; init; }
    public required double TurntableRadiusM { get; init; }
    public required double SpineRadiusM { get; init; }
    /// <summary>As far as anything on the spine stands out from the axis.</summary>
    public required double SpineReachM { get; init; }
    /// <summary>Of the one fixed port, at end B.</summary>
    public required double PortMountX { get; init; }
    public required double NominalRpm { get; init; }
    /// <summary>The fastest kittens still walk and run at without falling over, 6 g at the floor (docs/physics.md).</summary>
    public const double WalkingRpm = 5.0;

    /// <summary>
    /// The fastest that can be asked for, either way round. Over some 8 rpm things sink through the floor: the game's contacts push
    /// two bodies apart by 1.5 m/s at most.
    /// </summary>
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
    public required SpotlightRow Spotlights { get; init; }
    public required SunStrip SunStrip { get; init; }
    public required EndBeams EndBeams { get; init; }
    public required ElevatorSystem Elevators { get; init; }

    public required RoadLightRows RoadLights { get; init; }
    public required TubeLightRow TubeLights { get; init; }

    /// <summary>How many lights in the roads can be lit at a time: two for a pair.</summary>
    public required int LitRoadLights { get; init; }

    /// <summary>The safety lights are switched in this many slices round the drum.</summary>
    public required int SafetySlices { get; init; }

    private ProfileRect[]? _profile;

    /// <summary>The drum without its counterweights, about its centre and in its own frame.</summary>
    public MassSum Hull()
    {
        var hull = new MassSum();
        hull.Add(MassKg, new Vec3(MassCentreX, 0, 0), new Moments(MassKg * IxxPerKg, 0, MassKg * IyyPerKg, 0, 0, MassKg * IzzPerKg));
        return hull;
    }

    /// <summary>The solid as a body of revolution: shell, and at both ends lip, spokes, hub and the weights on their cables; the spine; the tubes.</summary>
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
            new ProfileRect(-SpokeInnerX, SpokeInnerX, 0.0, SpineReachM),
            new ProfileRect(w.Cover.MinX, w.Cover.MaxX, FloorRadiusM - w.Cover.RoofHeightM, FloorRadiusM),
        };
        foreach (int side in new[] { -1, 1 })
        {
            // A sled with its port, or the fixed port, stands on the hub's and the spokes' outer face.
            solid.Add(Ring(side, SpokeInnerX, SpokeOuterX + PortReachM, 0.0, FloorRadiusM));
            solid.Add(Ring(side, half - LipThicknessM, half, FloorRadiusM - LipHeightM, FloorRadiusM));
            solid.Add(Ring(side, half, half + EndBeams.ReachM, EndBeams.RadiusM - EndBeams.SizeM / 2.0, outerCorner));
        }
        foreach (WeightRod rod in w.Rods)
            if (!rod.IsAlongAxis) solid.Add(new ProfileRect(rod.X - rod.SizeM[0] / 2.0, rod.X + rod.SizeM[0] / 2.0, 0.0, FloorRadiusM));
        return solid.Distinct().ToArray();
    }

    private static ProfileRect Ring(int side, double from, double to, double minR, double maxR)
        => side > 0 ? new ProfileRect(from, to, minR, maxR) : new ProfileRect(-to, -from, minR, maxR);
}

/// <summary>The searchlights' stations along the spine, two heads each.</summary>
/// <param name="LampRadiusM">From the axis to a lamp.</param>
internal sealed record SpotlightRow(double FirstM, double LastM, double SpacingM, double LampRadiusM);

/// <summary>The light bar: slices round the spine, each from hub to hub, which lie over each other where less is lit.</summary>
internal sealed record SunStrip(int Slices, double SliceDeg, double RadiusM)
{
    /// <summary>From noon to the middle of a slice, so that together they light this much of the circle; it takes at least one.</summary>
    public double SliceAt(int slice, double litDeg) => litDeg <= SliceDeg ? 0.0 : (litDeg - SliceDeg) * (slice / (Slices - 1.0) - 0.5);
}

/// <summary>The beams that stand out from the rim at both ends, one over the end of each spoke, with a lamp on both sides that shines at the hub.</summary>
/// <param name="ReachM">Out from the end.</param>
/// <param name="RadiusM">From the axis to their middle.</param>
/// <param name="LampOutM">A lamp's place out from the end, and <paramref name="LampAsideM"/> from the beam's middle.</param>
/// <param name="ShadeM">How far the shade round a lamp stands out along its beam, and <paramref name="ShadeHalfM"/> half its width inside.</param>
internal sealed record EndBeams(double ReachM, double SizeM, double RadiusM, double LampOutM, double LampAsideM, double ShadeM, double ShadeHalfM);

/// <summary>The elevators at the docking end, one on each side of every spoke.</summary>
/// <param name="NearM">From the spoke's middle to a cabin's near side, along the floor, and <paramref name="FarM"/> to its far side.</param>
/// <param name="InnerX">Of the sunk part of the hub, which a cabin's wall towards the drum's middle passes with <paramref name="GapM"/> between.</param>
/// <param name="DepthM">From that wall to the one on the side of the end, outside. The cabin is at the middle of the spoke's side.</param>
/// <param name="WallM">How thick a cabin's floor, roof and walls are.</param>
/// <param name="TopRadiusM">Of the cabin's floor when it is at the hub, underneath, and <paramref name="RestRadiusM"/> when it is down in the
/// drum: just over the highest edge of the floor's facets under it.</param>
/// <param name="SillM">How far a sloped plate reaches out from the floor at the open side, for kittens to walk up; at its end its top is <paramref name="SillEndM"/> over
/// the underside of the floor.</param>
/// <param name="DeckRadiusM">Of the round middle of the hub, which is as high as the spokes; between the spokes ramps lead up to it from
/// <paramref name="RampFootM"/>.</param>
/// <param name="LadderRadiusM">Of the ladders at the hub, up the spokes' sides from the sunk part.</param>
internal sealed record ElevatorSystem(double SpeedMps, double NearM, double FarM, double InnerX, double DepthM, double HeightM, double GapM, double WallM, double SillM, double SillEndM, double SillThickM,
    double TopRadiusM, double RestRadiusM, double DeckRadiusM, double RampFootM, double RampWidthM, double LadderRadiusM)
{
    /// <summary>Of a cabin's wall towards the drum's middle, outside.</summary>
    public double CabinX => InnerX + GapM;

    /// <summary>From the spoke's middle to a cabin's.</summary>
    public double MiddleM => (NearM + FarM) / 2.0;

    /// <summary>Across a cabin, from the spoke's side to its open side.</summary>
    public double WidthM => FarM - NearM;
}
