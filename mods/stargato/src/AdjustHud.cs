using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace Stargato;

internal enum Tool { None, Translate, Rotate, Switch, Scale, Pivot }

internal static class AdjustHud
{
    private const int Count = (int)Tool.Scale;
    private const float Inner = 46, Outer = 142, HalfGap = 3.5f;

    // Offset both edges from the shared divider by a fixed perpendicular
    // distance. The inner arc therefore needs a larger angular inset.
    private static float HalfArc(float radius) => MathF.PI / Count - MathF.Asin(HalfGap / radius);
    private static readonly float InnerArc = HalfArc(Inner), OuterArc = HalfArc(Outer);
    private static readonly ImColor8 Shadow = new(0, 0, 0, 210);
    private static readonly ImColor8 Rim = new(235, 242, 255, 155);

    // Draw and hit-test in ImGui desktop coordinates, including detached viewports' offsets.
    private static float Scale()
    {
        var size = ImGui.GetMainViewport().Size;
        return MathF.Min(Math.Clamp(ImGui.GetFontSize() / 16, .85f, 2.5f), MathF.Min(size.X, size.Y) / 440);
    }

    internal static float2 ClampCenter(float2 mouse)
    {
        var ui = ImGui.GetMainViewport();
        float margin = (Outer + 8) * Scale();
        return new float2(Math.Clamp(mouse.X, ui.Pos.X + margin, ui.Pos.X + ui.Size.X - margin),
            Math.Clamp(mouse.Y, ui.Pos.Y + margin, ui.Pos.Y + ui.Size.Y - margin));
    }

    private static ImString Name(Tool tool) => tool switch
    {
        Tool.Pivot => "Pivot"u8,
        Tool.Translate => "Translate"u8,
        Tool.Rotate => "Rotate"u8,
        Tool.Scale => "Scale"u8,
        Tool.Switch => "Switch"u8,
        _ => default
    };
    private static float Angle(Tool tool) => ((int)tool - 1) * (MathF.Tau / Count) - MathF.PI / 2;
    private static float2 Unit(float angle) => new(MathF.Cos(angle), MathF.Sin(angle));

    // The angular insets and tessellation never change. Keep the original
    // multiply order so scaling and moving the ring still round identically.
    private const int Steps = 36;
    private const int Points = (Steps + 1) * 2;
    private static readonly float2[] Directions = BuildDirections();

    private static float2[] BuildDirections()
    {
        var directions = new float2[Count * Points];
        for (var tool = Tool.Translate; (int)tool <= Count; tool++)
        {
            int start = ((int)tool - 1) * Points;
            for (int i = 0; i <= Steps; i++)
            {
                float t = 2f * i / Steps - 1;
                directions[start + i] = Unit(Angle(tool) + OuterArc * t);
                directions[start + Points - 1 - i] = Unit(Angle(tool) + InnerArc * t);
            }
        }
        return directions;
    }

    private static float2 Axis(Tool tool) => Directions[((int)tool - 1) * Points + Steps / 2];

    internal static float2 Button(float2 center, Tool tool) =>
        center + Axis(tool) * ((Inner + Outer) * .5f * Scale());

    internal static Tool Hit(float2 center, float2 mouse)
    {
        var d = (mouse - center) / Scale();
        float radius = d.Length();
        if (radius < Inner || radius > Outer) return Tool.None;
        float threshold = radius * MathF.Cos(HalfArc(radius));
        for (var tool = Tool.Translate; (int)tool <= Count; tool++)
        {
            var axis = Axis(tool);
            if (d.X * axis.X + d.Y * axis.Y >= threshold) return tool;
        }
        return Tool.None;
    }

    private static void Text(ImDrawListPtr draw, float2 center, float size, ImColor8 ink, ImString text)
    {
        var font = ImGui.GetFont();
        var p = center - font.CalcTextSizeA(size, float.MaxValue, 0, text) * .5f;
        draw.AddText(font, size, p + new float2(0, size * .09f), Shadow, text);
        draw.AddText(font, size, p, ink, text);
    }

