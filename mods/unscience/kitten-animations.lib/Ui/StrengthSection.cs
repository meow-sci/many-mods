using System;
using MeowSci.Ui;

namespace MeowSci.KittenAnimationsLib.Ui;

/// <summary>
/// Per-processor animation strength. Each row is a switch that takes the value off the game, then the
/// value the mod holds; the driver re-applies them every frame from the pose prefix, because the
/// game rewrites several of these itself.
/// </summary>
internal static class StrengthSection
{
    public static void Render(AnimationUiContext ctx)
    {
        var driver = ctx.Driver;
        var processors = ctx.Processors;
        ConsoleUi.Hint("Switch a row on to take it over from the game.");
        ConsoleUi.Gap();

        Row("ka-ears", "Ear motion", processors.Ear != null, processors.Ear?.ExpressionWeight,
            driver.OverrideEarWeight, v => driver.OverrideEarWeight = v,
            driver.EarWeight, 0f, 1f, 2, "", v => driver.EarWeight = v,
            "1 is the full ear pose. At 0 the ears only follow the body.");
        Row("ka-eye-angle", "Eye turn limit", processors.Eye != null, null,
            driver.OverrideEyeLookAngle, v => driver.OverrideEyeLookAngle = v,
            driver.EyeLookAngleDeg, 0f, 90f, 0, "°", v => driver.EyeLookAngleDeg = v,
            "How far the eyes turn to follow the camera. The game uses 30.");
        Row("ka-eye-pitch", "Eye tilt", processors.Eye != null, null,
            driver.OverrideEyePitch, v => driver.OverrideEyePitch = v,
            driver.EyePitchDeg, -90f, 90f, 0, "°", v => driver.EyePitchDeg = v,
            "Where straight ahead is. The game changes it on ladders and while swimming.");
        Row("ka-mood", $"Mood face ({ctx.Avatar.Personality})", processors.Personality != null, processors.Personality?.ExpressionWeight,
            driver.OverridePersonalityWeight, v => driver.OverridePersonalityWeight = v,
            driver.PersonalityWeight, 0f, 1f, 2, "", v => driver.PersonalityWeight = v,
            "The face that goes with the kitten's personality. Neutral kittens have none.");
        Row("ka-scared", "Scared face limit", processors.Reactive != null, processors.Reactive?.ExpressionWeight,
            driver.LimitReactiveExpression, v => driver.LimitReactiveExpression = v,
            driver.ReactiveExpressionMax, 0f, 1f, 2, "", v => driver.ReactiveExpressionMax = v,
            "How scared the kitten may look when it is thrown about. 0 is never.");
    }

    private static void Row(string id, string label, bool available, float? live,
                            bool enabled, Action<bool> applyEnabled,
                            float value, float min, float max, int decimals, string unit, Action<float> applyValue,
                            string tip)
    {
        if (!available)
        {
            ConsoleUi.Readout(label, "Not on this kitten", tip);
            return;
        }
        if (live is { } now) tip += $"\nNow: {ConsoleUi.Number(now, 2)}";
        if (ConsoleUi.CheckboxRow(label, id, ref enabled, tip)) applyEnabled(enabled);
        if (enabled && ConsoleUi.SliderRow("", id + "-value", ref value, min, max, decimals, unit)) applyValue(value);
    }
}
