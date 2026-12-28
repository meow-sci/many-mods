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

    private static readonly ImColor8 Accent = new(83, 242, 225, 255);
    private static readonly ImColor8 Ink = new(12, 21, 38, 236);
    private static readonly ImColor8 Rim = new(204, 227, 249, 150);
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
        void Text(float2 at, float size, ImColor8 color, ImString label, float width = 104)
        {
            var font = ImGui.GetFont();
            float px = size * s;
            float w = font.CalcTextSizeA(px, float.MaxValue, 0, label).X;
            if (w > width*s) px *= width*s / w;
            draw.AddText(font, px, at - font.CalcTextSizeA(px, float.MaxValue, 0, label) * .5f, color, label);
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
            draw.AddConcavePolyFilled(points, empty ? new ImColor8(10, 18, 35, 140) :
                hot ? new ImColor8(19, 97, 108, 248) : Ink);
            draw.AddPolyline(points, hot ? Accent : Rim, ImDrawFlags.Closed, (hot ? 2.5f : 1.2f)*s);
            var at = center + Unit(a) * (121*s);
            if (empty)
            {
                if (hot) Text(at, 15, Accent, "+ Add"u8, 60);
                else draw.AddCircleFilled(at, 2.5f*s, Rim);
                continue;
            }
            draw.AddPolyline(points[7..18], Accent, ImDrawFlags.None, 3*s);
            var icon = at - new float2(0, 19*s);
            if (button.Kind == ActionKind.Folder)
            {
                draw.AddRectFilled(icon - new float2(11,7)*s, icon + new float2(11,8)*s, Accent, 2*s);
                draw.AddRectFilled(icon - new float2(11,10)*s, icon - new float2(1,5)*s, Accent, 2*s);
            }
            else if (button.Kind == ActionKind.Dance)
            {
                draw.AddCircleFilled(icon - new float2(0,8*s), 3*s, Accent);
                draw.AddLine(icon - new float2(0,4*s), icon + new float2(0,3*s), Accent, 2*s);
                for (int j = -1; j <= 1; j += 2)
                {
                    draw.AddLine(icon - new float2(0,2*s), icon + new float2(10*j,4*j-2)*s, Accent, 2*s);
                    draw.AddLine(icon + new float2(0,3*s), icon + new float2(6*j,10)*s, Accent, 2*s);
                }
            }
            else for (int j = -2; j <= 2; j++)
            {
                float h = j switch { -1 => 9, 1 => 7, 0 => 5, _ => 3 };
                var p = icon + new float2(6*j,0)*s;
                draw.AddLine(p - new float2(0,h*s), p + new float2(0,h*s), Accent, 3*s);
            }

            string name = button.Title(party.Data);
            float width = Math.Min(112, 840f / Count);
            int limit = (int)(width / 8);
            if (button.Kind == ActionKind.Dance && button.WithAudio)
            {
                string label = button.File.Length == 0 ? "Pick audio" : party.Data.Label(button.File);
                Text(at, 16, ImColor8.White, name, width);
                Text(at + new float2(0,17*s), 14, Accent,
                    "+ " + (label.Length > limit ? label[..(limit-2)] + ".." : label), width);
            }
            else if (name.Length > limit)
            {
                int split = name.LastIndexOf(' ', limit);
                if (split < limit / 2) split = limit;
                string tail = name[split..].TrimStart();
                Text(at, 16, ImColor8.White, name[..split], width);
                Text(at + new float2(0,17*s), 16, ImColor8.White,
                    tail.Length > limit ? tail[..(limit-2)] + ".." : tail, width);
            }
            else Text(at + new float2(0,9*s), 16, ImColor8.White, name, width);
            if (hot && button.Kind == ActionKind.Dance && button.WithAudio)
                ImGui.SetTooltip($"{name}  +  {party.Data.Label(button.File)}");
            if (hot && button.Kind == ActionKind.Audio)
                ImGui.SetTooltip($"{name}  /  {button.Audio.Volume:0}%  /  {button.Audio.Speed:0}%");
        }
        draw.AddCircleFilled(center, 59*s, hover == Hub ? new ImColor8(19,97,108,248) : Ink);
        draw.AddCircle(center, 59*s, hover == Hub ? Accent : Rim, 64, 1.4f*s);
        Text(center - new float2(0,10*s), 17, Accent,
            _path.TryPeek(out var folder) ? folder.Title(party.Data) : "Dance Party");
        Text(center + new float2(0,12*s), 14, ImColor8.White,
            Message ?? (Depth > 0 ? "< Back" : "Settings"));
    }
}
