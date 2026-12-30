using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.RadialMenu;

namespace MeowSci.Conductor;

internal sealed class Wheel
{
    private readonly record struct Entry(RadialButton Button, Action Open);
    private readonly RadialMenu<Entry> _menu;
    internal Vehicle Owner { get; }

    // Harness clicks use the rendered icons, including the library's viewport clamping.
    internal float2 EnginesButton, LightsButton;

    internal Wheel(Vehicle owner)
    {
        Owner = owner;
        _menu = new("conductor", new("Conductor",
        [
            new(new("Engines", EngineIcon), Mod.Engines),
            new(new("Lights", LightIcon), Mod.Lights)
        ])) { Scale = .5f };
        _menu.AnchorAtPointer();
    }

    internal void Draw()
    {
        var result = _menu.Draw(static (entry, _) => entry.Button, static (_, entry) =>
        {
            entry.Open();
            return RadialResult.Close;
        });
        if (result != RadialResult.KeepOpen) Mod.Ring = null;
    }

    private void EngineIcon(ImDrawListPtr d, float2 p, float s, ImColor8 color)
    {
        EnginesButton = p - ImGui.GetMainViewport().Pos;
        d.AddRectFilled(p + new float2(-5,-11)*s, p + new float2(5,-5)*s, color, 2*s);
        d.AddQuadFilled(p + new float2(-4,-4)*s, p + new float2(4,-4)*s,
            p + new float2(10,4)*s, p + new float2(-10,4)*s, color);
        for (int i = -1; i <= 1; i++)
            d.AddLine(p + new float2(i*5,7)*s, p + new float2(i*5,i == 0 ? 12 : 10)*s, color, 2*s);
    }

    private void LightIcon(ImDrawListPtr d, float2 p, float s, ImColor8 color)
    {
        LightsButton = p - ImGui.GetMainViewport().Pos;
        d.AddCircleFilled(p - new float2(0,2*s), 7*s, color, 20);
        d.AddRectFilled(p + new float2(-4,2)*s, p + new float2(4,7)*s, color, s);
        d.AddLine(p + new float2(-3,10)*s, p + new float2(3,10)*s, color, 2*s);
    }
}
