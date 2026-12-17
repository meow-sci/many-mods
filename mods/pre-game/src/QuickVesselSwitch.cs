using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.Ui;

namespace MeowSci.PreGame;

internal static partial class QuickVesselSwitch
{
    private sealed class Entry(Vehicle vehicle)
    {
        public Vehicle Vehicle { get; } = vehicle;
        public bool Included = true;
    }

    internal const string Title = "Quick Vessel Switch";
    internal const string ToggleId = "quick-vessel-switch-toggle";
    internal const string PickerId = "quick-vessel-switch-picker";
    private const string WindowId = "pre-game-quick-vessel-switch";

    private static readonly List<Entry> Entries = [];
    private static readonly List<Vehicle> Choices = [];
    private static readonly HashSet<Vehicle> Listed = new(ReferenceEqualityComparer.Instance);
    private static readonly ConsoleFilterCombo Picker = new(PickerId, "Filter vessels…");
    private static MethodInfo? _dispatch;
    private static CelestialSystem? _system;
    private static bool _enabled;
    private static bool _open;

    public static void Apply(Harmony harmony)
    {
        var dispatch = AccessTools.DeclaredMethod(typeof(Program), "DispatchKeyEvent")
            ?? throw new MissingMethodException(typeof(Program).FullName, "DispatchKeyEvent");
        var transpiler = AccessTools.Method(typeof(QuickVesselSwitch), nameof(ReplaceShortcutCalls));
        try
        {
            harmony.Patch(dispatch, transpiler: new HarmonyMethod(transpiler));
            _dispatch = dispatch;
        }
        catch
        {
            harmony.Unpatch(dispatch, transpiler);
            throw;
        }
    }

    public static void Remove(Harmony harmony)
    {
        if (_dispatch != null)
            harmony.Unpatch(_dispatch, AccessTools.Method(typeof(QuickVesselSwitch), nameof(ReplaceShortcutCalls)));
        _dispatch = null;
        _open = false;
        ResetList(null);
    }

    private static IEnumerable<CodeInstruction> ReplaceShortcutCalls(IEnumerable<CodeInstruction> source)
    {
        var original = AccessTools.Method(typeof(Universe), nameof(Universe.SeekNextVehicle));
        var replacement = AccessTools.Method(typeof(QuickVesselSwitch), nameof(SeekFromShortcut));
        var instructions = source.ToList();
        var calls = instructions.Where(instruction => instruction.Calls(original)).ToArray();
        if (calls.Length != 2)
            throw new InvalidOperationException($"Expected two vessel shortcuts in DispatchKeyEvent, found {calls.Length}.");

        // Keep the game's current action bindings, input routing and capture guards.
        foreach (var call in calls) call.operand = replacement;
        return instructions;
    }

    private static void SeekFromShortcut(SeekDirection direction)
    {
        if (_enabled) Prune();
        if (!_enabled)
        {
            Universe.SeekNextVehicle(direction);
            return;
        }
        if (Entries.Count == 0) return;

        var following = Program.HoveredViewport.BaseCamera.Following;
        bool forward = direction == SeekDirection.Forward;
        int current = Entries.FindIndex(entry => ReferenceEquals(entry.Vehicle, following));
        int index = current >= 0 ? current : forward ? Entries.Count - 1 : 0;
        for (int visited = 0; visited < Entries.Count; visited++)
        {
            index = (index + (forward ? 1 : -1) + Entries.Count) % Entries.Count;
            var entry = Entries[index];
            if (!entry.Included) continue;
            if (!ReferenceEquals(entry.Vehicle, following)) Universe.FollowInHoveredViewport(entry.Vehicle);
            return;
        }
    }

    public static void ToggleWindow() => _open = !_open;

    private static void ResetList(CelestialSystem? system)
    {
        _system = system;
        _enabled = false;
        Entries.Clear();
        Listed.Clear();
        Choices.Clear();
    }

