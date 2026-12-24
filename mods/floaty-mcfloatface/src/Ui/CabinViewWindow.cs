using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.FloatyMcFloatface.Core;
using MeowSci.FloatyMcFloatface.Game;

namespace MeowSci.FloatyMcFloatface.Ui;

/// <summary>
/// The cabin view's own window, in the game's console style: the leased viewport's picture (KSA's own window for it
/// is skipped, <see cref="CabinViewport"/>), drag on it to look around from the same spot, and the
/// &lt; 1..10 &gt; vantage point buttons under it. Opened and closed by the Floaty window's Cabin View switch.
/// Game thread only.
/// </summary>
internal sealed class CabinViewWindow
{
    private const string Signature = "MSC-FLT";

    /// <summary>Frames the picture's size must hold before the viewport is rebuilt at it (KSA waits 10 too).</summary>
    private const int ResizeSettleFrames = 10;

    private readonly FloatyRuntime _runtime;
    private int2 _pendingSize;
    private int _stableFrames;

    /// <summary>The height the button row under the picture took last frame (its spacing included): the picture
    /// leaves that much room, so the body never needs to scroll.</summary>
    private float _controlsHeight;

    public CabinViewWindow(FloatyRuntime runtime) => _runtime = runtime;

    /// <summary>Whether a drag on the picture is turning the view (for the harness).</summary>
    public bool Dragging { get; private set; }

