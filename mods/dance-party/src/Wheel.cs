using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.DancePartyLib;
using static MeowSci.DanceParty.WheelLayout;

namespace MeowSci.DanceParty;

internal sealed class Wheel(KittenEva owner, Party party)
{
    private readonly float2 _anchor = ImGui.GetMousePos();
    public const int Hub = -2;
    private readonly Stack<Assignment> _path = new();
    private Ring Current => _path.TryPeek(out var parent) ? parent.Children() : party.Data.Root;
    public int Depth => _path.Count;
    public IEnumerable<Assignment> Folders => _path.Reverse();
    public KittenEva Owner { get; } = owner;
    public string? Message { get; set; }
    public int Count => Current.Count;
    public int Frames { get; private set; }
    public Assignment? At(int slot) => slot >= 0 && slot < Count ? Current.Buttons[slot] : null;

    public void Enter(Assignment folder) => _path.Push(folder);
    public bool Back()
    {
        Message = null;
        return _path.TryPop(out _);
    }

    private static readonly ImColor8 Background = new(0, 0, 0, 178);
    private static readonly ImColor8 Hover = new(48, 48, 48, 178);
    private static readonly ImColor8 Rim = new(124, 124, 124, 104);
    private static readonly ImColor8 Foreground = new(235, 235, 235, 255);

    private static float2 Unit(float a) => new(MathF.Cos(a), MathF.Sin(a));

    // Stargato's AdjustHud uses concentric arcs separated by constant-width gaps.
    // Use the same angular inset for pointer tests and for both rims.
    public (float2 Center, float Scale, int Slot) UpdatePointer()
    {
        var view = ImGui.GetMainViewport();
        float s = Math.Min(Math.Clamp(ImGui.GetFontSize() / 16, .85f, 2.5f), Math.Min(view.Size.X, view.Size.Y) / 390);
        if (s <= 0) return default;
        float margin = (Outer + 8) * s;
        var center = new float2(Math.Clamp(_anchor.X, view.Pos.X + margin, view.Pos.X + view.Size.X - margin),
            Math.Clamp(_anchor.Y, view.Pos.Y + margin, view.Pos.Y + view.Size.Y - margin));
        var mouse = (ImGui.GetMousePos() - center) / s;
        int hover = mouse.Length() <= 59 ? Hub : Hit(mouse.X, mouse.Y, Count);
        return (center, s, hover);
    }

