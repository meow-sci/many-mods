using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.Conductor;

internal sealed class Wheel(Vehicle owner)
{
    internal Vehicle Owner { get; } = owner;
    private readonly float2 _anchor = ImGui.GetMousePos();
    internal float2 Button, LightsButton;
    private bool _shown;
    private static readonly ImColor8 Accent = new(83, 242, 225, 255), Rim = new(204, 227, 249, 160),
        Ink = new(12, 21, 38, 240), Hot = new(19, 97, 108, 250);

    // Leave the unused sector as a dial with no placeholder buttons.
    private static float2 Unit(float a) => new(MathF.Sin(a), -MathF.Cos(a));
    private static float Arc(float r) => MathF.PI / 4 - MathF.Asin(3.5f / r);
    private const float Inner = 61, Outer = 150;
    private static readonly float2[] Wedge = new float2[66], Ticks = new float2[23];

    static Wheel()
    {
        for (int i = 0; i < Ticks.Length; i++) Ticks[i] = Unit(MathF.Tau*(i+19)/48);
        for (int i = 0; i <= 32; i++)
        {
            float t = i/16f - 1;
            Wedge[i] = Unit(t*Arc(Outer))*Outer;
            Wedge[65-i] = Unit(t*Arc(Inner))*Inner;
        }
    }

    internal static void Bulb(ImDrawListPtr d, float2 p, float s, ImColor8 color)
    {
        d.AddCircleFilled(p,9*s,color,20);
        d.AddRectFilled(p+new float2(-4,6)*s,p+new float2(4,11)*s,color,s);
        d.AddLine(p+new float2(-3,14)*s,p+new float2(3,14)*s,color,2*s);
        for (int i=-2; i<=2; ++i)
        {
            var ray = Unit(i*MathF.PI/4)*s;
            d.AddLine(p+ray*12,p+ray*16,color,2*s);
        }
    }

    internal void Draw()
    {
        var view = ImGui.GetMainViewport();
        float s = Math.Min(Math.Clamp(ImGui.GetFontSize() / 16, .8f, 2.5f), Math.Min(view.Size.X, view.Size.Y) / 330);
        if (s <= 0) return;
        float m = (Outer + 6) * s;
        var c = new float2(Math.Clamp(_anchor.X, view.Pos.X+m, view.Pos.X+view.Size.X-m),
            Math.Clamp(_anchor.Y, view.Pos.Y+m, view.Pos.Y+view.Size.Y-m));
        Button = c - new float2(0,102*s) - view.Pos;
        LightsButton = c + new float2(102*s,0) - view.Pos;
        var delta = (ImGui.GetMousePos() - c) / s;
        float r = delta.Length();
        bool engines = r is >= Inner and <= Outer && Math.Abs(MathF.Atan2(delta.X, -delta.Y)) <= Arc(r);
        bool lights = r is >= Inner and <= Outer && Math.Abs(MathF.Atan2(delta.Y,delta.X)) <= Arc(r);
        if (_shown && (ImGui.IsMouseClicked(ImGuiMouseButton.Left) || ImGui.IsMouseClicked(ImGuiMouseButton.Right)))
        {
            Mod.Ring = null;
            if (engines && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) Mod.Engines();
            if (lights && ImGui.IsMouseClicked(ImGuiMouseButton.Left)) Mod.Lights();
            return;
        }
        _shown = true;
        ImGui.SetNextWindowPos(c - new float2(Outer*s));
        ImGui.SetNextWindowSize(new float2(Outer*2*s));
        ImGui.Begin("##ConductorWheel"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground |
            ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking);
        ImGui.End();
        var d = ImGui.GetForegroundDrawList(view);
        void Text(float x, float y, float size, ImColor8 color, ImString label)
        {
            var font = ImGui.GetFont();
            d.AddText(font, size*s, c + new float2(x,y)*s -
                font.CalcTextSizeA(size*s, float.MaxValue, 0, label)*.5f, color, label);
        }

        for (int i = 19; i <= 41; i++)
        {
            var dir = Ticks[i-19];
            d.AddLine(c + dir*(66*s), c + dir*((i%4 == 0 ? 78 : 71)*s), Rim, 2*s);
        }
        Span<float2> wedge = stackalloc float2[66];
        for (int i = 0; i < wedge.Length; i++) wedge[i] = c + Wedge[i]*s;
        d.AddConcavePolyFilled(wedge, engines ? Hot : Ink);
        d.AddPolyline(wedge, engines ? Accent : Rim, ImDrawFlags.Closed, (engines ? 2.5f : 1.4f)*s);
        d.AddPolyline(wedge[9..24], Accent, ImDrawFlags.None, 3*s);
        var p = c - new float2(0, 121*s);
        d.AddRectFilled(p-new float2(6,8)*s, p+new float2(6,0)*s, Accent, 2*s);
        d.AddQuadFilled(p+new float2(-5,1)*s, p+new float2(5,1)*s, p+new float2(11,10)*s, p+new float2(-11,10)*s, Accent);
        for (int i = -1; i <= 1; i++)
            d.AddLine(p+new float2(i*6,13)*s, p+new float2(i*6, i == 0 ? 20 : 17)*s, Accent, 2*s);
        Text(0,-86, 17, ImColor8.White, "Engines"u8);
        for (int i = 0; i < wedge.Length; i++) wedge[i] = c + new float2(-Wedge[i].Y,Wedge[i].X)*s;
        d.AddConcavePolyFilled(wedge,lights ? Hot : Ink);
        d.AddPolyline(wedge,lights ? Accent : Rim,ImDrawFlags.Closed,(lights ? 2.5f : 1.4f)*s);
        d.AddPolyline(wedge[9..24],Accent,ImDrawFlags.None,3*s);
        Bulb(d,c+new float2(104,-14)*s,s,Accent);
        Text(104,13,17,ImColor8.White,"Lights"u8);
        d.AddCircleFilled(c, 55*s, r <= 55 ? Hot : Ink);
        d.AddCircle(c, 55*s, r <= 55 ? Accent : Rim, 64, 1.4f*s);
        Text(0,-9, 17, Accent, "Conductor"u8);
        Text(0,12, 14, ImColor8.White, "Close"u8);
    }
}
