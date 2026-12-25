using System;
using System.Linq;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;
using MeowSci.Ui;

namespace MeowSci.Home2.Ui;

/// <summary>The Balance tab: where the counterweights are, what they leave over, and a load to try them with.</summary>
internal sealed partial class Home2Window
{
    public float TestTonnes = 300f, TestX, TestAngleDeg = 45f;

    private void DrawBalance(Status status)
    {
        ConsoleUi.Section("Counterweights", first: true);
        bool on = BalanceControl.IsOn;
        if (ConsoleUi.CheckboxRow("Balance the drum", "h2Balance", ref on, "Off: the weights go back to where they rest.")) WindowActions.Balance(on);
        if (status.Current is not { Balance: { } b } drum)
        {
            ConsoleUi.Hint("Launch a drum first.");
            return;
        }
        if (status.Drums.Count > 1) PickDrum(status);
        ConsoleUi.Readout("Weights", b.Moving ? "Moving" : "In place", "They slide 0.5 m a second.");
        ConsoleUi.Readout("Attached", ConsoleUi.Number(b.LoadKg / 1000.0, 1, " t"), "Docked ships and the ports. Loose and parked things are not counted.");
        ConsoleUi.Readout("Centre beside the axis", Metres(b.Now.OffsetM), $"With the weights at rest: {Metres(b.Rest.OffsetM)}");
        ConsoleUi.Readout("Axis off at the ends", Metres(b.Now.TiltM), $"How far from its own axis the drum would like to turn, at its ends. With the weights at rest: {Metres(b.Rest.TiltM)}");
        ConsoleUi.Readout("Centre from mid length", Metres(b.Now.AlongM), $"With the weights at rest: {Metres(b.Rest.AlongM)}");
        ConsoleUi.Readout("Wobble at the ends", Metres(b.SwayM) + (b.Damping ? ", damping" : ""), "How far the ends go round the middle of their way. The weights on the spokes take it out.");
        _notice = b.IsSaturated;
        if (_notice) ConsoleUi.Warning("More than the weights can balance: some are at the ends of their rods.");

        ConsoleUi.Section("Where they are");
        for (int i = 0; i < b.Rods.Count; i++)
        {
            WeightRod rod = b.Rods[i];
            ConsoleUi.BeginWideRow(Name(rod));
            ConsoleUi.Progress((b.Places[i] - rod.MinM) / (rod.MaxM - rod.MinM), ConsoleUi.Number(b.Places[i], 1, " m"));
            ConsoleUi.EndWideRow($"{rod.MassKg / 1000.0:0} t, from {rod.MinM:0} to {rod.MaxM:0} m {(rod.IsAlongAxis ? "along the drum" : "from the axis")}; goes to {b.Targets[i]:0.0} m.");
        }

        ConsoleUi.Section("Try a load");
        ConsoleUi.Hint("A mass on the floor that is only a number, to see the weights at work.");
        ConsoleUi.DragRow("Mass", "h2TestMass", ref TestTonnes, 0f, 5000f, 5f, 0, " t");
        ConsoleUi.DragRow("Along the drum", "h2TestX", ref TestX, -330f, 340f, 1f, 0, " m", "0 is mid length, more is towards end B.");
        ConsoleUi.DragRow("Angle", "h2TestAngle", ref TestAngleDeg, 0f, 360f, 1f, 0, " deg");
        ConsoleUi.Readout("On the drum now", ConsoleUi.Number(b.Test.MassKg / 1000.0, 0, " t"));
        ConsoleUi.Gap();
        float half = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("Put it on", half, ConsoleButton.Primary, "h2TestOn")) WindowActions.TestLoad(drum.Id, TestTonnes, TestX, TestAngleDeg);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Take it off", half, id: "h2TestOff")) WindowActions.TestLoad(drum.Id, 0, TestX, TestAngleDeg);
        Failure("balance");
    }

    private static string Metres(double m) => ConsoleUi.Number(Math.Abs(m) < 0.0005 ? 0.0 : m, 3, " m");

    private static string Name(WeightRod rod)
    {
        string end = rod.IsAlongAxis ? "Wall" : rod.X < 0 ? "End A" : "End B";
        return $"{end}, {rod.AngleDeg:0} deg";
    }
}
