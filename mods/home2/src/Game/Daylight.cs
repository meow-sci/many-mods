using System;
using Brutal.Numerics;
using KSA;
using KSA.Rendering.Lighting;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// The light of the bar on the drum's axis: a row of wide lamps that shine on the half of the floor where it is day. It keeps its own time
/// (<see cref="DayCycle"/>), whatever the drum's spin and the sun outside do.
/// </summary>
/// <remarks>
/// The light of a point falls with the square of the distance: from the bar itself it would burn out what flies past it before it lit the
/// floor. So the lamps stand far behind the bar, on the night side, and nothing hides them, for they cast no shadows.
/// </remarks>
internal static class Daylight
{
    public const double DefaultPeriodS = 1200.0;

    /// <summary>From the axis to the lamps, away from noon, m.</summary>
    private const double BehindM = 100.0;

    private const int Lamps = 10;

    /// <summary>What they add up to on the floor at noon, in the game's units: light intensity over squared distance.</summary>
    private const double NoonLight = 4.0;

    /// <summary>Full light to this angle and none beyond the other: seen from behind the bar, dusk is at 66 degrees.</summary>
    private const double EvenDeg = 48.0, EdgeDeg = 76.0;

    /// <summary>Beyond this from the drum's middle a camera sees no floor worth lighting, m.</summary>
    private const double SeenM = 5000.0;

    private static readonly float3 Colour = new(1.0f, 0.95f, 0.87f);

    public static DayCycle Cycle { get; set; } = new(DefaultPeriodS, 0.0);

    /// <summary>Off: the bar still shows, and lights nothing. For tests and night pictures.</summary>
    public static double Brightness { get; set; } = 1.0;

    public static void Reset()
    {
        Cycle = new DayCycle(DefaultPeriodS, 0.0);
        Brightness = 1.0;
    }

    /// <summary>While the game collects the lights of a frame.</summary>
    public static void Submit(IViewport view, Camera camera)
    {
        if (!(Brightness > 0.0) || Mod.Dims is not { } dims) return;
        foreach (Vehicle drum in DrumIndex.Vehicles)
        {
            if (drum.IsDisposed || !DrumIndex.TryGet(drum, out DrumInfo info)) continue;
            double4x4 drum2Ego = info.ToEgo(drum, camera);
            if (double3.Zero.Transform(drum2Ego).Length() > SeenM) continue;
            double noon = Cycle.NoonDeg(Universe.GetElapsedSeconds()) * Math.PI / 180.0;
            var ahead = new double3(0, Math.Cos(noon), Math.Sin(noon));
            double spacing = dims.LengthM / Lamps, floor = dims.FloorRadiusM + BehindM;
            // A long row of points: the sum over 1/(d^2 + x^2) is pi / (spacing d). The game fades each out towards its range.
            double intensity = Brightness * NoonLight * spacing * floor / Math.PI, range = 3.0 * floor;
            double3 direction = (ahead.Transform(drum2Ego) - double3.Zero.Transform(drum2Ego)).NormalizeOrZero();
            for (int i = 0; i < Lamps; i++)
            {
                double3 at = (new double3((i + 0.5) * spacing - dims.LengthM / 2.0, 0, 0) - BehindM * ahead).Transform(drum2Ego);
                Program.LightSystem.CreateLightInstance(Light.CreateSpotLight(at, direction, (float)range, (float)(EdgeDeg * Math.PI / 180.0),
                    (float)(EvenDeg * Math.PI / 180.0), Colour, (float)intensity, ELightFlags.None), view);
            }
        }
    }
}
