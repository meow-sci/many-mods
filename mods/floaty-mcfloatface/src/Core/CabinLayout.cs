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
    public const string SardinePartIdA = "FloatyMcFloatface_Prefab_DeanSardineA";
    public const string SardinePartIdB = "FloatyMcFloatface_Prefab_DeanSardineB";

    /// <summary>Mass of one tin, also authored in the part XML.</summary>
    public const double SardineMassKg = 0.06;

    /// <summary>Points in open cabin air, above the seats and in front of the instrument panel, each at least 19 cm
    /// from every collider (a tin is 30 cm long, so it starts clear whatever way it faces).</summary>
    public static readonly (double X, double Y, double Z)[] SpawnPoints =
    [
        new(-0.25, 0.0, -0.50),
        new(-0.30, 0.35, -0.45),
        new(-0.30, -0.35, -0.45),
        new(-0.60, 0.0, -0.70),
        new(0.0, 0.25, -0.30),
        new(0.0, -0.25, -0.30),
    ];

    /// <summary>The tins one press spawns: two of each, A then B, at the first four spawn points.</summary>
    public static readonly string[] BatchParts = [SardinePartIdA, SardinePartIdB, SardinePartIdA, SardinePartIdB];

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
