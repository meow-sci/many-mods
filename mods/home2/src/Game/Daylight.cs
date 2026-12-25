using System;
using Brutal.Numerics;
using KSA;
using KSA.Rendering.Lighting;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// The light of the bar on the drum's axis: rows of wide lamps that shine on the part of the floor where it is day. It keeps its own time
/// (<see cref="DayCycle"/>), whatever the drum's spin and the sun outside do, or is on all round, or off.
/// </summary>
/// <remarks>
/// The light of a point falls with the square of the distance: from the bar itself it would burn out what flies past it before it lit the
/// floor. So the lamps stand far behind the bar, on the other side of the axis, and nothing hides them, for they cast no shadows.
/// </remarks>
internal static class Daylight
{
    public const double DefaultPeriodS = 1200.0;

    /// <summary>From the axis to the lamps, away from what they light, m.</summary>
    private const double BehindM = 100.0;

    /// <summary>What they add up to on the floor at noon, in the game's units: light intensity over squared distance.</summary>
    private const double NoonLight = 6.0;

    /// <summary>With less than this much of the light that noon has a place is dark, and the safety lights are for it.</summary>
    private const double DarkBelow = 0.5;

    /// <summary>Beyond this from the drum's middle a camera sees no floor worth lighting, m.</summary>
    private const double SeenM = 5000.0;

    private static readonly float3 Colour = new(1.0f, 0.95f, 0.87f);

    public static DayCycle Cycle { get; set; } = new(DefaultPeriodS, 0.0);

    public static BarLight Mode { get; set; }

    /// <summary>At 0 the bar still shows, and lights nothing. For tests and night pictures.</summary>
    public static double Brightness { get; set; } = 1.0;

    /// <summary>Whether the lights for the dark are switched on.</summary>
    public static bool SafetyLights { get; set; }

    /// <summary>What the bar does now: always on is a day without a night, off one without light.</summary>
    public static DayCycle Now => Mode switch
    {
        BarLight.AlwaysOn => Cycle with { LitDeg = 360.0 },
        BarLight.Off => Cycle with { LitDeg = 0.0 },
        _ => Cycle,
    };

    public static void Reset()
    {
        Cycle = new DayCycle(DefaultPeriodS, 0.0);
        Mode = BarLight.DayAndNight;
        Brightness = 1.0;
        SafetyLights = false;
    }

    /// <summary>Whether the bar leaves the floor dark at an angle round the axis.</summary>
    public static bool IsDark(double angleDeg, double time) => !(Brightness > 0.0) || Now.LightAt(angleDeg, time) < DarkBelow;

    /// <summary>While the game collects the lights of a frame.</summary>
    public static void Submit(IViewport view, Camera camera)
    {
        if (!(Brightness > 0.0) || Mod.Dims is not { } dims) return;
        DayCycle day = Now;
        LampRow[] rows = LampRow.For(day.NoonDeg(Universe.GetElapsedSeconds()), day.LitDeg, dims.FloorRadiusM, BehindM);
        if (rows.Length == 0) return;
        foreach (Vehicle drum in DrumIndex.Vehicles)
        {
            if (drum.IsDisposed || !DrumIndex.TryGet(drum, out DrumInfo info)) continue;
            double4x4 drum2Ego = info.ToEgo(drum, camera);
            if (double3.Zero.Transform(drum2Ego).Length() > SeenM) continue;
            foreach (LampRow row in rows)
            {
                double angle = row.AheadDeg * Math.PI / 180.0;
                var ahead = new double3(0, Math.Cos(angle), Math.Sin(angle));
                double spacing = dims.LengthM / row.Count, floor = dims.FloorRadiusM + BehindM;
                // A long row of points: the sum over 1/(d^2 + x^2) is pi / (spacing d). The game fades each out towards its range.
                double intensity = Brightness * row.Strength * NoonLight * spacing * floor / Math.PI, range = 3.0 * floor;
                double3 direction = (ahead.Transform(drum2Ego) - double3.Zero.Transform(drum2Ego)).NormalizeOrZero();
                for (int i = 0; i < row.Count; i++)
                {
                    double3 at = (new double3((i + 0.5) * spacing - dims.LengthM / 2.0, 0, 0) - BehindM * ahead).Transform(drum2Ego);
                    Program.LightSystem.CreateLightInstance(Light.CreateSpotLight(at, direction, (float)range, (float)(row.EdgeDeg * Math.PI / 180.0),
                        (float)(row.EvenDeg * Math.PI / 180.0), Colour, (float)intensity, ELightFlags.None), view);
                }
            }
        }
    }
}
