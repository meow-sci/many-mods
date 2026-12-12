using KSA;
using MeowSci.Ui;

namespace MeowSci.KittenAnimationsLib.Ui;

/// <summary>
/// The animation-facing slice of KittenLocomotionTuning.Current: clip blend time, playback-rate
/// clamps, the nominal clip speeds the game divides ground speed by, and the moonwalk/swim blend
/// ramps. These are global game tuning, not mod state; the game's own Debug menu has the full set.
/// </summary>
internal static class TuningSection
{
    public static void Render(AnimationUiContext ctx)
    {
        ref var tuning = ref KittenLocomotionTuning.Current;
        ConsoleUi.Hint("The game's own settings, for every kitten.");
        ConsoleUi.Gap();
        if (ConsoleUi.Button("RESET TO DEFAULTS", ConsoleUi.ButtonColumn(2), id: "ka-tuning-reset")) ResetAnimationTuning();

        ConsoleUi.Section("Blending");
        Field("Blend time", "ka-blend", ref tuning.AnimBlendTime, 0.005f, 0f, 2f, " s", "Between two animations.");
        Field("Idle below", "ka-idle", ref tuning.IdleSpeedThreshold, 0.005f, 0f, 2f, " m/s", "Slower than this the kitten stands still.");
        Field("Slowest playback", "ka-ratemin", ref tuning.PlaybackRateMin, 0.01f, 0f, 4f, " x", "The clips speed up and slow down with the kitten, within these limits.");
        Field("Fastest playback", "ka-ratemax", ref tuning.PlaybackRateMax, 0.01f, 0f, 8f, " x");

        ConsoleUi.Section("Clip speeds");
        Field("Walk", "ka-walkclip", ref tuning.WalkClipNominalSpeed, 0.01f, 0f, 10f, " m/s", "The ground speed each clip was made for. Lower plays it faster.");
        Field("Run", "ka-runclip", ref tuning.RunClipNominalSpeed, 0.01f, 0f, 15f, " m/s");
        Field("Ladder", "ka-ladderclip", ref tuning.LadderNominalSpeed, 0.01f, 0f, 5f, " m/s");
        Field("Tumble playback", "ka-tumbleclip", ref tuning.TumbleNominalSpeed, 0.01f, 0f, 5f, " x");

        ConsoleUi.Section("Low gravity");
        Field("Moon walk", "ka-mwalk", ref tuning.MoonwalkWalkNominalSpeed, 0.01f, 0f, 10f, " m/s");
        Field("Moon run", "ka-mrun", ref tuning.MoonwalkRunNominalSpeed, 0.01f, 0f, 15f, " m/s");
        Field("Starts below", "ka-mstart", ref tuning.MoonwalkStartGravity, 0.01f, 0f, 30f, " m/s2", "The gravity where the moon walk begins to mix in.");
        Field("Full below", "ka-mfull", ref tuning.MoonwalkFullGravity, 0.01f, 0f, 30f, " m/s2");
        Field("Playback", "ka-mscale", ref tuning.MoonwalkPlaybackScale, 0.01f, 0f, 3f, " x", "Below 1 gives the floaty slow-motion look.");

        ConsoleUi.Section("Swimming");
        Field("Swim", "ka-swimclip", ref tuning.NominalSwimAnimSpeed, 0.01f, 0f, 10f, " m/s");
        Field("Full stroke at", "ka-swimfull", ref tuning.SwimBlendFullSpeed, 0.01f, 0f, 10f, " m/s");
        Field("Stroke change", "ka-swimhl", ref tuning.SwimBlendHalfLife, 0.01f, 0f, 3f, " s", "Higher is lazier.");
        Field("Eye tilt", "ka-swimeye", ref tuning.SwimEyePitchFactor, 0.01f, 0f, 3f, " x", "How much the eyes follow the tilt of the body.");

        ConsoleUi.Section("Jumps and ladders");
        Field("Landing", "ka-land", ref tuning.JumpLandDuration, 0.01f, 0f, 3f, " s");
        Field("Ignore bounces", "ka-bounce", ref tuning.JumpLandBounceIgnoreTime, 0.01f, 0f, 3f, " s", "A hop this soon after landing does not start the flail again.");
        Field("Eye tilt on ladders", "ka-ladeye", ref tuning.LadderEyePitchDeg, 0.5f, -90f, 90f, "°");

        var catalog = ctx.Catalog;
        ConsoleUi.Section("Mixed in now");
        ConsoleUi.Readout("Moon walk", Weight(catalog.WalkPairSampler?.Weight));
        ConsoleUi.Readout("Moon run", Weight(catalog.RunPairSampler?.Weight));
        ConsoleUi.Readout("Swim stroke", Weight(catalog.SwimPairSampler?.Weight));
    }

    /// <summary>The range limits dragging only; a typed value may go past it, as in the game's own tuning window.</summary>
    private static void Field(string label, string id, ref float value, float speed, float min, float max, string unit, string? tip = null) =>
        ConsoleUi.DragFloatRow(label, id, ref value, min, max, speed, "%.3f", ConsoleUi.Number(value, 2, unit), tip, clamp: false);

    private static string Weight(float? value) => value.HasValue ? ConsoleUi.Number(value.Value * 100.0, 0, "%") : "None";

    private static void ResetAnimationTuning()
    {
        var defaults = KittenLocomotionTuning.Default;
        ref var current = ref KittenLocomotionTuning.Current;

        current.AnimBlendTime = defaults.AnimBlendTime;
        current.IdleSpeedThreshold = defaults.IdleSpeedThreshold;
        current.PlaybackRateMin = defaults.PlaybackRateMin;
        current.PlaybackRateMax = defaults.PlaybackRateMax;
        current.WalkClipNominalSpeed = defaults.WalkClipNominalSpeed;
        current.RunClipNominalSpeed = defaults.RunClipNominalSpeed;
        current.LadderNominalSpeed = defaults.LadderNominalSpeed;
        current.TumbleNominalSpeed = defaults.TumbleNominalSpeed;
        current.MoonwalkWalkNominalSpeed = defaults.MoonwalkWalkNominalSpeed;
        current.MoonwalkRunNominalSpeed = defaults.MoonwalkRunNominalSpeed;
        current.MoonwalkStartGravity = defaults.MoonwalkStartGravity;
        current.MoonwalkFullGravity = defaults.MoonwalkFullGravity;
        current.MoonwalkPlaybackScale = defaults.MoonwalkPlaybackScale;
        current.NominalSwimAnimSpeed = defaults.NominalSwimAnimSpeed;
        current.SwimBlendFullSpeed = defaults.SwimBlendFullSpeed;
        current.SwimBlendHalfLife = defaults.SwimBlendHalfLife;
        current.SwimEyePitchFactor = defaults.SwimEyePitchFactor;
        current.JumpLandDuration = defaults.JumpLandDuration;
        current.JumpLandBounceIgnoreTime = defaults.JumpLandBounceIgnoreTime;
        current.LadderEyePitchDeg = defaults.LadderEyePitchDeg;
    }
}
