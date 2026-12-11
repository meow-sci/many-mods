using System;
using System.Linq;
using System.Reflection;
using System.Xml.Serialization;
using HarmonyLib;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>Extends native world/blueprint serializers without mutating KSA's shared XML overrides.</summary>
internal static class SpiffAnchorSerializers
{
    private static readonly object Gate = new();
    private static XmlSerializer? _world;
    private static XmlSerializer? _vehicle;
    private static readonly MethodInfo WorldGetter = AccessTools.PropertyGetter(typeof(GameSaves), nameof(GameSaves.UniverseSerializer));
    private static readonly MethodInfo VehicleGetter = AccessTools.PropertyGetter(typeof(VehicleSaves), nameof(VehicleSaves.VehicleSerializer));

    internal static void Apply(Harmony harmony)
    {
        harmony.Patch(WorldGetter, postfix: new HarmonyMethod(typeof(SpiffAnchorSerializers), nameof(WorldPostfix)));
        harmony.Patch(VehicleGetter, postfix: new HarmonyMethod(typeof(SpiffAnchorSerializers), nameof(VehiclePostfix)));
    }

    internal static void Remove(Harmony harmony)
    {
        harmony.Unpatch(WorldGetter, AccessTools.Method(typeof(SpiffAnchorSerializers), nameof(WorldPostfix)));
        harmony.Unpatch(VehicleGetter, AccessTools.Method(typeof(SpiffAnchorSerializers), nameof(VehiclePostfix)));
        lock (Gate) { _world = null; _vehicle = null; }
    }

    private static void WorldPostfix(ref XmlSerializer __result)
    {
        lock (Gate) __result = _world ??= Create(typeof(UniverseData));
    }

    private static void VehiclePostfix(ref XmlSerializer __result)
    {
        lock (Gate) __result = _vehicle ??= Create(typeof(VehicleSaveData));
    }

    internal static XmlSerializer Create(Type root)
    {
        var overrides = XmlHelper.BuildAttributeOverrides();
        var components = overrides[typeof(PartInstance), nameof(PartInstance.Components)]
            ?? throw new InvalidOperationException("KSA's PartInstance.Components XML mapping is missing.");
        components.XmlElements.Add(new XmlElementAttribute(SpiffAnchorModule.ElementName, typeof(SpiffAnchorModule.SaveData)));
        return new XmlSerializer(root, overrides);
    }

    internal static SpiffConnectorData? Decode(PartInstance? instance, PartTemplate template)
    {
        if (instance == null) return null;
        var records = instance.Components.OfType<SpiffAnchorModule.SaveData>().ToArray();
        if (records.Length > 1) throw new InvalidOperationException("Duplicate Spacecat Spiff anchor records.");
        if (records.Length == 0) return null;
        var data = SpiffConnectorData.Decode(records[0].Payload, template);
        data.Mode = records[0].Mode ?? "";
        return data;
    }
}
