using System;
using System.Xml.Serialization;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.PartyLight;

/// <summary>
/// The four places KSA lists its part modules by hand. A module type outside KSA.dll is invisible to
/// each of them until a postfix adds it.
/// </summary>
internal static class Hooks
{
    public static void Apply(Harmony harmony)
    {
        Postfix(harmony, AccessTools.Method(typeof(XmlHelper), nameof(XmlHelper.BuildAttributeOverrides)), nameof(AddXmlElement));
        Postfix(harmony, AccessTools.Method(typeof(ModuleList), nameof(ModuleList.CreateModules)), nameof(CreateModules));
        // VehicleUpdateState.UpdateModules is AggressiveInlining (a patch there may never run); the stock
        // PowerConsumer pass it calls is not, so PartyLight runs right after the stock consumers.
        Postfix(harmony, AccessTools.Method(typeof(PowerConsumer), nameof(PowerConsumer.UpdateModules)), nameof(UpdateModules));
        Postfix(harmony, AccessTools.Method(typeof(PartTree), nameof(PartTree.UpdateRenderData)), nameof(UpdateRenderData));
    }

    private static void Postfix(Harmony harmony, System.Reflection.MethodInfo? target, string patch) =>
        harmony.Patch(target ?? throw new MissingMethodException(patch), postfix: new HarmonyMethod(typeof(Hooks), patch));

    // XmlHelper only scans KSA.dll for TemplateDataBase types: teach <Components> the <PartyLight> element.
    private static void AddXmlElement(XmlAttributeOverrides __result) =>
        __result[typeof(PartTemplate), "Components"]!.XmlArrayItems.Add(
            new XmlArrayItemAttribute("PartyLight", typeof(PartyLight.Template)));

    // ModuleList.CreateModules calls each stock module's CreateComponents by name.
    private static void CreateModules(Part part, PartTemplate template) => PartyLight.CreateComponents(part, template);

    // VehicleUpdateState.UpdateModules calls each stock module's UpdateModules by name.
    private static void UpdateModules(ref ModuleUpdateContext context) => PartyLight.UpdateModules(in context);

    // PartTree.UpdateRenderData draws only LightModule lights.
    private static void UpdateRenderData(PartTree __instance, ref double4x4 matrixAsmb2Ego, IViewport viewport)
    {
        Span<PartyLight> lights = __instance.Modules.Get<PartyLight>();
        for (int i = 0; i < lights.Length; i++) lights[i].UpdateRenderData(in matrixAsmb2Ego, viewport);
    }
}
