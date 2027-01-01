using System.Text.Unicode;
using Brutal.ImGuiApi;
using Brutal.Numerics;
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
            Cryotube.LoadDisplay();
            Cryotube.LoadImprints();
            harmony.PatchAll(typeof(Cryotube).Assembly);
            harmony.Patch(AccessTools.Method(typeof(Part), nameof(Part.DrawPartInfo), Type.EmptyTypes),
                postfix: new HarmonyMethod(typeof(Mod), nameof(Details)));
            harmony.Patch(AccessTools.Method(typeof(Part), nameof(Part.ShowContextMenu), [typeof(Vehicle), typeof(Vehicle)]),
                postfix: new HarmonyMethod(typeof(Mod), nameof(Popup)));
            menuItem = menu.AddModMenuItem("Carbon Nite Nite", () => visible = !visible);
            Performance.Rows.Register();
            ready = true;
        }
        catch (Exception ex)
        {
            harmony.UnpatchAll(harmony.Id);
            Console.WriteLine($"Carbon Nite Nite failed to start: {ex}");
        }
    }

    [StarMapUnload]
    public void Unload()
    {
        ready = false;
        Performance.Rows.Unregister();
        Cryotube.UnloadDisplay();
        Cryotube.UnloadImprints();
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
            Span<byte> title = stackalloc byte[32];
            int index = 0;
            if (Program.Editor == null && Program.ControlledVehicle is { } vessel)
                foreach (var tube in vessel.Parts.Modules.Get<Cryotube>())
                {
                    ImGui.Separator();
                    if (Utf8.TryWrite(title[..^1], $"Tube {++index:00}", out int length)) ImGui.Text(Label(title, length));
                    Draw(tube, shared: true);
                }
            if (index == 0) ImGui.Text("Select a vessel with a cryotube."u8);
        }
        finally
        {
            PanelCharge.Clear();
            Candidates.Clear();
            listed = false;
            ImGui.End();
        }
    }

    private static readonly List<KittenEva> Candidates = [];

    // Reuse only within the Mods panel for one vessel and one draw. Popup
    // and details calls remain independent. Payment always reads live states.
    private static readonly Dictionary<int, double> PanelCharge = [];
    private static bool listed;

    private static double Charge(Cryotube tube, bool shared)
    {
        if (!shared) return tube.AvailableJoules;
        int key = tube.Parent.Tree!.ElectricalCircuits.IndexFor(tube.Parent);
        if (!PanelCharge.TryGetValue(key, out var value)) PanelCharge[key] = value = tube.AvailableJoules;
        return value;
    }

    // ImGui pins byte spans directly and reads through the first NUL. A shorter
    // label can reuse the same stack buffer immediately after a longer one.
    private static ReadOnlySpan<byte> Label(Span<byte> buffer, int length)
    {
        buffer[length] = 0;
        return buffer[..length];
    }

    private static bool CycleButton(ReadOnlySpan<char> label, bool enabled)
    {
        ConsoleStyle.EnsureInitialized();
        var size = new float2(MathF.Max(1, ImGui.GetContentRegionAvail().X), ConsoleStyle.FrameHeightPx);
        if (enabled) return ConsoleWidgets.PrimaryButton(label, "cycle", size);

        // The native danger widget only turns red on hover. Disabled items
        // never hover, so draw the danger outline after restoring style alpha.
        ImGui.BeginDisabled();
        try { ConsoleWidgets.DangerButton(label, "cycle", size); }
        finally { ImGui.EndDisabled(); }
        ImGui.GetWindowDrawList().AddRect(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(),
            ConsoleStyle.ApplyAlpha(ConsoleStyle.DangerU32), ConsoleStyle.FrameRoundingPx,
            ImDrawFlags.None, ConsoleStyle.WindowBorderThicknessPx);
        return false;
    }

    private static void Draw(Cryotube tube, bool shared = false)
    {
        if (tube.Parent.Tree is not { } tree) return;
        if (Program.Editor != null || tree.OwningVehicle == null)
        {
            ImGui.TextDisabled("One kitten. Mount on a crew cabin."u8);
            return;
        }
        using var zone = Performance.Measure(Performance.Cpu.Controls);
        Span<byte> line = stackalloc byte[192];
        ImGui.PushID((nint)tube.InstanceId);
        try
        {
            if (ImGui.Button(tube.ShowCone ? "Hide capture cone"u8 : "Show capture cone"u8))
                tube.ToggleCone();
            if (tube.Busy)
            {
                if (Utf8.TryWrite(line[..^1], $"{tube.Occupant?.Name ?? tube.Selection ?? "kitten"}   {(tube.Waking ? "Waking" : "Freezing")}   {(tube.Waking ? 1-tube.Phase : tube.Phase):P0}", out int size))
                    ImGui.Text(Label(line, size));
                CycleButton(tube.Waking ? "Wake" : "Enter stasis", false);
                return;
            }
            if (tube.Frozen)
            {
                ImGui.TextDisabled("Frozen   /   Shielded"u8);
                var blocked = tube.CheckWake(tube.WakeJoules > 0 ? Charge(tube, shared) : 0);
                if (Utf8.TryWrite(line[..^1], $"Wake cost   {tube.WakeJoules:G} J", out int count)) ImGui.TextDisabled(Label(line, count));
                if (blocked != null) ImGui.TextColored(ConsoleStyle.Danger, blocked);
                Span<char> wake = stackalloc char[64];
                var label = wake.TryWrite($"Wake {tube.Occupant?.Name ?? "kitten"}", out int written)
                    ? wake[..written] : "Wake".AsSpan();
                if (CycleButton(label, blocked == null))
                {
                    if (tube.Wake(out var wakeReason)) PanelCharge.Clear();
                    else TimedAlert.CreateWarning(wakeReason!);
                }
                return;
            }
            if (tube.Occupant is { } kitten)
            {
                if (Utf8.TryWrite(line[..^1], $"{kitten.Name} is awake", out int size)) ImGui.Text(Label(line, size));
                ImGui.TextDisabled("Go on EVA to enter stasis."u8);
                CycleButton("Enter stasis", false);
                return;
            }

            var candidates = Candidates;
            if (!shared || !listed) Cryotube.Candidates(candidates);
            listed = shared;
            tube.Selection ??= (Program.ControlledVehicle as KittenEva ?? (candidates.Count == 0 ? null : candidates[0]))?.Id;
            KittenEva? selected = null;
            foreach (var candidate in candidates)
                if (candidate.Id == tube.Selection) { selected = candidate; break; }
            ImGui.SetNextItemWidth(-1f);
            if (ImGui.BeginCombo("##eva"u8, selected?.Id ?? "Select kitten"))
            {
                try
                {
                    if (candidates.Count == 0) ImGui.TextDisabled("No kittens on EVA"u8);
                    foreach (var eva in candidates)
                    {
                        if (!ImGui.Selectable(eva.Id, eva == selected)) continue;
                        selected = eva;
                        tube.Selection = eva.Id;
                    }
                }
                finally { ImGui.EndCombo(); }
            }
            bool noEva = candidates.Count == 0;
            if (!shared) candidates.Clear();
            if (selected != null) tube.Preview();
            var reason = tube.Check(selected, out double distance,
                shared && selected != null ? Charge(tube, shared) : null);
            if (double.IsFinite(distance) && Utf8.TryWrite(line[..^1], $"{distance:F1} / {Cryotube.Reach:F0} m", out int length))
                ImGui.Text(Label(line, length));
            if (Utf8.TryWrite(line[..^1], $"Freeze cost   {tube.FreezeJoules:G} J", out int cost)) ImGui.TextDisabled(Label(line, cost));
            if (reason != null)
            {
                if (selected != null) ImGui.TextColored(ConsoleStyle.Danger, reason);
                else ImGui.TextDisabled(noEva ? "No kittens on EVA"u8 : "Select an EVA kitten"u8);
            }
            if (CycleButton("Enter stasis", reason == null) && selected != null && tube.Capture(selected))
                PanelCharge.Clear();
        }
        finally { ImGui.PopID(); }
    }
}
