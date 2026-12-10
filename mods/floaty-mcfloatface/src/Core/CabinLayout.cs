using System;

namespace MeowSci.FloatyMcFloatface.Core;

/// <summary>
/// Where the pod's cabin air is, in the pod's assembly frame (+X nose, -Z window side, +Z floor), and the ids
/// of the content this mod defines. Game-free. tools/gen_colliders.py and tools/check_assets.py read
/// <see cref="SpawnPoints"/> from this file and check that each one is clear of every collider.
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

    /// <summary>Points in open cabin air: between the seated kittens' heads in front of the instrument panel, and in
    /// front of their laps, each at least 17 cm from every collider (a tin is 30 cm long, so it starts clear whatever
    /// way it faces) and 35 cm from each other. The kittens' heads are big and fill most of the cabin behind them:
    /// gen_colliders.py found no other point this clear. A press uses them in this order.</summary>
    public static readonly (double X, double Y, double Z)[] SpawnPoints =
    [
        new(-0.05, 0.0, -0.50),
        new(0.0, 0.25, -0.25),
        new(0.0, -0.25, -0.25),
        new(0.0, 0.36, 0.14),
        new(0.0, -0.36, 0.14),
    ];

    /// <summary>The zero-g indicators the window offers, one entry per model. One press releases one of them, at the
    /// next free spawn point.</summary>
    public static readonly Indicator[] Indicators =
    [
        new("sardines-a", "Dean's Sardines A", SardinePartIdA),
        new("sardines-b", "Dean's Sardines B", SardinePartIdB),
        new("yarn-red", "Yarn Ball (Red)", YarnRedPartId),
        new("yarn-yellow", "Yarn Ball (Yellow)", YarnYellowPartId),
        new("yarn-blue", "Yarn Ball (Blue)", YarnBluePartId),
        new("kiwi", "Half Kiwi Plushie", KiwiHalfPartId),
        new("shark", "Great White Plushie", SharkPartId),
        new("kiwi-shark", "Kiwi Shark Plushie", KiwiSharkPartId),
        new("teddy", "Teddy Bear Plushie", TeddyBearPartId),
        new("wide-dean", "Wide Dean", WideDeanPartId),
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

    /// <summary>Where "Place Camera in IVA" puts the free camera: in the cabin air beside window A (the +Y one), a
    /// little in from the glass and clear of every collider, looking across at the kitten in seat B. Seat B
    /// (CoreIVASpaceAGameData.xml) is at (-0.45, -0.42, -0.35), facing +X with up -Z; its kitten's eyes are 0.125 m
    /// up from there (the seated origin 0.63 m below the seat, the eyes 0.755 m above the origin; docs/colliders.md).
    /// Pod frame, which is also the stock interior's frame.</summary>
    public static readonly (double X, double Y, double Z) IvaViewPoint = new(0.0, 0.28, -0.40);

    /// <summary>What that camera looks at: the seat B kitten's face.</summary>
    public static readonly (double X, double Y, double Z) IvaViewTarget = new(-0.45, -0.42, -0.475);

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

    /// <summary>Picks the spawn point for the n-th tin of a press, cycling through the list.</summary>
    public static (double X, double Y, double Z) SpawnPoint(int index) =>
        SpawnPoints[((index % SpawnPoints.Length) + SpawnPoints.Length) % SpawnPoints.Length];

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
