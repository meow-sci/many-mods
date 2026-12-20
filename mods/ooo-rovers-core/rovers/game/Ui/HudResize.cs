using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Uniformly scale a fixed-layout HUD by dragging its bottom-right corner.</summary>
internal sealed class HudResize(float initialScale = 1)
{
    public float Scale { get; private set; } = HudPlace.ClampScale(initialScale);
    public float2 Grip { get; private set; }
    public bool Dragging { get; private set; }
    private float2 _initialMouse, _initialSize;
    private float _initialScale;

    /// <summary>Draw the grip in the current HUD. True when a changed scale is ready to save.</summary>
    public bool Draw(ImDrawListPtr draw, float em, float2 viewportPos)
    {
        var size = new float2(.94f * em);
        float2 edge = ImGui.GetWindowPos() + ImGui.GetWindowSize() - new float2(.12f * em);
        float2 at = edge - size;
        Grip = at + size * .5f - viewportPos;
        ImGui.SetCursorScreenPos(at);
        ImGui.InvisibleButton("##resize-rover-hud"u8, size);
        bool hovered = ImGui.IsItemHovered(), active = ImGui.IsItemActive();
        var mouse = ImGui.GetIO().MousePos;
        if (ImGui.IsItemActivated())
        {
            _initialMouse = mouse;
            _initialSize = ImGui.GetWindowSize();
            _initialScale = Scale;
            Dragging = true;
        }
        bool finished = Dragging && !active;
        if (Dragging)
        {
            // The start geometry stays fixed as the window is redrawn, so either mouse axis can resize it
            // without the moving grip feeding back into the next frame's delta.
            float2 delta = mouse - _initialMouse;
            float along = delta.X * _initialSize.X + delta.Y * _initialSize.Y;
            float length = _initialSize.X * _initialSize.X + _initialSize.Y * _initialSize.Y;
            if (length > 0) Scale = HudPlace.ClampScale(_initialScale * (1 + along / length));
            Dragging = active;
        }
        bool reset = hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right) && Scale != 1;
        if (reset) Scale = 1;
        if (hovered || active) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNWSE);
        ImGui.SetItemTooltip("Drag to resize. Right-click to reset."u8);
        ImColor8 ink = hovered || active ? RoverHud.Ink : RoverHud.Dim;
        for (int i = 0; i < 3; i++)
        {
            float arm = (.24f + .17f * i) * em;
            float2 corner = edge - new float2(.14f * em);
            draw.AddLine(corner - new float2(0, arm), corner - new float2(arm, 0), ink, MathF.Max(1, .06f * em));
        }
        return reset || finished && Scale != _initialScale;
    }

    /// <summary>Use the HUD's effective font size for an ImGui popup or input widget.</summary>
    public static void PushFont(float em)
    {
        var style = ImGui.GetStyle();
        ImGui.PushFont(ImGui.GetFont(), em / (style.FontScaleMain * style.FontScaleDpi));
    }
}
