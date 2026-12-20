using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>
/// Keeps ground clutter (trees, rocks) off the launch complex and keeps the game loading with more than six launch pads
/// on a body (docs/complex/integration.md, "The site").
/// <para>
/// The game gives each clutter ecotype six exclusion zones, filled by
/// <c>GroundClutterPlacementData.PopulateLaunchPadExclusionZones</c> from the body's launch pads in list order; it throws
/// from the seventh pad on, and Earth has six stock pads before ours. The same zones go to the drawn clutter
/// (<c>Generate.comp</c>) and to the colliding clutter (<c>GenerateCollision.comp</c>): both read
/// <c>BuildEcotypeData</c>, so filling them here keeps the two in agreement.
/// </para>
/// <para>
/// A prefix skips the game's fill and a last postfix writes the zones: the six pads nearest the main camera, our site as
/// one zone of <see cref="FlattenLayout.ClearRadius"/> around the flattening decal's centre (the VAB landmark lies inside
/// it), every other pad as the game makes it (footprint + 50 m). Another mod's prefix for the same throw (such as
/// KSA-AndoyaSpaceport's, which returns false) may run or not: the postfix always runs last and always leaves six valid
/// entries. When the camera moves so that the six nearest change, a prefix on <c>GroundClutterRenderer.OnFrame</c>
/// uploads the zones again for the drawn and the colliding clutter and has both regenerated, as the game's own clutter
/// panel does after an edit. That only happens on a body with more than six pads, and then rarely: the pad that drops out
/// is the one farthest from the camera.
/// </para>
/// <para>
/// Installed once per process, before the game builds its renderers (StarMap's all-mods-loaded), and never removed:
/// the landmarks are XML and stay whether the system runs or not.
/// </para>
/// </summary>
internal static class ClutterZones
{
    private const int ZoneCount = ClutterCubeCellGrid.MAX_LAUNCH_PAD_EXCLUSION_ZONES;
    private const string HarmonyId = "MeowSci.OutOfOptions.LaunchComplex.Complex.ClutterZones";
    private const int FramesBetweenChecks = 30;
    private const double CameraMoveBeforeCheck = 20_000;

    private static readonly Dictionary<Celestial, BodyZones> Bodies = new(ReferenceEqualityComparer.Instance);
    private static Harmony? _harmony;
    private static Action<string> _log = _ => { };
    private static FlattenLayout? _flatten;
    private static bool _fillFailed;
    private static int _frame;

    /// <summary>Whether the fill is in place.</summary>
    internal static bool Installed => _harmony != null;

    /// <summary>Whether zones follow the camera; false when that patch could not be made or failed once.</summary>
    internal static bool Refreshing { get; private set; }

    /// <summary>How often the zones were uploaded again because the nearest six changed.</summary>
    internal static int Refreshes { get; private set; }

    /// <summary>The first failure of the fill or the refresh, or null.</summary>
    internal static string? Problem { get; private set; }

    /// <summary>
    /// Patches the fill (required: throws when it cannot) and the refresh (optional: logged). A second call only updates
    /// the site's zone.
    /// </summary>
    internal static void Install(FlattenLayout? flatten, Action<string> log)
    {
        _flatten = flatten;
        _log = log;
        Bodies.Clear();
        if (_harmony != null) return;

        int runtimeCount = Unsafe.SizeOf<GroundClutterGpuResources.ExclusionZoneArray>() / Unsafe.SizeOf<float4>();
        if (runtimeCount != ZoneCount)
            throw new InvalidOperationException($"the game has {runtimeCount} clutter exclusion zones, this build expects {ZoneCount}");
        var fill = AccessTools.Method(typeof(GroundClutterPlacementData), "PopulateLaunchPadExclusionZones")
            ?? throw new MissingMethodException("GroundClutterPlacementData.PopulateLaunchPadExclusionZones is gone");
        var harmony = new Harmony(HarmonyId);
        harmony.Patch(fill,
            prefix: new HarmonyMethod(typeof(ClutterZones), nameof(SkipGameFill)) { priority = Priority.First },
            postfix: new HarmonyMethod(typeof(ClutterZones), nameof(Fill)) { priority = Priority.Last });
        _harmony = harmony;

        try
        {
            var onFrame = AccessTools.Method(typeof(GroundClutterRenderer), nameof(GroundClutterRenderer.OnFrame))
                ?? throw new MissingMethodException("GroundClutterRenderer.OnFrame is gone");
            harmony.Patch(onFrame, prefix: new HarmonyMethod(typeof(ClutterZones), nameof(BeforeClutterFrame)));
            Refreshing = true;
        }
        catch (Exception ex)
        {
            Problem ??= "clutter zones do not follow the camera: " + ex.Message;
            log("launch-complex: " + Problem);
        }
    }

