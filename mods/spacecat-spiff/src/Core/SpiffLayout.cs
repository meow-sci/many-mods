using System;
using Brutal.Numerics;

namespace MeowSci.SpacecatSpiff;

/// <summary>
/// Game-free numbers of the Spacecat Spiff arrangement: the kitten's attachment nodes, the default parts on them and
/// the engine-size rule. Body-local frame of an EVA kitten: feet at the origin, -Z up (head), +X forward, +Y right.
/// docs/parts-and-tuning.md explains every value; tools/twr.py reads the constants below by name, so keep them literal.
/// </summary>
public static class SpiffLayout
{
    public const string TankPartId = "SpacecatSpiff_Prefab_TummyTank";
    public const string EnginePartId = "SpacecatSpiff_Prefab_FootRocket";
    public const string EditorTag = "Spacecat Spiff";
    /// <summary>The tank's and the engine's connector that mates with a kitten node (assets/SpacecatSpiff.xml).</summary>
    public const string TankConnector = "Mount";
    public const string EngineConnector = "Top";

    public const string Neck = "Neck";
    public const string LeftFoot = "LeftFoot";
    public const string RightFoot = "RightFoot";
    public const string Torso = "Torso";

    /// <summary>One attachment node: its name, body-local position (m), outward direction and radius (m).</summary>
    public readonly record struct Anchor(string Name, double3 Position, double3 Direction, double Radius);

    /// <summary>
    /// The nodes every Spacecat Spiff kitten gets, head to feet (connections are saved by index, so a later version
    /// only ever appends).
    /// Neck: inside the neck, pointing up into the head (spare; a second hidden tank fits there).
    /// Torso: the middle of the chest, pointing back towards the spine; the tank is centred on it.
    /// Feet: just above the soles, pointing down, so an engine hung from its top connector thrusts head-wards.
    /// </summary>
    public static readonly Anchor[] Anchors =
    [
        new(Neck, new double3(0, 0, -0.50), new double3(0, 0, -1), 0.05),
        new(Torso, new double3(0.02, 0, -0.33), new double3(-1, 0, 0), 0.08),
        new(LeftFoot, new double3(0, -0.108, -0.06), new double3(0, 0, 1), 0.05),
        new(RightFoot, new double3(0, 0.108, -0.06), new double3(0, 0, 1), 0.05),
    ];

    /// <summary>The default arrangement: which part goes on which node.</summary>
    public static readonly (string Anchor, string Part)[] DefaultArrangement =
    [
        (Torso, TankPartId),
        (LeftFoot, EnginePartId),
        (RightFoot, EnginePartId),
    ];

    /// <summary>Full-throttle thrust-to-weight the engines are sized for on the kitten's body.</summary>
    public const double TargetMaxTwr = 3.0;
    /// <summary>One foot rocket at scale 1 (assets/SpacecatSpiff.xml: MMH/NTO, 50 bar, area ratio 4, exit 0.0444 m):
    /// computed thrust at sea level on Earth and in vacuum, newtons (docs/parts-and-tuning.md).</summary>
    public const double EngineThrustSeaLevel = 2953;
    public const double EngineThrustVacuum = 3110;
    /// <summary>Engine part scales the fitting may choose. About 1.05 suits Earth; smaller is weaker and
    /// smaller to look at (thrust goes with scale squared).</summary>
    public const double MinEngineScale = 0.3;
    public const double MaxEngineScale = 1.25;
    /// <summary>The engines' minimum throttle (assets/SpacecatSpiff.xml MinimumThrottle).</summary>
    public const double MinimumThrottle = 0.2;
    public const int EngineCount = 2;

    /// <summary>
    /// The foot-rocket part scale that gives <see cref="TargetMaxTwr"/> at full throttle for a kitten of
    /// <paramref name="massKg"/> on a body with surface gravity <paramref name="gravity"/> (m/s²), with or without
    /// an atmosphere at the surface. Clamped to [<see cref="MinEngineScale"/>, <see cref="MaxEngineScale"/>].
    /// </summary>
    public static double EngineScaleFor(double gravity, double massKg, bool atmosphere)
    {
        if (!double.IsFinite(gravity) || gravity <= 0 || !double.IsFinite(massKg) || massKg <= 0) return MaxEngineScale;
        double perEngine = atmosphere ? EngineThrustSeaLevel : EngineThrustVacuum;
        double needed = TargetMaxTwr * massKg * gravity / (EngineCount * perEngine);
        return Math.Clamp(Math.Sqrt(needed), MinEngineScale, MaxEngineScale);
    }
}
