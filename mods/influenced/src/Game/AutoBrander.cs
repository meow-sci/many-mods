using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.Numerics;
using KSA;
using MeowSci.Influenced.Core;
using MeowSci.ProjectedDecals;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Puts a brand on a whole vessel: measures it as a cylinder round its longest axis, asks
/// <see cref="AutoBrandPlanner"/> where logos go, then casts a ray at the hull for each one and sticks the
/// logo where it lands. Game thread only.
/// </summary>
internal static class AutoBrander
{
    /// <summary>Axial nudges tried when a ray finds no hull (a gap between stages, a thin truss).</summary>
    private static readonly double[] Nudges = [0, 0.04, -0.04, 0.09, -0.09, 0.15, -0.15];

    /// <summary>
    /// Replaces the vessel's auto-placed logos with a fresh random layout, preferring logos it did not wear last
    /// time; returns how many were placed.
    /// </summary>
    public static int Apply(BrandingLayer layer, BrandTarget target, Brand brand, BrandingLevel level, int seed,
        out string message)
    {
        if (Program.GetMainCamera() is not { } camera)
        {
            message = "No camera yet.";
            return 0;
        }
        var logos = brand.Logos.Where(l => l.Width > 0 && l.Height > 0).ToList();
        if (logos.Count == 0)
        {
            message = $"Brand '{brand.Name}' has no logos to apply.";
            return 0;
        }
        if (target.Parts is not { } parts || parts.Count == 0)
        {
            message = "There is no craft to brand.";
            return 0;
        }
        if (!VesselGeometry.TryMeasure(parts, out var axes))
        {
            message = $"Could not measure {target.Name}.";
            return 0;
        }

        if (level == BrandingLevel.Influencer)
            return ApplyInfluencer(layer, target, brand, logos, parts, axes, seed, out message);

        var shape = new VesselShape(axes.Length, axes.Radius, parts.Count);
        var recent = RecentLogos(layer, target, brand.Name, logos);
        var plan = AutoBrandPlanner.Plan(shape, logos.Select(l => new LogoInfo(l.Aspect, l.Orientation)).ToList(),
            level, seed, recent);

        var vehicleMatrix = target.MatrixAsmb2Ego(camera);
        if (!double4x4.Invert(vehicleMatrix, out var egoToVehicle))
        {
            message = $"Could not place logos on {target.Name}.";
            return 0;
        }
        // Azimuth 0 faces the camera: the camera sits at the ego origin.
        var toCamera = double3.Transform(double3.Zero, egoToVehicle) - axes.Centre;
        var phase = Math.Atan2(double3.Dot(toCamera, axes.CrossB), double3.Dot(toCamera, axes.CrossA));
        if (!double.IsFinite(phase))
            phase = 0;

        var fresh = new List<PlacedLogo>();
        foreach (var item in plan)
        {
            var logo = logos[item.LogoIndex];
            if (!TryHitHull(parts, in vehicleMatrix, axes, item, phase, out var hitPart, out var hitPosition,
                    out var hitNormal, out var hullRadius))
                continue;
            var (width, height, depth) = FitToHull(item, hullRadius);
            if (Math.Max(width, height) < MinLogoMetres)
                continue; // landed on a thin strut or antenna: too small to see

            var upAsmb = item.UprightToVessel ? VesselGeometry.VesselUp : axes.LongAxis;
            if (!VesselGeometry.TryDirectionInPart(in vehicleMatrix, hitPart, upAsmb, out var up))
                continue;
            var placedLogo = new PlacedLogo
            {
                Brand = brand.Name,
                LogoFile = logo.FileName,
                ImagePath = logo.Path,
                PartTemplateId = hitPart.Template.Id,
                Position = hitPosition,
                Normal = hitNormal,
                Up = up,
                RollDeg = item.RollDeg,
                FlipX = item.FlipX,
                FlipY = item.FlipY,
                Width = width,
                Height = height,
                Depth = depth,
                Auto = true,
            };
            if (!layer.TryAnchor(target, hitPart, placedLogo))
                continue;
            fresh.Add(placedLogo);
        }
        layer.ReplaceAuto(target, fresh);
        var placed = fresh.Count;
        message = $"{brand.Name}: {placed} logo(s) on {target.Name} ({Describe(level)}).";
        Console.WriteLine($"influenced: auto-brand {message} (planned {plan.Count}, "
                          + $"{axes.Length:0.0} m long, r {axes.Radius:0.00} m)");
        return placed;
    }

    /// <summary>
    /// Influencer: samples the hull (<see cref="HullSampler"/>) and lets <see cref="InfluencerPlanner"/> cover it, each
    /// logo laid exactly where its sample's ray met the hull.
    /// </summary>
    private static int ApplyInfluencer(BrandingLayer layer, BrandTarget target, Brand brand, List<BrandLogo> logos,
        PartTree parts, VesselAxes axes, int seed, out string message)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var scan = HullSampler.Scan(parts, axes, HullSampler.PlanViews, HullSampler.PlanRays);
        var scanMs = watch.Elapsed.TotalMilliseconds;
        var plan = InfluencerPlanner.Plan(scan.Samples, HullSampler.ToVec(axes.LongAxis),
            HullSampler.ToVec(VesselGeometry.VesselUp), axes.Length * 0.35,
            logos.Select(l => new LogoInfo(l.Aspect, l.Orientation)).ToList(), seed, out var coverage);