    /// <summary>The zones the game would get now for <paramref name="body"/>'s ecotypes: the names of the pads, their radii in metres.</summary>
    internal static IReadOnlyList<(string Pad, double Radius)> Describe(Celestial body)
    {
        var zones = For(body);
        var list = new List<(string, double)>(zones.ChosenCount);
        for (int k = 0; k < zones.ChosenCount; k++)
        {
            int i = zones.Chosen[k];
            list.Add((zones.Keys[i], zones.Zones[i].W * body.MeanRadius));
        }
        return list;
    }

    /// <summary>The pads of <paramref name="body"/> that compete for zones, in list order.</summary>
    internal static int CandidateCount(Celestial body) => For(body).Count;

    /// <summary>Matches a zone written into the game's data with a candidate pad, for the harness.</summary>
    internal static string? PadOf(Celestial body, float4 zone)
    {
        var zones = For(body);
        for (int i = 0; i < zones.Count; i++)
            if (zones.Zones[i].Equals(zone)) return zones.Keys[i];
        return null;
    }

    /// <summary>
    /// Chooses again for the main camera without uploading anything: for the harness while ground clutter is off, so the
    /// choice reads as it will be when clutter is switched on (the game then builds its data through the fill).
    /// </summary>
    internal static void ChooseForCamera(Celestial body)
    {
        if (Program.GetMainCamera() is { } camera)
            For(body).Choose(body.GetPositionCce(camera).Transform(body.GetCce2Ccf()));
    }

    private static bool SkipGameFill() => false;

    private static void Fill(ref GroundClutterGpuResources.ExclusionZoneArray zones, Celestial ____celestial)
    {
        int written = 0;
        try
        {
            var body = For(____celestial);
            for (; written < body.ChosenCount; written++)
                zones[written] = body.Zones[body.Chosen[written]];
        }
        catch (Exception ex)
        {
            if (!_fillFailed)
            {
                _fillFailed = true;
                Problem ??= "clutter zones failed: " + ex.Message;
                _log($"launch-complex: FAILED to fill the clutter exclusion zones of {____celestial?.Id}; zones after {written} stay empty: {ex}");
            }
        }
        for (; written < ZoneCount; written++)
            zones[written] = float4.Zero;
    }

    private static void BeforeClutterFrame(GroundClutterRenderer __instance)
    {
        if (!Refreshing || ++_frame < FramesBetweenChecks) return;
        _frame = 0;
        try
        {
            var camera = Program.GetMainCamera();
            if (camera == null) return;
            foreach (var celestial in __instance.CelestialsWithGroundClutter)
            {
                if (!Bodies.TryGetValue(celestial, out var body) || body.Count <= ZoneCount) continue;
                double3 cameraCcf = celestial.GetPositionCce(camera).Transform(celestial.GetCce2Ccf());
                if (body.HasReference && (cameraCcf - body.Reference).Length() < CameraMoveBeforeCheck) continue;
                if (!body.Choose(cameraCcf)) continue;
                Upload(__instance, celestial);
                Refreshes++;
                _log($"launch-complex: clutter zones of {celestial.Id} now {string.Join(", ", Describe(celestial))}");
            }
        }
        catch (Exception ex)
        {
            Refreshing = false;
            Problem ??= "clutter zones stopped following the camera: " + ex.Message;
            _log("launch-complex: " + Problem + " " + ex);
        }
    }

