using System.Text.Json;
using Brutal.GlfwApi;
using KSA;
using MeowSci.DancePartyLib;
using MeowSci.RadialMenu;
using RenderCore.Input;

namespace MeowSci.DanceParty;

internal static class Commands
{
    [AgentCommand("dance.state", Summary = "Controlled kitten, radial menu, live clip phase, wraps and pack visibility.")]
    internal static string State(string parameters)
    {
        var active = Mod.Active;
        var wheel = Mod.OpenWheel?.Menu;
        var levels = Mod.Party.Track?.Levels();
        var kitten = Program.ControlledVehicle as KittenEva;
        return JsonSerializer.Serialize(new
        {
            kitten = kitten?.Id, mode = kitten?.LocomotionState.Mode.ToString(), hud = Program.DrawUI, menu = wheel != null, frames = wheel?.Frames,
            count = wheel?.Count, depth = wheel?.Depth, message = wheel?.Message,
            volume = levels?.Volume, speed = levels?.Speed, distance = Mod.Party.Track?.SourceDistance(),
            dancers = Mod.DanceCount, tracks = Mod.Party.TrackCount, fading = Mod.Party.FadeCount,
            audio = Mod.Party.Track?.Status, plays = Mod.Party.Track?.Plays, error = Mod.Party.Error,
            file = Mod.Party.Track?.FileKey, files = Mod.Party.Files.Length, settings = Mod.Settings.Visible,
            active = active != null, clip = active?.Name, duration = active?.Duration, phase = active?.Phase, loops = active?.Loops,
            ball = active?.BallVisible == true, shots = GolfBalls.Shots, balls = GolfBalls.Count,
            debris = GolfBalls.Latest?.IsDebris, launch = GolfBalls.ReleaseSpeed,
            separation = GolfBalls.Latest is { IsDisposed: false } shot && kitten != null
                ? (shot.GetPositionEcl() - kitten.GetPositionEcl()).Length() : 0,
            camera = active?.CameraVisible == true, flashes = active?.Flashes ?? 0,
            groundSpeed = kitten?.LocomotionState.GroundSpeed,
            detached = active?.Pack != null, pack = Mod.PackStage, rcs = kitten?.FlightComputer.RCSMode.ToString(),
            flags = kitten?.GetThrusterFlags().ToString()
        });
    }

    [AgentCommand("dance.input", Summary = "Exercise the wheel, selection, Escape and native kitten movement.",
        Params = ["action:string - toggle, hud, select, back, escape, walk, up, release, rcs", "slot:int - zero-based wedge", "enabled:bool - RCS state"])]
    internal static string Input(string parameters)
    {
        using var args = JsonDocument.Parse(parameters);
        var kitten = Program.ControlledVehicle as KittenEva;
        string? action = args.RootElement.GetProperty("action").GetString();
        switch (action)
        {
            case "hud":
            case "escape":
            case "toggle":
                var key = action switch { "hud" => GlfwKey.F2, "escape" => GlfwKey.Escape, _ => GlfwKey.E };
                var mods = action == "toggle" ? GlfwModifier.Shift : default;
                Program.Instance.OnKey(Program.GetWindow(), key, 0, GlfwKeyAction.Press, mods);
                Program.Instance.OnKey(Program.GetWindow(), key, 0, GlfwKeyAction.Release, mods);
                break;
            case "back": Mod.Choose(RadialLayout.Hub); break;
            case "select":
                int slot = args.RootElement.TryGetProperty("slot", out var field) ? field.GetInt32() : 0;
                int count = Mod.OpenWheel?.Menu.Count ?? 6;
                float a = RadialLayout.Angle(slot, count);
                Mod.Choose(RadialLayout.Hit(120 * MathF.Cos(a), 120 * MathF.Sin(a), count));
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

    [AgentCommand("dance.library", Summary = "Inspect or exercise the settings and audio library in a disposable instance.",
        Params = ["action:string - scan, picker, library, edit, close, assign, stop, state",
            "slot:int - root slot", "child:int - optional folder slot", "file:string - scanned filename",
            "paired:bool - attach the file to a dance", "loop:bool - repeat the paired dance",
            "label:string - library label", "options:object - audio options", "count:int - folder size"])]
    internal static string Library(string parameters)
    {
        using var doc = JsonDocument.Parse(parameters);
        var args = doc.RootElement;
        int slot = args.TryGetProperty("slot", out var index) ? index.GetInt32() : 0;
        int? child = args.TryGetProperty("child", out var sub) ? sub.GetInt32() : null;
        var party = Mod.Party;
        var root = party.Data.Root;
        switch (args.GetProperty("action").GetString())
        {
            case "scan": party.Scan(); break;
            case "picker": Mod.Settings.ShowLibrary(true); break;
            case "library": Mod.Settings.ShowLibrary(false); break;
            case "edit":
                Mod.Settings.Edit(child.HasValue ? [root.Buttons[slot]] : [], child ?? slot);
                break;
            case "close": Mod.Settings.Close(); break;
            case "stop": party.StopAudio(); break;
            case "assign":
                var file = args.GetProperty("file").GetString()!;
                if (!party.Files.Contains(file)) throw new ArgumentException("Unknown audio file.");
                var target = root.Buttons[slot];
                if (child.HasValue)
                {
                    target.Kind = ActionKind.Folder;
                    var ring = target.Children();
                    if (args.TryGetProperty("count", out var count)) ring.Resize(count.GetInt32());
                    target = ring.Buttons[child.Value];
                }
                target.WithAudio = args.TryGetProperty("paired", out var paired) && paired.GetBoolean();
                target.Kind = target.WithAudio ? ActionKind.Dance : ActionKind.Audio;
                if (target.WithAudio && args.TryGetProperty("loop", out var loop)) target.Loop = loop.GetBoolean();
                target.File = file;
                if (args.TryGetProperty("label", out var label)) party.Data.SetLabel(file, label.GetString() ?? "");
                if (args.TryGetProperty("options", out var options))
                    target.Audio = JsonSerializer.Deserialize<AudioOptions>(options, new JsonSerializerOptions
                    {
                        IncludeFields = true, PropertyNameCaseInsensitive = true,
                        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
                    })!;
                target.Audio.Normalize();
                party.Changed();
                party.Flush();
                break;
            case "state": break;
            default: throw new ArgumentException("Unknown library action.");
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
