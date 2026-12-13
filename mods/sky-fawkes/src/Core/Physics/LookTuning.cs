using System.Numerics;

namespace SkyFawkes.Physics;

/// <summary>
/// The user's look settings (DESIGN 5.3), each 1 for the calibrated look and 1 when not given: intensity, trail
/// length, hull glow and debris streaks 0..10; then the advanced ones, colour saturation 0..3, trail brightness
/// 0..10, shock brightness 0..10, streakiness 0..2, flow speed 0..4, light strength 0..10, and spark brightness,
/// length and size 0..10, the two opacities 0..5, far glow 0..2 and far start 5..200. <see cref="PlasmaLookSolver.Solve"/> holds each to its range.
/// </summary>
public readonly record struct LookSettings(
    float Intensity,
    float TrailLength,
    float HullGlow,
    float Debris = 1f,
    float Saturation = 1f,
    float TrailBrightness = 1f,
    float ShockBrightness = 1f,
    float Streakiness = 1f,
    float FlowSpeed = 1f,
    float LightStrength = 1f,
    float SparkBrightness = 1f,
    float SparkLength = 1f,
    float SparkSize = 1f,
    float StreamerLength = 1f,
    float StreamerBrightness = 1f,
    float FrontOpacity = 1f,
    float TrailOpacity = 1f,
    float FarGlow = 1f,
    float FarStart = LookSettings.DefaultFarStart,
    float StreamerCount = 1f,
    float StreamerWidth = 1f,
    float StreamerTaper = 1f,
    float StreamerVariation = 1f,
    float PlumeGlow = 1f)
{
    /// <summary>The most a plain multiplier among them can be: intensity, trail length, hull glow, debris, trail
    /// brightness, light strength and the three spark settings.</summary>
    public const float MaxMultiplier = 10f;

    /// <summary>The number of streamers over the quality's own, their width at the root, and how much they narrow from
    /// there: 0 not at all, 1 evenly, above 1 sooner.</summary>
    public const float MinStreamerCount = 0.25f, MaxStreamerCount = 4f;

    public const float MinStreamerWidth = 0.25f, MaxStreamerWidth = 4f;

    public const float MaxStreamerTaper = 4f;

    /// <summary>0 is even streamers all round the craft, 1 clusters, gaps and a side that leads for a while.</summary>
    public const float MaxStreamerVariation = 3f;

    /// <summary>0 leaves the streamers apart, with the dark between them.</summary>
    public const float MaxPlumeGlow = 4f;

    /// <summary>0 is white at the same luminance, 1 the gas's own colour, above 1 more vivid than that.</summary>
    public const float MaxSaturation = 3f;

    /// <summary>0 is an even glow, 1 the streak contrast of the air, 2 full contrast in any air.</summary>
    public const float MaxStreakiness = 2f;

    /// <summary>The streaming speed of the gas, and so the pace of every motion of the effect, at most four times
    /// the calibrated one.</summary>
    public const float MaxFlowSpeed = 4f;

    /// <summary>Denser gas than this hides more than its own glow replaces, and turns into dark ribbons by day.</summary>
    public const float MaxOpacity = 5f;

    /// <summary>How strongly the glow rises with distance, and from how many sizes of the vehicle away
    /// (<see cref="FarLook.StartRadii"/> body radii each). The default start is where the body's radius is 0.7% of
    /// the view's height: nearer than that a craft looks the same at every distance.</summary>
    public const float MaxFarGlow = 2f, MinFarStart = 5f, MaxFarStart = 200f, DefaultFarStart = 15f;

    /// <summary>All at 1, the far start at its default.</summary>
    public static LookSettings Default => new(1f, 1f, 1f, 1f);
}

/// <summary>
/// The per-vehicle outputs of <see cref="PlasmaLookSolver.Solve"/> that are not part of the push constants.
/// </summary>
/// <param name="Visible">Whether anything (plasma or hull glow) should be drawn.</param>
/// <param name="ScrollRate">Streak scroll rate in body radii per second (the caller integrates it into the phase).</param>
/// <param name="LightColor">Point-light colour: the shock tint, linear, max-normalised.</param>
/// <param name="LightIntensity">Light level: proportional to the shock radiance magnitude, 0 when nothing is
/// visible.</param>
public readonly record struct PlasmaLook(bool Visible, float ScrollRate, Vector3 LightColor, float LightIntensity);

