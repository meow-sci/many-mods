using Brutal.ImGuiApi;
using Brutal.Numerics;
using static MeowSci.RadialMenu.RadialLayout;

namespace MeowSci.RadialMenu;

public delegate void RadialIcon(ImDrawListPtr draw, float2 center, float scale, ImColor8 color);

public readonly record struct RadialButton(string Label, RadialIcon? Icon = null, string SecondLine = "",
    string Subtitle = "", string? Tooltip = null, string? EmptyHint = null, bool AutoWrap = true,
    ImColor8? IndicatorColor = null);

public static class RadialMenuImGui
{
    public static void AnchorAtPointer<T>(this RadialMenu<T> menu)
    {
        var mouse = ImGui.GetMousePos();
        menu.Anchor = (mouse.X, mouse.Y);
    }

    private static readonly ImColor8 Background = new(0, 0, 0, 178);
    private static readonly ImColor8 Hover = new(48, 48, 48, 178);
    private static readonly ImColor8 Rim = new(124, 124, 124, 104);
    private static readonly ImColor8 Foreground = new(235, 235, 235, 255);

    private static float2 Unit(float a) => new(MathF.Cos(a), MathF.Sin(a));

    /// <summary>Call once per ImGui frame. Discard the menu on Close or RootHub.</summary>
    public static RadialResult Draw<T>(this RadialMenu<T> menu,
        Func<T, bool, RadialButton> describe, Func<int, T, RadialResult> activate)
    {
        var mousePos = ImGui.GetMousePos();
        var anchor = menu.Anchor ??= (mousePos.X, mousePos.Y);
        var view = ImGui.GetMainViewport();
        var (s, textScale) = menu.Fit(ImGui.GetFontSize(), view.Size.X, view.Size.Y);
        if (s <= 0) return RadialResult.KeepOpen;
        float margin = (Outer + 8) * s;
        var center = new float2(Math.Clamp(anchor.X, view.Pos.X + margin, view.Pos.X + view.Size.X - margin),
            Math.Clamp(anchor.Y, view.Pos.Y + margin, view.Pos.Y + view.Size.Y - margin));
        var mouse = (mousePos - center) / s;
        int hover = Hit(mouse.X, mouse.Y, menu.Count);
        bool right = ImGui.IsMouseClicked(ImGuiMouseButton.Right);
        if (right || ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            var result = menu.Select(hover, activate, right);
            if (result != RadialResult.KeepOpen) return result;
            hover = Hit(mouse.X, mouse.Y, menu.Count);
        }

        menu.Frames++;
        ImGui.SetNextWindowPos(center - new float2(Outer*s));
        ImGui.SetNextWindowSize(new float2(2*Outer*s));
        ImGui.Begin(menu.WindowId, ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoDecoration |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking);
        ImGui.End();
        var draw = ImGui.GetForegroundDrawList(view);
        void Text(float2 at, float size, ImString label, float width = 104)
        {
            var font = ImGui.GetFont();
            float px = size * textScale;
            var bounds = font.CalcTextSizeA(px, float.MaxValue, 0, label);
            if (bounds.X > width*s)
            {
                px *= width*s / bounds.X;
                bounds = font.CalcTextSizeA(px, float.MaxValue, 0, label);
            }
            draw.AddText(font, px, at - bounds * .5f, Foreground, label);
        }

        string? tooltip = null;
        const int steps = 24;
        Span<float2> points = stackalloc float2[(steps + 1)*2];
        for (int slot = 0; slot < menu.Count; slot++)
        {
            var hot = slot == hover;
            var button = describe(menu.Items[slot], hot);
            if (hot) tooltip = button.Tooltip;
            float a = Angle(slot, menu.Count);
            for (int i = 0; i <= steps; i++)
            {
                float t = 2f*i/steps - 1;
                points[i] = center + Unit(a + t*HalfArc(Outer, menu.Count)) * (Outer*s);
                points[points.Length-1-i] = center + Unit(a + t*HalfArc(Inner, menu.Count)) * (Inner*s);
            }
            draw.AddConcavePolyFilled(points, hot ? Hover : Background);
            draw.AddPolyline(points, Rim, ImDrawFlags.Closed, 1.2f*s);
            var at = center + Unit(a) * (121*s);
            if (button.EmptyHint is { } hint)
            {
                if (hot) Text(at, 15, hint, 60);
                else draw.AddCircleFilled(at, 2.5f*s, Foreground);
                continue;
            }
            var icon = at - new float2(0, 19*s);
            button.Icon?.Invoke(draw, icon, s, Foreground);
            if (button.IndicatorColor is { } indicator)
            {
                var dot = button.Icon == null ? icon : icon + new float2(23*s, 0);
                draw.AddCircleFilled(dot, 8*s, Background, 20);
                draw.AddCircleFilled(dot, 6.5f*s, indicator, 20);
            }
            else if (button.Icon == null) at -= new float2(0, 9*s);

            var name = button.Label;
            var second = button.SecondLine;
            float width = Math.Min(112, 840f / menu.Count);
            int limit = (int)(width / 8);
            if (second.Length > 0)
            {
                // Fit both lines at the same size, then center each on the icon axis.
                var font = ImGui.GetFont();
                float longest = Math.Max(font.CalcTextSizeA(16*textScale, float.MaxValue, 0, name).X,
                    font.CalcTextSizeA(16*textScale, float.MaxValue, 0, second).X);
                float size = 16 * Math.Min(1, width*s / longest);
                var mid = at + new float2(0, 9*s);
                var offset = new float2(0, (size + 1)*textScale*.5f);
                Text(mid - offset, size, name, width);
                Text(mid + offset, size, second, width);
            }
            else if (button.Subtitle.Length > 0)
            {
                string label = button.Subtitle;
                Text(at, 16, name, width);
                Text(at + new float2(0,17*textScale), 14,
                    label.Length > limit ? label[..(limit-2)] + ".." : label, width);
            }
            else if (name.Length > limit && button.AutoWrap)
            {
                int split = name.LastIndexOf(' ', limit);
                if (split < limit / 2) split = limit;
                string tail = name[split..].TrimStart();
                Text(at, 16, name[..split], width);
                Text(at + new float2(0,17*textScale), 16,
                    tail.Length > limit ? tail[..(limit-2)] + ".." : tail, width);
            }
            else Text(at + new float2(0,9*s), 16, name, width);
        }
        draw.AddCircleFilled(center, HubRadius*s, hover == Hub ? Hover : Background);
        draw.AddCircle(center, HubRadius*s, Rim, 64, 1.2f*s);
        Text(center - new float2(0,10*textScale), 17, menu.Title);
        Text(center + new float2(0,12*textScale), 14,
            menu.Message ?? (menu.Depth > 0 ? menu.BackLabel : menu.HubLabel));

        // ImGui tooltips sit underneath the foreground list. Draw the hint last on that same list.
        void Tooltip(ImString label)
        {
            var font = ImGui.GetFont();
            float px = 16 * textScale;
            var pad = new float2(8, 5) * s;
            float wrap = Math.Min(360*s, view.Size.X - 2*pad.X);
            var size = font.CalcTextSizeA(px, float.MaxValue, wrap, label) + pad*2;
            var pos = ImGui.GetMousePos() + new float2(16, 12) * s;
            var limit = view.Pos + view.Size - size;
            if (pos.Y > limit.Y) pos.Y -= size.Y + 24*s;
            pos = new float2(Math.Max(view.Pos.X, Math.Min(pos.X, limit.X)), Math.Max(view.Pos.Y, pos.Y));
            draw.AddRectFilled(pos, pos + size, Background, 3*s);
            draw.AddRect(pos, pos + size, Rim, 3*s);
            draw.AddText(font, px, pos + pad, Foreground, label, wrap);
        }

        if (!string.IsNullOrEmpty(tooltip)) Tooltip(tooltip);
        return RadialResult.KeepOpen;
    }
}