        var planMs = watch.Elapsed.TotalMilliseconds - scanMs;
        var fresh = new List<PlacedLogo>();
        var identity = double4x4.Identity;
        foreach (var patch in plan)
        {
            var part = scan.Parts[patch.SampleIndex];
            var (position, normal) = scan.Local[patch.SampleIndex];
            var upAsmb = patch.UprightToVessel ? VesselGeometry.VesselUp : axes.LongAxis;
            if (!VesselGeometry.TryDirectionInPart(in identity, part, upAsmb, out var up))
                continue;
            var logo = logos[patch.LogoIndex];
            var placedLogo = new PlacedLogo
            {
                Brand = brand.Name,
                LogoFile = logo.FileName,
                ImagePath = logo.Path,
                PartTemplateId = part.Template.Id,
                Position = position,
                Normal = normal,
                Up = up,
                RollDeg = patch.RollDeg,
                FlipX = patch.FlipX,
                FlipY = patch.FlipY,
                Width = patch.Width,
                Height = patch.Height,
                Depth = patch.Depth,
                Auto = true,
            };
            if (!layer.TryAnchor(target, part, placedLogo))
                continue;
            fresh.Add(placedLogo);
        }
        layer.ReplaceAuto(target, fresh);
        var placed = fresh.Count;
        message = $"{brand.Name}: {placed} logo(s) on {target.Name} ({Describe(BrandingLevel.Influencer)}).";
        LastTimings = $"scan {scanMs:0} ms ({scan.Rays} rays, {scan.Samples.Count} samples), plan {planMs:0} ms, "
                      + $"place {watch.Elapsed.TotalMilliseconds - scanMs - planMs:0} ms";
        Console.WriteLine($"influenced: auto-brand {message} (planned {plan.Count} to cover {coverage:P0} of "
                          + $"{scan.Samples.Count} hull samples, {scan.Rays} rays, {watch.Elapsed.TotalMilliseconds:0} ms)");
        return placed;
    }

    /// <summary>Where the last Influencer brand spent its time (for the agent command).</summary>
    public static string LastTimings { get; private set; } = "";

    public static string Describe(BrandingLevel level) => level switch
    {
        BrandingLevel.Tasteful => "tasteful",
        BrandingLevel.Tacky => "tacky",
        _ => "influencer",
    };

    /// <summary>
    /// Shrinks a planned logo to the hull it actually landed on. The plan sizes logos from the vessel's bounding box,
    /// whose girth side boosters, trusses and panels inflate far past the hull's: on such a vessel a logo would be
    /// several times the hull, which then shows only the middle of the image. Across the hull a logo may span
    /// <see cref="AcrossPerHullRadius"/> hull radii.
    /// </summary>
    internal static (double Width, double Height, double Depth) FitToHull(PlannedLogo item, double hullRadius)
    {
        var (width, height, depth) = (item.Width, item.Height, item.Depth);
        if (!(hullRadius > 0) || !double.IsFinite(hullRadius))
            return (width, height, depth);
        var across = Math.Min(width, height);
        var cap = AcrossPerHullRadius * hullRadius;
        if (across > cap)
        {
            var shrink = cap / across;
            width *= shrink;
            height *= shrink;
        }
        depth = Math.Clamp(Math.Min(depth, 0.5 * Math.Max(width, height)), 0.3, Math.Max(0.3, hullRadius * 1.5));
        return (width, height, depth);
    }

    private const double AcrossPerHullRadius = 1.4;
    private const double MinLogoMetres = 0.2;

    /// <summary>
    /// Casts from outside the hull towards the long axis at the planned spot, nudging along the axis on a miss.
    /// <paramref name="hullRadius"/> is how far from the axis the hull was met.
    /// </summary>
    private static bool TryHitHull(PartTree parts, in double4x4 vehicleMatrix, VesselAxes axes,
        PlannedLogo item, double phase, out Part hitPart, out double3 hitPosition, out double3 hitNormal,
        out double hullRadius)
    {
        hitPart = null!;
        hitPosition = hitNormal = default;
        hullRadius = 0;
        var angle = phase + item.AzimuthDeg * Math.PI / 180.0;
        var radial = axes.CrossA * Math.Cos(angle) + axes.CrossB * Math.Sin(angle);
        var standOff = axes.Radius * 3.0 + 10.0;
        foreach (var nudge in Nudges)
        {
            var axial = Math.Clamp(item.AxialFraction + nudge, -0.49, 0.49);
            var targetAsmb = axes.Centre + axes.LongAxis * (axial * axes.Length);
            var originEgo = VesselGeometry.ToEgo(in vehicleMatrix, targetAsmb + radial * standOff);
            var targetEgo = VesselGeometry.ToEgo(in vehicleMatrix, targetAsmb);
            var direction = targetEgo - originEgo;
            var length = direction.Length();
            if (!double.IsFinite(length) || length <= 0)
                return false;
            if (PartRaycast.TryHitParts(parts.Parts, in vehicleMatrix, new Ray(originEgo, direction),
                    length + axes.Radius, out hitPart, out hitPosition, out hitNormal, out var distance))
            {
                // Ray normalises its direction, so the hit distance is in metres from the stand-off point.
                hullRadius = Math.Max(0.05, length - distance);
                return true;
            }
        }
        return false;
    }

    /// <summary>Indices into <paramref name="logos"/> of the brand's logos the vessel wears from its last auto-brand.</summary>
    private static HashSet<int> RecentLogos(BrandingLayer layer, BrandTarget target, string brandName, List<BrandLogo> logos)
    {
        var on = new List<PlacedLogo>();
        layer.LogosOn(target, on);
        var worn = on
            .Where(l => l.Auto && l.Brand == brandName)
            .Select(l => l.LogoFile)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var recent = new HashSet<int>();
        for (var i = 0; i < logos.Count; i++)
            if (worn.Contains(logos[i].FileName))
                recent.Add(i);
        return recent;
    }
}

