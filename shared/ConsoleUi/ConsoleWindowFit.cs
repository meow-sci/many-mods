using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace MeowSci.Ui;

/// <summary>
/// Fits a console window's height to its body's content when asked (first open, a new tab), so a short tab is not a
/// tall empty panel and a long one does not open scrolled; between requests the player's own resize stands. One per
/// window, game thread only:
/// <code>
/// var (size, cond) = _fit.Next(ConsoleUi.InitialSize(30f, 46f));
/// if (!ConsoleStyle.BeginWindow(id, title, sig, ref open, size, flags, cond)) return;
/// _fit.MeasureWindow();            // before BeginBody
/// ConsoleStyle.BeginBody(...); ... draw ...; _fit.MeasureBody(); ConsoleStyle.EndBody();
/// if (tabChanged) _fit.Request();
/// </code>
/// The new tab is measured on the frame it is first drawn and the window takes its height on the next.
/// </summary>
internal sealed class ConsoleWindowFit
{
    private float _windowWidth, _windowHeight, _chrome, _content;
    private bool _pending = true;

    /// <summary>The smallest fitted height, in font heights.</summary>
    public float MinHeightEm { get; init; } = 16f;

    /// <summary>Fit the window to its content once the body has been measured again. The measurement taken before the
    /// request is dropped: called at the top of a frame (a tab change noticed late), it was of the old tab.</summary>
    public void Request()
    {
        _pending = true;
        _content = 0f;
    }

    /// <summary>The size and condition to hand <c>ConsoleStyle.BeginWindow</c>: the fitted size once (with
    /// <see cref="ImGuiCond.Always"/>) after a request, otherwise <paramref name="initial"/> on first use.</summary>
    public (float2 Size, ImGuiCond Condition) Next(float2 initial)
    {
        if (!_pending || _content <= 0f || _windowWidth <= 0f) return (initial, ImGuiCond.FirstUseEver);
        _pending = false;
        var work = ImGui.GetMainViewport().WorkSize;
        float em = ImGui.GetFontSize();
        float height = MathF.Max(MinHeightEm * em, _chrome + _content);
        return (new float2(_windowWidth, MathF.Min(height, work.Y - 64f)), ImGuiCond.Always);
    }

    /// <summary>Call right after <c>BeginWindow</c> returned true, before <c>BeginBody</c>.</summary>
    public void MeasureWindow()
    {
        _windowWidth = ImGui.GetWindowWidth();
        _windowHeight = ImGui.GetWindowHeight();
    }

    /// <summary>Call inside the body after its last control, before <c>EndBody</c>.</summary>
    public void MeasureBody()
    {
        _chrome = _windowHeight - ImGui.GetWindowHeight();
        // The cursor is in window-local coordinates with the scroll included, so this is the content's full height,
        // plus the body's bottom padding.
        _content = ImGui.GetCursorPosY() + ImGui.GetStyle().WindowPadding.Y;
    }
}
