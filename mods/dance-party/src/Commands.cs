using System.Text.Json;
using Brutal.GlfwApi;
using KSA;
using RenderCore.Input;

namespace MeowSci.DanceParty;

internal static class Commands
{
    [AgentCommand("dance.state", Summary = "Controlled kitten, radial menu, live clip phase, wraps and pack visibility.")]
    internal static string State(string parameters)
    {
        var active = Mod.Active;
        var kitten = Program.ControlledVehicle as KittenEva;
        return JsonSerializer.Serialize(new
        {
            kitten = kitten?.Id, mode = kitten?.LocomotionState.Mode.ToString(), menu = Mod.Menu != null, frames = Mod.Menu?.Frames,
            count = Mod.Menu?.Count, message = Mod.Menu?.Message,
            active = active != null, clip = active?.Name, phase = active?.Phase, loops = active?.Loops,
            hidden = active?.HiddenPack != null, rcs = kitten?.FlightComputer.RCSMode.ToString(),
            flags = kitten?.GetThrusterFlags().ToString()
        });
    }

    [AgentCommand("dance.input", Summary = "Exercise the wheel, selection, Escape and native kitten movement.",
        Params = ["action:string - toggle, select, escape, walk, up, release, rcs", "slot:int - zero-based wedge", "enabled:bool - RCS state"])]
    internal static string Input(string parameters)
    {
        using var args = JsonDocument.Parse(parameters);
        var kitten = Program.ControlledVehicle as KittenEva;
        string? action = args.RootElement.GetProperty("action").GetString();
        switch (action)
        {
            case "escape":
            case "toggle":
                var key = action == "escape" ? GlfwKey.Escape : GlfwKey.E;
                var mods = action == "escape" ? default : GlfwModifier.Shift;
                Program.Instance.OnKey(Program.GetWindow(), key, 0, GlfwKeyAction.Press, mods);
                Program.Instance.OnKey(Program.GetWindow(), key, 0, GlfwKeyAction.Release, mods);
                break;
            case "select":
                int slot = args.RootElement.TryGetProperty("slot", out var field) ? field.GetInt32() : 0;
                float a = WheelLayout.Angle(slot);
                Mod.Choose(WheelLayout.Hit(120 * MathF.Cos(a), 120 * MathF.Sin(a)));
                break;
            case "walk": kitten?.ProcessInput(InputAction.TranslateForward, GlfwKeyAction.Press, default); break;
            case "up": kitten?.ProcessInput(InputAction.TranslateUp, GlfwKeyAction.Press, default); break;
            case "release": kitten?.ClearHeldPlayerInput(); break;
            case "rcs":
                bool enabled = args.RootElement.GetProperty("enabled").GetBoolean();
                if (kitten != null && (kitten.FlightComputer.RCSMode == FlightComputerRCSMode.Enabled) != enabled)
                    kitten.FlightComputer.ToggleRCSMode();
                break;
            default: throw new ArgumentException("Unknown dance action.");
        }
        return State(parameters);
    }

    [AgentCommand("dance.eva", Summary = "Send a free crew member through the controlled test capsule's EVA door.")]
    internal static string Eva(string parameters)
    {
        var craft = Program.ControlledVehicle ?? throw new ArgumentException("Control the capsule first.");
        var crew = Universe.KittenRoster.Kittens.First(k => !k.Kia && !k.Retired && !k.AssignedToVehicle);
        foreach (var seat in craft.Parts.Modules.Get<IVASeat>())
        {
            if (seat.AssignedKittenHash != KeyHash.Zero) continue;
            Vehicle.SetSeatCrew(seat, crew.NameHash, craft.Id, craft.HasLaunched);
            return JsonSerializer.Serialize(new { request = EVADoor.PerformEvaForSeat(craft, seat).ToString() });
        }
        throw new ArgumentException("No free EVA seat.");
    }
}
