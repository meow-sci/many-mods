using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MeowSci.Influenced.Core;

namespace MeowSci.Influenced.Tests;

internal static class Program
{
    private static readonly (string Name, Action Run)[] Checks =
    [
        ("aspect ratios classify as horizontal, vertical or square", Classify),
        ("a chosen orientation overrides the image's shape", ChosenOverrides),
        ("PNG sizes are read from the IHDR header and junk is rejected", PngHeader),
        ("GIF sizes are read from the screen descriptor; brands hold PNG and GIF only", GifHeader),
        ("Animation atlases fit their limit, keep 4-px-aligned cells and never overlap frames", AtlasLayout),
        ("GIF delays normalise like browsers and frames are found by time, looping", AtlasTiming),
        ("tasteful: one logo on a small vessel, two on a large one", TastefulCounts),
        ("tacky puts on more than tasteful and cycles every logo", TackyCounts),
        ("influencer covers a rocket's core and side boosters, angled, mirrored, never past its ends", InfluencerCoversBoosters),
        ("a logo box covers what the decal shader paints", BoxCoverage),
        ("plans repeat for a seed and differ across seeds", PlansAreDeterministic),
        ("re-branding picks logos the vessel did not wear last time", RebrandPicksFreshLogos),
        ("horizontal logos run along the long axis, vertical stand along it, square stays upright", OrientationRules),
        ("every planned logo fits the vessel and is finite", PlansAreFinite),
        ("no logos or a degenerate vessel plans nothing", EmptyPlans),
        ("A/D turn by 15 degrees and wrap, W/S flip, Q/E resize within limits", PoseKeys),
        ("pose dimensions follow the image's aspect", PoseDimensions),
        ("settings round-trip, read old level names, sanitise bad values and survive a corrupt file", SettingsRoundTrip),
        ("brands are created, listed with logo sizes, renamed and trashed", BrandStoreLifecycle),
        ("brand names that would escape the folder are refused", BrandNameValidation),
        ("a logo's chosen orientation is remembered across refreshes", OrientationPersists),
        ("built-in brands install once and stay deleted, renamed or edited", BuiltInBrandsInstallOnce),
    ];

    private static int Main()
    {
        var failed = 0;
        foreach (var (name, run) in Checks)
        {
            try
            {
                run();
                Console.WriteLine($"PASS {name}");
            }
            catch (Exception ex)
            {
                failed++;
                Console.WriteLine($"FAIL {name}: {ex.Message}");
            }
        }
        Console.WriteLine(failed == 0 ? $"All {Checks.Length} checks passed." : $"{failed} of {Checks.Length} checks failed.");
        return failed == 0 ? 0 : 1;
    }

    private static readonly LogoInfo Wide = new(4.0, LogoOrientation.Horizontal);
    private static readonly LogoInfo Tall = new(0.25, LogoOrientation.Vertical);
    private static readonly LogoInfo Square = new(1.0, LogoOrientation.Square);
    private static readonly VesselShape Small = new(6.0, 1.2, 5);
    private static readonly VesselShape Large = new(40.0, 2.5, 60);

    private static void Classify()
    {
        Equal(LogoOrientation.Horizontal, LogoShape.Classify(512, 128), "512x128");
        Equal(LogoOrientation.Vertical, LogoShape.Classify(128, 512), "128x512");
        Equal(LogoOrientation.Square, LogoShape.Classify(256, 256), "256x256");
        Equal(LogoOrientation.Square, LogoShape.Classify(300, 260), "a little wide is still square");
        Equal(LogoOrientation.Square, LogoShape.Classify(0, 0), "no size");
    }

    private static void ChosenOverrides()
    {
        Equal(LogoOrientation.Vertical, LogoShape.Resolve(LogoOrientation.Vertical, 512, 128), "chosen vertical");
        Equal(LogoOrientation.Horizontal, LogoShape.Resolve(LogoOrientation.Auto, 512, 128), "auto");
    }

