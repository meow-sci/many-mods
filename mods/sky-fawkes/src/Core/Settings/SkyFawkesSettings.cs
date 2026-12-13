using System.Text.Json.Serialization;
using SkyFawkes.Physics;

namespace SkyFawkes.Settings;

/// <summary>How finely the gas is solved and drawn.</summary>
public enum PlasmaQuality
{
    Low = 0,
    Medium = 1,
    High = 2,
}

/// <summary>Where the preview's air comes from, relative to the controlled vehicle.</summary>
public enum PreviewFlow
{
    /// <summary>Against the vehicle's real air-relative velocity (nose first while it is nearly at rest).</summary>
    Velocity = 0,

    /// <summary>The vehicle falls tail first (base, -X end, leading).</summary>
    TailFirst = 1,

    /// <summary>The vehicle flies nose first (+X end leading).</summary>
    NoseFirst = 2,

    /// <summary>The vehicle falls belly first (+Z side leading).</summary>
    BellyFirst = 3,
}

/// <summary>How much one <see cref="PlasmaQuality"/> spends.</summary>
/// <param name="MaxCells">Cells across the largest box of gas a craft gets.</param>
/// <param name="VoxelCells">Voxels along the longest side of a craft with a large box.</param>
/// <param name="Budget">Cost of all boxes that may be solved together, in boxes of 96 cells (<c>DetailPlanner.Cost</c>).</param>
/// <param name="SparkCount">Sparks drawn per vehicle and view, at most.</param>
/// <param name="StreamerCount">Streamers drawn per vehicle and view, at a count setting of 1; with fewer, each is wider.</param>
/// <param name="StepCells">Length of one step of the march, in cells.</param>
/// <param name="MaxSteps">Most steps of one ray through the box, and as many again through the trail.</param>
public readonly record struct QualityProfile(int MaxCells, int VoxelCells, float Budget, int SparkCount, int StreamerCount,
    float StepCells, int MaxSteps)
{
    public static QualityProfile For(PlasmaQuality quality) => quality switch
    {
        PlasmaQuality.Low => new QualityProfile(64, 64, 0.4f, 48, 56, 1.6f, 64),
        PlasmaQuality.High => new QualityProfile(128, 128, 6f, 192, 96, 1f, 192),
        _ => new QualityProfile(96, 96, 2f, 96, 72, 1.2f, 128),
    };
}

/// <summary>
/// User settings (DESIGN 5.3). Plain .NET: no game types. Every property has a default; <see cref="Validate"/>
/// clamps ranges, repairs non-finite values and maps unknown enum values to their defaults.
/// </summary>
public sealed class SkyFawkesSettings
{
    /// <summary>The most any plain look multiplier (intensity, trail length, hull glow, debris, trail brightness,
    /// light strength, spark brightness, length and size) can be set to. <c>PlasmaLookSolver</c> accepts as much.</summary>
    public const float MaxLookMultiplier = LookSettings.MaxMultiplier;

