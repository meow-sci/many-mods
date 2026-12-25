using System;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;
using MeowSci.Ui;

namespace MeowSci.Home2.Ui;

/// <summary>The Elevators tab: a row of buttons for each cabin of the picked end, by the name on its walls.</summary>
internal sealed partial class Home2Window
{
    private void DrawElevators(Status status)
    {
        ConsoleUi.Section($"Elevators, end {End}", first: true);
        if (status.Current is not { } drum)
        {
            ConsoleUi.Hint("Launch a drum first.");
            return;
        }
        if (status.Drums.Count > 1) PickDrum(status);
        PickEnd();
        if (status.Docks.End != End) return; // the next sample has it
        ConsoleUi.Hint("The name is on the cabin's walls, inside and outside. Whatever is in a cabin rides along on its floor. A kitten may hold on to the ladders inside: near the hub the ride pushes sideways, the more the slower the drum turns.");
        foreach (CabinView cabin in status.Docks.Cabins) DrawCabin(drum.Id, cabin);
        Failure("elevators");
    }

    private static void DrawCabin(string drum, CabinView view)
    {
        ElevatorCabin cabin = view.Cabin;
        string goal = view.Goal == ElevatorStop.Hub ? "hub" : "drum";
        string state = view.IsHeld ? $"Held on the way to the {goal}"
            : view.IsMoving ? view.Goal == null ? "Stops" : FormattableString.Invariant($"To the {goal}, {view.SecondsLeft:0} s")
            : view.At switch { ElevatorStop.Hub => "At the hub", ElevatorStop.Drum => "At the drum's floor", _ => "Stopped on the way" };
        ConsoleUi.Readout($"Elevator {cabin.Name}, spoke {cabin.Spoke}", state + (view.Riders > 0 ? $", {view.Riders} on board" : ""));
        float quarter = ConsoleUi.ButtonColumn(4);
        string id = $"h2Lift{cabin.Number}-";
        foreach (ElevatorStop stop in (ElevatorStop[])[ElevatorStop.Drum, ElevatorStop.Hub])
        {
            if (ConsoleUi.Button(stop == ElevatorStop.Drum ? "Drum" : "Hub", quarter, id: id + stop, enabled: view.At != stop && (view.IsHeld || view.Goal != stop)))
                WindowActions.Elevator(drum, cabin.Slot, stop);
            ConsoleUi.SameLine();
        }
        if (ConsoleUi.Button(view.IsHeld ? "Go on" : "Hold", quarter, id: id + "Hold", enabled: view.Goal != null, tip: "Waits where it is until you press again."))
            WindowActions.HoldElevator(drum, cabin.Slot);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Stop", quarter, id: id + "Stop", enabled: view.Goal != null, tip: "Stops where it is and forgets where it was going."))
            WindowActions.StopElevator(drum, cabin.Slot);
    }
}
