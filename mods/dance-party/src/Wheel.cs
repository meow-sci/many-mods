using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.DancePartyLib;
using static MeowSci.DanceParty.WheelLayout;

namespace MeowSci.DanceParty;

internal sealed class Wheel(KittenEva owner)
{
    private readonly float2 _anchor = ImGui.GetMousePos();
    private readonly List<Routine> _routines = Routine.Catalog();
    private int _page;
    public KittenEva Owner { get; } = owner;
    public string? Message { get; set; }
    public int Count => _routines.Count;
    public int Frames { get; private set; }
    public Routine? At(int slot) => slot >= 0 && slot < Slots
        ? _routines.ElementAtOrDefault(_page * Slots + slot) : null;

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
        int hover = Hit(mouse.X, mouse.Y);
        int pages = Pages(Count);
        if (pages > 1 && ImGui.GetIO().MouseWheel != 0)
        {
            _page = (_page + pages - Math.Sign(ImGui.GetIO().MouseWheel)) % pages;
            Message = null;
        }
        return (center, s, hover);
    }

    public void Render(float2 center, float s, int hover)
    {
        Frames++;
        var view = ImGui.GetMainViewport();
        int pages = Pages(Count);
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
        for (int slot = 0; slot < Slots; slot++)
        {
            var routine = At(slot);
            var hot = slot == hover && routine != null;
            float a = Angle(slot);
            for (int i = 0; i <= steps; i++)
            {
                float t = 2f*i/steps - 1;
                points[i] = center + Unit(a + t*HalfArc(Outer)) * (Outer*s);
                points[points.Length-1-i] = center + Unit(a + t*HalfArc(Inner)) * (Inner*s);
            }
            draw.AddConcavePolyFilled(points, routine == null ? new ImColor8(10, 18, 35, 140) :
                hot ? new ImColor8(19, 97, 108, 248) : Ink);
            draw.AddPolyline(points, hot ? Accent : Rim, ImDrawFlags.Closed, (hot ? 2.5f : 1.2f)*s);
            var at = center + Unit(a) * (121*s);
            if (routine == null)
            {
                draw.AddCircleFilled(at, 2.5f*s, Rim);
                continue;
            }
            draw.AddPolyline(points[7..18], Accent, ImDrawFlags.None, 3*s);
            // Equalizer bars above the clip label.
            for (int j = -2; j <= 2; j++)
            {
                float h = j switch { -1 => 9, 1 => 7, 0 => 5, _ => 3 };
                var p = at + new float2(6*j, -19)*s;
                draw.AddLine(p - new float2(0,h*s), p + new float2(0,h*s), Accent, 3*s);
            }
            string name = routine.Name;
            int split = name.Length > 10 ? name.IndexOf(' ', name.Length / 3) : -1;
            if (split > 0)
            {
                Text(at, 17, ImColor8.White, name[..split]);
                Text(at + new float2(0,18*s), 17, ImColor8.White, name[(split+1)..]);
            }
            else Text(at + new float2(0,9*s), 17, ImColor8.White, name);
        }
        draw.AddCircleFilled(center, 59*s, Ink);
        draw.AddCircle(center, 59*s, Rim, 64, 1.4f*s);
        Text(center - new float2(0,10*s), 17, Accent, "Dance Party"u8);
        if (Message != null) Text(center + new float2(0,12*s), 14, ImColor8.White, Message);
        else if (pages > 1) Text(center + new float2(0,12*s), 14, ImColor8.White, $"Scroll  {_page+1}/{pages}");
        else Text(center + new float2(0,12*s), 14, ImColor8.White, Mod.Active == null ? "Esc  Close" : "Esc  Stop");
    }
}