    // The same trapezoid identifies the next shot, placed ends and edit target.
    internal static void RimIcon(ImDrawListPtr draw, float2 center, float radius, bool solid, ImColor8 ink)
    {
        Span<float2> corners = stackalloc float2[4];
        for (int i = 0; i < 4; i++)
        {
            float x = i < 2 ? .70f : .84f;
            corners[i] = center + new float2(i is 0 or 3 ? -x : x, i < 2 ? -1 : 1) * radius;
        }
        float width = Math.Max(1.5f, radius * .2f);
        if (solid)
        {
            draw.AddPolyline(corners, ink, ImDrawFlags.Closed, width);
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            var a = corners[i];
            var b = corners[(i + 1) % 4];
            var delta = b - a;
            draw.AddLine(a, a + delta * .27f, ink, width);
            draw.AddLine(b - delta * .27f, b, ink, width);
        }
    }

    internal static void Ring(float2 center, Tool hover, bool first, bool canSwitch, int transparency, bool outOfView)
    {
        var draw = ImGui.GetForegroundDrawList(ImGui.GetMainViewport());
        float s = Scale();
        var color = Lamp.For(Mod.Channel);
        // Reserve the ring footprint while open so a wedge drawn over another
        // ImGui window never activates the widget behind it.
        ImGui.SetNextWindowPos(center - new float2(Outer * s));
        ImGui.SetNextWindowSize(new float2(Outer * s * 2));
        ImGui.Begin("##StargatoRing"u8, ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoDecoration |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking);
        ImGui.End();
        var fill = new ImColor8(0, 0, 0, (byte)MathF.Round((100 - Math.Clamp(transparency, 0, 100)) * 2.55f));
        Span<float2> points = stackalloc float2[Points];
        for (var tool = Tool.Translate; (int)tool <= Count; tool++)
        {
            bool hot = hover == tool && (tool != Tool.Switch || canSwitch);
            // One clockwise concave outline keeps antialiasing off the interior of the sector.
            var directions = Directions.AsSpan(((int)tool - 1) * Points, Points);
            for (int i = 0; i <= Steps; i++)
            {
                points[i] = center + directions[i] * (Outer * s);
                points[Points - 1 - i] = center + directions[Points - 1 - i] * (Inner * s);
            }
            draw.AddConcavePolyFilled(points, fill);
            if (hot) draw.AddConcavePolyFilled(points, color.Tint(65));
            draw.AddPolyline(points, Shadow, ImDrawFlags.Closed, 3 * s);
            draw.AddPolyline(points, hot ? color.Label : Rim, ImDrawFlags.Closed, 1.4f * s);
            if (hot) draw.AddPolyline(points[11..26], ImColor8.White, ImDrawFlags.None, 3 * s);
            var at = Button(center, tool);
            var icon = at - new float2(0, 11 * s);
            if (tool == Tool.Switch)
            {
                for (int i = 0; i < 2; i++)
                {
                    bool selected = first == (i == 0);
                    var pos = icon + new float2((i == 0 ? -17 : 17) * s, 0);
                    if (selected)
                    {
                        var half = new float2(15, 17) * s;
                        draw.AddRectFilled(pos - half, pos + half, Shadow, 5 * s);
                        draw.AddRect(pos - half, pos + half, ImColor8.White, 5 * s, thickness: 1.6f * s);
                    }
                    RimIcon(draw, pos, 10 * s, i == 0, selected || canSwitch ? color.Label : Rim);
                }
                Text(draw, at + new float2(0, 16 * s), 16 * s, canSwitch ? ImColor8.White : Rim,
                    canSwitch ? Name(tool) : "Single"u8);
                continue;
            }
            Icon(draw, icon, tool, s, Shadow, 5);
            Icon(draw, icon, tool, s, hot ? ImColor8.White : color.Label, 2.4f);
            Text(draw, at + new float2(0, 18 * s), 17 * s, hot ? color.Label : ImColor8.White, Name(tool));
        }

        // Keep hints out of the foreground ring, which covers ImGui tooltips.
        if (hover != Tool.Switch && !outOfView) return;
        var ui = ImGui.GetMainViewport();
        float sign = center.Y + (Outer + 44) * s <= ui.Pos.Y + ui.Size.Y ? 1 : -1;
        float x = Math.Clamp(center.X, ui.Pos.X + 175 * s, ui.Pos.X + ui.Size.X - 175 * s);
        var hint = new float2(x, center.Y + sign * (Outer + 24) * s);
        var box = new float2(169, 16) * s;
        draw.AddRectFilled(hint - box, hint + box, Shadow, 8 * s);
        if (hover != Tool.Switch)
            Text(draw, hint, 15 * s, ImColor8.White, $"Bring the {Lamp.Rim(first)} gate into view.");
        else if (canSwitch)
            Text(draw, hint, 15 * s, ImColor8.White, $"{color.Name} · {Lamp.Rim(first)}. Switch to {Lamp.Rim(!first)}.");
        else
            Text(draw, hint, 15 * s, ImColor8.White, "Place the other gate to switch ends."u8);
    }

