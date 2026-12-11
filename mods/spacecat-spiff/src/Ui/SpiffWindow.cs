using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>
/// The Spacecat Spiff window, in the game's console style: the two buttons that turn the flown EVA kitten into a
/// Spacecat Spiff (in the editor, or right where it is), and, once it is one, engines, the stability assist and
/// "Back to EVA". A short muted line under the buttons says why they are disabled. Game thread only.
/// </summary>
internal sealed class SpiffWindow
{
    private const string Signature = "MSC-SPF";
    private const long MessageMilliseconds = 2500;
    private static readonly string[] AssistLabels = ["OFF", "HOLD", "UPRIGHT"];

    private readonly SpiffController _controller;
    private string? _thugError;

    public SpiffWindow(SpiffController controller) => _controller = controller;

    public bool Visible { get; set; }

    public void Toggle() => Visible = !Visible;

    /// <summary>Centre of each button as last drawn, in pixels from the game window's top-left corner (what the
    /// harness's <c>ui.pointer</c> takes): "LoadEditor", "Transmogrify", "Undo", "Engines", "ThugLife".</summary>
    public static Dictionary<string, float2> UiPoints { get; } = new();

    /// <summary>The hint shown under the buttons last frame (the harness reads it).</summary>
    public static string LastHint { get; private set; } = "";

