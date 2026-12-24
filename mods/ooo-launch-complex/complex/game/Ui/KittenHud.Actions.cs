using System;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Launch;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

internal static partial class KittenHud
{
    private readonly record struct BoardChoice(KittenEva Actor, Vehicle Host, EVADoor Door, IVASeat Seat, int Number);
    private readonly record struct ExitChoice(Vehicle Host, IVASeat Seat, KittenRosterEntryData Kitten, int Number, EvaCheck Check);
    private readonly record struct Pending(KittenRosterData Roster, BoardChoice? Board, ExitChoice? Exit);
    private static Pending? _pending;
    private static KittenEva? _displayActor;
    private static BoardChoice? _displayBoard;
    private static long _displayAt;

    private static bool BoardLocked(KittenEva kitten) => Vehicle.ControlsLockout.Create(Universe.GetSimulationSpeed(),
        kitten.FlightComputer.AttitudeMode, kitten.FlightComputer.BurnMode, kitten.Authority, kitten.Id).IsLockedOutTimeWarp;

    private static void ClearBoardCache()
    {
        _displayActor = null;
        _displayBoard = null;
    }

    private static BoardChoice? BoardForDisplay(KittenEva kitten)
    {
        if (BoardLocked(kitten)) { ClearBoardCache(); return null; }
        long now = Environment.TickCount64;
        // The game's portrait and world prompt already search for doors. Throttle our additional full search only;
        // invalidate a displayed door immediately if its seat becomes occupied, goes away or moves out of range.
        if (!ReferenceEquals(_displayActor, kitten) || now - _displayAt >= 100
            || _displayBoard is { } cached && !StillEligible(cached))
        {
            _displayActor = kitten;
            _displayBoard = FindBoard(kitten);
            _displayAt = now;
        }
        return _displayBoard;
    }

    private static bool StillEligible(BoardChoice choice) => Live(choice.Host)
        && ReferenceEquals(choice.Door.Parent.Tree, choice.Host.Parts)
        && ReferenceEquals(choice.Seat.Parent.Tree, choice.Host.Parts)
        && choice.Seat.AssignedKittenHash == KeyHash.Zero
        && ReferenceEquals(choice.Door.AlignedSeat ?? choice.Host.GetFirstAvailableSeat(), choice.Seat)
        && choice.Actor.CheckBoarding(choice.Host, choice.Door) == BoardingCheck.Ready;

    private static BoardChoice? FindBoard(KittenEva kitten)
    {
        if (_roster == null || !Live(kitten) || BoardLocked(kitten)) return null;
        var target = kitten.FindBoardTarget();
        if (target.Status != BoardTargetStatus.Found || target.Host is not { } host || target.Door is not { } door
            || !Live(host) || host is KittenEva) return null;
        host.Parts.EnsureDerived(DerivedData.EvaSeats);
        bool doorExists = false;
        foreach (var candidate in host.Parts.EVADoors.Modules)
            if (ReferenceEquals(candidate, door)) { doorExists = true; break; }
        if (!doorExists || kitten.CheckBoarding(host, door) != BoardingCheck.Ready) return null;
        if ((door.AlignedSeat ?? host.GetFirstAvailableSeat()) is not { } seat) return null;
        int number = SeatNumber(host, seat);
        if (number == 0 || seat.AssignedKittenHash != KeyHash.Zero) return null;
        return new BoardChoice(kitten, host, door, seat, number);
    }

    private static ExitChoice? FindExit(Vehicle vessel)
    {
        if (_roster == null || !Live(vessel)) return null;
        vessel.Parts.EnsureDerived(DerivedData.EvaSeats);
        if (vessel.Parts.EVADoors.Modules.Length == 0) return null;

        IVASeat? only = null, remembered = null;
        int occupied = 0;
        foreach (var seat in vessel.Parts.Modules.Get<IVASeat>())
        {
            if (seat.AssignedKittenHash == KeyHash.Zero) continue;
            occupied++;
            only = seat;
            if (seat.AssignedKittenHash == _lastEva) remembered = seat;
        }
        // Multiple occupants are ambiguous until the player has controlled one of them as an EVA kitten.
        var selected = remembered ?? (occupied == 1 ? only : null);
        if (selected == null || _roster.Find(selected.AssignedKittenHash) is not { } kitten
            || kitten.Kia || kitten.Retired || kitten.AssignedVehicleId != vessel.Id) return null;
        return new ExitChoice(vessel, selected, kitten, SeatNumber(vessel, selected), vessel.CheckEva(kitten, selected));
    }