    public const float MaxIntensity = MaxLookMultiplier;
    public const float MaxTrailLength = MaxLookMultiplier;
    public const float MaxHullGlow = MaxLookMultiplier;
    public const float MaxDebris = MaxLookMultiplier;
    public const float MaxSaturation = LookSettings.MaxSaturation;
    public const float MaxTrailBrightness = MaxLookMultiplier;
    public const float MaxShockBrightness = MaxLookMultiplier;
    public const float MaxStreamerLength = MaxLookMultiplier;
    public const float MaxStreamerBrightness = MaxLookMultiplier;
    public const float MinStreamerCount = LookSettings.MinStreamerCount;
    public const float MaxStreamerCount = LookSettings.MaxStreamerCount;
    public const float MinStreamerWidth = LookSettings.MinStreamerWidth;
    public const float MaxStreamerWidth = LookSettings.MaxStreamerWidth;
    public const float MaxStreamerTaper = LookSettings.MaxStreamerTaper;
    public const float MaxStreamerVariation = LookSettings.MaxStreamerVariation;
    public const float MaxPlumeGlow = LookSettings.MaxPlumeGlow;
    public const float MinDetail = 0.25f;
    public const float MaxDetail = 4f;
    public const float MinSolverSpeed = 0.25f;
    public const float MaxSolverSpeed = 2f;
    public const float MaxStreakiness = LookSettings.MaxStreakiness;
    public const float MaxFlowSpeed = LookSettings.MaxFlowSpeed;
    public const float MaxLightStrength = MaxLookMultiplier;
    public const float MaxSparkBrightness = MaxLookMultiplier;
    public const float MaxSparkLength = MaxLookMultiplier;
    public const float MaxSparkSize = MaxLookMultiplier;
    public const float MaxOpacity = LookSettings.MaxOpacity;
    public const float MaxFarGlow = LookSettings.MaxFarGlow;
    public const float MinFarStart = LookSettings.MinFarStart;
    public const float MaxFarStart = LookSettings.MaxFarStart;
    public const float DefaultFarStart = LookSettings.DefaultFarStart;
    public const float MinPreviewSpeedKms = 0.5f;
    public const float MaxPreviewSpeedKms = 50f;
    public const float MinPreviewDensity = 1e-7f;
    public const float MaxPreviewDensity = 1f;

    public const bool DefaultEnabled = true;
    public const float DefaultIntensity = 1f;
    public const float DefaultTrailLength = 1f;
    public const float DefaultHullGlow = 1f;
    public const float DefaultDebris = 1f;

    /// <summary>The default of every advanced look setting: the calibrated look.</summary>
    public const float DefaultAdvancedLook = 1f;
    public const PlasmaQuality DefaultQuality = PlasmaQuality.Medium;
    public const bool DefaultCastLight = true;
    public const bool DefaultDebugTimings = false;
    public const float DefaultPreviewSpeedKms = 7.5f;
    public const float DefaultPreviewDensity = 1e-4f;
    public const PreviewFlow DefaultPreviewFlow = PreviewFlow.Velocity;

    public bool Enabled { get; set; } = DefaultEnabled;

    /// <summary>Brightness multiplier of the shock layer and wake, 0..10.</summary>
    public float Intensity { get; set; } = DefaultIntensity;

    /// <summary>Wake length multiplier, 0..10.</summary>
    public float TrailLength { get; set; } = DefaultTrailLength;

    /// <summary>Hull incandescence multiplier, 0..10.</summary>
    public float HullGlow { get; set; } = DefaultHullGlow;

    /// <summary>Debris streaks multiplier (how many bits break off a hot hull), 0..10.</summary>
    public float Debris { get; set; } = DefaultDebris;

    // Advanced look (DESIGN 5.3). Each is 1 for the calibrated look.

    /// <summary>Colour saturation of the shock layer, wake and light, 0..3: 0 white at the same luminance, above 1
    /// more vivid than the gas's own colour.</summary>
    public float Saturation { get; set; } = DefaultAdvancedLook;

    /// <summary>Brightness of the wake column and the streamers over the glow at the front, 0..10.</summary>
    public float TrailBrightness { get; set; } = DefaultAdvancedLook;

    /// <summary>Brightness of the hot layer on the hull's front, 0..10.</summary>
    public float ShockBrightness { get; set; } = DefaultAdvancedLook;

    /// <summary>Streak contrast, 0..2: 0 an even glow, 1 the air's own, 2 full contrast in any air.</summary>
    public float Streakiness { get; set; } = DefaultAdvancedLook;

    /// <summary>How fast the gas streams past, and so every motion of the effect, 0..4 (0 stops it).</summary>
    public float FlowSpeed { get; set; } = DefaultAdvancedLook;

    /// <summary>How strongly the plasma lights the vehicle and its surroundings, 0..10 (with <see cref="CastLight"/>).</summary>
    public float LightStrength { get; set; } = DefaultAdvancedLook;

    /// <summary>How far back the streamers run, 0..10.</summary>
    public float StreamerLength { get; set; } = DefaultAdvancedLook;