/// <summary>
/// Every tunable constant of the look mapping (DESIGN 4.4) and the brightness calibration (DESIGN 4.3 step 5),
/// in one place. All of them are estimates to be tuned by eye in the game (DESIGN 9).
/// </summary>
public static class LookTuning
{
    // Brightness calibration (entry-physics 7.3).

    /// <summary>L0: log10 of emitting column x emission at the visibility floor (Starship onset near 100 km).</summary>
    public const double BrightnessFloorLog = -12.5;

    /// <summary>L1: the log10 at which brightness saturates (Apollo, Venus and Galileo class).</summary>
    public const double BrightnessCeilingLog = -5.0;

    /// <summary>
    /// x_ref of the trace-carbon factor x_C^3/(x_C^3 + x_ref^3) on the carbon radicals CH, CN and C2, with x_C the
    /// carbon atoms per molecule of mixture. Not in the research: its model was calibrated on compositions without
    /// traces, and with the game's 420 ppm CO2 Earth turns CN-violet (B 0.28 at 100 km) while the 0.1-0.5 % methane
    /// of the gas giants makes them glow at 15 km/s. Trace radicals radiate far below Boltzmann (formation-limited,
    /// quenched; even Titan's CN is about 10x sub-Boltzmann), so traces are switched off smoothly: Earth 4e-5,
    /// Jupiter 2e-3, Saturn 0.03, Titan (5.7 % CH4) 0.98, Mars and Venus 1.
    /// </summary>
    public const double TraceCarbonReference = 0.015;

    // Shock layer.

    /// <summary>
    /// Shock radiance = tint * ShockGain * B^RadianceExponent * intensity. Calibrated by eye against the game's
    /// display transform (it clips each channel near 1.17): a low-orbit return at peak heating (B 0.42) has a core
    /// that just clips and a wake that keeps its hue; a lunar return (B 0.8) is white-hot at the head.
    /// </summary>
    public const float ShockGain = 12f;

    /// <summary>
    /// Exponent of B in the shock and wake radiance (0.76 at B 0.1, 4.2 at B 0.42, 9.2 at B 0.8). Close to linear
    /// because B is already logarithmic in the physical luminosity; at the visibility threshold (B 0.004) the
    /// shock still draws 0.016.
    /// </summary>
    public const float RadianceExponent = 1.2f;

    /// <summary>Standoff = max(StandoffShock * physical standoff + StandoffMeanFreePaths * lambda, StandoffMin * R_ref) ...</summary>
    public const float StandoffShock = 2.5f;

    /// <summary>Mean free paths added to the drawn standoff (rarefied shocks are thick).</summary>
    public const float StandoffMeanFreePaths = 3f;

    /// <summary>Floor of the drawn standoff as a fraction of the reference radius.</summary>
    public const float StandoffMin = 0.07f;

    /// <summary>... capped at StandoffMax * R_ref.</summary>
    public const float StandoffMax = 0.6f;

    // Wake.

    /// <summary>Wake radiance = mix(tint, afterglow, WakeAfterglowMix) * WakeGain * B^RadianceExponent * intensity.</summary>
    public const float WakeGain = 16f;

    public const float WakeAfterglowMix = 0.55f;

    /// <summary>
    /// Share of <see cref="WakeAfterglowMix"/> left in thin air, rising to all of it in dense air on the scale the
    /// streak contrast uses (ContrastLogOffset, ContrastLogRange). The afterglow comes from recombination, which
    /// needs collisions; high up, the wake is the shock layer's own glow carried downstream, so head and trail
    /// share one colour, as recordings of an entry at 85 to 100 km show (docs/reference). Estimate.
    /// </summary>
    public const float WakeAfterglowThin = 0.25f;

    /// <summary>Softening of the composition's afterglow colour toward white.</summary>
    public const float AfterglowSoftening = 0.2f;

    /// <summary>Colour of the soot / hot-particle term added to the afterglow as the wall heats.</summary>
    public static readonly Vector3 SootColor = new(1.00f, 0.42f, 0.10f);

    /// <summary>Wall temperature (K) where the soot term starts ...</summary>
    public const float SootOnsetTemperature = 1600f;

    /// <summary>... and where it reaches <see cref="SootStrength"/> (relative to the max-normalised afterglow).</summary>
    public const float SootFullTemperature = 3000f;

    public const float SootStrength = 0.35f;

    /// <summary>
    /// Trail length = sqrt(R_major * R_minor) * (TrailLengthBase + TrailLengthPerBrightness * B) * fast boost * trail
    /// setting.
    /// </summary>
    public const float TrailLengthBase = 6f;

    public const float TrailLengthPerBrightness = 34f;

