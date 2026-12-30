using System.Xml.Serialization;
using Brutal.ImGuiApi;
using HarmonyLib;
using KSA;
using StarMap.API;

namespace MeowSci.SaveStateTest;

[StarMapMod]
public sealed class ModEntry
{
    private const string Id = "MeowSci.SaveStateTest";
    private readonly Harmony _harmony = new(Id);
    public bool ImmediateUnload => false;

    [StarMapBeforeMain]
    public void BeforeMain()
    {
        // Content builds fresh maps. The stock serializers use the shared map, which may
        // already exist when StarMap calls us. Register in both before content loads.
        _harmony.Patch(AccessTools.Method(typeof(XmlHelper), nameof(XmlHelper.BuildAttributeOverrides)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(Register)));
        Register(XmlHelper.AttributeOverrides);

        // KSA's factory and both menus enumerate stock types explicitly.
        _harmony.Patch(AccessTools.Method(typeof(ModuleList), nameof(ModuleList.CreateModules)),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(Create)));
        _harmony.Patch(AccessTools.Method(typeof(Part), nameof(Part.DrawPartInfo), Type.EmptyTypes),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(AfterDetails)));
        _harmony.Patch(AccessTools.Method(typeof(Part), nameof(Part.ShowContextMenu), [typeof(Vehicle), typeof(Vehicle)]),
            postfix: new HarmonyMethod(typeof(ModEntry), nameof(AfterPopup)));
    }

    [StarMapUnload]
    public void Unload() => _harmony.UnpatchAll(Id);

    private static void Register(XmlAttributeOverrides __result)
    {
        var templates = __result[typeof(PartTemplate), nameof(PartTemplate.Components)]!.XmlArrayItems;
        if (!templates.Cast<XmlArrayItemAttribute>().Any(a => a.Type == typeof(ChannelModule.Template)))
            templates.Add(new XmlArrayItemAttribute(ChannelModule.TemplateElement, typeof(ChannelModule.Template)));

        var instances = __result[typeof(PartInstance), nameof(PartInstance.Components)]!.XmlElements;
        if (!instances.Cast<XmlElementAttribute>().Any(a => a.Type == typeof(ChannelModule.SaveData)))
            instances.Add(new XmlElementAttribute(ChannelModule.DataElement, typeof(ChannelModule.SaveData)));
    }

    private static void Create(Part part, PartTemplate template)
    {
        foreach (var component in template.Components)
            if (component is ChannelModule.Template channel)
                part.Modules.Add(new ChannelModule(channel) { Parent = part });
    }

    // Editor and pinned flight details finish with DrawPartInfo. The pinned window
    // also calls ShowContextMenu first, so only append there for the standalone popup.
    private static void AfterDetails(Part __instance)
    {
        if (__instance.IsPartWindowOpen || ChannelModule.InEditor(__instance)) Draw(__instance);
    }

    private static void AfterPopup(Part __instance, Vehicle? vehicle, bool __result)
    {
        if (!__result && vehicle != null && !__instance.IsPartWindowOpen) Draw(__instance);
    }

    private static readonly string[] Choices = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9"];

    private static void Draw(Part part)
    {
        if (part.Tree == null || !ChannelModule.TryGetFrom(part.Tree.States, out var list)) return;
        foreach (var module in part.Modules.Get<ChannelModule>())
        {
            int selected = list.GetState(module);
            ImGui.PushID(module.TemplateId);
            ImGuiHelper.BeginColumns(2);
            try
            {
                ImGui.Text("Channel"u8);
                ImGui.NextColumn();
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.Combo("##channel"u8, ref selected, Choices, Choices.Length))
                    module.Select(selected);
            }
            finally
            {
                ImGuiHelper.EndColumns();
                ImGui.PopID();
            }
        }
    }
}