    private static void Icon(ImDrawListPtr draw, float2 p, Tool tool, float s, ImColor8 ink, float width)
    {
        float2 At(float x, float y) => p + new float2(x, y) * s;
        void Line(float x, float y, float u, float v) => draw.AddLine(At(x, y), At(u, v), ink, width * s);
        if (tool == Tool.Translate)
        {
            Line(-15, 0, 15, 0);
            Line(0, -15, 0, 15);
            for (int i = -1; i <= 1; i += 2)
            {
                Line(15 * i, 0, 9 * i, -5);
                Line(15 * i, 0, 9 * i, 5);
                Line(0, 15 * i, -5, 9 * i);
                Line(0, 15 * i, 5, 9 * i);
            }
        }
        else if (tool == Tool.Scale)
        {
            Line(-10, 10, 10, -10);
            for (int i = -1; i <= 1; i += 2)
            {
                Line(2 * i, -11 * i, 11 * i, -11 * i);
                Line(11 * i, -11 * i, 11 * i, -2 * i);
            }
        }
        else
        {
            Span<float2> arc = stackalloc float2[29];
            for (int i = 0; i < arc.Length; i++)
                arc[i] = p + Unit(.35f + i * .17f) * (11 * s);
            draw.AddPolyline(arc, ink, ImDrawFlags.None, width * s);
            Line(5, -10, -2, -7);
            Line(5, -10, 2, -16);
            draw.AddCircleFilled(p, (width + .5f) * s, ink);
        }
    }