    // As the game's ground clutter panel does after an edit (GroundClutterRenderer.OnDrawUI): new ecotype data for the
    // drawn and the colliding clutter, then both regenerate with it.
    private static void Upload(GroundClutterRenderer clutter, Celestial celestial)
    {
        var drawn = clutter.PlanetEcotypeRenderData[celestial.Hash];
        var colliding = clutter.PlanetPhysicalData[celestial.Hash];
        var renderer = Program.GetRenderer();
        var pool = renderer.Allocator.CreateStagingPool(renderer.GraphicsAndCompute, 1);
        var commands = pool.NextCommandBuffer();
        commands.Begin();
        for (int i = 0; i < drawn.Length; i++) drawn[i].PopulateEcotypeDataBuffer(pool, commands);
        for (int i = 0; i < colliding.Length; i++) colliding[i].PopulateEcotypeDataBuffer(pool, commands);
        commands.End();
        pool.Dispose();
        for (int i = 0; i < drawn.Length; i++) drawn[i].RequestRegeneration();
        for (int i = 0; i < colliding.Length; i++) colliding[i].InvalidateGeneratedClutter();
    }

    private static BodyZones For(Celestial celestial)
    {
        if (Bodies.TryGetValue(celestial, out var body)) return body;
        body = new BodyZones(celestial, _flatten);
        double3? reference = null;
        try
        {
            if (Program.GetMainCamera() is { } camera)
                reference = celestial.GetPositionCce(camera).Transform(celestial.GetCce2Ccf());
        }
        catch (Exception)
        {
            // No camera while the game builds its renderers: our site, if the body has it, else list order.
        }
        body.Choose(reference ?? body.SiteCentre ?? double3.Zero, firstChoice: true, hasReference: reference != null);
        Bodies[celestial] = body;
        return body;
    }

    private sealed class BodyZones
    {
        public readonly string[] Keys;
        public readonly float4[] Zones;
        public readonly double3[] Centres;
        public readonly double[] Distances;
        public readonly int[] Chosen = new int[ZoneCount];
        public readonly int Count;
        public int ChosenCount;
        public double3 Reference;
        public bool HasReference;
        public readonly double3? SiteCentre;

        public BodyZones(Celestial celestial, FlattenLayout? flatten)
        {
            var keys = new List<string>();
            var zones = new List<float4>();
            var centres = new List<double3>();
            double radius = celestial.MeanRadius;
            if (celestial.BodyTemplate is { } template)
            {
                foreach (var location in template.Locations)
                {
                    if (location is not LandmarkReference { IsLaunchPad: true } pad) continue;
                    var staticObject = pad.GetStaticObject();
                    if (staticObject == null || staticObject.FootprintRadius <= 0) continue;
                    double3 direction;
                    double clear;
                    if (flatten != null && LaunchComplexSystem.IsOurs(pad.Key))
                    {
                        // One zone for the whole site, including the VAB and the rover launch site.
                        if (pad.Key != LaunchComplexSystem.PadLandmark) continue;
                        pad.GetAxesCcf(out double3 up, out double3 east, out double3 north);
                        direction = (up * radius + east * flatten.Centre.X + north * flatten.Centre.Y).Normalized();
                        clear = flatten.ClearRadius;
                        SiteCentre = direction * radius;
                    }
                    else
                    {
                        direction = pad.ForwardCcf;
                        clear = staticObject.FootprintRadius + LocationReference.CLUTTER_CLEARANCE_METERS;
                    }
                    keys.Add(pad.Key);
                    zones.Add(new float4(float3.Pack(direction), (float)(clear / radius)));
                    centres.Add(direction * radius);
                }
            }
            Keys = keys.ToArray();
            Zones = zones.ToArray();
            Centres = centres.ToArray();
            Distances = new double[Keys.Length];
            Count = Keys.Length;
        }

        /// <summary>Chooses the six nearest <paramref name="reference"/>; true when the choice changed.</summary>
        public bool Choose(double3 reference, bool firstChoice = false, bool hasReference = true)
        {
            Reference = reference;
            HasReference = hasReference;
            for (int i = 0; i < Count; i++)
                Distances[i] = reference.Equals(double3.Zero) ? i : (Centres[i] - reference).Length();
            Span<int> chosen = stackalloc int[ZoneCount];
            int count = ZoneChoice.Nearest(Distances, chosen);
            if (!firstChoice && ZoneChoice.Same(chosen[..count], Chosen.AsSpan(0, ChosenCount))) return false;
            chosen[..count].CopyTo(Chosen);
            ChosenCount = count;
            return true;
        }
    }
}
