using System.Numerics;
using KSA;
using SkyFawkes.Gpu;

namespace SkyFawkes.Rendering;

/// <summary>One glowing vehicle for one frame, queued with <see cref="PlasmaRenderer.Submit"/>.</summary>
internal struct PlasmaDrawItem
{
    /// <summary>The vehicle; the per-view model matrix comes from <c>vehicle.GetMatrixAsmb2Ego(camera)</c>.</summary>
    public Vehicle Vehicle;

    /// <summary>The gas round it, which the renderer keeps from frame to frame (<see cref="PlasmaRenderer.CreateGas"/>).</summary>
    public CraftGas Gas;

    /// <summary>Middle of the box the craft fills, assembly axes (m), and that box's half extents.</summary>
    public Vector3 Centre, HalfExtents;

    /// <summary>The flight's Mach number.</summary>
    public float Mach;

    public PlasmaFrame Frame;

    /// <summary>Colour of the shock-layer light, linear and max-normalised.</summary>
    public Vector3 LightColor;

    /// <summary>
    /// Radiance level the lights are scaled from (the shock radiance magnitude); 0 = no lights. The renderer turns
    /// it into the game's light units with the body size, and derives the wake light from the frame's wake radiance.
    /// </summary>
    public float LightIntensity;

    /// <summary>How deep the lights flicker (<see cref="Physics.LightFlicker.Depth"/>), for the lights placed per view
    /// (the windows of a cabin seen from inside).</summary>
    public float LightFlickerDepth;

    /// <summary>This frame's multipliers on the shock light and the wake light (<see cref="Physics.LightFlicker.Factor"/>).</summary>
    public float ShockLightFactor, WakeLightFactor;
}
