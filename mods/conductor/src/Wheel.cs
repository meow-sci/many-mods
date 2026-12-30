using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.ConductorLib;
using MeowSci.RadialMenu;

namespace MeowSci.Conductor;

internal sealed class Wheel
{
    private readonly record struct Entry(RadialButton Button, Action Activate,
        Func<bool?>? State = null, string? WhenOn = null, string? WhenOff = null);
    private static readonly ImColor8 On = new(80, 230, 116, 255);
    private static readonly ImColor8 Off = new(200, 204, 210, 255);
    private readonly RadialMenu<Entry> _menu;
    internal Vehicle Owner { get; }

    // Harness clicks use the rendered icons, including the library's viewport clamping.
    internal float2 EnginesButton, LightsButton, SwitchButton, LegsButton;

    internal Wheel(Vehicle owner)
    {
        Owner = owner;
        _menu = new("conductor", new("Conductor",
        [
            new(new("Engines", EngineIcon), Mod.Engines),
            new(new("Lights", LightIcon), Mod.Lights),
            new(new("All lights", SwitchIcon), ToggleLights, () => LightControls.AnyOn(Owner),
                "Turn all lights off", "Turn all lights on"),
            new(new("Legs", LegsIcon), () => LegControls.ToggleAll(Owner), () => LegControls.AllDeployed(Owner),
                "Retract all landing legs", "Deploy all landing legs")
        ])) { Scale = .75f, TextScale = 1 };
        _menu.AnchorAtPointer();
    }

    private void ToggleLights()
    {
        if (LightControls.AnyOn(Owner) is bool on) LightControls.SetAll(Owner, !on);
    }

    private static RadialButton Describe(Entry entry, bool hovered)
    {
        if (entry.State == null) return entry.Button;
        bool? on = entry.State();
        return entry.Button with
        {
            IndicatorColor = on == true ? On : Off,
            Tooltip = !hovered ? null : on switch
            {
                true => entry.WhenOn,
                false => entry.WhenOff,
                null => "Unavailable on this vehicle"
            }
        };
    }

    internal void Draw()
    {
        var result = _menu.Draw(Describe, static (_, entry) =>
        {
            entry.Activate();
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

    private void SwitchIcon(ImDrawListPtr d, float2 p, float s, ImColor8 color)
    {
        SwitchButton = p - ImGui.GetMainViewport().Pos;
        d.AddRect(p + new float2(-12,-7)*s, p + new float2(12,7)*s, color, 7*s, default, 2*s);
        d.AddCircleFilled(p + new float2(5,0)*s, 4*s, color, 16);
    }

    private void LegsIcon(ImDrawListPtr d, float2 p, float s, ImColor8 color)
    {
        LegsButton = p - ImGui.GetMainViewport().Pos;
        d.AddLine(p + new float2(-8,-11)*s, p + new float2(-8,1)*s, color, 4*s);
        d.AddLine(p + new float2(-8,-10)*s, p + new float2(6,10)*s, color, 3*s);
        d.AddLine(p + new float2(-8,0)*s, p + new float2(1,3)*s, color, 2*s);
        d.AddLine(p + new float2(-1,10)*s, p + new float2(13,10)*s, color, 3*s);
    }

    private void LightIcon(ImDrawListPtr d, float2 p, float s, ImColor8 color)
    {
        LightsButton = p - ImGui.GetMainViewport().Pos;
        d.AddCircleFilled(p - new float2(0,2*s), 7*s, color, 20);
        d.AddRectFilled(p + new float2(-4,2)*s, p + new float2(4,7)*s, color, s);
        d.AddLine(p + new float2(-3,10)*s, p + new float2(3,10)*s, color, 2*s);
    }
}
