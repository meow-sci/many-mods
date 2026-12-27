using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace Stargato;

// All geometry, including hit boxes, uses a single scaled font unit.
internal static class Hud
{
    private const float Width = 20.35f, Padding = .4f, RowHeight = 1.48f, Pitch = 1.75f;
    private const float Height = 2 * Padding + RowHeight + 3 * Pitch;
    private const float Tabs = 1.24f, TabWidth = 3.55f, Labels = 5.28f, Controls = 9.04f;
    private const float LabelRight = Controls - .55f;
    private static float Row(int index) => Padding + RowHeight / 2 + index * Pitch;
    private static readonly ImColor8 Panel = new(0, 0, 0, 158), Ink = new(250, 252, 255),
        Muted = new(203, 215, 225), Dim = new(186, 200, 212, 130), Fill = new(255, 255, 255, 24),
        Hover = new(255, 255, 255, 54), Accent = new(99, 233, 209), Amber = new(255, 210, 90);
    private static float2 _corner, _size, _mouseStart, _cornerStart;
    private static float _scaleStart, _sizeStart;
    private static bool _moving, _resizing;
    internal static float2 Grip, Resize, Mode, Smaller, Larger, Apply, Preset;
    internal static readonly float2[] Channels = new float2[ChannelColors.Palette.Length];

    internal static bool Captures(float2 mouse) => _moving || _resizing ||
        mouse.X >= _corner.X && mouse.X < _corner.X + _size.X &&
        mouse.Y >= _corner.Y && mouse.Y < _corner.Y + _size.Y;

    internal static void ResetInput()
    {
        _size = default;
        _moving = _resizing = false;
    }

