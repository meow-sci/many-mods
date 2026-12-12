using System.Numerics;

namespace SkyFawkes.Gpu;

/// <summary>What one vehicle's plasma looks like in one frame: filled by <c>PlasmaLookSolver.Solve</c>, turned into a
/// box's cells per view by the renderer. Lengths in metres, radiances in scene units.</summary>
public struct PlasmaFrame
{
    public PlasmaFrame()
    {
    }

    /// <summary>Downstream airflow, unit, assembly axes.</summary>
    public Vector3 FlowDirection;

    /// <summary>Distance the drawn gas has streamed, in body radii, wrapped at 32768.</summary>
    public float Phase;

    /// <summary>Radius of a disc of the craft's frontal area.</summary>
    public float BodyRadius;

    /// <summary>Half the craft's width across the flow, the wider way.</summary>
    public float MajorRadius;

    /// <summary>How far the craft reaches upstream and downstream of its middle.</summary>
    public float FrontExtent, BackExtent;

    /// <summary>Physical distance of the shock layer from the hull, floored and capped by the body's size.</summary>
    public float Standoff;

    /// <summary>Length of the trail and of the longest streamers behind the craft.</summary>
    public float TrailLength, StreamerLength;

    public int StreamerCount;

    /// <summary>How much debris is shed, 0..10, and the most sparks drawn.</summary>
    public float SparkRate;

    public int SparkCount;

    public Vector3 ShockRadiance, WakeRadiance, HullRadiance;

    /// <summary>How ragged the trail is toward its end, and how strong its streaks are, 0..1.</summary>
    public float Raggedness, StreakContrast;

    /// <summary>0..255: tells vehicles' noise apart.</summary>
    public int Seed;

    // Multipliers from the settings; 1 is the calibrated look.
    public float ShockBrightness = 1f;
    public float TrailBrightness = 1f;
    public float StreamerBrightness = 1f;
    public float SparkBrightness = 1f;
    public float SparkLength = 1f;
    public float SparkSize = 1f;

    /// <summary>How much of the scene the hot layer, and the trail with its streamers, hide: 1 as calibrated.</summary>
    public float FrontOpacity = 1f, TrailOpacity = 1f;

    /// <summary>Strength and start of the rise in brightness with distance.</summary>
    public float FarGlow = 1f, FarStart = Physics.LookSettings.DefaultFarStart;
}