    /// <summary>Brightness of the streamers, 0..10; 0 draws none.</summary>
    public float StreamerBrightness { get; set; } = DefaultAdvancedLook;

    /// <summary>How many streamers there are, 0.25..4 of the quality's own number. Fewer are wider: together they fill
    /// about the same volume.</summary>
    public float StreamerCount { get; set; } = DefaultAdvancedLook;

    /// <summary>How wide the streamers are where they leave the hull, 0.25..4.</summary>
    public float StreamerWidth { get; set; } = DefaultAdvancedLook;

    /// <summary>How much the streamers narrow on their way back, 0..4: 0 keeps their width, 1 narrows them evenly.</summary>
    public float StreamerTaper { get; set; } = DefaultAdvancedLook;

    /// <summary>How unlike one another and how restless the streamers are.</summary>
    public float StreamerVariation { get; set; } = DefaultAdvancedLook;

    /// <summary>Brightness of the soft glow between and round the streamers.</summary>
    public float PlumeGlow { get; set; } = DefaultAdvancedLook;

    /// <summary>Brightness of the debris streaks, 0..10.</summary>
    public float SparkBrightness { get; set; } = DefaultAdvancedLook;

    /// <summary>Length of the debris streaks' tails, 0..10.</summary>
    public float SparkLength { get; set; } = DefaultAdvancedLook;

    /// <summary>Width of the debris streaks, 0..10 (never thinner than about a pixel).</summary>
    public float SparkSize { get; set; } = DefaultAdvancedLook;

    /// <summary>How much of the scene the hot layer hides, whatever its brightness. 0 hides nothing.</summary>
    public float FrontOpacity { get; set; } = DefaultAdvancedLook;

    /// <summary>How much of the scene the trail and the streamers hide, whatever their brightness.</summary>
    public float TrailOpacity { get; set; } = DefaultAdvancedLook;

    /// <summary>How much brighter the glow gets as the vehicle gets smaller in the view. 0 turns that off.</summary>
    public float FarGlow { get; set; } = DefaultAdvancedLook;

    /// <summary>How many of the vehicle's radii away that begins.</summary>
    public float FarStart { get; set; } = DefaultFarStart;

    public PlasmaQuality Quality { get; set; } = DefaultQuality;

    // The gas itself, for looking into its cost and its shape.

    /// <summary>Cells a craft's box gets for its size on the screen, over the calibrated number, 0.25..4.</summary>
    public float Detail { get; set; } = DefaultAdvancedLook;

    /// <summary>How fast the gas follows a turn, 0.25..2: solver steps a frame over the calibrated number.</summary>
    public float SolverSpeed { get; set; } = DefaultAdvancedLook;

    /// <summary>Solves the gas in every frame, settled or not. Session only: never written to disk.</summary>
    [JsonIgnore]
    public bool AlwaysSolve { get; set; }

    /// <summary>Draws the soft glow of a craft the camera is close to at half the view's resolution, as everywhere else, and
    /// not at a quarter: the same look for more GPU time, to compare the two. Session only: never written to disk.</summary>
    [JsonIgnore]
    public bool FineGlow { get; set; }

    /// <summary>Draws a slice through the gas in place of the plasma: 0 off, 1 temperature, 2 afterglow. Session only:
    /// never written to disk.</summary>
    [JsonIgnore]
    public int SliceView { get; set; }

    /// <summary>Adds a point light per glowing vehicle.</summary>
    public bool CastLight { get; set; } = DefaultCastLight;

    /// <summary>Measures the frame hook and shows its cost in the settings window.</summary>
    public bool DebugTimings { get; set; } = DefaultDebugTimings;

    /// <summary>Forces an entry on the controlled vehicle. Session only: never written to disk.</summary>
    [JsonIgnore]
    public bool PreviewEnabled { get; set; }

    /// <summary>Preview air speed, km/s (0.5..50).</summary>
    public float PreviewSpeedKms { get; set; } = DefaultPreviewSpeedKms;