    /// <summary>Fast boost = 1 + WakeFastBoost * saturate((V - WakeFastOnset) / WakeFastRange).</summary>
    public const float WakeFastBoost = 0.8f;

    public const float WakeFastOnset = 9000f;

    public const float WakeFastRange = 5000f;

    /// <summary>Length of the longest streamers over the trail's at a trail setting of 1: a few run nearly all the way
    /// back, most end in its first third.</summary>
    public const float StreamerReach = 0.85f;

    /// <summary>Points on the hull that streamers and sparks start from.</summary>
    public const int SurfacePoints = 512;

    /// <summary>Places along the path of a streamer. Sync with STREAM_POINTS in Content/SkyFawkes/Streams.glsl.</summary>
    public const int StreamPoints = 24;

    // How much of those radiances the gas gives off over its depth, per body radius of it: the box's cells differ in
    // size from craft to craft and with the distance, and the glow must not.

    public const float LayerGlow = 9f;

    public const float TrailGlow = 0.18f;

    /// <summary>Radiance of a streamer's root over the shock layer's, and of a spark's head.</summary>
    public const float StreamerGlow = 0.06f;

    public const float SparkGlow = 0.5f;

    /// <summary>Optical depth, against the scene behind, of one body radius of the hottest layer and of fresh trail gas:
    /// how much they hide at opacity 1. A streamer's is per its own radiance scale.</summary>
    public const float LayerDepth = 12f;

    public const float TrailDepth = 7f;
    public const float StreamerDepth = 8f;

    /// <summary>Half-width of a streamer at its root over the body's radius, when all points shed one.</summary>
    public const float StreamerWidth = 0.11f;

    /// <summary>Most by which fewer streamers make up for it in width, squared: far away there are too few to fill the
    /// trail, and they would turn into a blob.</summary>
    public const float StreamerWidening = 12f;

    // Streaks.

    /// <summary>Streak contrast = mix(ContrastThin, ContrastDense, saturate((log10 rho + ContrastLogOffset) /
    /// ContrastLogRange)) * (1 - ContrastRarefactionCut * rarefaction).</summary>
    public const float ContrastThin = 0.45f;

    public const float ContrastDense = 0.9f;

    public const float ContrastLogOffset = 5.5f;

    public const float ContrastLogRange = 2f;

    public const float ContrastRarefactionCut = 0.7f;

    /// <summary>Raggedness = mix(RaggednessContinuum, RaggednessRarefied, rarefaction).</summary>
    public const float RaggednessContinuum = 0.45f;

    public const float RaggednessRarefied = 0.25f;

    /// <summary>
    /// Scroll rate = ScrollCalm + ScrollTurbulent * smoothstep(TurbulenceOnset, TurbulenceFull, B)
    /// + ScrollPerBrightness * B, body radii per second: how fast the gas appears to stream past, which also sets
    /// the pace of every other motion of the effect. Recordings of real entries (docs/reference) show a smooth,
    /// steady sheet of glow at onset that starts to burst and flicker as the air thickens and is new in every
    /// 30 fps frame at full heating. The real flow covers thousands of radii a second, which no frame rate can show
    /// as motion; at the full rate here the large features still read as streaming and the fine ones flicker, and
    /// the change from one 30 fps frame to the next (8 to 10 % of the lit picture) falls between the two
    /// recordings. All estimates, set by eye and by that measure.
    /// </summary>
    public const float ScrollCalm = 6f;

    public const float ScrollTurbulent = 42f;

    public const float ScrollPerBrightness = 48f;

    /// <summary>Brightness below which the glow is calm ...</summary>
    public const float TurbulenceOnsetBrightness = 0.05f;

    /// <summary>... and from which it is fully turbulent.</summary>
    public const float TurbulenceFullBrightness = 0.25f;

    // Hull incandescence (scene units: 1 is about 1e5 cd/m^2).

    /// <summary>Hull luminance = HullLuminanceScale * exp(HullLuminanceTheta * (1/HullReferenceTemperature - 1/T_w)).</summary>
    public const double HullLuminanceScale = 6.0;

    public const double HullLuminanceTheta = 25924.0;

    public const double HullReferenceTemperature = 2042.0;

    /// <summary>Above 1 the hull luminance is compressed to 1 + HullCompression * log10(L).</summary>
    public const double HullCompression = 1.5;

    // Visibility and light.

    /// <summary>The plasma is drawn above this brightness ...</summary>
    public const float VisibleBrightness = 0.004f;

    /// <summary>... and the hull above this radiance (peak channel).</summary>
    public const float VisibleHullRadiance = 0.01f;

