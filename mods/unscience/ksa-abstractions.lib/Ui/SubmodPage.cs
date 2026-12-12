using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Internal;
using KSA;
using MeowSci.Ui;

namespace MeowSci.KsaAbstractions;

/// <summary>
/// A submod's panel as a page of a console-style window: its short name, one muted line on what it does, then its
/// <see cref="ISubmod.RenderContent"/>. The Unscience Toolbox and every submod's development window draw it, so a panel
/// is always inside <c>ConsoleStyle.PushWidgetStyle</c> and can use <c>ConsoleUi</c> and <c>ConsoleWidgets</c> directly.
/// </summary>
public static class SubmodPage
{
    private static readonly Dictionary<string, (string Title, string Topic)> Titles = new();

    /// <summary>"Blinky - LCD Grids" as its short title and its topic ("" when the name has none).</summary>
    public static (string Title, string Topic) TitleOf(ISubmod submod)
    {
        if (Titles.TryGetValue(submod.Name, out var known)) return known;
        string name = submod.Name;
        int cut = name.IndexOf(" - ", StringComparison.Ordinal);
        if (cut < 0) cut = name.IndexOf(" — ", StringComparison.Ordinal);
        return Titles[name] = cut < 0 ? (name, "") : (name[..cut], name[(cut + 3)..]);
    }

    /// <summary>
    /// Draws the page inside a window body. An exception from the panel is returned after ImGui's stacks are put back
    /// to where the panel started, and shown on the page, so the rest of the window is drawn normally.
    /// </summary>
    public static unsafe Exception? Draw(ISubmod submod, bool description = true)
    {
        var (title, topic) = TitleOf(submod);
        ConsoleStyle.PushLabelFont(1.35f);
        ImGui.TextColored(ConsoleStyle.TextPrimary, title);
        ConsoleStyle.PopFont();
        if (topic.Length > 0)
        {
            ImGui.SameLine(0f, ConsoleStyle.ContentPaddingPx * 1.5f);
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + ImGui.GetFontSize() * 0.3f);
            ImGui.TextColored(ConsoleStyle.TextMuted, topic);
        }
        if (description) ConsoleUi.Hint(submod.Tooltip);
        ConsoleUi.Gap();
        ConsoleUi.Gap();

        ImGuiErrorRecoveryState state = default;
        ImGui.Internal.ErrorRecoveryStoreState(&state);
        try
        {
            submod.RenderContent();
            return null;
        }
        catch (Exception ex)
        {
            Recover(&state);
            ConsoleUi.Error($"This panel failed: {ex.Message}");
            return ex;
        }
    }

    private static unsafe void Recover(ImGuiErrorRecoveryState* state)
    {
        // The recovery is the plan, not a fault: without this each missing Pop would be reported as one.
        var io = ImGui.GetIO();
        bool asserts = io.ConfigErrorRecoveryEnableAssert, tooltip = io.ConfigErrorRecoveryEnableTooltip;
        io.ConfigErrorRecoveryEnableAssert = false;
        io.ConfigErrorRecoveryEnableTooltip = false;
        ImGui.Internal.ErrorRecoveryTryToRecoverState(state);
        io.ConfigErrorRecoveryEnableAssert = asserts;
        io.ConfigErrorRecoveryEnableTooltip = tooltip;
        // ConsoleWidgets keeps the row it was in itself.
        if (ConsoleWidgets.RowControlWidth > 0f)
        {
            ConsoleWidgets.BeginRow("");
            ConsoleWidgets.EndRow();
        }
    }
}