    /// <summary>Preview free-stream density, kg/m³ (1e-7..1).</summary>
    public float PreviewDensity { get; set; } = DefaultPreviewDensity;

    public PreviewFlow PreviewFlow { get; set; } = DefaultPreviewFlow;

    /// <summary>A diagnostic: the id of the body whose atmosphere gives every effect its gas (composition, colour,
    /// heating constant) in place of the body each vehicle flies through; the flight itself (speed, density,
    /// temperature) stays the vehicle's own. Null for each vehicle's own body. Session only: never written to
    /// disk.</summary>
    [JsonIgnore]
    public string? GasBody { get; set; }

    /// <summary>The box, march, spark and streamer sizes of the current quality.</summary>
    [JsonIgnore]
    public QualityProfile QualityProfile => QualityProfile.For(Quality);

    /// <summary>The look values, as the look solver takes them.</summary>
    [JsonIgnore]
    public LookSettings Look => new(Intensity, TrailLength, HullGlow, Debris, Saturation, TrailBrightness, ShockBrightness,
        Streakiness, FlowSpeed, LightStrength, SparkBrightness, SparkLength, SparkSize, StreamerLength, StreamerBrightness,
        FrontOpacity, TrailOpacity, FarGlow, FarStart, StreamerCount, StreamerWidth, StreamerTaper, StreamerVariation, PlumeGlow);

    /// <summary>True when every advanced look setting is at its default.</summary>
    [JsonIgnore]
    public bool AdvancedLookIsDefault =>
        Same(Saturation, DefaultAdvancedLook) && Same(TrailBrightness, DefaultAdvancedLook) && Same(ShockBrightness, DefaultAdvancedLook)
        && Same(Streakiness, DefaultAdvancedLook) && Same(FlowSpeed, DefaultAdvancedLook) && Same(LightStrength, DefaultAdvancedLook)
        && Same(SparkBrightness, DefaultAdvancedLook) && Same(SparkLength, DefaultAdvancedLook) && Same(SparkSize, DefaultAdvancedLook)
        && Same(FrontOpacity, DefaultAdvancedLook) && Same(TrailOpacity, DefaultAdvancedLook)
        && Same(FarGlow, DefaultAdvancedLook) && Same(FarStart, DefaultFarStart)
        && Same(StreamerLength, DefaultAdvancedLook) && Same(StreamerBrightness, DefaultAdvancedLook)
        && Same(StreamerCount, DefaultAdvancedLook) && Same(StreamerWidth, DefaultAdvancedLook) && Same(StreamerTaper, DefaultAdvancedLook)
        && Same(StreamerVariation, DefaultAdvancedLook) && Same(PlumeGlow, DefaultAdvancedLook);

