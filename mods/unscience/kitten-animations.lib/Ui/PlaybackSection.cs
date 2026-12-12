using MeowSci.Ui;

namespace MeowSci.KittenAnimationsLib.Ui;

/// <summary>What is playing, and the controls that take the body animation off the game.</summary>
internal static class PlaybackSection
{
    public static void Render(AnimationUiContext ctx)
    {
        var driver = ctx.Driver;
        bool hasClip = driver.ForcedAnimation != null;

        ConsoleUi.Readout("Playing", hasClip && driver.OverrideActive ? driver.ForcedLabel : $"{ctx.Kitten.LocomotionState.Mode} (game)",
            $"Control: {ctx.Kitten.ControlMode}\nSpeed: {ConsoleUi.Number(ctx.Kitten.LocomotionState.GroundSpeed, 2)} m/s\n"
            + $"Gravity: {ConsoleUi.Number(ctx.Kitten.LocomotionState.GravityMagnitude, 2)} m/s2\nPersonality: {ctx.Avatar.Personality}");

        float blend = driver.BlendTime;
        if (ConsoleUi.DragRow("Blend in", "ka-blend", ref blend, 0f, 2f, 0.01f, 2, " s")) driver.BlendTime = blend;
        float rate = driver.PlaybackRateScale;
        if (ConsoleUi.DragRow("Speed", "ka-rate", ref rate, 0f, 5f, 0.01f, 2, " x")) driver.PlaybackRateScale = rate;

        if (!hasClip)
        {
            ConsoleUi.Hint("The game animates this kitten. Pick an animation to take over.");
            return;
        }

        bool active = driver.OverrideActive;
        if (ConsoleUi.CheckboxRow("Hold this animation", "ka-override", ref active, "Off gives the body back to the game and keeps your pick."))
        {
            if (active) driver.OverrideActive = true;
            else driver.Release();
        }
        bool paused = driver.Paused;
        if (ConsoleUi.CheckboxRow("Freeze", "ka-pause", ref paused)) driver.Paused = paused;

        float column = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("RESTART", column, id: "ka-restart")) driver.Restart();
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("GIVE BACK TO GAME", column, id: "ka-clear")) driver.ClearClip();
    }
}
