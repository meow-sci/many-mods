using Brutal.ImGuiApi;
using HarmonyLib;
using KSA;
using StarMap.API;
using StarMap.API.Services;

namespace OutOfOptions.CarbonNiteNite;

[StarMapMod]
public sealed partial class Mod(IModMenuService menu)
{
    private readonly Harmony harmony = new("MeowSci.CarbonNiteNite");
    private IDisposable? menuItem;
    private bool visible;
    private static bool ready;
    public bool ImmediateUnload => false;

    [StarMapBeforeMain]
    public void BeforeMain() => Cryotube.Install(harmony);

    [StarMapAllModsLoaded]
    public void Load()
    {
        try
        {
            _ = ModLibrary.Get<PartTemplate>(Cryotube.PartId);
            harmony.PatchAll(typeof(Cryotube).Assembly);
            harmony.Patch(AccessTools.Method(typeof(Part), nameof(Part.DrawPartInfo), Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(Mod), nameof(Details)));
            harmony.Patch(AccessTools.Method(typeof(Part), nameof(Part.ShowContextMenu), [typeof(Vehicle), typeof(Vehicle)]),
                postfix: new HarmonyMethod(typeof(Mod), nameof(Popup)));
            menuItem = menu.AddModMenuItem("Carbon Nite Nite", () => visible = !visible);
            ready = true;
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(harmony.Id);
            Console.WriteLine($"Carbon Nite Nite failed to start: {ex}");
        }
    }

    [StarMapAfterOnFrame]
    public void Update(double currentPlayerTime, double dtPlayer) => Cryotube.Advance(dtPlayer);

    [StarMapUnload]
    public void Unload()
    {
        ready = false;
        menuItem?.Dispose();
        harmony.UnpatchAll(harmony.Id);
    }

    private static void Details(Part __instance)
    {
        if (__instance.IsPartWindowOpen && Cryotube.For(__instance) is { } tube) Draw(tube);
    }

    private static void Popup(Part __instance, Vehicle? vehicle, bool __result)
    {
        if (!__result && vehicle != null && !__instance.IsPartWindowOpen && Cryotube.For(__instance) is { } tube)
            Draw(tube);
    }

    [StarMapAfterGui]
    public void AfterGui(double dt)
    {
        if (!visible) return;
        bool draw = ImGui.Begin("Carbon Nite Nite"u8, ref visible, ImGuiWindowFlags.AlwaysAutoResize);
        try
        {
            if (!draw) return;
            ImGui.TextDisabled("OUT OF OPTIONS   /   CRYOSTASIS"u8);
            int index = 0;
            if (Program.Editor == null && Program.ControlledVehicle is { } vessel)
                foreach (var tube in vessel.Parts.Modules.Get<Cryotube>())
                {
                    ImGui.Separator();
                    ImGui.Text($"Tube {++index:00}");
                    Draw(tube);
                }
            if (index == 0) ImGui.Text("Select a vessel with a cryotube."u8);
        }
        finally { ImGui.End(); }
    }

    private static void Draw(Cryotube tube)
    {
        if (tube.Parent.Tree is not { } tree) return;
        if (Program.Editor != null || tree.OwningVehicle != Program.ControlledVehicle || tree.OwningVehicle == null)
        {
            ImGui.TextDisabled("One kitten. Mount on a crew cabin."u8);
            return;
        }
        ImGui.PushID((nint)tube.InstanceId);
        try
        {
            if (tube.Busy)
            {
                ImGui.Text($"{tube.Occupant?.Name ?? "kitten"}   {(tube.Waking ? "Waking" : "Freezing")}   {(tube.Waking ? 1-tube.Phase : tube.Phase):P0}");
                return;
            }
            if (tube.Frozen)
            {
                ImGui.TextDisabled("Frozen   /   Shielded"u8);
                if (ImGui.Button($"Wake {tube.Occupant?.Name ?? "kitten"}")) tube.Wake();
                return;
            }
            if (tube.Occupant is { } kitten) ImGui.Text($"{kitten.Name} is awake");
            else ImGui.TextDisabled("Vacant"u8);
            bool available = false;
            foreach (var seat in tree.Modules.Get<IVASeat>())
            {
                if (!tube.CanBoard(seat)) continue;
                available = true;
                var crew = Universe.KittenRoster.Find(seat.AssignedKittenHash)!;
                if (ImGui.Button($"Freeze {crew.Name}"))
                {
                    tube.Sleep(seat);
                    break;
                }
            }
            if (!available) ImGui.TextDisabled("No eligible crew in this habitat."u8);
            else ImGui.TextDisabled("Keep a pilot awake or use a probe."u8);
        }
        finally { ImGui.PopID(); }
    }
}
