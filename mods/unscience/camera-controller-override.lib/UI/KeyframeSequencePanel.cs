using System;
using System.Linq;
using Brutal.ImGuiApi;
using MeowSci.CameraControllerOverrideLib.Animation;
using MeowSci.KsaAbstractions;
using MeowSci.Ui;

namespace MeowSci.CameraControllerOverrideLib.UI;

/// <summary>The sequence page: playback, what happens at its end, and the moves in order.</summary>
internal static class KeyframeSequencePanel
{
    private static readonly string[] EasingNames = { "NONE", "IN", "OUT", "BOTH" };
    private static readonly string[] MoveButtons = { "UP", "DOWN", "REMOVE" };

    public static void Render(KeyframeSequencePlayer player)
    {
        RenderPlayback(player);

        ConsoleUi.Section("At the end");
        bool returns = player.ReturnToStartEnabled;
        if (ConsoleUi.CheckboxRow("Return to the start", "cco-return", ref returns)) player.ReturnToStartEnabled = returns;
        ImGui.BeginDisabled(!returns);
        double duration = player.ReturnToStartDuration;
        if (ConsoleUi.DragRow("Duration", "cco-return-duration", ref duration, 1.0, 10.0, 0.1f, 1, " s")) player.ReturnToStartDuration = duration;
        int easing = (int)player.ReturnToStartEasing;
        float start = (float)player.ReturnToStartEasingPowerStart, end = (float)player.ReturnToStartEasingPowerEnd;
        if (EasingRows("cco-return-easing", ref easing, ref start, ref end))
        {
            player.ReturnToStartEasing = (EasingType)easing;
            player.ReturnToStartEasingPowerStart = start;
            player.ReturnToStartEasingPowerEnd = end;
        }
        ImGui.EndDisabled();

        ConsoleUi.Section($"Moves ({player.Keyframes.Count})");
        if (player.Keyframes.Count == 0) ConsoleUi.Hint("Add moves on the Moves tab.");
        for (int i = 0; i < player.Keyframes.Count; i++)
        {
            var move = player.Keyframes[i].Animation;
            bool current = player.State == PlaybackState.Playing && player.CurrentKeyframeIndex == i;
            string settings = string.Join("\n", move.GetDisplayProperties()?.Select(p => $"{p.Key}: {p.Value}") ?? Array.Empty<string>());
            int pressed = ConsoleUi.ActionRow($"{i + 1}. {move.Name}", ConsoleUi.Number(move.DurationSeconds, 1, current ? " s, playing" : " s"),
                $"cco-step-{i}", MoveButtons, danger: true, tip: settings.Length > 0 ? settings : null);
            if (pressed == 0 && i > 0) player.MoveKeyframe(i, i - 1);
            else if (pressed == 1 && i < player.Keyframes.Count - 1) player.MoveKeyframe(i, i + 1);
            else if (pressed == 2) player.RemoveKeyframe(i--);
        }
        if (player.Keyframes.Count == 0) return;
        ConsoleUi.Gap();
        if (ConsoleUi.Button("CLEAR SEQUENCE", ConsoleUi.ButtonColumn(2), ConsoleButton.Danger, "cco-clear")) player.Clear();
    }

    /// <summary>State, progress, and the playback buttons.</summary>
    public static void RenderPlayback(KeyframeSequencePlayer player)
    {
        ConsoleUi.Section("Playback", first: true);
        bool any = player.Keyframes.Count > 0;
        string state = player.IsReturningToStart ? "Returning to the start"
            : player.State == PlaybackState.Stopped ? "Stopped"
            : $"{(player.State == PlaybackState.Playing ? "Playing" : "Paused")} {player.CurrentKeyframeIndex + 1} of {player.Keyframes.Count}";
        ConsoleUi.Readout("State", state);

        double elapsed = player.IsReturningToStart ? player.ReturnElapsedTime : player.TotalElapsedTime;
        double total = player.IsReturningToStart ? player.ReturnToStartDuration : player.TotalDuration;
        ConsoleUi.Progress(total > 0 ? elapsed / total : 0, $"{ConsoleUi.Number(elapsed, 1)} / {ConsoleUi.Number(total, 1, " s")}");
        ConsoleUi.Gap();

        bool playing = player.State == PlaybackState.Playing, paused = player.State == PlaybackState.Paused;
        float width = ConsoleUi.ButtonColumn(2);
        if (playing)
        {
            if (ConsoleUi.Button("PAUSE", width, id: "cco-play")) player.Pause();
        }
        else if (ConsoleUi.Button(paused ? "RESUME" : "PLAY", width, ConsoleButton.Primary, "cco-play", any))
        {
            if (paused) player.Resume();
            else player.Play();
        }
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("STOP", width, id: "cco-stop", enabled: player.State != PlaybackState.Stopped)) player.Stop();
    }

    /// <summary>How a move starts and ends: the easing, and the strength at the ends it eases.</summary>
    public static bool EasingRows(string id, ref int easing, ref float powerStart, ref float powerEnd)
    {
        bool changed = ConsoleUi.ChoiceRow("Ease", id, EasingNames, ref easing, "Slow at the start, at the end, or both.");
        var type = (EasingType)easing;
        if (type is EasingType.EaseIn or EasingType.EaseInOut)
            changed |= ConsoleUi.DragRow("Start strength", id + "-start", ref powerStart, 1f, 6f, 0.1f, 1);
        if (type is EasingType.EaseOut or EasingType.EaseInOut)
            changed |= ConsoleUi.DragRow("End strength", id + "-end", ref powerEnd, 1f, 6f, 0.1f, 1);
        return changed;
    }
}
