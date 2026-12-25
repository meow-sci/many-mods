using System;
using System.Linq;
using Brutal.ImGuiApi;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;
using MeowSci.Ui;

namespace MeowSci.Home2.Ui;

/// <summary>The Lights tab: day and night of the light bar, and the searchlights.</summary>
internal sealed partial class Home2Window
{
    private static readonly string[] ModeNames = ["Day and night", "Always on", "Off"];

    public float DayMinutes = (float)(Daylight.DefaultPeriodS / 60.0);

    private void DrawLights(Status status)
    {
        ConsoleUi.Section("Day and night", first: true);
        if (status.Current is not { } drum)
        {
            ConsoleUi.Hint("Launch a drum first.");
            return;
        }
        if (status.Drums.Count > 1) PickDrum(status);
        ConsoleUi.Readout("Time of day here", status.Lights.Hour, "Under the kitten or ship you control, or else at spoke 1. The light bar goes by its own clock, whatever the drum and the sun outside do.");
        int mode = (int)Daylight.Mode;
        if (ConsoleUi.ChoiceRow("Light bar", "h2BarMode", ModeNames, ref mode, "Day and night: a part of the circle is lit and goes round. Always on: all of it.")) WindowActions.Light((BarLight)mode);
        bool turns = Daylight.Mode == BarLight.DayAndNight;
        if (!turns) ImGui.BeginDisabled();
        float lit = (float)Daylight.Cycle.LitDeg;
        if (ConsoleUi.SliderRow("Lit part", "h2BarLit", ref lit, 0f, 360f, 0, " deg", "How much of the circle has day at a time: 180 is half.")) WindowActions.LitAngle(lit);
        if (ConsoleUi.DragRow("One day lasts", "h2Day", ref DayMinutes, 1f, 1440f, 1f, 0, " min", "Of game time.")) WindowActions.DayLength(DayMinutes);
        if (!turns) ImGui.EndDisabled();
        float bright = (float)Daylight.Brightness;
        if (Daylight.Mode == BarLight.Off) ImGui.BeginDisabled();
        if (ConsoleUi.PercentRow("Illumination", "h2Bright", ref bright)) WindowActions.Brightness(bright);
        if (Daylight.Mode == BarLight.Off) ImGui.EndDisabled();
        bool safety = Daylight.SafetyLights;
        if (ConsoleUi.CheckboxRow("Safety lights", "h2Safety", ref safety, "Half of the lights in the roads shine wherever the light bar leaves it dark.")) WindowActions.SafetyLights(safety);
        ConsoleUi.Gap();
        float quarter = ConsoleUi.ButtonColumn(4);
        foreach (var (name, hour) in new[] { ("Dawn", 6.0), ("Noon", 12.0), ("Dusk", 18.0), ("Midnight", 0.0) })
        {
            if (hour != 6.0) ConsoleUi.SameLine();
            if (ConsoleUi.Button(name, quarter, id: "h2Day" + name, enabled: turns, tip: "Makes it so here.")) WindowActions.MakeIt(drum.Id, hour);
        }
        Failure("day");

        ConsoleUi.Section("Searchlights");
        ConsoleUi.Hint($"The nearest free one on the spine follows what you tick, up to {SpotlightRota<object>.MostLit} at a time.");
        foreach (LitLine line in status.Lights.Bodies)
        {
            bool on = line.IsWanted;
            if (ConsoleUi.CheckboxRow(line.Id, "h2Lit-" + line.Id, ref on, line.IsWanted && !line.IsLit ? "Waiting for a free searchlight." : null)) WindowActions.Searchlight(line.Id, on);
        }
        if (status.Lights.Bodies.Count == 0) ConsoleUi.Hint("Nothing in the drum yet.");
        ConsoleUi.Gap();
        if (ConsoleUi.Button("All off", ConsoleUi.FullWidth, id: "h2LitOff", enabled: status.Lights.Bodies.Any(b => b.IsWanted))) WindowActions.SearchlightsOff();

        ConsoleUi.Section("Disco");
        DrawDisco(Spotlights.HeadsOf(Mod.Dims!).Length);
        Failure("lights");
    }

    private static void DrawDisco(int heads)
    {
        DiscoSettings disco = DiscoShow.Settings;
        bool on = DiscoShow.IsOn;
        if (ConsoleUi.CheckboxRow("Disco", "h2Disco", ref on, "Searchlights that follow nothing wander round the drum in changing colours. The ones you ticked above stay on what they follow.")) WindowActions.Disco(on, disco);
        if (!on) ImGui.BeginDisabled();
        float lamps = disco.Lamps, speed = (float)disco.Speed, swing = (float)disco.SwingDeg, blend = (float)disco.BlendSeconds;
        if (ConsoleUi.SliderRow("Lights", "h2DiscoLamps", ref lamps, 1f, heads, 0, "", "How many take part.")) WindowActions.Disco(on, disco with { Lamps = (int)Math.Round(lamps) });
        if (ConsoleUi.SliderRow("Speed", "h2DiscoSpeed", ref speed, (float)DiscoSettings.LeastSpeed, (float)DiscoSettings.MostSpeed, 1, "x", "Each light has a pace of its own; this is times all of them."))
            WindowActions.Disco(on, disco with { Speed = speed });
        if (ConsoleUi.SliderRow("Swing", "h2DiscoSwing", ref swing, (float)DiscoSettings.LeastSwingDeg, (float)DiscoSettings.MostSwingDeg, 0, " deg", "How far to the sides the lights go."))
            WindowActions.Disco(on, disco with { SwingDeg = swing });
        if (ConsoleUi.SliderRow("Colour change", "h2DiscoBlend", ref blend, (float)DiscoSettings.LeastBlendSeconds, (float)DiscoSettings.MostBlendSeconds, 1, " s", "From one colour to the next, on average."))
            WindowActions.Disco(on, disco with { BlendSeconds = blend });
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Shuffle", ConsoleUi.FullWidth, id: "h2DiscoShuffle", enabled: on, tip: "New patterns, paces and colours for every light.")) WindowActions.Disco(on, disco with { Seed = Random.Shared.Next(1, 1_000_000) });
        if (!on) ImGui.EndDisabled();
    }
}