    private static void Prune()
    {
        var system = Universe.CurrentSystem;
        if (!ReferenceEquals(_system, system)) ResetList(system);
        if (system == null) return;

        var live = system.All.AsSpan();
        for (int i = Entries.Count - 1; i >= 0; i--)
        {
            var vehicle = Entries[i].Vehicle;
            int index = vehicle.LookupIndex;
            if (!vehicle.IsDisposed && (uint)index < (uint)live.Length && ReferenceEquals(live[index], vehicle)) continue;
            RemoveEntry(i);
        }
    }

    private static void RemoveEntry(int index)
    {
        Listed.Remove(Entries[index].Vehicle);
        Entries.RemoveAt(index);
    }

    public static void Draw()
    {
        if (!_open || _dispatch == null) return;
        Prune();
        if (!ConsoleStyle.BeginWindow(WindowId, Title, "", ref _open, ConsoleUi.InitialSize(23, 21),
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)) return;

        try
        {
            ConsoleStyle.BeginBody(WindowId + "-body");
            ConsoleStyle.PushWidgetStyle();
            try { DrawBody(); }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
        }
        finally { ConsoleStyle.EndWindow(); }
    }

    private static void DrawBody()
    {
        if (ConsoleUi.Button(_enabled ? "Enabled" : "Disabled", ConsoleUi.FullWidth,
                _enabled ? ConsoleButton.Primary : ConsoleButton.Normal, ToggleId)) _enabled = !_enabled;

        Choices.Clear();
        if (_system != null)
            foreach (var vessel in _system.All.OfType<Vehicle>())
                if (!vessel.IsDisposed && !Listed.Contains(vessel)) Choices.Add(vessel);
        Choices.Sort(static (left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Id, right.Id));
        if (Picker.Draw(Choices, static vessel => vessel.Id, ConsoleFilterCombo.None, out int index, preview: "Add vessel…")
            && (uint)index < (uint)Choices.Count)
        {
            var vessel = Choices[index];
            Listed.Add(vessel);
            Entries.Add(new Entry(vessel));
        }
        if (Entries.Count == 0)
        {
            ConsoleUi.Hint("Add vessels to start a switch list.");
            return;
        }

        var flags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.BordersInnerH;
        if (!ImGui.BeginTable("##quick-vessels"u8, 3, flags, new float2(0f, Math.Max(1f, ImGui.GetContentRegionAvail().Y)))) return;
        int remove = -1;
        try
        {
            ImGui.TableSetupColumn("Vessel"u8, ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("Included"u8, ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
            ImGui.TableSetupColumn("Remove"u8, ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
            ImGuiListClipper clipper = default;
            clipper.Begin(Entries.Count);
            while (clipper.Step())
                for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                    if (DrawEntry(i)) remove = i;
            clipper.End();
        }
        finally { ImGui.EndTable(); }
        if (remove >= 0) RemoveEntry(remove);
    }

    private static bool DrawEntry(int index)
    {
        var entry = Entries[index];
        ImGui.PushID(index);
        try
        {
            ImGui.TableNextRow();
            if (ImGui.TableNextColumn())
            {
                ImGui.AlignTextToFramePadding();
                if (ImGui.Selectable(entry.Vehicle.Id, size: new float2(0f, ImGui.GetFrameHeight()))
                    && !entry.Vehicle.IsDisposed)
                    Universe.FollowInHoveredViewport(entry.Vehicle);
                if (ConsoleTrace.Enabled)
                    ConsoleTrace.Record($"quick-vessel-switch-focus-{index}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }
            if (ImGui.TableNextColumn())
            {
                ImGui.Checkbox("##include"u8, ref entry.Included);
                if (ConsoleTrace.Enabled)
                    ConsoleTrace.Record($"quick-vessel-switch-entry-{index}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }
            if (!ImGui.TableNextColumn()) return false;
            float height = ImGui.GetFrameHeight();
            bool remove = ImGui.Button("X##remove"u8, new float2(height, height));
            if (ConsoleTrace.Enabled)
                ConsoleTrace.Record($"quick-vessel-switch-remove-{index}", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Remove from switch list"u8);
            return remove;
        }
        finally { ImGui.PopID(); }
    }
}
