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
    private const string WindowPrefix = "quick-vessel-switch";
    private const string HudPrefix = "quick-vessel-switch-hud";
    internal const string ToggleId = WindowPrefix + "-toggle";
    internal const string PickerId = WindowPrefix + "-picker";
    private const string HudToggleId = HudPrefix + "-toggle";
    private const string HudPickerId = HudPrefix + "-picker";
    private const string WindowAddCurrentId = WindowPrefix + "-add-current";
    private const string HudAddCurrentId = HudPrefix + "-add-current";
    private const string WindowId = "pre-game-quick-vessel-switch";
    private static readonly ImColor8 Gold = new(255, 210, 90, 255), Mint = new(99, 233, 209, 255);

    private static readonly List<Entry> Entries = [];
    private static readonly List<Vehicle> Choices = [];
    private static readonly HashSet<Vehicle> Listed = new(ReferenceEqualityComparer.Instance);
    private static readonly ConsoleFilterCombo Picker = new(PickerId, "Filter vessels…");
    private static readonly ConsoleFilterCombo HudPicker = new(HudPickerId, "Filter vessels…");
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

        for (int i = Entries.Count - 1; i >= 0; i--)
            if (!IsLive(Entries[i].Vehicle)) RemoveEntry(i);
    }

    private static bool IsLive(Vehicle? vehicle)
    {
        if (_system == null || vehicle is not { IsDisposed: false }) return false;
        var live = _system.All.AsSpan();
        int index = vehicle.LookupIndex;
        return (uint)index < (uint)live.Length && ReferenceEquals(live[index], vehicle);
    }

    /// <summary>The picker, current vessel and map all pin the same live vessel object once.</summary>
    public static bool Add(Vehicle vehicle)
    {
        if (_dispatch == null) return false;
        Prune();
        if (!IsLive(vehicle) || !Listed.Add(vehicle)) return false;
        Entries.Add(new Entry(vehicle));
        return true;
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
            try { DrawBody(false); }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }
        }
        finally { ConsoleStyle.EndWindow(); }
    }

    /// <summary>Called by the entry point's launch-complex column only while the expanded HUD is visible.</summary>
    public static void DrawHud(float em)
    {
        ConsoleStyle.BeginGaugeHostScope(em * GameSettings.GetInterfaceScale() / ConsoleStyle.InterfaceFontSize);
        ConsoleStyle.PushWidgetStyle();
        ImGui.PushStyleColor(ImGuiCol.CheckMark, Mint);
        ImGui.PushStyleColor(ImGuiCol.Header, new ImColor8(255, 196, 65, 44));
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, new ImColor8(228, 236, 244, 62));
        ImGui.PushStyleColor(ImGuiCol.Button, new ImColor8(255, 255, 255, 24));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new ImColor8(228, 236, 244, 62));
        try
        {
            ImGui.TextColored(Gold.AsFloat4(), "QUICK VESSEL SWITCH"u8);
            if (_dispatch == null)
            {
                ImGui.TextDisabled("Switching unavailable"u8);
                return;
            }
            Prune();
            DrawBody(true);
        }
        finally
        {
            ImGui.PopStyleColor(5);
            ConsoleStyle.PopWidgetStyle();
            ConsoleStyle.EndGaugeHostScope();
        }
    }

    private static void RefreshChoices()
    {
        Choices.Clear();
        if (_system != null)
            foreach (var item in _system.All.AsSpan())
                if (item is Vehicle { IsDisposed: false } vessel && !Listed.Contains(vessel)) Choices.Add(vessel);
        Choices.Sort(static (left, right) => StringComparer.OrdinalIgnoreCase.Compare(left.Id, right.Id));
    }

    private static int CheckedCount
    {
        get
        {
            int count = 0;
            foreach (var entry in Entries)
                if (entry.Included) count++;
            return count;
        }
    }

    private static void DrawBody(bool hud)
    {
        string prefix = hud ? HudPrefix : WindowPrefix;
        string toggleId = hud ? HudToggleId : ToggleId;
        if (hud)
        {
            if (_enabled)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, Gold);
                ImGui.PushStyleColor(ImGuiCol.Button, new ImColor8(255, 196, 65, 44));
            }
            bool clicked = ImGui.Button(_enabled ? "Enabled###toggle"u8 : "Disabled###toggle"u8, new float2(-1, 0));
            if (_enabled) ImGui.PopStyleColor(2);
            if (ConsoleTrace.Enabled) Record(toggleId);
            if (clicked) _enabled = !_enabled;
        }
        else if (ConsoleUi.Button(_enabled ? "Enabled" : "Disabled", ConsoleUi.FullWidth,
                     _enabled ? ConsoleButton.Primary : ConsoleButton.Normal, toggleId)) _enabled = !_enabled;

        if ((hud ? HudPicker : Picker).Draw(Choices, static vessel => vessel.Id, ConsoleFilterCombo.None, out int index,
                preview: "Add vessel…", refreshItems: RefreshChoices) && (uint)index < (uint)Choices.Count)
            Add(Choices[index]);
        Choices.Clear();

        var current = Program.ControlledVehicle;
        bool canAddCurrent = IsLive(current) && !Listed.Contains(current!);
        if (hud)
        {
            ImGui.BeginDisabled(!canAddCurrent);
            bool clicked = ImGui.Button("Add current"u8, new float2(-1, 0));
            ImGui.EndDisabled();
            if (ConsoleTrace.Enabled) Record(HudAddCurrentId);
            ImGui.SetItemTooltip("Add the currently controlled vessel"u8);
            if (clicked && canAddCurrent) Add(current!);
        }
        else if (ConsoleUi.Button("Add current", ConsoleUi.FullWidth, ConsoleButton.Normal, WindowAddCurrentId,
                     enabled: canAddCurrent, tip: "Add the currently controlled vessel")) Add(current!);

        ImGui.TextWrapped($"{Input.GetAssignmentString(InputAction.VesselPrevious)} Previous    {Input.GetAssignmentString(InputAction.VesselNext)} Next");
        int selected = CheckedCount;
        ImGui.TextColored((selected == 0 ? Gold : Mint).AsFloat4(), $"{selected} selected");
        if (selected == 0 && _enabled) ImGui.TextColored(Gold.AsFloat4(), "Cycling paused"u8);
        else if (!_enabled) ImGui.TextDisabled("Stock cycling"u8);
        else ImGui.TextDisabled("Cycle checked vessels"u8);
        if (Entries.Count == 0)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled));
            ImGui.TextWrapped("Add vessels to start a switch list."u8);
            ImGui.PopStyleColor();
            return;
        }

        var flags = ImGuiTableFlags.ScrollY | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.NoPadOuterX;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(2f, 2f));
        bool table = ImGui.BeginTable("##quick-vessels"u8, 3, flags, new float2(0f, Math.Max(1f, ImGui.GetContentRegionAvail().Y)));
        if (!table)
        {
            ImGui.PopStyleVar();
            return;
        }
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
                    if (DrawEntry(i, prefix)) remove = i;
            clipper.End();
        }
        finally { ImGui.EndTable(); ImGui.PopStyleVar(); }
        if (remove >= 0) RemoveEntry(remove);
    }

    private static void Record(string id) => ConsoleTrace.Record(id, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

    private static bool DrawEntry(int index, string prefix)
    {
        var entry = Entries[index];
        ImGui.PushID(index);
        try
        {
            ImGui.TableNextRow();
            if (ImGui.TableNextColumn())
            {
                ImGui.AlignTextToFramePadding();
                bool active = ReferenceEquals(entry.Vehicle, Program.ControlledVehicle);
                if (active) ImGui.PushStyleColor(ImGuiCol.Text, Gold);
                bool clicked = ImGui.Selectable(entry.Vehicle.Id, active, size: new float2(0f, ImGui.GetFrameHeight()));
                if (active) ImGui.PopStyleColor();
                if (clicked && IsLive(entry.Vehicle))
                    Universe.FollowInHoveredViewport(entry.Vehicle);
                if (ConsoleTrace.Enabled)
                    Record($"{prefix}-focus-{index}");
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(entry.Vehicle.Id);
            }
            if (ImGui.TableNextColumn())
            {
                ImGui.Checkbox("##include"u8, ref entry.Included);
                if (ConsoleTrace.Enabled)
                    Record($"{prefix}-entry-{index}");
            }
            if (!ImGui.TableNextColumn()) return false;
            float height = ImGui.GetFrameHeight();
            bool remove = ImGui.Button("X##remove"u8, new float2(height, height));
            if (ConsoleTrace.Enabled)
                Record($"{prefix}-remove-{index}");
            if (ImGui.IsItemHovered()) ImGui.SetTooltip("Remove from switch list"u8);
            return remove;
        }
        finally { ImGui.PopID(); }
    }
}