    internal static void Draw(string warning)
    {
        var ui = ImGui.GetMainViewport();
        var room = ui.WorkSize;
        float em = MathF.Min(ImGui.GetFontSize() * Options.HudScale, MathF.Min(room.X / Width, room.Y / Height));
        if (em <= 0) return;
        _size = new float2(Width, Height) * em;
        _corner = ui.WorkPos + (room - _size) * new float2(Options.HudX, Options.HudY);
        ImGui.SetNextWindowPos(_corner);
        ImGui.SetNextWindowSize(_size);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Panel);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(0));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .4f * em);
        bool visible = ImGui.Begin("##StargatoControls"u8, ImGuiWindowFlags.NoDecoration |
            ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings |
            ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoNav);
        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor();
        try
        {
            if (!visible) return;
            _corner = ImGui.GetWindowPos();
            var draw = ImGui.GetWindowDrawList();
            var font = ImGui.GetFont();
            var lamp = Lamp.For(Mod.Channel);
            var mouse = ImGui.GetIO().MousePos;
            float2 At(float x, float y) => _corner + new float2(x, y) * em;
            void Text(float x, float y, float size, ImColor8 ink, ImString text, float align = .5f)
            {
                float px = size * em;
                float width = font.CalcTextSizeA(px, float.MaxValue, 0, text).X;
                draw.AddText(font, px, At(x, y) - new float2(width * align, px * .5f), ink, text);
            }
            bool Button(ImString id, float x, float y, float w, bool selected = false)
            {
                y -= RowHeight / 2;
                var corner = At(x, y);
                ImGui.SetCursorScreenPos(corner);
                bool clicked = ImGui.InvisibleButton(id, new float2(w, RowHeight) * em);
                var fill = ImGui.IsItemHovered() || ImGui.IsItemActive() ? Hover : selected ? lamp.Tint(64) : Fill;
                draw.AddRectFilled(corner, At(x + w, y + RowHeight), fill, em * .22f);
                if (selected) draw.AddRect(corner, At(x + w, y + RowHeight), lamp.Label, em * .22f, thickness: Math.Max(1, .075f * em));
                return clicked;
            }
            void Key(float x, float y, ImString key)
            {
                draw.AddRectFilled(At(x - .49f, y - .48f), At(x + .49f, y + .48f), Hover, .16f * em);
                Text(x, y, .78f, Ink, key);
            }

            float next = Row(0), surface = Row(1), size = Row(2), keys = Row(3);
            Grip = At(Tabs / 2, next) - ui.Pos;
            ImGui.SetCursorScreenPos(At(0, Padding));
            ImGui.InvisibleButton("##move"u8, new float2(Tabs - .05f, RowHeight) * em);
            bool hot = ImGui.IsItemHovered() || ImGui.IsItemActive();
            if (hot) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
            if (ImGui.IsItemActivated())
            {
                _moving = true;
                _mouseStart = mouse;
                _cornerStart = _corner;
            }
            if (_moving)
            {
                Place(_cornerStart + mouse - _mouseStart, ui, _size);
                if (!ImGui.IsItemActive()) { _moving = false; Options.Save(); }
            }
            if (warning.Length > 0) ImGui.SetItemTooltip(warning);
            else ImGui.SetItemTooltip("Drag to move."u8);
            for (int i = 0; i < 6; i++)
                draw.AddCircleFilled(At(Tabs / 2 + (i % 2 - .5f) * .29f, next + (i / 2 - 1) * .29f),
                    .079f * em, hot ? Ink : warning.Length > 0 ? Amber : Dim);

            // Share the same row centres for the channel column and the controls.
            bool live = false;
            for (int i = 0; i < Channels.Length; i++)
            {
                float y = Row(i);
                var color = Lamp.For(i);
                Channels[i] = At(Tabs + TabWidth / 2, y) - ui.Pos;
                if (Button($"##channel{i}", Tabs, y, TabWidth, i == Mod.Channel)) Mod.Tune(i);
                ImGui.SetItemTooltip($"Channel {i} · {color.Name}. Lit rims are live gates.");
                Text(Tabs + .59f, y, .95f, color.Label, $"{i}");
                var pair = Mod.Pairs.GetValueOrDefault(i);
                bool solidLive = pair?.Solid?.Resolve() != null, dashedLive = pair?.Dashed?.Resolve() != null;
                if (i == Mod.Channel) live = solidLive || dashedLive;
                AdjustHud.RimIcon(draw, At(Tabs + 1.70f, y), .43f * em, true, solidLive ? color.Label : Dim);
                AdjustHud.RimIcon(draw, At(Tabs + 2.80f, y), .43f * em, false, dashedLive ? color.Label : Dim);
            }

            Text(LabelRight, next, .83f, Muted, "Next"u8, 1);
            for (int i = 0; i < 2; i++)
            {
                bool solid = i == 0;
                float x = Controls + i * 5.55f;
                if (Button(solid ? "##solid"u8 : "##dashed"u8, x, next, 5.36f, Mod.NextSolid == solid)
                    && Mod.NextSolid != solid) Mod.Swap();
                ImGui.SetItemTooltip("Right-click in the world to swap the next shot."u8);
                AdjustHud.RimIcon(draw, At(x + .82f, next), .42f * em, solid, Mod.NextSolid == solid ? lamp.Label : Muted);
                Text(x + 3.13f, next, .85f, Ink, solid ? "Solid"u8 : "Dashed"u8);
            }

            Text(LabelRight, surface, .83f, Muted, "Surface"u8, 1);
            Mode = At(Controls + 5.45f, surface) - ui.Pos;
            if (Button("##surface"u8, Controls, surface, 10.91f)) Options.ToggleMode();
            ImGui.SetItemTooltip("V toggles the starting angle. Drag after placing to pivot."u8);
            Key(Controls + 10.10f, surface, "V"u8);
            float stroke = Math.Max(1.5f, .105f * em);
            void Line(float dy) => draw.AddLine(At(Controls + .45f, surface + dy), At(Controls + 1.6f, surface + dy), Accent, stroke);
            Line(.32f);
            if (Options.Perpendicular)
                draw.AddLine(At(Controls + 1.03f, surface + .32f), At(Controls + 1.03f, surface - .41f), Accent, stroke);
            else Line(-.23f);
            Text(Controls + 5.53f, surface, .86f, Ink, Options.Perpendicular ? "Perpendicular"u8 : "Parallel"u8);

            Text(LabelRight, size, .83f, Muted, "Size"u8, 1);
            Smaller = At(Controls + .76f, size) - ui.Pos;
            Larger = At(Controls + 6.27f, size) - ui.Pos;
            Preset = At(Controls + 3.51f, size) - ui.Pos;
            Apply = At(Controls + 9.06f, size) - ui.Pos;
            int percent = (int)MathF.Round(Mod.SizeFor(Mod.Channel) * 100);
            if (Button("##minus"u8, Controls, size, 1.52f)) percent -= 10;
            Text(Controls + .76f, size, 1, Ink, "-"u8);
            if (Button("##plus"u8, Controls + 5.51f, size, 1.52f)) percent += 10;
            Text(Controls + 6.27f, size, 1, Ink, "+"u8);
            Button("##preset"u8, Controls + 1.68f, size, 3.67f);
            if (ImGui.IsItemActivated()) { _mouseStart = mouse; _sizeStart = percent; }
            if (ImGui.IsItemActive())
                percent = (int)(_sizeStart + MathF.Round((_mouseStart.Y - mouse.Y) * 1.5f));
            if (ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) percent = 100;
            ImGui.SetItemTooltip("New gates only. Drag vertically from 50% to 500%. Right-click to reset."u8);
            percent = Math.Clamp(percent, 50, 500);
            if (percent / 100f != Mod.SizeFor(Mod.Channel)) Mod.SetDefaultSize(Mod.Channel, percent / 100f);
            Text(Controls + 3.51f, size, .9f, Ink, $"{percent}%");
            if (Button("##apply"u8, Controls + 7.21f, size, 3.70f)) Mod.ApplySize();
            ImGui.SetItemTooltip("Apply the default size to live gates on this channel."u8);
            Text(Controls + 9.06f, size, .82f, live ? Ink : Dim, "Apply"u8);

            Key(Labels + .49f, keys, "G"u8);
            Text(Labels + 1.32f, keys, .8f, Muted, "Edit"u8, 0);
            Key(Labels + 5.12f, keys, "O"u8);
            Text(Labels + 5.95f, keys, .8f, Muted, "Clear"u8, 0);
            Key(Labels + 10.12f, keys, "P"u8);
            Text(Labels + 10.95f, keys, .8f, Muted, "Stow"u8, 0);

            Resize = At(Width - .64f, Height - .64f) - ui.Pos;
            ImGui.SetCursorScreenPos(At(Width - 1.28f, Height - 1.28f));
            ImGui.InvisibleButton("##resize"u8, new float2(1.28f * em));
            hot = ImGui.IsItemHovered() || ImGui.IsItemActive();
            if (hot) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNWSE);
            if (ImGui.IsItemActivated())
            {
                _resizing = true;
                _mouseStart = mouse;
                _cornerStart = _corner;
                _scaleStart = Options.HudScale;
            }
            if (_resizing)
            {
                float2 delta = mouse - _mouseStart;
                float change = (delta.X * Width + delta.Y * Height) / (Width * Width + Height * Height);
                Options.HudScale = Math.Clamp(_scaleStart + change / ImGui.GetFontSize(), .6f, 1.8f);
                Place(_cornerStart, ui, new float2(Width, Height) * (ImGui.GetFontSize() * Options.HudScale));
                if (!ImGui.IsItemActive()) { _resizing = false; Options.Save(); }
            }
            if (ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
            {
                Options.HudScale = 1;
                Options.Save();
            }
            ImGui.SetItemTooltip("Drag to resize. Right-click to reset scale."u8);
            for (int i = 0; i < 3; i++)
            {
                float end = .56f + i * .22f;
                draw.AddLine(At(Width - end, Height - .28f), At(Width - .28f, Height - end), hot ? Ink : Dim, Math.Max(1, .075f * em));
            }
        }
        finally { ImGui.End(); }
    }

    private static void Place(float2 corner, ImGuiViewportPtr ui, float2 size)
    {
        var room = ui.WorkSize - size;
        var offset = corner - ui.WorkPos;
        Options.HudX = room.X > 0 ? Math.Clamp(offset.X / room.X, 0, 1) : 0;
        Options.HudY = room.Y > 0 ? Math.Clamp(offset.Y / room.Y, 0, 1) : 0;
    }
}
