using System.Text.Json;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

public sealed partial class Mod
{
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

    [AgentCommand("cryo.sleep", Summary = "Freeze a crew member.", Params = ["index:int", "name:string"])]
    internal static string Sleep(string parameters)
    {
        var tube = Selected(parameters);
        using var doc = JsonDocument.Parse(parameters);
        foreach (var seat in tube.Parent.Tree!.Modules.Get<IVASeat>())
            if (tube.CanBoard(seat) && (!doc.RootElement.TryGetProperty("name", out var name) ||
                Universe.KittenRoster.Find(seat.AssignedKittenHash)?.Name == name.GetString()) && tube.Sleep(seat))
                return State(parameters);
        throw new InvalidOperationException("No eligible crew");
    }

    [AgentCommand("cryo.wake", Summary = "Wake the occupant.", Params = ["index:int"])]
    internal static string Wake(string parameters)
    {
        if (!Selected(parameters).Wake()) throw new InvalidOperationException("Tube is empty or cycling");
        return State(parameters);
    }

    [AgentCommand("cryo.crew", Summary = "Seat a free roster kitten in the test cabin.")]
    internal static string Crew(string parameters)
    {
        var vessel = Program.ControlledVehicle ?? throw new InvalidOperationException("Select the test cabin");
        foreach (var seat in vessel.Parts.Modules.Get<IVASeat>())
        {
            if (Cryotube.For(seat.Parent) != null || seat.AssignedKittenHash != KeyHash.Zero) continue;
            var kitten = Universe.KittenRoster.Kittens.First(k => !k.Kia && !k.Retired && !k.AssignedToVehicle);
            Vehicle.SetSeatCrew(seat, kitten.NameHash, vessel.Id, vessel.HasLaunched);
            return State(parameters);
        }
        throw new InvalidOperationException("No empty cabin seat");
    }
}
