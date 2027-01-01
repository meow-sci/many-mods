using System.Text.Json;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

public sealed partial class Mod
{
    [AgentCommand("cryo.profiler", Summary = "Cryotube CPU times, allocations, submissions and shared scene GPU times from View > Profiler.")]
    internal static string Profile() => Performance.Report();

    [AgentCommand("cryo.assets", Summary = "Read bound GPU formats and active pod geometry, excluding procedural draws.")]
    internal static string Assets()
    {
        var textures = new Dictionary<string, object>();
        foreach (var prefix in new[] { "CNN_", "CNN_Poses_", "CNN_Arm_" })
        foreach (var channel in new[] { "Diffuse", "Normal", "ORM", "Emissive" })
        {
            if (prefix == "CNN_Arm_" && channel == "Emissive") continue;
            string id = prefix + channel;
            var reference = ModLibrary.Get<TextureReference>(id);
            if (!reference.IsBound) continue;
            var texture = reference.Texture;
            textures[id] = new { width = texture.Width, height = texture.Height, format = texture.Format.ToString() };
        }

        var tubes = new List<object>();
        if (Program.ControlledVehicle?.Parts is { } tree)
            foreach (var tube in tree.Modules.Get<Cryotube>())
            {
                int indices = 0;
                foreach (var part in tube.Parent.SubParts)
                {
                    foreach (var model in part.Modules.Get<PartModelModule>())
                        indices += model.PartModel.Template.Mesh!.Value!.DeviceMeshInterleaved.IndexCount;
                    foreach (var pane in part.Modules.Get<PartModelGlassModule>())
                        indices += pane.PartModelGlass.Template.Mesh!.Value!.DeviceMeshInterleaved.IndexCount;
                }
                tubes.Add(new { triangles = indices / 3, distant = tube.Distant, railLights = tube.RailLights });
            }
        return JsonSerializer.Serialize(new { textures, tubes, avatars = Cryotube.AvatarCount });
    }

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
                    focused = tree.OwningVehicle!.OrbitView.OffsetPart == tube.Parent,
                    showCone = tube.ShowCone, distant = tube.Distant, railLights = tube.RailLights,
                    avatar = tube.HasAvatar,
                    arm = tube.ArmVisible,
                    display = tube.Message(Program.GetPlayerTime()).Text,
                    charge = tube.AvailableJoules, freezeJoules = tube.FreezeJoules, wakeJoules = tube.WakeJoules,
                    pattern = tube.Frozen ? tube.Pattern.ToString() : null,
                    targets = Cryotube.Candidates().Select(e =>
                    {
                        var reason = tube.Check(e, out double metres);
                        return new { name = e.Id, assignment = Universe.KittenRoster.Find(e.Hash)?.AssignedVehicleId,
                            reason, distance = double.IsFinite(metres) ? metres : -1 };
                    }).ToArray(),
                    inStasis = crew?.IsFrozen() ?? false,
                    name = crew?.Name, frozen = tube.Frozen, busy = tube.Busy, phase = tube.Phase,
                    active = zone?.CountKittens(), dose = crew?.LifetimeDose.Value(),
                    acute = crew?.AcuteDose.Value(), eva = crew == null ? null :
                        tree.OwningVehicle!.CheckEva(crew, tube.Seat).ToString(),
                    without = crew == null ? null : Enum.GetValues<LifeSupportSupply>().Select(s =>
                        crew.Condition.GetTimeWithout(s, Universe.GetElapsedTime()).Seconds()).ToArray()
                });
            }
        }
        var voices = GameAudio.ActiveChannels.Select(c => c?.Sound.Id)
            .Where(id => id is "CNN_Love" or "CNN_Know").ToArray();
        var effects = GameAudio.ActiveChannels.Select(c => c?.Sound.Id)
            .Where(id => id is "CNN_Swish" or "CNN_Reel" or "CNN_Vacuum" or "CNN_Ready"
                or "CNN_Refill" or "CNN_Awake" or "CNN_Hinge").Order().ToArray();
        var eva = Program.ControlledVehicle as KittenEva;
        var viewport = Program.MainViewport;
        return JsonSerializer.Serialize(new { ready, tubes, voices, effects, controlledEva = eva?.Id,
            controlled = Program.ControlledVehicle?.Id, following = viewport.GetCamera().Following?.Id,
            mode = viewport.Mode.ToString(),
            evaAssignment = eva == null ? null : Universe.KittenRoster.Find(eva.Hash)?.AssignedVehicleId });
    }

    private static Cryotube Selected(string parameters)
    {
        using var doc = JsonDocument.Parse(parameters);
        var host = doc.RootElement.TryGetProperty("vessel", out var key)
            ? Universe.CurrentSystem?.Get(key.GetString()!) as Vehicle : Program.ControlledVehicle;
        var tree = host?.Parts ?? throw new InvalidOperationException("Select a vessel");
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

    [AgentCommand("cryo.sleep", Summary = "Retrieve a kitten on EVA.", Params = ["index:int", "name:string", "vessel:string"])]
    internal static string Sleep(string parameters)
    {
        var tube = Selected(parameters);
        using var doc = JsonDocument.Parse(parameters);
        var name = doc.RootElement.TryGetProperty("name", out var key) ? key.GetString() : null;
        var target = Cryotube.Candidates().FirstOrDefault(e => name == null ? tube.Check(e, out _) == null : e.Id == name);
        if (target == null || !tube.Capture(target)) throw new InvalidOperationException(tube.Check(target, out _));
        return State(parameters);
    }

    [AgentCommand("cryo.wake", Summary = "Wake the occupant.", Params = ["index:int", "vessel:string"])]
    internal static string Wake(string parameters)
    {
        var tube = Selected(parameters);
        if (!tube.Wake(out var reason)) throw new InvalidOperationException(reason);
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
