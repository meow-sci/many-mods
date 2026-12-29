using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace MeowSci.Conductor;

internal sealed class HudHandles
{
    private readonly string _path;
    private readonly bool _lights;

    internal HudHandles(bool lights)
    {
        _lights = lights;
        _path = Path.Combine(KSA.Constants.DocumentsFolderPath,"conductor",lights ? "lights.json" : "settings.json");
        _layout = lights && !File.Exists(_path) ? new HudLayout(.01f,.53f,1) : HudLayout.Load(_path);
    }

    private static readonly ImColor8 Dim = new(186, 200, 212, 155);
    private HudLayout _layout;
    private float2 _grab, _startMouse, _startSize, _startCorner;
    private HudLayout _startLayout;
    private bool? _horizontal;
    private bool _resizing, _reset, _moved;
    internal HudLayout Layout => _layout;
    internal float Scale => _layout.Scale;
    internal float Trim => _lights ? 0 : _layout.Trim;
    internal float2 MoveGrip, ResizeGrip, Corner, Size;

    internal void Restore(HudLayout layout)
    {
        _layout = layout;
        _resizing = _moved = _reset = false;
        _layout.Save(_path);
    }

    internal float2 Position(float2 room)
    {
        if (!_resizing && !_reset)
            return new(MathF.Round(room.X * _layout.X), MathF.Round(room.Y * _layout.Y));
        return new(Math.Clamp(_startCorner.X, 0, room.X), Math.Clamp(_startCorner.Y, 0, room.Y));
    }

    internal void Draw(ImDrawListPtr draw, ImGuiViewportPtr view, float em, bool interactive)
    {
        var pos = ImGui.GetWindowPos();
        Corner = pos - view.Pos;
        Size = ImGui.GetWindowSize();
        var room = view.WorkSize - Size;
        var mouse = ImGui.GetMousePos();
        var grip = pos + new float2(.86f, 1.15f) * em;
        MoveGrip = grip - view.Pos;
        ImGui.SetCursorScreenPos(pos + new float2(.35f,.15f) * em);
        ImGui.InvisibleButton("move"u8, new float2(26.7f-Trim,1.8f) * em);
        bool moving = interactive && ImGui.IsItemActive();
        if (interactive && ImGui.IsItemActivated()) _grab = mouse - pos;
        if (moving)
        {
            var corner = mouse - _grab - view.WorkPos;
            var next = _layout.Move(corner.X, corner.Y, room.X, room.Y);
            _moved |= next != _layout;
            _layout = next;
        }
        if (_moved && !moving)
        {
            _layout.Save(_path);
            _moved = false;
        }
        bool hot = interactive && ImGui.IsItemHovered();
        if (hot || moving) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
        if (hot && Math.Abs(mouse.X - grip.X) < .7f * em) ImGui.SetTooltip("Drag to move"u8);
        for (int i = 0; i < 6; i++)
        {
            var dot = grip + new float2((i % 2 - .5f) * .23f, (i / 2 - 1) * .22f) * em;
            draw.AddCircleFilled(dot, .06f * em, hot || moving ? HudStyle.Ink : Dim);
        }

        var edge = pos + Size - new float2(.12f * em);
        var hit = new float2(.94f * em);
        ResizeGrip = edge - hit * .5f - view.Pos;
        ImGui.SetCursorScreenPos(edge - hit);
        ImGui.InvisibleButton("resize"u8, hit);
        bool active = interactive && ImGui.IsItemActive();
        bool hovered = interactive && ImGui.IsItemHovered();
        if (interactive && ImGui.IsItemActivated())
        {
            _startMouse = mouse;
            _startSize = Size;
            _startCorner = pos - view.WorkPos;
            _startLayout = _layout;
            _horizontal = _lights ? false : null;
            _resizing = true;
        }
        if (_resizing && active)
        {
            var delta = mouse - _startMouse;
            // Lock the direction once so a drifting pointer cannot switch modes mid-drag.
            if (_horizontal == null && Math.Max(Math.Abs(delta.X),Math.Abs(delta.Y)) >= 2)
                _horizontal = Math.Abs(delta.X) >= Math.Abs(delta.Y);
            if (_horizontal == true)
                _layout = _startLayout.ResizeWidth(_startSize.X,delta.X);
            else if (_horizontal == false)
                _layout = _startLayout with { Scale = HudLayout.Resize(_startLayout.Scale, _startSize.X, _startSize.Y, delta.X, delta.Y) };
        }
        if ((_resizing && !active) || _reset)
        {
            _resizing = _reset = false;
            var corner = pos - view.WorkPos;
            _layout = _layout.Move(corner.X, corner.Y, room.X, room.Y);
            if (Scale != _startLayout.Scale || Trim != _startLayout.Trim) _layout.Save(_path);
        }
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Right) && (Scale != 1 || Trim != 0))
        {
            _startCorner = pos - view.WorkPos;
            _startLayout = _layout;
            _layout = _layout with { Scale = 1, Trim = 0 };
            _reset = true;
        }
        if (hovered || active) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNWSE);
        if (interactive) ImGui.SetItemTooltip(_lights ? "Drag to resize. Right-click to reset."u8
            : "Drag sideways to shorten sliders, then scale. Right-click to reset."u8);
        for (int i = 0; i < 3; i++)
        {
            float arm = (.24f + .17f * i) * em;
            var corner = edge - new float2(.14f * em);
            draw.AddLine(corner - new float2(0,arm), corner - new float2(arm,0),
                hovered || active ? HudStyle.Ink : Dim, MathF.Max(1,.06f * em));
        }
    }
}