    /// <summary>Clamps every value into range; NaN and infinities fall back to the default, unknown enum
    /// values to their default.</summary>
    public void Validate()
    {
        Intensity = Clamp(Intensity, 0f, MaxIntensity, DefaultIntensity);
        TrailLength = Clamp(TrailLength, 0f, MaxTrailLength, DefaultTrailLength);
        HullGlow = Clamp(HullGlow, 0f, MaxHullGlow, DefaultHullGlow);
        Debris = Clamp(Debris, 0f, MaxDebris, DefaultDebris);
        Saturation = Clamp(Saturation, 0f, MaxSaturation, DefaultAdvancedLook);
        TrailBrightness = Clamp(TrailBrightness, 0f, MaxTrailBrightness, DefaultAdvancedLook);
        ShockBrightness = Clamp(ShockBrightness, 0f, MaxShockBrightness, DefaultAdvancedLook);
        StreamerLength = Clamp(StreamerLength, 0f, MaxStreamerLength, DefaultAdvancedLook);
        StreamerBrightness = Clamp(StreamerBrightness, 0f, MaxStreamerBrightness, DefaultAdvancedLook);
        StreamerCount = Clamp(StreamerCount, MinStreamerCount, MaxStreamerCount, DefaultAdvancedLook);
        StreamerWidth = Clamp(StreamerWidth, MinStreamerWidth, MaxStreamerWidth, DefaultAdvancedLook);
        StreamerTaper = Clamp(StreamerTaper, 0f, MaxStreamerTaper, DefaultAdvancedLook);
        StreamerVariation = Clamp(StreamerVariation, 0f, MaxStreamerVariation, DefaultAdvancedLook);
        PlumeGlow = Clamp(PlumeGlow, 0f, MaxPlumeGlow, DefaultAdvancedLook);
        Detail = Clamp(Detail, MinDetail, MaxDetail, DefaultAdvancedLook);
        SolverSpeed = Clamp(SolverSpeed, MinSolverSpeed, MaxSolverSpeed, DefaultAdvancedLook);
        if (SliceView is < 0 or > 2) SliceView = 0;
        Streakiness = Clamp(Streakiness, 0f, MaxStreakiness, DefaultAdvancedLook);
        FlowSpeed = Clamp(FlowSpeed, 0f, MaxFlowSpeed, DefaultAdvancedLook);
        LightStrength = Clamp(LightStrength, 0f, MaxLightStrength, DefaultAdvancedLook);
        SparkBrightness = Clamp(SparkBrightness, 0f, MaxSparkBrightness, DefaultAdvancedLook);
        SparkLength = Clamp(SparkLength, 0f, MaxSparkLength, DefaultAdvancedLook);
        SparkSize = Clamp(SparkSize, 0f, MaxSparkSize, DefaultAdvancedLook);
        FrontOpacity = Clamp(FrontOpacity, 0f, MaxOpacity, DefaultAdvancedLook);
        TrailOpacity = Clamp(TrailOpacity, 0f, MaxOpacity, DefaultAdvancedLook);
        FarGlow = Clamp(FarGlow, 0f, MaxFarGlow, DefaultAdvancedLook);
        FarStart = Clamp(FarStart, MinFarStart, MaxFarStart, DefaultFarStart);
        PreviewSpeedKms = Clamp(PreviewSpeedKms, MinPreviewSpeedKms, MaxPreviewSpeedKms, DefaultPreviewSpeedKms);
        PreviewDensity = Clamp(PreviewDensity, MinPreviewDensity, MaxPreviewDensity, DefaultPreviewDensity);
        if (!Enum.IsDefined(Quality)) Quality = DefaultQuality;
        if (!Enum.IsDefined(PreviewFlow)) PreviewFlow = DefaultPreviewFlow;
        if (string.IsNullOrWhiteSpace(GasBody)) GasBody = null;
        else if (GasBody.Length != GasBody.Trim().Length) GasBody = GasBody.Trim();
    }

    /// <summary>Restores every value, including the session-only preview switch and gas body, to its default.</summary>
    public void ResetToDefaults() => CopyFrom(new SkyFawkesSettings());

    /// <summary>Restores the advanced look settings, and nothing else, to the calibrated look.</summary>
    public void ResetAdvancedLook()
    {
        Saturation = DefaultAdvancedLook;
        TrailBrightness = DefaultAdvancedLook;
        ShockBrightness = DefaultAdvancedLook;
        StreamerLength = DefaultAdvancedLook;
        StreamerBrightness = DefaultAdvancedLook;
        StreamerCount = DefaultAdvancedLook;
        StreamerWidth = DefaultAdvancedLook;
        StreamerTaper = DefaultAdvancedLook;
        StreamerVariation = DefaultAdvancedLook;
        PlumeGlow = DefaultAdvancedLook;
        Streakiness = DefaultAdvancedLook;
        FlowSpeed = DefaultAdvancedLook;
        LightStrength = DefaultAdvancedLook;
        SparkBrightness = DefaultAdvancedLook;
        SparkLength = DefaultAdvancedLook;
        SparkSize = DefaultAdvancedLook;
        FrontOpacity = DefaultAdvancedLook;
        TrailOpacity = DefaultAdvancedLook;
        FarGlow = DefaultAdvancedLook;
        FarStart = DefaultFarStart;
    }

