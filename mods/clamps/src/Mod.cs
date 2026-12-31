using System.Text.Json;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using StarMap.API;

namespace MeowSci.Clamps;

[StarMapMod]
public sealed class Mod
{
    internal const string Id = "Clamps_HoldDown";
    private readonly Harmony harmony = new("MeowSci.Clamps");
    private static bool ready;
    public bool ImmediateUnload => false;

    [StarMapBeforeMain]
    public void BeforeMain() => HoldDown.Install(harmony);

    [StarMapAllModsLoaded]
    public void Load()
    {
        try
        {
            _ = ModLibrary.Get<PartTemplate>(Id);
            harmony.PatchAll(typeof(Mod).Assembly);
            ready = true;
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(harmony.Id);
            Console.WriteLine($"Clamps failed to start: {ex}");
        }
    }

    [StarMapUnload]
    public void Unload()
    {
        harmony.UnpatchAll(harmony.Id);
        Pad.Clear();
        ready = false;
    }

    [AgentCommand("clamps.gap", Summary = "Edit or open one clamp’s height and horizontal offset.", Params = ["index:int", "gap:number", "horizontal:number", "open:bool"])]
    internal static string Edit(string parameters)
    {
        using var doc = JsonDocument.Parse(parameters);
        var args = doc.RootElement;
        var tree = Program.Editor?.EditingSpace.Parts ?? Program.ControlledVehicle?.Parts
            ?? throw new InvalidOperationException("Place a clamp first");
        var module = tree.Modules.Get<HoldDown>()[args.TryGetProperty("index", out var i) ? i.GetInt32() : 0];
        var settings = module.Settings;
        module.Set(args.TryGetProperty("gap", out var gap) ? gap.GetSingle() : settings.Gap,
            args.TryGetProperty("horizontal", out var horizontal) ? horizontal.GetSingle() : settings.Horizontal);
        if (args.TryGetProperty("open", out var open) && open.GetBoolean())
        {
            if (Program.Editor is { } editor)
            {
                var menu = new PartMenu { Part = module.Parent };
                if (!editor.PartMenus.Contains(menu)) editor.PartMenus.Add(menu);
            }
            else module.Parent.PartClicked = true;
        }
        return State(parameters);
    }

    [AgentCommand("clamps.sequence", Summary = "Move clamp releases through the editor's native sequence list.", Params = ["number:int!"])]
    internal static string Sequence(string parameters)
    {
        var tree = Program.Editor?.EditingSpace.Parts ?? throw new InvalidOperationException("Open a design first");
        using var doc = JsonDocument.Parse(parameters);
        int number = doc.RootElement.GetProperty("number").GetInt32();
        foreach (var d in tree.Modules.Get<Decoupler>())
            if (d.Parent.Template.Id == Id) tree.SequenceList.MoveModule(d, d.Parent, number);
        return State(parameters);
    }

    [AgentCommand("clamps.symmetry", Summary = "Set the editor symmetry selector.", Params = ["order:number"])]
    internal static string Symmetry(string parameters)
    {
        var editor = Program.Editor ?? throw new InvalidOperationException("Open the editor first");
        using var input = JsonDocument.Parse(parameters);
        int index = Array.IndexOf(new[] { 1, 2, 3, 4, 6, 8 }, input.RootElement.GetProperty("order").GetInt32());
        if (index < 0) throw new ArgumentOutOfRangeException(nameof(parameters));
        AccessTools.Field(typeof(VehicleEditor), "_symmetryIndex").SetValue(editor, index);
        return JsonSerializer.Serialize(new { order = editor.SymmetryAmount });
    }

    [AgentCommand("clamps.state", Summary = "Read attachment, sequence, tower geometry and launch drift.")]
    internal static string State(string parameters)
    {
        var v = Program.Editor == null ? Program.ControlledVehicle : null;
        var tree = Program.Editor?.EditingSpace.Parts ?? v?.Parts;
        var towers = new List<object>();
        if (tree != null)
            foreach (var d in tree.Modules.Get<Decoupler>())
                if (d.Parent.Template.Id == Id)
                {
                    var clamp = d.Parent.Modules.Get<HoldDown>()[0];
                    var t = clamp.Tower;
                    var settings = clamp.Settings;
                    towers.Add(new
                    {
                        attached = d.Connector.Connection != null,
                        sequence = d.Sequence,
                        gap = settings.Gap,
                        offset = settings.Horizontal,
                        reach = t.Reach,
                        drop = t.Drop,
                        horizontal = t.Horizontal,
                        vertical = t.Vertical,
                        routed = t.Routed
                    });
                }
        Anchor? anchor = null;
        double drift = 0, speed = 0, altitude = 0, tilt = 0, clearance = 0;
        int active = 0;
        if (v != null)
        {
            v.GetPhysicsStates().GetStatesCcf(out var p, out var velocity, out var rotation);
            speed = velocity.Length();
            foreach (var engine in v.Parts.Modules.Get<EngineController>())
                if (engine.IsActive) active++;
            if (v.Parent is Celestial planet)
            {
                altitude = Anchor.Height(planet, p);
                var low = double3.UnitX * v.Parts.ComputeBoundingBoxAsmb().Min.X;
                clearance = Anchor.Height(planet, p + (low - v.CenterOfMassAsmb).Transform(rotation));
            }
            if (Anchor.Held.TryGetValue(v, out anchor))
            {
                drift = (p - v.CenterOfMassAsmb.Transform(rotation) - anchor.Origin).Length();
                tilt = (double3.UnitX.Transform(rotation) - double3.UnitX.Transform(anchor.Attitude)).Length();
            }
        }
        return JsonSerializer.Serialize(new
        {
            ready,
            editing = Program.Editor != null,
            requested = tree == null || towers.Count == 0 ? 0 : HoldDown.Maximum(tree),
            count = towers.Count,
            towers,
            held = anchor != null,
            steps = anchor?.Steps ?? 0,
            drift,
            tilt,
            speed,
            altitude,
            clearance,
            active,
            mass = v?.TotalMass,
            throttle = v?.GetManualThrottle(),
            sequence = tree?.SequenceList.ActiveSequence,
            parts = tree?.Count
        });
    }
}