    internal static void PivotGauge(float2 anchor, float value, Lamp color)
    {
        var ui = ImGui.GetMainViewport();
        var draw = ImGui.GetForegroundDrawList(ui);
        float s = Scale();
        const float min = -180, max = 180;
        value = Math.Clamp(value, min, max);
        // Prefer the outside of the screen, away from the character and gate.
        float left = anchor.X - ui.Pos.X, right = ui.Size.X - left;
        float side = left < right ? -1 : 1;
        if (Math.Min(left, right) < 210 * s) side = -side;
        float x = Math.Clamp(anchor.X + side * 86 * s, ui.Pos.X + 40 * s, ui.Pos.X + ui.Size.X - 40 * s);
        float y = Math.Clamp(anchor.Y, ui.Pos.Y + 185 * s, ui.Pos.Y + ui.Size.Y - 185 * s);
        float2 At(float dx, float dy) => new(x + side * dx * s, y + dy * s);
        float Row(float v) => 112 - 224 * (v - min) / (max - min);
        float row = Row(value);
        var panel = new ImColor8(8, 11, 18, 215);
        var ink = color.Label;
        var half = new float2(34, 166) * s;
        var center = new float2(x, y - 11 * s);
        draw.AddRectFilled(center - half, center + half, panel, 15 * s);
        draw.AddRect(center - half, center + half, Rim, 15 * s);
        Text(draw, At(0, -160), 15 * s, ink, Name(Tool.Pivot));
        Text(draw, At(0, -136), 14 * s, ImColor8.White, "+180°"u8);
        Text(draw, At(0, 136), 14 * s, ImColor8.White, "-180°"u8);
        draw.AddLine(At(0, -112), At(0, 112), Rim, 3 * s);
        draw.AddLine(At(0, Row(0)), At(0, row), ink, 4 * s);
        const int ticks = 24;
        for (int i = 0; i <= ticks; i++)
        {
            bool major = i % 3 == 0;
            float tick = 112 - 224f * i / ticks;
            draw.AddLine(At(-7, tick), At(major ? -21 : -14, tick), major ? ImColor8.White : Rim, (major ? 2 : 1) * s);
        }

        draw.AddLine(At(0, row), At(47, row), ink, 2 * s);
        draw.AddCircleFilled(At(0, row), 8 * s, Shadow);
        draw.AddCircleFilled(At(0, row), 6 * s, ink);
        var bubble = At(81, row);
        var box = new float2(37, 17) * s;
        draw.AddRectFilled(bubble - box, bubble + box, panel, 9 * s);
        draw.AddRect(bubble - box, bubble + box, ink, 9 * s, thickness: 2 * s);
        Text(draw, bubble, 17 * s, ImColor8.White, $"{value:+0;-0;0}°");
    }

    internal static void Guide(GateGizmo gizmo, bool first)
    {
        var ui = ImGui.GetMainViewport();
        var draw = ImGui.GetForegroundDrawList(ui);
        float s = Scale();
        var center = ui.Pos + new float2(ui.Size.X * .5f, ui.Size.Y * .77f - 15 * s);
        var half = new float2(186, 34) * s;
        float2 At(float x, float y) => center + new float2(x, y) * s;
        draw.AddRectFilled(center - half, center + half, Shadow, 9 * s);
        var lamp = Lamp.For(Mod.Channel);
        RimIcon(draw, At(-164, -15), 10 * s, first, lamp.Label);
        Text(draw, At(-103, -15), 16 * s, lamp.Label, Name(gizmo.Tool));
        Text(draw, At(62, -15), 14 * s, ImColor8.White, gizmo.Grabbed < 0
            ? "Drag a handle  ·  Esc back"u8 : "Release to keep  ·  Esc undo"u8);

        var values = gizmo.Readout;
        int active = gizmo.Grabbed >= 0 ? gizmo.Grabbed : gizmo.Hover;
        void Axis(int index, ImString label, ImColor8 ink, double value)
        {
            float x = (index - 1) * 119;
            var a = At(x - 57, 2);
            var b = At(x + 57, 27);
            draw.AddRectFilled(a, b, new ImColor8(255, 255, 255, 24), 5 * s);
            if (index == active) draw.AddRect(a, b, ink, 5 * s, thickness: 1.3f * s);
            Text(draw, At(x - 43, 14), 15 * s, ink, label);
            // Round only for display and avoid showing -0.0 after a snap.
            if (Math.Abs(value) < .05) value = 0;
            float font = Math.Abs(value) >= 10000 ? 12 : 15;
            var pos = At(x + 10, 14);
            if (gizmo.Tool == Tool.Rotate) Text(draw, pos, font * s, ImColor8.White, $"{value:F1}°");
            else if (gizmo.Tool == Tool.Translate) Text(draw, pos, font * s, ImColor8.White, $"{value:F1} m");
            else Text(draw, pos, font * s, ImColor8.White, $"{value:F1}%");
        }
        Axis(0, "X"u8, new ImColor8(255, 121, 115), values.X);
        Axis(1, "Y"u8, new ImColor8(133, 237, 129), values.Y);
        Axis(2, "Z"u8, new ImColor8(119, 179, 255), values.Z);
    }
}
