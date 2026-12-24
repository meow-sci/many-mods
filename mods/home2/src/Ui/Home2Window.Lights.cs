using System;
using System.Linq;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;
using MeowSci.Ui;

namespace MeowSci.Home2.Ui;

/// <summary>The Lights tab: day and night of the light bar, and the searchlights.</summary>
internal sealed partial class Home2Window
{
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
        if (ConsoleUi.DragRow("One day lasts", "h2Day", ref DayMinutes, 1f, 1440f, 1f, 0, " min", "Of game time.")) WindowActions.DayLength(DayMinutes);
        float bright = (float)Daylight.Brightness;
        if (ConsoleUi.PercentRow("Brightness", "h2Bright", ref bright)) WindowActions.Brightness(bright);
        ConsoleUi.Gap();
        float quarter = ConsoleUi.ButtonColumn(4);
        foreach (var (name, hour) in new[] { ("Dawn", 6.0), ("Noon", 12.0), ("Dusk", 18.0), ("Midnight", 0.0) })
        {
            if (hour != 6.0) ConsoleUi.SameLine();
            if (ConsoleUi.Button(name, quarter, id: "h2Day" + name, tip: "Makes it so here.")) WindowActions.MakeIt(drum.Id, hour);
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
        Failure("lights");
    }
}
