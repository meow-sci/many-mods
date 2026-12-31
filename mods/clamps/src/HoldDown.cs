using System.Xml.Serialization;
using Brutal.ImGuiApi;
using HarmonyLib;
using KSA;

namespace MeowSci.Clamps;

public readonly record struct ClampSettings(float Gap, float Horizontal);

// Same registration and KSA StateUpdater contract as save-state-test. XML
// types must be nested so KSA matches SaveData to this module and its key.
public sealed class HoldDown : ModuleStateful<HoldDown, ClampSettings, EmptyStruct, EmptyStruct>
{
    private const string Element = "ClampsHoldDown";
    private const string Data = "ClampsHoldDownData";
    private const float Default = 2, Min = 1, Max = 50;

    [XmlType(Element)]
    public sealed class Template : TemplateDataBase
    {
        [XmlAttribute] public float Gap = Default;
        [XmlAttribute] public float Horizontal;
    }

    [XmlType(Data)]
    public sealed class SaveData : SaveDataBase
    {
        [XmlAttribute] public float Gap = Default;
        [XmlAttribute] public float Horizontal;
        public override void OnDataLoad(KSA.Mod mod) { }
    }

    internal readonly Tower Tower = new();
    private readonly ClampSettings initial;
    private HoldDown(Template template) : base(template.Key) => initial = Limit(template.Gap, template.Horizontal);
    private static ClampSettings Limit(float gap, float horizontal) => new(
        float.IsFinite(gap) ? Math.Clamp(gap, Min, Max) : Default,
        float.IsFinite(horizontal) ? Math.Clamp(horizontal, 0, Max) : 0);

    public override void CreateStates(out ClampSettings state, out EmptyStruct fxState)
    {
        state = initial;
        fxState = default;
    }

    public override SaveDataBase? GetSaveData(ref uint localRunningId, ModuleStateList states) =>
        TryGetFrom(states, out var list) ? new SaveData
        {
            InstanceOf = TemplateId,
            LocalInstanceId = localRunningId++,
            Gap = list.GetState(this).Gap,
            Horizontal = list.GetState(this).Horizontal
        } : null;

    public override void ApplySaveData(SaveDataBase saveData, ModuleStateList states)
    {
        var data = (SaveData)saveData;
        if (TryGetFrom(states, out var list))
            list.GetModuleAndAllMutableStatesForInitialization(this).State = Limit(data.Gap, data.Horizontal);
    }

    internal ClampSettings Settings => Parent.Tree is { } tree && TryGetFrom(tree.States, out var list)
        ? list.GetState(this) : initial;

    internal static float Maximum(PartTree tree) => TryGetFrom(tree.States, out var list) ? Maximum(list) : 0;

    internal static float Maximum(StateList list)
    {
        float gap = 0;
        foreach (var entry in list.ModulesAndStates)
            if (entry.Module.Parent.Connectors[0].Connection != null) gap = Math.Max(gap, entry.State.Gap);
        return gap;
    }

    private static bool Editing(Part p) => Program.Editor is { } editor && p.Tree is { } tree &&
        (tree == editor.EditingSpace.Parts || editor.UnattachedPartTrees.Contains(tree));

    internal void Set(float gap, float horizontal, bool slider = false)
    {
        var tree = Parent.Tree;
        if (tree == null || !TryGetFrom(tree.States, out var list)) return;
        var previous = list.GetState(this);
        var value = Limit(gap, horizontal);
        if (previous == value) return;
        bool editing = Editing(Parent);
        if (editing && !slider) VehicleEditor.SyncHistoryBeforeEditFor(tree);
        using var update = new StateUpdater(list);
        update.GetNewState(this) = value;
        update.UpdateBulkStates();
        if (editing)
        {
            tree.HasUnsavedChanges = true;
            if (!slider) VehicleEditor.MarkHistoryStepFor(tree, EditorHistoryAction.PartSettings);
        }
        else if (previous.Gap != value.Gap && tree.OwningVehicle is { } v && Anchor.Held.TryGetValue(v, out var anchor))
            anchor.RequestAdjustment();
    }