    private static void PngHeader()
    {
        var header = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }
            .CopyTo(header, 0);
        header[18] = 0x02; header[19] = 0x00; // width 512
        header[22] = 0x00; header[23] = 0x80; // height 128
        True(LogoShape.TryReadPngSize(header, out var w, out var h), "valid header");
        Equal(512, w, "width");
        Equal(128, h, "height");
        var junk = (byte[])header.Clone();
        junk[1] = (byte)'X';
        True(!LogoShape.TryReadPngSize(junk, out _, out _), "bad signature rejected");
        True(!LogoShape.TryReadPngSize(header.AsSpan(0, 20), out _, out _), "short header rejected");
    }

    private static void GifHeader()
    {
        var header = new byte[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a', 0x40, 0x01, 0xC8, 0x00, 0, 0 };
        True(LogoShape.TryReadGifSize(header, out var w, out var h), "valid GIF89a");
        Equal(320, w, "width");
        Equal(200, h, "height");
        header[4] = (byte)'7';
        True(LogoShape.TryReadGifSize(header, out _, out _), "GIF87a too");
        True(!LogoShape.TryReadGifSize(header.AsSpan(0, 8), out _, out _), "short header rejected");
        header[0] = (byte)'X';
        True(!LogoShape.TryReadGifSize(header, out _, out _), "bad signature rejected");
        True(LogoShape.IsImageFile("cat.GIF") && LogoShape.IsImageFile("logo.png"), "png and gif");
        True(!LogoShape.IsImageFile("notes.txt") && !LogoShape.IsImageFile("brand.json"), "others ignored");
    }

    private static void AtlasLayout()
    {
        var single = MeowSci.ProjectedDecals.DecalAtlas.Layout(640, 480, 1, 4096);
        True(!single.IsAnimated && single.Width == 640 && single.Height == 480 && single.FrameGutter == 0, "a still image is itself");
        Equal((0f, 0f, 1f, 1f), single.FrameRect(0), "whole image");
        var shrunk = MeowSci.ProjectedDecals.DecalAtlas.Layout(8000, 2000, 1, 4096);
        Equal(4096, shrunk.Width, "still image shrinks to the limit");
        Equal(1024, shrunk.Height, "keeping its shape");

        foreach (var (w, h, frames, max) in new[] { (100, 100, 24, 8192), (500, 120, 37, 2048), (1920, 1080, 90, 8192), (33, 17, 5, 512) })
        {
            var atlas = MeowSci.ProjectedDecals.DecalAtlas.Layout(w, h, frames, max);
            var what = $"{frames} x {w}x{h} in {max}";
            True(atlas.Width <= max && atlas.Height <= max, $"{what}: fits");
            True(atlas.CellWidth % 4 == 0 && atlas.CellHeight % 4 == 0, $"{what}: cells 4-px aligned");
            True(atlas.Columns * atlas.Rows >= frames, $"{what}: room for every frame");
            True(atlas.FrameWidth + 2 * atlas.FrameGutter <= atlas.CellWidth
                 && atlas.FrameHeight + 2 * atlas.FrameGutter <= atlas.CellHeight, $"{what}: gutter inside the cell");
            True(Math.Abs((double)atlas.FrameWidth / atlas.FrameHeight - (double)w / h) < 0.1 * w / h + 0.05, $"{what}: shape kept");
            var ratio = (double)atlas.Width / atlas.Height;
            True(ratio < 4 && ratio > 0.25, $"{what}: near square ({atlas.Width} x {atlas.Height})");
            var (u0, v0, uw, vh) = atlas.FrameRect(0);
            var (u1, v1, _, _) = atlas.FrameRect(frames - 1);
            True(u0 > 0 && v0 > 0 && u0 + uw < 1 && v0 + vh < 1, $"{what}: first frame inside its gutter");
            True(u1 + uw <= 1 && v1 + vh <= 1, $"{what}: last frame inside the atlas");
            if (frames > 1)
            {
                var (ua, va, _, _) = atlas.FrameRect(1);
                True(ua >= u0 + uw || va >= v0 + vh, $"{what}: frames do not overlap");
            }
        }
    }

    private static void AtlasTiming()
    {
        Equal(100, MeowSci.ProjectedDecals.DecalAtlas.NormalizeDelayMs(0), "missing delay");
        Equal(100, MeowSci.ProjectedDecals.DecalAtlas.NormalizeDelayMs(10), "10 ms plays at 100");
        Equal(20, MeowSci.ProjectedDecals.DecalAtlas.NormalizeDelayMs(20), "20 ms kept");
        var atlas = MeowSci.ProjectedDecals.DecalAtlas.Layout(16, 16, 3, 1024, new[] { 50, 0, 150 });
        Equal(300, atlas.LoopMs, "loop length");
        Equal(0, atlas.FrameAt(0), "start");
        Equal(0, atlas.FrameAt(49.9), "first frame's end");
        Equal(1, atlas.FrameAt(50), "second frame");
        Equal(2, atlas.FrameAt(299), "last frame");
        Equal(0, atlas.FrameAt(300), "loops");
        Equal(1, atlas.FrameAt(3 * 300 + 120), "many loops");
        Equal(2, atlas.FrameAt(-1), "negative time counts back from the loop end");
        Equal(0, atlas.FrameAt(double.NaN), "no time");
        Equal(0, MeowSci.ProjectedDecals.DecalAtlas.Layout(16, 16, 1, 64).FrameAt(1234), "a still image");
        var before = GC.GetAllocatedBytesForCurrentThread();
        var sum = 0;
        for (var i = 0; i < 1000; i++)
            sum += atlas.FrameAt(i * 7.3);
        Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before, $"frame lookup allocates nothing ({sum})");
    }

    private static void TastefulCounts()
    {
        True(!AutoBrandPlanner.IsLarge(Small), "small vessel is small");
        True(AutoBrandPlanner.IsLarge(Large), "large vessel is large");
        Equal(1, AutoBrandPlanner.Plan(Small, [Wide, Square], BrandingLevel.Tasteful, 1).Count, "small");
        var two = AutoBrandPlanner.Plan(Large, [Wide, Square], BrandingLevel.Tasteful, 1);
        Equal(2, two.Count, "large");
        Near(180.0, Math.Abs(two[1].AzimuthDeg - two[0].AzimuthDeg), 1e-9, "on opposite sides");
    }

    private static void TackyCounts()
    {
        foreach (var vessel in new[] { Small, Large })
        {
            var tasteful = AutoBrandPlanner.Plan(vessel, [Wide, Tall, Square], BrandingLevel.Tasteful, 3).Count;
            var plan = AutoBrandPlanner.Plan(vessel, [Wide, Tall, Square], BrandingLevel.Tacky, 3);
            True(plan.Count > tasteful, $"{plan.Count} > {tasteful}");
            Equal(3, plan.Select(p => p.LogoIndex).Distinct().Count(), "every logo used");
        }
    }

    /// <summary>
    /// A rocket's hull as the game's sampler would see it: a 16 m core of radius 1.5 along +X and two 12 m boosters of
    /// radius 0.9 beside it, sampled every 10 degrees round and every 0.3 m along. Body radius and centrality as a view
    /// from the sample's own side would give them.
    /// </summary>
    private static List<HullSample> Rocket(out int coreCount)
    {
        var samples = new List<HullSample>();
        void Cylinder(double y, double radius, double length)
        {
            for (var a = 0; a < 36; a++)
            {
                var angle = a * Math.PI / 18.0;
                var normal = new Vec3(0, Math.Cos(angle), Math.Sin(angle));
                for (var x = -length / 2 + 0.15; x < length / 2; x += 0.3)
                    samples.Add(new HullSample(new Vec3(x, y, 0) + normal * radius, normal, radius, 0.3));
            }
        }
        Cylinder(0, 1.5, 16);
        coreCount = samples.Count;
        Cylinder(3.2, 0.9, 12);
        Cylinder(-3.2, 0.9, 12);
        return samples;
    }

    private static readonly Vec3 AxisX = new(1, 0, 0);

    private static void InfluencerCoversBoosters()
    {
        var hull = Rocket(out var core);
        var plan = InfluencerPlanner.Plan(hull, AxisX, AxisX, 16 * 0.35, [Wide, Tall, Square], 9, out var planned);
        True(plan.Count >= InfluencerPlanner.MinLogos && plan.Count <= InfluencerPlanner.MaxLogos, $"count {plan.Count}");
        var boxes = plan.Select(p => InfluencerPlanner.Box(hull[p.SampleIndex], p, AxisX, AxisX)).ToList();
        var all = HullCoverage.Fraction(hull, boxes);
        var boosters = HullCoverage.Fraction(hull.Skip(core).ToList(), boxes);
        True(all >= 0.95, $"whole hull covered ({all:P0})");
        True(boosters >= 0.95, $"boosters covered ({boosters:P0})");
        True(planned >= 0.9, $"the planner's own solid count ({planned:P0})");
        var onBooster = plan.Where(p => p.SampleIndex >= core).ToList();
        True(onBooster.Count >= plan.Count / 4, $"{onBooster.Count} of {plan.Count} logos on the boosters");
        True(onBooster.Average(p => Math.Min(p.Width, p.Height)) < plan.Where(p => p.SampleIndex < core)
            .Average(p => Math.Min(p.Width, p.Height)), "booster logos sized to the thinner boosters");
        True(plan.Any(p => p.FlipX || p.FlipY), "some mirrored");
        True(plan.Select(p => Math.Round(p.RollDeg)).Distinct().Count() > plan.Count / 2, "angled every which way");
        foreach (var p in plan)
        {
            var box = InfluencerPlanner.Box(hull[p.SampleIndex], p, AxisX, AxisX);
            var reach = HullCoverage.HalfExtent(box, AxisX);
            True(box.Centre.X - reach >= -8.0 - 1e-6 && box.Centre.X + reach <= 8.0 + 1e-6, "no box past the hull's ends");
            True(double.IsFinite(p.Width) && p.Width > 0 && double.IsFinite(p.Height) && p.Height > 0
                 && double.IsFinite(p.Depth) && p.Depth > 0 && double.IsFinite(p.RollDeg), "finite");
        }
    }

    private static void BoxCoverage()
    {
        var up = new Vec3(0, 0, 1);
        var box = new LogoBox(new Vec3(0, 0, 0), up, new Vec3(1, 0, 0), 0, 2, 1, 1);
        True(HullCoverage.Covers(box, new HullSample(new Vec3(0.4, 0.9, 0.2), up, 1, 0)), "inside, facing");
        True(!HullCoverage.Covers(box, new HullSample(new Vec3(0, 1.1, 0), up, 1, 0)), "past the width");
        True(!HullCoverage.Covers(box, new HullSample(new Vec3(0.6, 0, 0), up, 1, 0)), "past the height (top along +X)");
        True(!HullCoverage.Covers(box, new HullSample(new Vec3(0, 0, 0.6), up, 1, 0)), "past the depth");
        True(!HullCoverage.Covers(box, new HullSample(new Vec3(0, 0, 0), new Vec3(0, 1, 0), 1, 0)), "hull turned away");
        True(!HullCoverage.Covers(box, new HullSample(new Vec3(0, 0.9, 0), up, 1, 0), 0.8, 0.4), "outside the solid middle");
        var turned = box with { RollDeg = 90 };
        True(HullCoverage.Covers(turned, new HullSample(new Vec3(0.9, 0, 0), up, 1, 0)), "a quarter turn swaps the sides");
        Near(1.0, HullCoverage.HalfExtent(turned, new Vec3(1, 0, 0)), 1e-9, "reach along the axis");
    }

    private static void PlansAreDeterministic()
    {
        var a = AutoBrandPlanner.Plan(Large, [Wide, Tall, Square], BrandingLevel.Tacky, 42);
        var b = AutoBrandPlanner.Plan(Large, [Wide, Tall, Square], BrandingLevel.Tacky, 42);
        var c = AutoBrandPlanner.Plan(Large, [Wide, Tall, Square], BrandingLevel.Tacky, 43);
        True(a.SequenceEqual(b), "same seed, same plan");
        True(!a.SequenceEqual(c), "another seed, another plan");
        var hull = Rocket(out _);
        var x = InfluencerPlanner.Plan(hull, AxisX, AxisX, 5, [Wide, Tall, Square], 42, out _);
        var y = InfluencerPlanner.Plan(hull, AxisX, AxisX, 5, [Wide, Tall, Square], 42, out _);
        var z = InfluencerPlanner.Plan(hull, AxisX, AxisX, 5, [Wide, Tall, Square], 43, out _);
        True(x.SequenceEqual(y), "influencer: same seed, same plan");
        True(!x.SequenceEqual(z), "influencer: another seed, another plan");
    }

    private static void RebrandPicksFreshLogos()
    {
        LogoInfo[] three = [Wide, Tall, Square];
        LogoInfo[] wides = [Wide, Wide, Wide];
        var picked = new HashSet<int>();
        for (var seed = 0; seed < 40; seed++)
        {
            var tasteful = AutoBrandPlanner.Plan(Large, three, BrandingLevel.Tasteful, seed, [0]);
            True(tasteful.All(p => p.LogoIndex != 0), $"tasteful avoids last time's logo (seed {seed})");
            Equal(1, tasteful.Select(p => p.LogoIndex).Distinct().Count(), "one logo, both sides");
            Equal(1, tasteful[0].LogoIndex, "the best-fitting fresh logo (tall beats square)");
            Equal(0, AutoBrandPlanner.Plan(Large, three, BrandingLevel.Tasteful, seed, [1]).First().LogoIndex,
                "wide is back once it was not the last one");
            picked.Add(AutoBrandPlanner.Plan(Small, wides, BrandingLevel.Tasteful, seed).First().LogoIndex);

            var tacky = AutoBrandPlanner.Plan(Small, three, BrandingLevel.Tacky, seed, [0, 2]);
            Equal(1, tacky.First().LogoIndex, "tacky leads with a fresh logo");
            Equal(3, tacky.Select(p => p.LogoIndex).Distinct().Count(), "and still uses them all");
        }
        Equal(3, picked.Count, "equally good logos take turns at random");
        Equal(1, AutoBrandPlanner.Plan(Small, [Wide], BrandingLevel.Tasteful, 5, [0]).Count, "a one-logo brand repeats it");
    }

    private static void OrientationRules()
    {
        // The planner lays width along the decal's own X; a roll of 90 turns X onto the vessel's long axis.
        var wide = AutoBrandPlanner.Plan(Small, [Wide], BrandingLevel.Tasteful, 1)[0];
        Near(90.0, Wrap(wide.RollDeg), 1e-9, "horizontal turned onto the long axis");
        True(wide.Width > wide.Height, "horizontal is wider than tall");
        True(!wide.UprightToVessel, "horizontal follows the long axis");

        var tall = AutoBrandPlanner.Plan(Small, [Tall], BrandingLevel.Tasteful, 1)[0];
        Near(0.0, Wrap(tall.RollDeg), 1e-9, "vertical stands along the long axis");
        True(tall.Height > tall.Width, "vertical is taller than wide");

        var square = AutoBrandPlanner.Plan(Small, [Square], BrandingLevel.Tasteful, 1)[0];
        True(square.UprightToVessel, "square takes the vessel's up");
        Near(0.0, Wrap(square.RollDeg), 1e-9, "square is not turned");

        Equal(0, AutoBrandPlanner.BestFit([Wide, Square]), "a slender vessel prefers the horizontal logo");
    }

    private static void PlansAreFinite()
    {
        foreach (var level in Enum.GetValues<BrandingLevel>())
        foreach (var vessel in new[] { Small, Large, new VesselShape(1.0, 0.3, 1), new VesselShape(120.0, 6.0, 300) })
        foreach (var p in AutoBrandPlanner.Plan(vessel, [Wide, Tall, Square], level, 5))
        {
            True(double.IsFinite(p.Width) && p.Width > 0 && double.IsFinite(p.Height) && p.Height > 0, "size");
            True(double.IsFinite(p.Depth) && p.Depth > 0, "depth");
            True(p.AxialFraction >= -0.5 && p.AxialFraction <= 0.5, $"axial {p.AxialFraction} on the hull");
            True(double.IsFinite(p.RollDeg) && double.IsFinite(p.AzimuthDeg), "angles");
            True(Math.Max(p.Width, p.Height) <= Math.Max(vessel.Length * 0.35, vessel.Radius * 1.2) * 1.0001,
                    $"{level} logo {p.Width:F2}x{p.Height:F2} fits a {vessel.Length}x{vessel.Radius} vessel");
        }
    }

    private static void EmptyPlans()
    {
        Equal(0, AutoBrandPlanner.Plan(Large, [], BrandingLevel.Tacky, 1).Count, "no logos");
        Equal(0, AutoBrandPlanner.Plan(Large, [Wide], BrandingLevel.Influencer, 1).Count, "influencer is the hull planner's");
        Equal(0, InfluencerPlanner.Plan(Rocket(out _), AxisX, AxisX, 5, [], 1, out _).Count, "influencer, no logos");
        Equal(0, InfluencerPlanner.Plan([], AxisX, AxisX, 5, [Wide], 1, out _).Count, "influencer, no hull");
        Equal(0, AutoBrandPlanner.Plan(new VesselShape(0, 1, 1), [Wide], BrandingLevel.Tasteful, 1).Count, "no length");
        Equal(0, AutoBrandPlanner.Plan(new VesselShape(double.NaN, 1, 1), [Wide], BrandingLevel.Tasteful, 1).Count, "NaN");
    }

    private static void PoseKeys()
    {
        var pose = new PlacementPose(2.0);
        pose.Apply(PlacementKey.RotateLeft);
        Near(15.0, pose.RollDeg, 1e-9, "A turns 15");
        pose.Apply(PlacementKey.RotateRight);
        pose.Apply(PlacementKey.RotateRight);
        Near(345.0, pose.RollDeg, 1e-9, "D wraps below zero");
        for (var i = 0; i < 24; i++)
            pose.Apply(PlacementKey.RotateLeft);
        Near(345.0, pose.RollDeg, 1e-9, "a full turn comes back");
        pose.Apply(PlacementKey.FlipVertical);
        pose.Apply(PlacementKey.FlipHorizontal);
        True(pose.FlipX && pose.FlipY, "W and S flip");
        pose.Apply(PlacementKey.FlipHorizontal);
        True(!pose.FlipX, "S again unflips");
        pose.Apply(PlacementKey.Grow);
        Near(2.3, pose.Size, 1e-9, "E grows");
        for (var i = 0; i < 200; i++)
            pose.Apply(PlacementKey.Shrink);
        Near(PlacementPose.MinSize, pose.Size, 1e-12, "Q stops at the minimum");
        True(pose.WrapAroundHull, "wraps round the hull by default");
        pose.Apply(PlacementKey.ToggleWrap);
        True(!pose.WrapAroundHull, "R projects flat");
        pose.Reset(3.0);
        True(pose.RollDeg == 0 && !pose.FlipX && !pose.FlipY && pose.Size == 3.0 && pose.WrapAroundHull, "reset");
        pose.Set(30, false, false, 2.0, wrapAroundHull: false);
        True(!pose.WrapAroundHull, "placing a flat logo again starts flat");
    }

    private static void PoseDimensions()
    {
        var pose = new PlacementPose(2.0);
        Equal((2.0, 0.5), pose.Dimensions(4.0), "wide");
        Equal((0.5, 2.0), pose.Dimensions(0.25), "tall");
        Equal((2.0, 2.0), pose.Dimensions(double.NaN), "unknown aspect is square");
    }

    private static void SettingsRoundTrip()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "settings.json");
        var missing = InfluencedSettings.Load(path, out var error);
        True(error == null && !missing.AutoApplyEnabled && missing.AutoApplyLevel == BrandingLevel.Tasteful
             && missing.InstalledBuiltInBrands.Count == 0, "defaults");

        var settings = new InfluencedSettings
        {
            CurrentBrand = "Meow Cola", AutoApplyEnabled = true, AutoApplyLevel = BrandingLevel.Influencer,
            PlaceSizeMetres = 3.5, PreviewAlpha = 0.4, StayInPlaceMode = true, ThumbnailScale = 9.5,
            InstalledBuiltInBrands = ["RocketWerkz"],
        };
        settings.Save(path);
        True(File.ReadAllText(path).Contains("\"Influencer\""), "level saved by name");
        var loaded = InfluencedSettings.Load(path, out error);
        True(error == null, "loads");
        True(loaded.CurrentBrand == "Meow Cola" && loaded.AutoApplyEnabled && loaded.AutoApplyLevel == BrandingLevel.Influencer
             && loaded.PlaceSizeMetres == 3.5 && loaded.PreviewAlpha == 0.4 && loaded.StayInPlaceMode
             && loaded.ThumbnailScale == 9.5 && loaded.InstalledBuiltInBrands.SequenceEqual(["RocketWerkz"]), "round trip");

        var bad = new InfluencedSettings { PlaceSizeMetres = double.NaN, PreviewAlpha = 7, CurrentBrand = null!, ThumbnailScale = 99, InstalledBuiltInBrands = null! };
        bad.Sanitize();
        True(double.IsFinite(bad.PlaceSizeMetres) && bad.PlaceSizeMetres > 0, "size sanitised");
        True(bad.PreviewAlpha is >= 0 and <= 1, "alpha sanitised");
        True(bad.CurrentBrand != null && bad.InstalledBuiltInBrands != null, "brand and installed list sanitised");
        True(bad.ThumbnailScale == InfluencedSettings.MaxThumbnailScale, "thumb size clamped");

        File.WriteAllText(path, "{ \"AutoApplyLevel\": \"Gaudy\" }");
        True(InfluencedSettings.Load(path, out error).AutoApplyLevel == BrandingLevel.Tasteful && error == null,
            "an unknown level reads as Tasteful");
        settings.AutoApplyLevel = BrandingLevel.Tacky;
        settings.Save(path);
        True(File.ReadAllText(path).Contains("\"Tacky\""), "Tacky saved by name");

        File.WriteAllText(path, "{ not json");
        var corrupt = InfluencedSettings.Load(path, out error);
        True(error != null && !corrupt.AutoApplyEnabled, "corrupt file gives defaults and an error");
    }

    private static void BrandStoreLifecycle()
    {
        using var dir = new TempDir();
        var store = new BrandStore(dir.Path);
        store.Refresh();
        Equal(0, store.Brands.Count, "empty");
        Equal("Meow Cola", store.Create("  Meow Cola ", out var error), $"create ({error})");
        True(store.Create("meow cola", out error) == null && error != null, "duplicate refused, any case");

        var brand = store.Find("MEOW COLA")!;
        WritePng(Path.Combine(brand.Directory, "banner.png"), 512, 128);
        WritePng(Path.Combine(brand.Directory, "badge.png"), 200, 200);
        File.WriteAllText(Path.Combine(brand.Directory, "notes.txt"), "not a logo");
        store.Refresh();
        brand = store.Find("Meow Cola")!;
        Equal(2, brand.Logos.Count, "two PNGs listed");
        var banner = brand.Logos.Single(l => l.FileName == "banner.png");
        True(banner.Width == 512 && banner.Height == 128 && banner.Orientation == LogoOrientation.Horizontal, "banner size and shape");

        Equal("Purr Mart", store.Rename(brand, "Purr Mart", out error), $"rename ({error})");
        True(store.Find("Meow Cola") == null && store.Find("Purr Mart")!.Logos.Count == 2, "logos follow the rename");
        Equal("purr mart", store.Rename(store.Find("Purr Mart")!, "purr mart", out error), $"case-only rename ({error})");
        True(store.Find("purr mart")!.Name == "purr mart", "case-only rename took");

        var renamed = store.Find("purr mart")!;
        True(store.DeleteLogo(renamed.Logos.Single(l => l.FileName == "badge.png"), out error), $"delete logo ({error})");
        Equal(1, store.Find("purr mart")!.Logos.Count, "one logo left");
        True(store.Delete(store.Find("purr mart")!, out error), $"delete brand ({error})");
        Equal(0, store.Brands.Count, "no brands left");
        True(Directory.Exists(Path.Combine(dir.Path, ".trash")), "deletions go to the trash");
        True(Directory.EnumerateFiles(Path.Combine(dir.Path, ".trash"), "*.png", SearchOption.AllDirectories).Count() == 2,
            "both logos recoverable");
    }

    private static void BrandNameValidation()
    {
        foreach (var bad in new[] { "", "   ", ".hidden", "a/b", "..\\up", "x:y", "what?", new string('a', 65) })
            True(BrandStore.ValidateName(bad, out var error) == null && error != null, $"'{bad}' refused");
        Equal("Ok Brand", BrandStore.ValidateName(" Ok Brand ", out _), "trimmed");
    }

    private static void OrientationPersists()
    {
        using var dir = new TempDir();
        var store = new BrandStore(dir.Path);
        store.Create("B", out _);
        WritePng(Path.Combine(store.Find("B")!.Directory, "wide.png"), 400, 100);
        store.Refresh();
        store.SetOrientation(store.Find("B")!.Logos[0], LogoOrientation.Square);
        var again = new BrandStore(dir.Path);
        again.Refresh();
        var logo = again.Find("B")!.Logos[0];
        True(logo.Chosen == LogoOrientation.Square && logo.Orientation == LogoOrientation.Square, "chosen square kept");
    }

    private static void BuiltInBrandsInstallOnce()
    {
        using var shipped = new TempDir();
        using var player = new TempDir();
        Directory.CreateDirectory(Path.Combine(shipped.Path, "Rocket Co"));
        WritePng(Path.Combine(shipped.Path, "Rocket Co", "wide.png"), 300, 100);
        WritePng(Path.Combine(shipped.Path, "Rocket Co", "square.png"), 100, 100);
        File.WriteAllText(Path.Combine(shipped.Path, "Rocket Co", "readme.txt"), "not shipped");
        var store = new BrandStore(player.Path);
        store.Refresh();
        var installed = new List<string>();

        Equal(1, BuiltInBrands.Install(shipped.Path, store, installed).Count, "first start installs it");
        True(store.Find("rocket co")?.Logos.Count == 2, "both logos, listed straight away");
        True(!File.Exists(Path.Combine(player.Path, "Rocket Co", "readme.txt")), "only PNGs copied");
        True(!Directory.EnumerateDirectories(player.Path, ".installing-*").Any(), "no staging folder left");
        Equal(0, BuiltInBrands.Install(shipped.Path, store, installed).Count, "second start does nothing");

        store.DeleteLogo(store.Find("Rocket Co")!.Logos[0], out _);
        BuiltInBrands.Install(shipped.Path, store, installed);
        Equal(1, store.Find("Rocket Co")!.Logos.Count, "a deleted logo stays deleted");
        store.Delete(store.Find("Rocket Co")!, out _);
        BuiltInBrands.Install(shipped.Path, store, installed);
        True(store.Find("Rocket Co") == null, "a deleted brand stays deleted");

        // A player who already has a brand of that name keeps theirs untouched.
        using var other = new TempDir();
        var mine = new BrandStore(other.Path);
        mine.Create("ROCKET CO", out _);
        WritePng(Path.Combine(mine.Find("ROCKET CO")!.Directory, "mine.png"), 100, 100);
        mine.Refresh();
        var none = new List<string>();
        BuiltInBrands.Install(shipped.Path, mine, none);
        True(mine.Find("Rocket Co")!.Logos.Single().FileName == "mine.png" && none.Count == 1, "own brand kept, marked installed");
        Equal(0, BuiltInBrands.Install(Path.Combine(shipped.Path, "missing"), mine, none).Count, "no shipped folder is fine");
    }

    private static void WritePng(string path, int width, int height)
    {
        // Only the signature and IHDR matter to the store; the rest of the file is never decoded here.
        var bytes = new byte[33];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }
            .CopyTo(bytes, 0);
        bytes[16] = (byte)(width >> 24); bytes[17] = (byte)(width >> 16); bytes[18] = (byte)(width >> 8); bytes[19] = (byte)width;
        bytes[20] = (byte)(height >> 24); bytes[21] = (byte)(height >> 16); bytes[22] = (byte)(height >> 8); bytes[23] = (byte)height;
        File.WriteAllBytes(path, bytes);
    }

    private static double Wrap(double degrees) => ((degrees % 360.0) + 360.0) % 360.0;

    private static void True(bool condition, string what)
    {
        if (!condition)
            throw new Exception(what);
    }

    private static void Equal<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{what}: expected {expected}, got {actual}");
    }

    private static void Near(double expected, double actual, double tolerance, string what)
    {
        if (!(Math.Abs(expected - actual) <= tolerance))
            throw new Exception($"{what}: expected {expected}, got {actual}");
    }

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "influenced-tests-" + Guid.NewGuid().ToString("N"));
        public TempDir() => Directory.CreateDirectory(Path);
        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); } catch (IOException) { }
        }
    }
}
