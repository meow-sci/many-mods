using System;

namespace MeowSci.FloatyMcFloatface.Core;

/// <summary>
/// Where the pod's cabin air is, in the pod's assembly frame (+X nose, -Z window side, +Z floor), and the ids
/// of the content this mod defines. Game-free. tools/gen_colliders.py and tools/check_assets.py read
/// <see cref="SpawnPoint"/> from this file and check that it is clear of every collider.
/// </summary>
public static class CabinLayout
{
    public const string PodPartId = "FloatyMcFloatface_Prefab_Pod";
    public const string InteriorPartId = "FloatyMcFloatface_Prefab_Interior";

    /// <summary>The stock Mk1 Command Pod the Floaty pod is built on, and its interior: the pod swap trades these
    /// for <see cref="PodPartId"/> and <see cref="InteriorPartId"/> and back.</summary>
    public const string StockPodPartId = "CoreCommandA_Prefab_MediumCapsuleVariantA";
    public const string StockInteriorPartId = "CoreIVASpaceA_Prefab_MediumCapsuleA";
    public const string SardinePartIdA = "FloatyMcFloatface_Prefab_DeanSardineA";
    public const string SardinePartIdB = "FloatyMcFloatface_Prefab_DeanSardineB";
    public const string YarnRedPartId = "FloatyMcFloatface_Prefab_YarnBallRed";
    public const string YarnYellowPartId = "FloatyMcFloatface_Prefab_YarnBallYellow";
    public const string YarnBluePartId = "FloatyMcFloatface_Prefab_YarnBallBlue";
    public const string KiwiHalfPartId = "FloatyMcFloatface_Prefab_KiwiHalf";
    public const string SharkPartId = "FloatyMcFloatface_Prefab_Shark";
    public const string KiwiSharkPartId = "FloatyMcFloatface_Prefab_KiwiShark";
    public const string TeddyBearPartId = "FloatyMcFloatface_Prefab_TeddyBear";
    public const string WideDeanPartId = "FloatyMcFloatface_Prefab_WideDean";

    /// <summary>Mass of one tin, also authored in the part XML.</summary>
    public const double SardineMassKg = 0.06;

    /// <summary>Where every press lets its indicator go: in the cabin air midway between the two windows, about
    /// 30 cm in from the window wall, 18 cm from every collider (a tin is 30 cm long, so it starts clear whatever
    /// way it faces). One point, always the same, so the player knows which spot to clear (an RCS puff, or waiting
    /// for the push each release gets) before releasing more. Probing gen_colliders.py's shapes, the cabin's open
    /// air is a thin slab between the instrument panel and the kittens, widest (y within 0.3 m, z from -0.45 to
    /// -0.15) at x = 0; this is its window end. A point 10 cm aft and nearer the wall was a pocket where releases
    /// stalled against the kittens' helmets and blocked it.</summary>
    public static readonly (double X, double Y, double Z) SpawnPoint = new(0.0, 0.0, -0.45);

    /// <summary>How close (metres, centre to centre, times the release's size when above 1) the nearest loose
    /// indicator may be to <see cref="SpawnPoint"/> for a release to go ahead.</summary>
    public const double SpawnClearance = 0.18;

    /// <summary>Every release (not the harness's still ones) moves away from the spawn point at least this fast
    /// (m/s), so the spot clears itself in a few seconds.</summary>
    public const double MinAwaySpeed = 0.08;

    /// <summary>The zero-g indicators the window offers, one entry per model, in the window's order (the owner's,
    /// 2026-12-10); the first is the window's default. One press releases one of them, at the spawn point.</summary>
    public static readonly Indicator[] Indicators =
    [
        new("wide-dean", "Wide Dean", WideDeanPartId),
        new("kiwi-shark", "Kiwi Shark Plushie", KiwiSharkPartId),
        new("teddy", "Teddy Bear Plushie", TeddyBearPartId),
        new("sardines-a", "Dean's Sardines A", SardinePartIdA),
        new("yarn-red", "Yarn Ball (Red)", YarnRedPartId),
        new("kiwi", "Half Kiwi Plushie", KiwiHalfPartId),
        new("shark", "Great White Plushie", SharkPartId),
        new("sardines-b", "Dean's Sardines B", SardinePartIdB),
        new("yarn-blue", "Yarn Ball (Blue)", YarnBluePartId),
        new("yarn-yellow", "Yarn Ball (Yellow)", YarnYellowPartId),
    ];