    internal static void Install(Harmony harmony)
    {
        void Patch(Type type, string name, string handler, Type[]? args = null) =>
            harmony.Patch(AccessTools.Method(type, name, args), postfix: new HarmonyMethod(typeof(HoldDown), handler));

        Patch(typeof(XmlHelper), nameof(XmlHelper.BuildAttributeOverrides), nameof(Register));
        Register(XmlHelper.AttributeOverrides);
        Patch(typeof(ModuleList), nameof(ModuleList.CreateModules), nameof(Create));
        Patch(typeof(Part), nameof(Part.DrawPartInfo), nameof(Details), Type.EmptyTypes);
        Patch(typeof(Part), nameof(Part.ShowContextMenu), nameof(Popup), [typeof(Vehicle), typeof(Vehicle)]);
    }

    private static void Register(XmlAttributeOverrides __result)
    {
        var scenery = __result[typeof(CelestialSystemData), nameof(CelestialSystemData.GroundClutter)];
        if (scenery == null)
        {
            scenery = new XmlAttributes();
            scenery.XmlElements.Add(new XmlElementAttribute("GroundClutter", typeof(ClutterEcotypeSaveData)));
            __result.Add(typeof(CelestialSystemData), nameof(CelestialSystemData.GroundClutter), scenery);
        }
        if (!scenery.XmlElements.Cast<XmlElementAttribute>().Any(a => a.Type == typeof(PadData)))
            scenery.XmlElements.Add(new XmlElementAttribute("ClampsPad", typeof(PadData)));
        var templates = __result[typeof(PartTemplate), nameof(PartTemplate.Components)]!.XmlArrayItems;
        if (!templates.Cast<XmlArrayItemAttribute>().Any(a => a.Type == typeof(Template)))
            templates.Add(new XmlArrayItemAttribute(Element, typeof(Template)));
        var saves = __result[typeof(PartInstance), nameof(PartInstance.Components)]!.XmlElements;
        if (!saves.Cast<XmlElementAttribute>().Any(a => a.Type == typeof(SaveData)))
            saves.Add(new XmlElementAttribute(Data, typeof(SaveData)));
    }

    private static void Create(Part part, PartTemplate template)
    {
        if (template.Id != Mod.Id) return;
        foreach (var component in template.Components)
            if (component is Template data) part.Modules.Add(new HoldDown(data) { Parent = part });
    }

    private static void Details(Part __instance)
    {
        if (__instance.Template.Id == Mod.Id && (__instance.IsPartWindowOpen || Editing(__instance)))
            Draw(__instance);
    }

    private static void Popup(Part __instance, Vehicle? vehicle, bool __result)
    {
        if (!__result && vehicle != null && !__instance.IsPartWindowOpen && __instance.Template.Id == Mod.Id)
            Draw(__instance);
    }

    private static bool Slider(PartTree tree, ReadOnlySpan<byte> id, ref float value, float min)
    {
        ImGui.SetNextItemWidth(218f * ImGuiHelper.InterfaceScale);
        bool changed = ImGui.SliderFloat(id, ref value, min, Max, "%.1f m"u8, ImGuiSliderFlags.AlwaysClamp);
        // Follow KSA's TrackSliderHistoryFor. A drag is one undo step, and
        // deactivation can occur after the last frame with a value change.
        if (Program.Editor != null)
        {
            if (ImGui.IsItemActivated()) VehicleEditor.SyncHistoryBeforeEditFor(tree);
            if (ImGui.IsItemDeactivatedAfterEdit())
                VehicleEditor.MarkHistoryStepFor(tree, EditorHistoryAction.PartSettings);
        }
        return changed;
    }

    private static void Draw(Part part)
    {
        if (part.Tree == null) return;
        foreach (var module in part.Modules.Get<HoldDown>())
        {
            if (!Editing(part) && part.Connectors[0].Connection == null)
            {
                ImGui.Text("Clamp released"u8);
                continue;
            }
            var settings = module.Settings;
            float value = settings.Gap;
            float horizontal = settings.Horizontal;
            ImGui.PushID((nint)module.InstanceId);
            try
            {
                ImGui.Text("Height above pad"u8);
                bool changed = Slider(part.Tree, "##gap"u8, ref value, Min);
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("Clearance below the lowest part. The largest attached setting wins."u8);
                ImGui.Text("Horizontal offset"u8);
                changed |= Slider(part.Tree, "##horizontal"u8, ref horizontal, 0);
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("Extra distance beyond this tower's automatic clearance."u8);
                if (changed) module.Set(value, horizontal, slider: true);
            }
            finally
            {
                ImGui.PopID();
            }
            float highest = Maximum(part.Tree);
            if (highest > value) ImGui.TextDisabled($"Other clamps request {highest:0.0} m");
        }
    }
}