    /// <summary>Light level per unit of shock radiance magnitude (peak channel); the renderer scales it by the
    /// body's size to get the game's light units.</summary>
    public const float LightGain = 1f;

    // Light flicker (LightFlicker). The light comes from the plasma, so it surges and flickers with it. Frequencies
    // are in cycles per phase unit, like the sparks' flicker: the phase advances at the scroll rate, about 70 body
    // radii a second at the peak heating of a low-orbit return (B 0.42: 68), so the flicker keeps pace with the
    // drawn motion, stops when the game is paused and follows time warp up to the clock's cap.

    /// <summary>The most the light swings either side of its level once the glow is turbulent (from
    /// <see cref="TurbulenceFullBrightness"/>): 0.25 is a quarter up or down at worst and about 8 % RMS. At the onset
    /// of the glow (<see cref="TurbulenceOnsetBrightness"/>) the light is steady, as the drawn sheet of glow is.
    /// A cabin's window lights flicker twice as deep (the renderer's WindowFlickerScale), which from the seat of the
    /// test capsule makes the cabin's light vary about as much as the window does (DESIGN 9.1).</summary>
    public const float LightFlickerDepth = 0.25f;

    /// <summary>Share of the swing carried by the slow surges; the rest is the fast jitter. The surges are what the eye
    /// reads as the glow breathing, and jitter that large would read as a strobe.</summary>
    public const float LightSurgeShare = 0.7f;

    /// <summary>Middle frequency of the three slow surges: about 1 Hz at 68 phase units a second, the three spanning
    /// 0.5 to 2 Hz. The gust clock that reshapes the drawn envelope runs at 0.04 per phase unit (shaders'
    /// SF_GUST_RATE), so a surge lasts a few of its cells, as the tongues and bulges of the wake do.</summary>
    public const float LightSurgeFrequency = 0.0145f;

    /// <summary>Middle frequency of the three jitter terms: about 7.5 Hz at 68 phase units a second, the three spanning
    /// 5 to 12 Hz, at the slow end of the sparks' flicker (0.1 to 0.32 cycles per phase unit).</summary>
    public const float LightJitterFrequency = 0.11f;

    // Debris streaks (sparks). Spark rate = min(smoothstep(onset, full, T_w) * smoothstep(0, full, q)
    // * (1 - smoothstep(onset, limit, rarefaction)) * debris setting, MaxSparkRate) * smoothstep(VisibleBrightness,
    // SparkFullBrightness, B): 0 while no plasma is drawn, and coming in with it. At a debris setting of 1 it is at
    // most 1, the hottest places shedding in every life of their slots; above 1 it goes on rising, so cooler places
    // shed too, and the slots drawn grow with the setting (PlasmaLookSolver.SparkSlots).

    /// <summary>The most the spark rate can be: the debris setting's maximum times a rate of 1.</summary>
    public const float MaxSparkRate = 10f;

    /// <summary>The most sparks drawn for one vehicle and view.</summary>
    public const int MaxSparks = 4 * SurfacePoints;

    /// <summary>Brightness at which the sparks are at their full rate. Below the brightness at which plasma is drawn
    /// there are none, and at the end of an entry the wall is still hot and the air dense when the glow goes out
    /// (near Mach 9): without this the sparks stopped and started at more than half their full rate as the brightness
    /// crossed that line.</summary>
    public const float SparkFullBrightness = 0.1f;

    /// <summary>Wall temperature (K) below which nothing breaks off. An estimate: charring ablators and tile
    /// coatings start to shed somewhere around here; not taken from measurements.</summary>
    public const float SparkWallOnsetTemperature = 700f;

    /// <summary>Wall temperature (K) at which the wall term reaches 1. An estimate, like the onset.</summary>
    public const float SparkWallFullTemperature = 1800f;

    /// <summary>Dynamic pressure 0.5 rho V^2 (Pa) at which the pressure term reaches 1 (a smoothstep from 0). An
    /// estimate: "a few kPa", where peak heating of a low-orbit return sits.</summary>
    public const float SparkPressureFull = 3000f;

    /// <summary>Rarefaction (3 lambda / (standoff + 3 lambda)) at which sparks start to thin out. An estimate: in thin
    /// air the heating and the shear that tear bits off fall away.</summary>
    public const float SparkRarefactionOnset = 0.1f;

    /// <summary>Rarefaction at which no sparks are left. An estimate, like the onset.</summary>
    public const float SparkRarefactionLimit = 0.5f;
}