    /// <summary>Every part an indicator releases: a one-part vessel of one of these is a loose indicator.</summary>
    public static readonly string[] LooseParts =
    [
        SardinePartIdA, SardinePartIdB, YarnRedPartId, YarnYellowPartId, YarnBluePartId, KiwiHalfPartId, SharkPartId,
        KiwiSharkPartId, TeddyBearPartId, WideDeanPartId,
    ];

    /// <summary>The indicator with this key, or null.</summary>
    public static Indicator? FindIndicator(string? key)
    {
        foreach (var indicator in Indicators)
        {
            if (string.Equals(indicator.Key, key, StringComparison.OrdinalIgnoreCase))
                return indicator;
        }
        return null;
    }

    public static bool IsLoosePart(string id) => Array.IndexOf(LooseParts, id) >= 0;

    /// <summary>The window's Size slider: a scale on an indicator's default size (the plushies and yarn are drawn
    /// 1.3 times their modelled size by their XML, the sardines as they are).</summary>
    public const double MinIndicatorSize = 0.1, MaxIndicatorSize = 3.0;

    /// <summary>Clamps a size to the slider's range (1 for anything that is not a number).</summary>
    public static double ClampIndicatorSize(double size) =>
        double.IsFinite(size) ? Math.Clamp(size, MinIndicatorSize, MaxIndicatorSize) : 1.0;

    /// <summary>Where "Place Camera in IVA" puts the free camera: in the cabin air on window A's side (+Y), just in
    /// front of the seat A kitten's helmet, looking across the cabin and forward. The owner's framing (2026-12-10,
    /// from an in-game shot): the seat A kitten in profile at the left, window B at the top middle, the spawn point
    /// (<see cref="SpawnPoint"/>) and anything just released in the middle, the instrument panel's notes at the
    /// right; not in a kitten's face. Pod frame, which is also the stock interior's frame.</summary>
    public static readonly (double X, double Y, double Z) IvaViewPoint = new(-0.25, 0.30, -0.47);

    /// <summary>What that camera looks at: across the cabin, a little forward of window B.</summary>
    public static readonly (double X, double Y, double Z) IvaViewTarget = new(0.05, -0.28, -0.43);

    /// <summary>That camera's up: the seats' up, towards the windows.</summary>
    public static readonly (double X, double Y, double Z) IvaViewUp = new(0.0, 0.0, -1.0);

    /// <summary>A gentle random drift so the tins do not sit still: up to this many metres per second.</summary>
    public const double MaxDriftSpeed = 0.15;

    /// <summary>And up to this many radians per second of tumble.</summary>
    public const double MaxTumbleRate = 1.2;

    /// <summary>The stock hull's outer cone (tools/capsule_geometry.py): radius 1.257 m at the heat shield end,
    /// 0.500 m at the nose end.</summary>
    public const double HullX0 = -0.996, HullR0 = 1.257, HullX1 = 1.036, HullR1 = 0.500;

    /// <summary>Whether a point (pod frame) is inside the pod's outer hull: a tin that left the cabin is not.</summary>
    public static bool InsideHull(double x, double y, double z)
    {
        if (x < HullX0 || x > HullX1)
            return false;
        var radius = HullR0 + (HullR1 - HullR0) * (x - HullX0) / (HullX1 - HullX0);
        return y * y + z * z < radius * radius;
    }

    /// <summary>A release's push in the pod frame: <see cref="MinAwaySpeed"/> to <see cref="MaxDriftSpeed"/>, away
    /// from the window wall (+Z) and fanned out up to 60 degrees either way along the windows (Y), the open air's wide
    /// direction, so releases spread out instead of queueing behind each other; a little along X too.</summary>
    public static (double X, double Y, double Z) ReleaseDrift(Random random)
    {
        var speed = MinAwaySpeed + (MaxDriftSpeed - MinAwaySpeed) * random.NextDouble();
        var angle = (random.NextDouble() * 2 - 1) * Math.PI / 3;
        return ((random.NextDouble() * 2 - 1) * 0.02, speed * Math.Sin(angle), speed * Math.Cos(angle));
    }

    /// <summary>A uniformly random vector inside a ball of the given radius.</summary>
    public static (double X, double Y, double Z) RandomInBall(Random random, double radius)
    {
        while (true)
        {
            double x = random.NextDouble() * 2 - 1, y = random.NextDouble() * 2 - 1, z = random.NextDouble() * 2 - 1;
            if (x * x + y * y + z * z <= 1) return (x * radius, y * radius, z * radius);
        }
    }
}

/// <summary>A choice in the window: its key (for the harness), its name, and the part one press releases.</summary>
public sealed record Indicator(string Key, string Name, string PartId);
