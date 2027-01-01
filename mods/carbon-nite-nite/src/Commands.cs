using System.Text.Json;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

public sealed partial class Mod
{
    [AgentCommand("cryo.profiler", Summary = "Cryotube CPU times, allocations, submissions and shared scene GPU times from View > Profiler.")]
    internal static string Profile() => Performance.Report();

    [AgentCommand("cryo.state", Summary = "Report chamber, crew and exposure state.")]
    internal static string State(string parameters)
    {
        var tubes = new List<object>();
        if (Program.ControlledVehicle?.Parts is { } tree)
        {
            tree.EnsureHabitatZones();
            foreach (var tube in tree.Modules.Get<Cryotube>())
            {
                var crew = tube.Occupant;
                var zone = HabitatZone.FindZone(tree, tube.Parent);
                tubes.Add(new
                {
                    showCone = tube.ShowCone,
                    charge = tube.AvailableJoules, freezeJoules = tube.FreezeJoules, wakeJoules = tube.WakeJoules,
                    pattern = tube.Frozen ? tube.Pattern.ToString() : null,
                    targets = Cryotube.Candidates().Select(e =>
                    {
                        var reason = tube.Check(e, out double metres);
                        return new { name = e.Id, reason, distance = double.IsFinite(metres) ? metres : -1 };
                    }).ToArray(),
                    name = crew?.Name, frozen = tube.Frozen, busy = tube.Busy, phase = tube.Phase,
                    active = zone?.CountKittens(), dose = crew?.LifetimeDose.Value(),
                    acute = crew?.AcuteDose.Value(), eva = crew == null ? null :
                        tree.OwningVehicle!.CheckEva(crew, tube.Seat).ToString(),
                    without = crew == null ? null : Enum.GetValues<LifeSupportSupply>().Select(s =>
                        crew.Condition.GetTimeWithout(s, Universe.GetElapsedTime()).Seconds()).ToArray()
                });
            }
        }
        return JsonSerializer.Serialize(new { ready, tubes });
    }

    private static Cryotube Selected(string parameters)
    {
        using var doc = JsonDocument.Parse(parameters);
        var tree = Program.ControlledVehicle?.Parts ?? throw new InvalidOperationException("Select a vessel");
        return tree.Modules.Get<Cryotube>()[doc.RootElement.TryGetProperty("index", out var i) ? i.GetInt32() : 0];
    }

    [AgentCommand("cryo.pose", Summary = "Preview a foil pattern on a frozen chamber.", Params = ["index:int", "pattern:string"])]
    internal static string Pose(string parameters)
    {
        using var doc = JsonDocument.Parse(parameters);
        var pattern = Enum.Parse<Imprint>(doc.RootElement.GetProperty("pattern").GetString()!, true);
        Selected(parameters).PreviewImprint(pattern);
        return State(parameters);
    }

    [AgentCommand("cryo.cone", Summary = "Toggle the chamber capture outline.", Params = ["index:int"])]
    internal static string Cone(string parameters)
    {
        Selected(parameters).ToggleCone();
        return State(parameters);
    }

    [AgentCommand("cryo.sleep", Summary = "Retrieve a kitten on EVA.", Params = ["index:int", "name:string"])]
    internal static string Sleep(string parameters)
    {
        var tube = Selected(parameters);
        using var doc = JsonDocument.Parse(parameters);
        var name = doc.RootElement.TryGetProperty("name", out var key) ? key.GetString() : null;
        var target = Cryotube.Candidates().FirstOrDefault(e => name == null ? tube.Check(e, out _) == null : e.Id == name);
        if (target == null || !tube.Capture(target)) throw new InvalidOperationException(tube.Check(target, out _));
        return State(parameters);
    }

    [AgentCommand("cryo.wake", Summary = "Wake the occupant.", Params = ["index:int"])]
    internal static string Wake(string parameters)
    {
        var tube = Selected(parameters);
        if (!tube.Wake()) throw new InvalidOperationException(tube.Frozen && !tube.Busy && tube.AvailableJoules < tube.WakeJoules
            ? "Insufficient battery charge." : "Tube is empty or cycling");
        return State(parameters);
    }

    [AgentCommand("cryo.popup", Summary = "Open the chamber's native right-click menu.", Params = ["index:int"])]
    internal static string OpenPopup(string parameters)
    {
        Selected(parameters).Parent.PartClicked = true;
        return State(parameters);
    }

    [AgentCommand("cryo.eva", Summary = "Send a test kitten through the empty chamber hatch.")]
    internal static string Eva(string parameters)
    {
        var tube = Selected(parameters);
        var vessel = tube.Parent.Tree!.OwningVehicle!;
        if (tube.Busy || tube.Seat.AssignedKittenHash != KeyHash.Zero) throw new InvalidOperationException("Berth busy");
        var kitten = Universe.KittenRoster.Kittens.First(k => !k.Kia && !k.Retired && !k.AssignedToVehicle);
        Vehicle.SetSeatCrew(tube.Seat, kitten.NameHash, vessel.Id, vessel.HasLaunched);
        var request = EVADoor.PerformEvaForSeat(vessel, tube.Seat);
        return JsonSerializer.Serialize(new { ready, name = kitten.Name, result = request.ToString() });
    }
}
