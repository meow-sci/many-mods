using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace Foldpaw;

// All geometry, including hit boxes, uses a single scaled font unit.
internal static class Hud
{
    private const float Width = 17, Height = 10.65f;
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
        bool visible = ImGui.Begin("##FoldpawControls"u8, ImGuiWindowFlags.NoDecoration |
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
            bool Button(ImString id, float x, float y, float w, float h, bool selected = false)
            {
                var corner = At(x, y);
                ImGui.SetCursorScreenPos(corner);
                bool clicked = ImGui.InvisibleButton(id, new float2(w, h) * em);
                var fill = ImGui.IsItemHovered() || ImGui.IsItemActive() ? Hover : selected ? lamp.Tint(64) : Fill;
                draw.AddRectFilled(corner, At(x + w, y + h), fill, em * .22f);
                if (selected) draw.AddRect(corner, At(x + w, y + h), lamp.Label, em * .22f, thickness: Math.Max(1, .075f * em));
                return clicked;
            }
            void Key(float x, float y, ImString key)
            {
                draw.AddRectFilled(At(x - .49f, y - .48f), At(x + .49f, y + .48f), Hover, .16f * em);
                Text(x, y, .78f, Ink, key);
            }

            // The entire heading is a grab area. Use the original mouse and
            // corner throughout a drag, including after hitting a screen edge.
            Grip = At(.94f, .93f) - ui.Pos;
            ImGui.SetCursorScreenPos(At(.2f, .15f));
            ImGui.InvisibleButton("##move"u8, new float2(Width - .4f, 1.45f) * em);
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
            ImGui.SetItemTooltip(warning.Length > 0 ? warning : "Drag to move. Left-click in the world to place, hold and drag to pivot.");
            for (int i = 0; i < 6; i++)
                draw.AddCircleFilled(At(.76f + i % 2 * .29f, .60f + i / 2 * .29f), .079f * em, hot ? Ink : Dim);
            Text(1.62f, .9f, 1, Ink, "FOLDPAW"u8, 0);
            int live = (Mod.Pink.HasValue ? 1 : 0) + (Mod.Yellow.HasValue ? 1 : 0);
            if (warning.Length > 0) Text(16.3f, .9f, .8f, Amber, "View notice !"u8, 1);
            else
            {
                draw.AddCircleFilled(At(12.36f, .9f), .16f * em, live == 2 ? Accent : live == 1 ? Amber : Dim);
                Text(12.85f, .9f, .82f, Muted, live == 2 ? "Linked"u8 : live == 1 ? "Single"u8 : "Empty"u8, 0);
            }

            // Each channel has a fixed slot, with separate occupancy marks
            // for its solid and dashed ends.
            for (int i = 0; i < Channels.Length; i++)
            {
                float x = .55f + 4.02f * i;
                var color = Lamp.For(i);
                Channels[i] = At(x + 1.92f, 2.52f) - ui.Pos;
                if (Button($"##channel{i}", x, 1.72f, 3.84f, 1.6f, i == Mod.Channel)) Mod.Tune(i);
                ImGui.SetItemTooltip($"Channel {i} · {color.Name}. Lit rims are live gates.");
                Text(x + .68f, 2.52f, .95f, color.Label, i.ToString());
                var pair = Mod.Pairs.GetValueOrDefault(i);
                AdjustHud.RimIcon(draw, At(x + 1.86f, 2.52f), .43f * em, true, pair?.Pink?.Resolve() != null ? color.Label : Dim);
                AdjustHud.RimIcon(draw, At(x + 3.02f, 2.52f), .43f * em, false, pair?.Yellow?.Resolve() != null ? color.Label : Dim);
            }

            Text(.68f, 4.36f, .83f, Muted, "Next"u8, 0);
            for (int i = 0; i < 2; i++)
            {
                bool solid = i == 0;
                float x = 5.55f + i * 5.55f;
                if (Button(solid ? "##solid"u8 : "##dashed"u8, x, 3.62f, 5.36f, 1.48f, Mod.NextPink == solid)
                    && Mod.NextPink != solid) Mod.Swap();
                ImGui.SetItemTooltip("Right-click in the world to swap the next shot."u8);
                AdjustHud.RimIcon(draw, At(x + .82f, 4.36f), .42f * em, solid, Mod.NextPink == solid ? lamp.Label : Muted);
                Text(x + 3.13f, 4.36f, .85f, Ink, Lamp.Rim(solid));
            }

            Text(.68f, 6.13f, .83f, Muted, "Surface"u8, 0);
            Mode = At(11, 6.13f) - ui.Pos;
            if (Button("##surface"u8, 5.55f, 5.39f, 10.91f, 1.48f)) Options.ToggleMode();
            ImGui.SetItemTooltip("V toggles the starting angle. Drag after placing to pivot."u8);
            Key(15.65f, 6.13f, "V"u8);
            float stroke = Math.Max(1.5f, .105f * em);
            draw.AddLine(At(6, 6.45f), At(7.15f, 6.45f), Accent, stroke);
            if (Options.Perpendicular) draw.AddLine(At(6.58f, 6.45f), At(6.58f, 5.72f), Accent, stroke);
            else draw.AddLine(At(6, 5.9f), At(7.15f, 5.9f), Accent, stroke);
            Text(11.08f, 6.13f, .86f, Ink, Options.Perpendicular ? "Perpendicular"u8 : "Parallel"u8);

            Text(.68f, 7.92f, .83f, Muted, "Default"u8, 0);
            Smaller = At(6.31f, 7.92f) - ui.Pos;
            Larger = At(11.82f, 7.92f) - ui.Pos;
            Preset = At(9.06f, 7.92f) - ui.Pos;
            Apply = At(14.63f, 7.92f) - ui.Pos;
            int percent = (int)MathF.Round(Mod.SizeFor(Mod.Channel) * 100);
            if (Button("##minus"u8, 5.55f, 7.18f, 1.52f, 1.48f)) percent -= 10;
            Text(6.31f, 7.92f, 1, Ink, "-"u8);
            if (Button("##plus"u8, 11.06f, 7.18f, 1.52f, 1.48f)) percent += 10;
            Text(11.82f, 7.92f, 1, Ink, "+"u8);
            Button("##preset"u8, 7.23f, 7.18f, 3.67f, 1.48f);
            if (ImGui.IsItemActivated()) { _mouseStart = mouse; _sizeStart = percent; }
            if (ImGui.IsItemActive())
                percent = (int)(_sizeStart + MathF.Round((_mouseStart.Y - mouse.Y) * 1.5f));
            if (ImGui.IsItemHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Right)) percent = 100;
            ImGui.SetItemTooltip("New gates only. Drag vertically from 50% to 500%. Right-click to reset."u8);
            percent = Math.Clamp(percent, 50, 500);
            if (percent / 100f != Mod.SizeFor(Mod.Channel)) Mod.SetDefaultSize(Mod.Channel, percent / 100f);
            Text(9.06f, 7.92f, .9f, Ink, $"{percent}%");
            if (Button("##apply"u8, 12.76f, 7.18f, 3.70f, 1.48f)) Mod.ApplySize();
            ImGui.SetItemTooltip("Apply the default size to live gates on this channel."u8);
            Text(14.61f, 7.92f, .82f, live > 0 ? Ink : Dim, "Apply"u8);

            Key(1.12f, 9.64f, "G"u8);
            Text(1.95f, 9.64f, .8f, Muted, "Edit"u8, 0);
            Key(6.12f, 9.64f, "O"u8);
            Text(6.95f, 9.64f, .8f, Muted, "Clear"u8, 0);
            Key(11.38f, 9.64f, "P"u8);
            Text(12.21f, 9.64f, .8f, Muted, "Stow"u8, 0);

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