    private static int SeatNumber(Vehicle host, IVASeat seat)
    {
        var seats = host.Parts.Modules.Get<IVASeat>();
        for (int i = 0; i < seats.Length; i++)
            if (ReferenceEquals(seats[i], seat)) return i + 1;
        return 0;
    }

    /// <summary>Consume a UI request at the safe input join, after all stock input events and before the solver.</summary>
    internal static void ApplyPending(LaunchComplexSystem system)
    {
        ObserveWorld();
        if (_pending is not { } click) return;
        _pending = null;
        if (!ReferenceEquals(click.Roster, Universe.KittenRoster) || !Context(system, out Vehicle controlled, out _))
        {
            Reject("Kitten controls are no longer available.");
            return;
        }
        try
        {
            if (click.Board is { } board)
            {
                if (!ReferenceEquals(controlled, board.Actor) || FindBoard(board.Actor) is not { } live
                    || !ReferenceEquals(live.Host, board.Host) || !ReferenceEquals(live.Door, board.Door)
                    || !ReferenceEquals(live.Seat, board.Seat) || live.Number != board.Number)
                {
                    Reject("Boarding target or seat changed.");
                    return;
                }
                // Apply the game buffer's own event now, so a subsequent frame cannot change the chosen seat or actor.
                KeyHash kitten = KeyHash.Make(board.Actor.Id);
                new InputEvents.KittenBoardData { Kitten = board.Actor, Host = board.Host, Door = board.Door }.Apply();
                if (ReferenceEquals(Program.ControlledVehicle, board.Host) && board.Seat.AssignedKittenHash == kitten)
                {
                    _lastEva = kitten;
                    KittenVisits.Focus(board.Host);
                    Accept("Boarded");
                }
                else Reject("Boarding was refused by the game.");
            }
            else if (click.Exit is { } exit)
            {
                if (!ReferenceEquals(controlled, exit.Host) || FindExit(exit.Host) is not { } live
                    || !ReferenceEquals(live.Seat, exit.Seat) || !ReferenceEquals(live.Kitten, exit.Kitten)
                    || live.Number != exit.Number || live.Check != EvaCheck.Ready
                    || exit.Seat.AssignedKittenHash != exit.Kitten.NameHash)
                {
                    Reject("The selected kitten or seat changed.");
                    return;
                }
                ExitNow(exit);
            }
        }
        catch (Exception ex) { Reject(ex.Message); }
    }

    private static void ExitNow(ExitChoice exit)
    {
        // The native helper picks a door for this exact seat and appends one EVA request. Consume that request at
        // this safe join, on the main camera, while leaving any other producer's earlier requests in the buffer.
        int before = InputEvents.EvaSpawnBuffer.Count;
        var result = EVADoor.PerformEvaForSeat(exit.Host, exit.Seat);
        if (result != EvaRequest.Queued)
        {
            Reject($"EVA refused: {result}.");
            return;
        }
        if (InputEvents.EvaSpawnBuffer.Count != before + 1)
            throw new InvalidOperationException("Unexpected EVA request count.");
        var spawn = InputEvents.EvaSpawnBuffer.Get()[before];
        InputEvents.EvaSpawnBuffer.Count = before;
        if (!ReferenceEquals(spawn.Vehicle, exit.Host) || !ReferenceEquals(spawn.Seat, exit.Seat)
            || !ReferenceEquals(spawn.RosterEntry, exit.Kitten))
        {
            Reject("EVA request identity changed.");
            return;
        }
        spawn.Camera = Program.GetMainCamera();
        spawn.Apply();
        if (Program.ControlledVehicle is KittenEva kitten && kitten.Id == exit.Kitten.Name)
        {
            _lastEva = exit.Kitten.NameHash;
            Accept("Exited");
        }
        else Reject("EVA was refused by the game.");
    }

    private static void Accept(string result)
    {
        LastResult = result;
        _message = null;
    }

    private static void Reject(string reason)
    {
        LastResult = reason;
        _message = reason;
        _messageAt = Environment.TickCount64;
    }
}