    /// <summary>Copies every value, including the session-only preview switch and gas body.</summary>
    public void CopyFrom(SkyFawkesSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Enabled = other.Enabled;
        Intensity = other.Intensity;
        TrailLength = other.TrailLength;
        HullGlow = other.HullGlow;
        Debris = other.Debris;
        Saturation = other.Saturation;
        TrailBrightness = other.TrailBrightness;
        ShockBrightness = other.ShockBrightness;
        StreamerLength = other.StreamerLength;
        StreamerBrightness = other.StreamerBrightness;
        StreamerCount = other.StreamerCount;
        StreamerWidth = other.StreamerWidth;
        StreamerTaper = other.StreamerTaper;
        StreamerVariation = other.StreamerVariation;
        PlumeGlow = other.PlumeGlow;
        Detail = other.Detail;
        SolverSpeed = other.SolverSpeed;
        AlwaysSolve = other.AlwaysSolve;
        FineGlow = other.FineGlow;
        SliceView = other.SliceView;
        Streakiness = other.Streakiness;
        FlowSpeed = other.FlowSpeed;
        LightStrength = other.LightStrength;
        SparkBrightness = other.SparkBrightness;
        SparkLength = other.SparkLength;
        SparkSize = other.SparkSize;
        FrontOpacity = other.FrontOpacity;
        TrailOpacity = other.TrailOpacity;
        FarGlow = other.FarGlow;
        FarStart = other.FarStart;
        Quality = other.Quality;
        CastLight = other.CastLight;
        DebugTimings = other.DebugTimings;
        PreviewEnabled = other.PreviewEnabled;
        PreviewSpeedKms = other.PreviewSpeedKms;
        PreviewDensity = other.PreviewDensity;
        PreviewFlow = other.PreviewFlow;
        GasBody = other.GasBody;
    }

    public SkyFawkesSettings Clone()
    {
        var copy = new SkyFawkesSettings();
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>True when every value that is written to disk is equal (bitwise for floats). Allocation free.</summary>
    public bool PersistedEquals(SkyFawkesSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Enabled == other.Enabled
            && Same(Intensity, other.Intensity)
            && Same(TrailLength, other.TrailLength)
            && Same(HullGlow, other.HullGlow)
            && Same(Debris, other.Debris)
            && Same(Saturation, other.Saturation)
            && Same(TrailBrightness, other.TrailBrightness)
            && Same(ShockBrightness, other.ShockBrightness)
            && Same(StreamerLength, other.StreamerLength)
            && Same(StreamerBrightness, other.StreamerBrightness)
            && Same(StreamerCount, other.StreamerCount)
            && Same(StreamerWidth, other.StreamerWidth)
            && Same(StreamerTaper, other.StreamerTaper)
            && Same(StreamerVariation, other.StreamerVariation)
            && Same(PlumeGlow, other.PlumeGlow)
            && Same(Detail, other.Detail)
            && Same(SolverSpeed, other.SolverSpeed)
            && Same(Streakiness, other.Streakiness)
            && Same(FlowSpeed, other.FlowSpeed)
            && Same(LightStrength, other.LightStrength)
            && Same(SparkBrightness, other.SparkBrightness)
            && Same(SparkLength, other.SparkLength)
            && Same(SparkSize, other.SparkSize)
            && Same(FrontOpacity, other.FrontOpacity)
            && Same(TrailOpacity, other.TrailOpacity)
            && Same(FarGlow, other.FarGlow)
            && Same(FarStart, other.FarStart)
            && Quality == other.Quality
            && CastLight == other.CastLight
            && DebugTimings == other.DebugTimings
            && Same(PreviewSpeedKms, other.PreviewSpeedKms)
            && Same(PreviewDensity, other.PreviewDensity)
            && PreviewFlow == other.PreviewFlow;
    }

    private static bool Same(float a, float b) => BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);

    private static float Clamp(float value, float min, float max, float fallback) =>
        float.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}
