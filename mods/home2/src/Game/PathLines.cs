using System;
using System.Collections.Generic;
using System.Threading;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>
/// The paths of what was popped up, as lines that stand still in the drum: solid what was flown, dashed what theory says.
/// Drawn with the game's own orbit line pass, so walls and craft hide them, and with the interface hidden there are none.
/// </summary>
internal static class PathLines
{
    /// <summary>A path stays this long after the landing, simulated s.</summary>
    private const double KeepSeconds = 60.0;

    /// <summary>From further than this the lines are not drawn, m.</summary>
    private const double FarM = 3000.0;

    private const int MostPoints = 240;

    /// <summary>The pass draws lines one pixel wide: three of them side by side show better, m.</summary>
    private const double StrandM = 0.03;

    private static readonly byte4[] Colours =
    [
        new(90, 170, 255, 255), new(255, 140, 60, 255), new(110, 220, 110, 255), new(255, 90, 90, 255), new(150, 220, 255, 255),
        new(240, 240, 240, 255), new(255, 215, 60, 255), new(235, 130, 235, 255),
    ];

    private static float3[] _points = new float3[MostPoints + 2];
    private static byte4[] _colours = new byte4[MostPoints + 2];
    private static string? _fault;

    public static bool Enabled { get; set; } = true;

    /// <summary>Lines drawn so far.</summary>
    public static long Count;

    public static void Apply(Harmony harmony)
    {
        // Where every orbit line of the frame is made: the camera has moved, and the line buffer of the frame is open.
        var target = AccessTools.DeclaredMethod(typeof(CelestialSystem), nameof(CelestialSystem.OnPreRender))
                     ?? throw new MissingMethodException("KSA.CelestialSystem.OnPreRender not found");
        harmony.Patch(target, postfix: new HarmonyMethod(typeof(PathLines), nameof(AfterPreRender)));
    }

    private static void AfterPreRender(IViewport inViewport)
    {
        if (!Enabled || !Program.DrawUI || PopUps.Records.Count == 0) return;
        try
        {
            for (int i = 0; i < PopUps.Records.Count; i++) Draw(inViewport, PopUps.Records[i], Colours[i % Colours.Length]);
        }
        catch (Exception ex)
        {
            if (ex.Message == _fault) return;
            _fault = ex.Message;
            Hits.Fault(ex);
        }
    }

    private static void Draw(IViewport viewport, PopUpRecord record, byte4 colour)
    {
        if (record.Drum.IsDisposed || !DrumIndex.TryGet(record.Drum, out DrumInfo info) || record.StartPosition is not { } start) return;
        if (record.EndedAt is { } ended && Universe.GetElapsedSeconds() > ended + KeepSeconds) return;
        Camera camera = viewport.GetCamera();
        if (camera.GetPositionEgo(record.Drum).Length() > FarM) return;
        double4x4 asmb2Ego = record.Drum.GetMatrixAsmb2Ego(camera);
        double4x4 drum2Ego = double4x4.CreateFromQuaternion(info.Drum2Body) * double4x4.CreateTranslation(info.Part.PositionVehicleAsmb) * asmb2Ego;

        List<FlightSample> flown = record.Samples;
        int step = Math.Max((flown.Count + MostPoints - 1) / MostPoints, 1);
        foreach (double aside in new[] { -StrandM, 0.0, StrandM })
        {
            int n = 0;
            for (int i = 0; i < flown.Count - 1; i += step) Put(ref n, flown[i].Position + new Vec3(aside, 0, 0));
            if (flown.Count > 0) Put(ref n, flown[^1].Position + new Vec3(aside, 0, 0));
            Send(n);
        }

        // Theory, in dashes.
        Cylindrical from = DrumFrame.ToCylindrical(start);
        double whole = record.Plan.Seconds;
        const int dashes = 40, perDash = 3;
        colour = new byte4(colour.X, colour.Y, colour.Z, 170);
        for (int dash = 0; dash < dashes; dash++)
        {
            int n = 0;
            for (int k = 0; k < perDash; k++)
            {
                double t = whole * (dash + 0.5 * k / (perDash - 1)) / dashes;
                Put(ref n, DrumFrame.FromCylindrical(new Cylindrical(from.X + record.Plan.Axial * t, record.Plan.RadiusAt(t),
                    from.Angle + record.SpinSign * record.Plan.AngleAt(t))));
            }
            Send(n);
        }

        void Put(ref int n, Vec3 inDrum)
        {
            double3 ego = inDrum.ToDouble3().Transform(drum2Ego);
            _points[n] = float3.Pack(in ego);
            _colours[n++] = colour;
        }

        void Send(int n)
        {
            if (n < 2) return;
            OrbitLinePass.AddLineVertices(viewport, _points.AsSpan(0, n), _colours.AsSpan(0, n));
            OrbitLinePass.AddLineEnd(viewport);
            Interlocked.Increment(ref Count);
        }
    }
}