/// <summary>
/// Launch detection: the launch menu's create-vehicle event and the editor's launch both raise
/// <see cref="Launched"/> with the new vessel. Decoupling also creates vessels but is neither.
/// </summary>
internal static class LaunchHooks
{
    public static event Action<Vehicle>? Launched;

    /// <summary>The launch menu is creating a vessel from a part tree (raised before <see cref="Launched"/>): id, root part.</summary>
    public static event Action<string, Part?>? CreatingVehicle;

    /// <summary>The vehicle editor closed (after its <c>Dispose</c>, before <see cref="Launched"/>).</summary>
    public static event Action<VehicleEditor>? EditorClosed;

    private static System.Reflection.MethodInfo? _menuTarget, _menuPostfix, _editorTarget, _editorPrefix, _editorPostfix;

    public static void Apply(HarmonyLib.Harmony harmony)
    {
        _menuTarget = HarmonyLib.AccessTools.Method(typeof(InputEvents.CreateVehicleData), nameof(InputEvents.CreateVehicleData.Apply));
        _menuPostfix = HarmonyLib.AccessTools.Method(typeof(LaunchHooks), nameof(AfterCreateVehicle));
        if (_menuTarget != null)
            harmony.Patch(_menuTarget, postfix: new HarmonyLib.HarmonyMethod(_menuPostfix));
        else
            Console.WriteLine("influenced: InputEvents.CreateVehicleData.Apply not found; launch-menu launches are not auto-branded");

        _editorTarget = HarmonyLib.AccessTools.Method(typeof(VehicleEditor), nameof(VehicleEditor.Dispose));
        _editorPrefix = HarmonyLib.AccessTools.Method(typeof(LaunchHooks), nameof(BeforeEditorExit));
        _editorPostfix = HarmonyLib.AccessTools.Method(typeof(LaunchHooks), nameof(AfterEditorExit));
        if (_editorTarget != null)
            harmony.Patch(_editorTarget, prefix: new HarmonyLib.HarmonyMethod(_editorPrefix),
                postfix: new HarmonyLib.HarmonyMethod(_editorPostfix));
        else
            Console.WriteLine("influenced: VehicleEditor.Dispose not found; editor launches are not auto-branded");
    }

    public static void Remove(HarmonyLib.Harmony harmony)
    {
        if (_menuTarget != null) harmony.Unpatch(_menuTarget, _menuPostfix);
        if (_editorTarget != null)
        {
            harmony.Unpatch(_editorTarget, _editorPrefix);
            harmony.Unpatch(_editorTarget, _editorPostfix);
        }
    }

    // The launch menu path: the event creates the vehicle and makes it the controlled one.
    private static void AfterCreateVehicle(ref InputEvents.CreateVehicleData __instance)
    {
        if (__instance.Template != null)
            return;
        try { CreatingVehicle?.Invoke(__instance.Id, __instance.Root); }
        catch (Exception ex) { Console.WriteLine($"influenced: launch design handler: {ex.Message}"); }
        Raise(Universe.CurrentSystem?.Get(__instance.Id) as Vehicle);
    }

    // The editor's Launch: Dispose creates ExistingVehicle when LaunchNewVehicle is set and there was none.
    private static void BeforeEditorExit(VehicleEditor __instance, out bool __state)
        => __state = __instance.ExistingVehicle == null && __instance.LaunchNewVehicle;

    private static void AfterEditorExit(VehicleEditor __instance, bool __state)
    {
        try { EditorClosed?.Invoke(__instance); }
        catch (Exception ex) { Console.WriteLine($"influenced: editor close handler: {ex.Message}"); }
        if (__state)
            Raise(__instance.ExistingVehicle);
    }

    private static void Raise(Vehicle? vehicle)
    {
        if (vehicle == null)
            return;
        try { Launched?.Invoke(vehicle); }
        catch (Exception ex) { Console.WriteLine($"influenced: launch handler: {ex.Message}"); }
    }
}