    public void Render(float2 center, float s, int hover)
    {
        Frames++;
        var view = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(center - new float2(Outer*s));
        ImGui.SetNextWindowSize(new float2(2*Outer*s));
        ImGui.Begin("##DancePartyWheel"u8, ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoDecoration |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking);
        ImGui.End();
        var draw = ImGui.GetForegroundDrawList(view);
        void Text(float2 at, float size, ImString label, float width = 104)
        {
            var font = ImGui.GetFont();
            float px = size * s;
            float w = font.CalcTextSizeA(px, float.MaxValue, 0, label).X;
            if (w > width*s) px *= width*s / w;
            draw.AddText(font, px, at - font.CalcTextSizeA(px, float.MaxValue, 0, label) * .5f, Foreground, label);
        }

        const int steps = 24;
        Span<float2> points = stackalloc float2[(steps + 1)*2];
        for (int slot = 0; slot < Count; slot++)
        {
            var button = Current.Buttons[slot];
            bool empty = button.Kind == ActionKind.Empty;
            var hot = slot == hover;
            float a = Angle(slot, Count);
            for (int i = 0; i <= steps; i++)
            {
                float t = 2f*i/steps - 1;
                points[i] = center + Unit(a + t*HalfArc(Outer, Count)) * (Outer*s);
                points[points.Length-1-i] = center + Unit(a + t*HalfArc(Inner, Count)) * (Inner*s);
            }
            draw.AddConcavePolyFilled(points, hot ? Hover : Background);
            draw.AddPolyline(points, Rim, ImDrawFlags.Closed, 1.2f*s);
            var at = center + Unit(a) * (121*s);
            if (empty)
            {
                if (hot) Text(at, 15, "+ Add"u8, 60);
                else draw.AddCircleFilled(at, 2.5f*s, Foreground);
                continue;
            }
            var icon = at - new float2(0, 19*s);
            if (button.Kind == ActionKind.Folder)
            {
                draw.AddRectFilled(icon - new float2(11,7)*s, icon + new float2(11,8)*s, Foreground, 2*s);
                draw.AddRectFilled(icon - new float2(11,10)*s, icon - new float2(1,5)*s, Foreground, 2*s);
            }
            else if (button.Kind == ActionKind.Dance)
            {
                draw.AddCircleFilled(icon - new float2(0,8*s), 3*s, Foreground);
                draw.AddLine(icon - new float2(0,4*s), icon + new float2(0,3*s), Foreground, 2*s);
                for (int j = -1; j <= 1; j += 2)
                {
                    draw.AddLine(icon - new float2(0,2*s), icon + new float2(10*j,4*j-2)*s, Foreground, 2*s);
                    draw.AddLine(icon + new float2(0,3*s), icon + new float2(6*j,10)*s, Foreground, 2*s);
                }
            }
            else for (int j = -2; j <= 2; j++)
            {
                float h = j switch { -1 => 9, 1 => 7, 0 => 5, _ => 3 };
                var p = icon + new float2(6*j,0)*s;
                draw.AddLine(p - new float2(0,h*s), p + new float2(0,h*s), Foreground, 3*s);
            }

            var (name, second) = button.WheelLabel(party.Data);
            float width = Math.Min(112, 840f / Count);
            int limit = (int)(width / 8);
            if (second.Length > 0)
            {
                // Fit both lines at the same size, then center each on the icon axis.
                var font = ImGui.GetFont();
                float longest = Math.Max(font.CalcTextSizeA(16*s, float.MaxValue, 0, name).X,
                    font.CalcTextSizeA(16*s, float.MaxValue, 0, second).X);
                float size = 16 * Math.Min(1, width*s / longest);
                var mid = at + new float2(0, 9*s);
                var offset = new float2(0, (size + 1)*s*.5f);
                Text(mid - offset, size, name, width);
                Text(mid + offset, size, second, width);
            }
            else if (button.Kind == ActionKind.Dance && button.WithAudio)
            {
                string label = button.File.Length == 0 ? "Pick audio" : party.Data.Label(button.File);
                Text(at, 16, name, width);
                Text(at + new float2(0,17*s), 14,
                    "+ " + (label.Length > limit ? label[..(limit-2)] + ".." : label), width);
            }
            else if (name.Length > limit && string.IsNullOrWhiteSpace(button.LabelLine1))
            {
                int split = name.LastIndexOf(' ', limit);
                if (split < limit / 2) split = limit;
                string tail = name[split..].TrimStart();
                Text(at, 16, name[..split], width);
                Text(at + new float2(0,17*s), 16,
                    tail.Length > limit ? tail[..(limit-2)] + ".." : tail, width);
            }
            else Text(at + new float2(0,9*s), 16, name, width);
        }
        draw.AddCircleFilled(center, 59*s, hover == Hub ? Hover : Background);
        draw.AddCircle(center, 59*s, Rim, 64, 1.2f*s);
        Text(center - new float2(0,10*s), 17,
            _path.TryPeek(out var folder) ? folder.Title(party.Data) : "Dance Party");
        Text(center + new float2(0,12*s), 14,
            Message ?? (Depth > 0 ? "< Back" : "Settings"));

        // ImGui tooltips sit underneath the foreground list. Draw the hint last on that same list.
        void Tooltip(ImString label)
        {
            var font = ImGui.GetFont();
            float px = ImGui.GetFontSize();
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

        if (At(hover) is { } hovered)
        {
            if (hovered.Kind == ActionKind.Dance && hovered.WithAudio)
                Tooltip($"{hovered.Title(party.Data)}  +  {party.Data.Label(hovered.File)}");
            else if (hovered.Kind == ActionKind.Audio)
                Tooltip($"{hovered.Title(party.Data)}  /  {hovered.Audio.Volume:0}%  /  {hovered.Audio.Speed:0}%");
        }
    }
}