    public void Draw()
    {
        if (!Visible) return;
        var viewport = ImGui.GetMainViewport();
        var workSize = viewport.WorkSize;
        float em = ImGui.GetFontSize();
        ImGui.SetNextWindowPos(viewport.WorkPos + new float2(workSize.X * 0.78f, workSize.Y * 0.20f),
            ImGuiCond.FirstUseEver, new float2(1f, 0f));
        bool open = Visible;
        var initial = new float2(MathF.Min(25f * em, workSize.X), MathF.Min(29f * em, workSize.Y));
        if (!ConsoleStyle.BeginWindow("spacecat-spiff", "SPACECAT SPIFF", Signature, ref open, initial,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            return; // it has already ended the window
        try
        {
            ConsoleStyle.BeginBody("spiff-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                var kitten = SpiffController.Target;
                if (kitten != null && _controller.IsEnabled(kitten)) DrawFlying(kitten);
                else DrawPromote(kitten);
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            ConsoleStyle.BeginFooter();
            if (_controller.IsPending) ConsoleStyle.FooterStatus("Working...", pending: true);
            else if (_controller.Status.Length > 0 && Environment.TickCount64 - _controller.StatusTicks < MessageMilliseconds)
                ConsoleStyle.FooterStatus(_controller.Status, pending: false);
            ConsoleStyle.EndFooter();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
        if (!open) Visible = false;
    }

    private void DrawPromote(KittenEva? kitten)
    {
        bool can = _controller.CanPromote(kitten, out var hint);
        LastHint = hint;
        Section("Suit Up");
        if (kitten != null) Row("Kitten", kitten.Id);

        var size = new float2(MathF.Max(1f, ConsoleStyle.ContentAvailWidth()), ConsoleWidgets.ButtonHeight);
        if (!can) ImGui.BeginDisabled();
        if (Track("Transmogrify", ConsoleWidgets.PrimaryButton("Transmogrify Now!", "Transmogrify", size))
            && can && kitten != null)
            _controller.RequestTransmogrify(kitten);
        ConsoleWidgets.ItemTooltip("Hidden tank and foot rockets, right here.");
        Gap();
        if (Track("LoadEditor", ConsoleWidgets.Button("Transmogrify in Editor", "LoadEditor", size)) && can && kitten != null)
            _controller.RequestLoadInEditor(kitten);
        ConsoleWidgets.ItemTooltip("Same parts, then tweak them in the editor. Flies when you exit.");
        if (!can) ImGui.EndDisabled();
        if (hint.Length > 0) Hint(hint);

        if (kitten != null && _controller.IsConfigured(kitten) && !Program.IsEditorOpen)
        {
            Gap();
            DrawUndo(kitten);
        }
        DrawThugLife(kitten);
    }

    private void DrawFlying(KittenEva kitten)
    {
        LastHint = "";
        var t = SpiffTelemetry.Of(kitten);
        Section("Spacecat Spiff");
        Row("Kitten", kitten.Id);
        Row("Fuel", Percent(t.FuelFraction));
        Row("TWR", $"{t.TwrAtMin:0.0} - {t.TwrAtMax:0.0}");
        Row("Tilt", double.IsFinite(t.TiltDeg) ? $"{t.TiltDeg:0} deg" : "-");

        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var half = new float2(MathF.Max(1f, (ConsoleStyle.ContentAvailWidth() - spacing) / 2f), ConsoleWidgets.ButtonHeight);
        bool lit = t.LiveThrustN > 0;
        Gap();
        bool busy = _controller.IsPending || Program.IsEditorOpen;
        if (busy) ImGui.BeginDisabled();
        if (lit)
        {
            if (Track("Engines", ConsoleWidgets.Button("Engines off", "Engines", half)) && !busy)
                _controller.RequestEngines(kitten, ignite: false);
        }
        else if (Track("Engines", ConsoleWidgets.PositiveButton("Ignite", "Engines", half)) && !busy)
            _controller.RequestEngines(kitten, ignite: true);
        ImGui.SameLine(0f, spacing);
        if (Track("Undo", ConsoleWidgets.DangerButton("Back to EVA", "Undo", half)) && !busy)
            _controller.RequestUndo(kitten);
        if (busy) ImGui.EndDisabled();
        Hint("Up/Down arrows throttle. WASD steers, Q/E rolls.");

        Section("Stability Assist");
        int active = (int)_controller.Assist;
        int picked = ConsoleWidgets.Segmented("spiff-assist", AssistLabels, active);
        if (picked != active && picked >= 0) _controller.Assist = (SpiffAssist)picked;
        ConsoleWidgets.ItemTooltip("When you let go of the steering keys: nothing, stop turning, or stand back up.");
        DrawThugLife(kitten);
    }

    /// <summary>"Thug Life": the default button colour when off, the primary colour while the sunglasses are on (or
    /// sliding on). Shown whenever a flown EVA kitten is the target, outside the editor.</summary>
    private void DrawThugLife(KittenEva? kitten)
    {
        var thug = SpiffThugLife.Instance;
        if (thug == null || kitten == null || Program.IsEditorOpen || !ReferenceEquals(Program.ControlledVehicle, kitten))
            return;
        Gap();
        var size = new float2(MathF.Max(1f, ConsoleStyle.ContentAvailWidth()), ConsoleWidgets.ButtonHeight);
        bool on = thug.IsOnFor(kitten);
        bool pressed = on
            ? ConsoleWidgets.PrimaryButton("Thug Life", "ThugLife", size)
            : ConsoleWidgets.Button("Thug Life", "ThugLife", size);
        if (Track("ThugLife", pressed)) _thugError = thug.Toggle(kitten) ? null : thug.LastError;
        if (_thugError != null) Hint(_thugError);
    }

    private void DrawUndo(KittenEva kitten)
    {
        bool can = _controller.CanUndo(kitten, out var hint);
        var size = new float2(MathF.Max(1f, ConsoleStyle.ContentAvailWidth()), ConsoleWidgets.ButtonHeight);
        if (!can) ImGui.BeginDisabled();
        if (Track("Undo", ConsoleWidgets.DangerButton("Back to EVA", "Undo", size)) && can)
            _controller.RequestUndo(kitten);
        if (!can) ImGui.EndDisabled();
        if (hint.Length > 0) Hint(hint);
    }

    private static bool Track(string key, bool pressed)
    {
        UiPoints[key] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - ImGui.GetMainViewport().Pos;
        return pressed;
    }

    private static string Percent(double fraction) =>
        double.IsFinite(fraction) ? $"{Math.Clamp(fraction, 0, 1) * 100:0}%" : "-";

    private static void Row(string label, string value)
    {
        ConsoleWidgets.BeginRow(label);
        ConsoleWidgets.ValueText(value);
        ConsoleWidgets.EndRow();
    }

    private static void Hint(string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, ConsoleStyle.TextMuted);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
    }

    private static void Gap() => ImGui.Dummy(new float2(0f, ConsoleStyle.ContentPaddingPx));

    /// <summary>A section divider with an extra gap line above and below it.</summary>
    private static void Section(string title)
    {
        Gap();
        Gap();
        ConsoleWidgets.RegionHeader(title);
        Gap();
    }
}