    public void Draw()
    {
        var view = _runtime.CabinView;
        if (view.Viewport is not { } viewport)
        {
            Dragging = false;
            return;
        }

        var em = ImGui.GetFontSize();
        var pad = ConsoleStyle.ContentPaddingPx;
        var controls = ConsoleWidgets.ButtonHeight + ConsoleStyle.FrameHeightPx + 2f * ImGui.GetStyle().ItemSpacing.Y;
        var initial = new float2(CabinViews.Width + 2f * pad,
            CabinViews.Height + controls + 2f * pad + ConsoleStyle.TitlebarHeight + ConsoleStyle.FooterHeight);
        if (view.JustOpened)
        {
            view.JustOpened = false;
            // Left of the Floaty window, top edges level, as far as the screen allows.
            var work = ImGui.GetMainViewport().WorkPos;
            var anchor = _runtime.Window.LastPos ?? work + new float2(ImGui.GetMainViewport().WorkSize.X * 0.5f, 0f);
            var pos = anchor - new float2(initial.X + 1.5f * em, 0f);
            ImGui.SetNextWindowPos(new float2(MathF.Max(work.X, pos.X), MathF.Max(work.Y, pos.Y)), ImGuiCond.Always);
            ImGui.SetNextWindowSize(initial, ImGuiCond.Always);
        }

        var open = true;
        if (!ConsoleStyle.BeginWindow("floaty-cabin-view", "CABIN VIEW", Signature, ref open, initial,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            return; // it has already ended the window
        try
        {
            // The body as ConsoleStyle.BeginBody lays it out, but never scrolling: the picture takes what the button
            // row leaves.
            var layout = ConsoleStyle.CurrentLayout;
            ConsoleStyle.BeginBody("floaty-cabin-view-body", layout.BodyPos + new float2(pad, pad),
                layout.BodySize - new float2(2f * pad, 2f * pad), ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
            ConsoleStyle.PushWidgetStyle();
            try
            {
                if (_controlsHeight <= 0f)
                    _controlsHeight = controls;
                var pictureBottom = DrawPicture(view, viewport, _controlsHeight);
                DrawButtons(view);
                HelpLine(DragHint);
                var measured = ImGui.GetItemRectMax().Y - pictureBottom;
                if (measured > 0f)
                    _controlsHeight = MathF.Ceiling(measured);
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
            ConsoleStyle.BeginFooter();
            var turned = view.Yaw != 0 || view.Pitch != 0;
            ConsoleStyle.FooterStatus($"{view.Index + 1}  {view.View.Name}{(turned ? "  (turned)" : "")}", pending: false);
            ConsoleStyle.EndFooter();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }
        if (!open)
        {
            Dragging = false;
            view.Hide();
        }
    }

    /// <summary>Draws the picture and returns its bottom edge (screen y).</summary>
    private float DrawPicture(CabinViewport view, IGameViewport viewport, float controls)
    {
        var avail = ImGui.GetContentRegionAvail();
        var size = new float2(MathF.Max(16f, MathF.Floor(avail.X)), MathF.Max(16f, MathF.Floor(avail.Y - controls)));
        Settle(viewport, new int2((int)size.X, (int)size.Y));

        var min = ImGui.GetCursorScreenPos();
        viewport.SetPosition(min);
        viewport.ImGuiId = ImGui.GetWindowViewport().ID;
        ImGui.Image(viewport.ImGuiTexture, size, (float2?)null, (float2?)null);
        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton("##floaty_cabin_view_look"u8, size);
        SpawnerWindow.UiPoints["CabinViewPicture"] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - ImGui.GetMainViewport().Pos;
        Dragging = ImGui.IsItemActive();
        if (Dragging)
        {
            // Mouse-look, as KSA's IVA camera: the view turns the way the pointer moves, a picture height per
            // field of view.
            var delta = ImGui.GetIO().MouseDelta;
            var degreesPerPixel = CabinViews.FieldOfView / size.Y;
            if (delta.X != 0f || delta.Y != 0f)
                view.Look(delta.X * degreesPerPixel, -delta.Y * degreesPerPixel);
        }
        else if (ImGui.IsItemHovered())
        {
            ConsoleWidgets.ItemTooltip("Drag to look around. Pick a view below to snap back.");
        }
        return min.Y + size.Y;
    }

    private static void DrawButtons(CabinViewport view)
    {
        // < > 1 2 3 ... 10 in one row.
        var spacing = MathF.Max(2f, ImGui.GetStyle().ItemSpacing.X * 0.5f);
        var count = CabinViews.Count + 2;
        var width = (ImGui.GetContentRegionAvail().X - (count - 1) * spacing) / count;
        var size = new float2(MathF.Max(1f, width), ConsoleWidgets.ButtonHeight);
        if (ViewButton("<", "ViewPrev", size, false))
            view.Previous();
        ConsoleWidgets.ItemTooltip("The previous vantage point.");
        ImGui.SameLine(0f, spacing);
        if (ViewButton(">", "ViewNext", size, false))
            view.Next();
        ConsoleWidgets.ItemTooltip("The next vantage point.");
        for (var i = 0; i < CabinViews.Count; i++)
        {
            ImGui.SameLine(0f, spacing);
            if (ViewButton((i + 1).ToString(), "View" + (i + 1), size, i == view.Index))
                view.Select(i);
            ConsoleWidgets.ItemTooltip(CabinViews.All[i].Name);
        }
    }

    /// <summary>The line of help under the buttons.</summary>
    public const string DragHint = "Click and drag in viewport to move camera";

    /// <summary>One line of muted text centred across the body, as tall as a row.</summary>
    private static void HelpLine(string text)
    {
        var width = ImGui.GetContentRegionAvail().X;
        var at = ImGui.GetCursorScreenPos();
        var height = ConsoleStyle.FrameHeightPx;
        ConsoleStyle.PushValueFont();
        var size = ImGui.CalcTextSize(text);
        var pos = new float2(at.X + MathF.Max(0f, (width - size.X) * 0.5f), at.Y + (height - ImGui.GetFontSize()) * 0.5f);
        ImGui.GetWindowDrawList().AddText(in pos, ConsoleStyle.ApplyAlpha(ConsoleStyle.TextMutedU32), text);
        ConsoleStyle.PopFont();
        ImGui.Dummy(new float2(width, height));
    }

    private static bool ViewButton(string label, string key, float2 size, bool current)
    {
        var pressed = current
            ? ConsoleWidgets.PrimaryButton(label, key, size)
            : ConsoleWidgets.Button(label, key, size);
        SpawnerWindow.UiPoints[key] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - ImGui.GetMainViewport().Pos;
        return pressed;
    }

    /// <summary>Rebuilds the viewport at the picture's size once that has held for a few frames (rebuilding waits
    /// for the GPU, so not every frame of a window resize).</summary>
    /// <remarks>KSA (since 2026.12.7.6067) fits its own camera windows within the main view (<c>GameViewport.FitToMain</c>;
    /// a bigger one crashed before). This picture never needs it: <c>ConsoleStyle.BeginWindow</c> pins the window
    /// inside the main viewport, so the picture is always smaller than it.</remarks>
    private void Settle(IGameViewport viewport, int2 size)
    {
        if (size == viewport.Size)
        {
            _stableFrames = 0;
            return;
        }
        if (size != _pendingSize)
        {
            _pendingSize = size;
            _stableFrames = 0;
            return;
        }
        if (++_stableFrames >= ResizeSettleFrames)
        {
            _stableFrames = 0;
            viewport.RequestResize(size);
        }
    }
}
