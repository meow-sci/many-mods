using System.Runtime.CompilerServices;
using System.Xml.Serialization;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>The optional governor, ramp rate, and overdrive settings owned by a motor part.
/// Saved with designs and games and copied with the part, including editor history snapshots.</summary>
public static partial class MotorSettings
{
    // Editor snapshots compare components by identity first. Reuse each unchanged entry and replace it on every edit.
    private sealed record Entry(Values Settings, SaveData Saved);
    private static readonly ConditionalWeakTable<Part, Entry> Table = new();
    private static int _version;
    public static int Version => Volatile.Read(ref _version);

    public static Values? Of(Part part) => Table.TryGetValue(part, out var entry) ? entry.Settings : null;

    public static void Set(Part part, float? maxTurn = null, float? speedChange = null,
        float? stallTorque = null, float? noLoadSpeed = null)
    {
        Values now = Of(part) ?? new();
        float change = Normalize(speedChange ?? now.SpeedChange);
        var values = new Values(Normalize(maxTurn ?? now.MaxTurn),
            float.IsFinite(change) ? Math.Clamp(change, LeastChange, MostChange) : float.NaN,
            Normalize(stallTorque ?? now.StallTorque), Normalize(noLoadSpeed ?? now.NoLoadSpeed));
        if (values == now && (!Table.TryGetValue(part, out var entry) || entry.Saved.Schema <= SchemaNow)) return;
        if (values.IsDefault) Table.Remove(part);
        else Table.AddOrUpdate(part, new Entry(values, new SaveData
        {
            InstanceOf = "OutOfOptionsMotorSettings", Schema = SchemaNow, MaxTurn = values.MaxTurn,
            SpeedChange = values.SpeedChange, StallTorque = values.StallTorque, NoLoadSpeed = values.NoLoadSpeed,
        }));
        Interlocked.Increment(ref _version);
    }

    public static void Reset(Part part) => Set(part, float.NaN, float.NaN, float.NaN, float.NaN);

    // HUD and standalone part menus also read ratings before a motor is paired with a wheel.
    private sealed class Rating
    {
        public MotorSpec? Template, Scaled;
        public float Scale;
    }

    private static readonly ConditionalWeakTable<Part, Rating> Ratings = new();

    internal static MotorSpec? Rated(Part part, PartCatalogue catalogue)
    {
        MotorSpec? template = catalogue.Motor(part.Template.Id);
        if (template == null) return null;
        float scale = PartScan.ScaleOf(part);
        if (scale == 1) return template;
        Rating rating = Ratings.GetOrCreateValue(part);
        if (!ReferenceEquals(rating.Template, template) || rating.Scale != scale)
        {
            rating.Template = template;
            rating.Scale = scale;
            rating.Scaled = template.AtScale(scale);
        }
        return rating.Scaled;
    }

    internal static (int Count, float MinTorque, float MaxTorque, float MinRpm, float MaxRpm) Boosts(PartTree tree, PartCatalogue catalogue)
    {
        int count = 0;
        float minTorque = float.MaxValue, maxTorque = 1, minRpm = float.MaxValue, maxRpm = 1;
        foreach (Part part in tree.Parts)
        {
            if (Rated(part, catalogue) is not { } rated) continue;
            MotorSpec effective = Of(part)?.Effective(rated) ?? rated;
            float torque = effective.StallTorque / rated.StallTorque, rpm = effective.NoLoadSpeed / rated.NoLoadSpeed;
            minTorque = MathF.Min(minTorque, torque);
            maxTorque = MathF.Max(maxTorque, torque);
            minRpm = MathF.Min(minRpm, rpm);
            maxRpm = MathF.Max(maxRpm, rpm);
            count++;
        }
        return count == 0 ? (0, 1, 1, 1, 1) : (count, minTorque, maxTorque, minRpm, maxRpm);
    }

    internal static float CruiseCeiling(PartTree tree, RoverRig? rig, RigLayout? layout)
    {
        if (rig == null || layout == null) return LeastSpeed;
        float top = float.MaxValue;
        for (int i = 0; i < rig.WheelCount; i++)
        {
            int m = layout.MotorParts[i];
            if (rig.Wheels[i].Motor is not { } rated || (uint)m >= (uint)tree.Parts.Length) continue;
            MotorSpec effective = Of(tree.Parts[m])?.Effective(rated) ?? rated;
            top = MathF.Min(top, effective.CruiseSpeed * rig.Wheels[i].Wheel.Radius);
        }
        return top == float.MaxValue ? LeastSpeed : top;
    }

    /// <summary>Applies a relative boost to different sizes of motor. A tread governor needs a paired wheel.</summary>
    internal static int SetAll(PartTree tree, PartCatalogue catalogue, RoverRig? rig, RigLayout? layout,
        float? maxSpeed, float? change, float? torqueScale, float? rpmScale)
    {
        int count = 0;
        var parts = tree.Parts;
        for (int p = 0; p < parts.Length; p++)
        {
            Part part = parts[p];
            if (Rated(part, catalogue) is not { } rated) continue;
            float? turn = maxSpeed is { } max && !float.IsFinite(max) ? float.NaN : null;
            if (maxSpeed is { } speed && float.IsFinite(speed) && rig != null && layout != null)
                for (int w = 0; w < rig.WheelCount; w++)
                    if (layout.MotorParts[w] == p) { turn = speed / rig.Wheels[w].Wheel.Radius; break; }
            float? torque = torqueScale is { } t ? rated.StallTorque * Math.Clamp(t, 1, MotorSpec.MaxTorqueMultiplier) : null;
            float? noLoad = rpmScale is { } r ? rated.NoLoadSpeed * Math.Clamp(r, 1, MotorSpec.MaxSpeedMultiplier) : null;
            Set(part, turn, change, torque, noLoad);
            count++;
        }
        return count;
    }

    private static float Normalize(float value) => float.IsFinite(value) ? value : float.NaN;

    /// <summary>The settings as saved: an element in the part's saved components.</summary>
    [XmlType("OutOfOptionsMotorSettings")]
    public sealed class SaveData : ModuleBase.SaveDataBase
    {
        /// <summary>Schema 0/1 has only MaxTurn and SpeedChange; schema 2 adds explicit overdrive.</summary>
        [XmlAttribute] public int Schema;
        [XmlAttribute] public float MaxTurn = float.NaN;
        [XmlAttribute] public float SpeedChange = float.NaN;
        [XmlAttribute] public float StallTorque = float.NaN;
        [XmlAttribute] public float NoLoadSpeed = float.NaN;
        [XmlAnyAttribute] public System.Xml.XmlAttribute[]? ExtraAttributes;
        [XmlAnyElement] public System.Xml.XmlElement[]? ExtraElements;

        public override void OnDataLoad(Mod mod) { }
    }

    internal static void Apply(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(Part), "GetReferenceWithChildren",
                [typeof(uint).MakeByRefType(), typeof(PartInstance), typeof(bool), AccessTools.Inner(typeof(EditorSnapshot), "PreviousTransforms")])
                ?? throw new MissingMethodException("Part.GetReferenceWithChildren"),
            postfix: new HarmonyMethod(typeof(MotorSettings), nameof(Write)));
        harmony.Patch(AccessTools.Method(typeof(PartTree), "ApplyModuleSaveData", [typeof(Part), typeof(List<ModuleBase.SaveDataBase>)])
                ?? throw new MissingMethodException("PartTree.ApplyModuleSaveData"),
            prefix: new HarmonyMethod(typeof(MotorSettings), nameof(Read)));
        harmony.Patch(AccessTools.Method(typeof(PartCloner), "ApplySaveData") ?? throw new MissingMethodException("PartCloner.ApplySaveData"),
            postfix: new HarmonyMethod(typeof(MotorSettings), nameof(Cloned)));
    }

    private static void Write(Part __instance, PartInstance __result)
    {
        WriteSettings(__instance, __result);
        // KSA recurses into children but builds sub-part records inline, in SubParts order.
        var subParts = __instance.SubParts;
        for (int i = 0; i < subParts.Length; i++)
            WriteSettings(subParts[i], __result.SubPartInstances![i]);
    }

    private static void WriteSettings(Part part, PartInstance instance)
    {
        WheelSettings.Write(part, instance);
        if (Table.TryGetValue(part, out var entry)) instance.Components.Add(entry.Saved);
    }

    // Takes ours out of the list, so the game does not warn that no module took it.
    private static void Read(Part part, ref List<ModuleBase.SaveDataBase> entries)
    {
        if (entries == null) return;
        bool ours = false;
        foreach (ModuleBase.SaveDataBase e in entries)
        {
            // The root's game snapshot is consumed by RoverSaves after KSA constructs the vehicle.
            if (e is RoverGameData) ours = true;
            else if (e is SaveData s)
            {
                ours = true;
                if (s.Schema > SchemaNow)
                {
                    Table.AddOrUpdate(part, new Entry(new(), s));
                    Interlocked.Increment(ref _version);
                }
                else Set(part, s.MaxTurn, s.SpeedChange, s.Schema >= 2 ? s.StallTorque : float.NaN,
                    s.Schema >= 2 ? s.NoLoadSpeed : float.NaN);
            }
            else if (e is WheelSettings.SaveData wheel)
            {
                ours = true;
                WheelSettings.Read(part, wheel);
            }
        }
        if (ours) entries = entries.Where(x => x is not SaveData and not WheelSettings.SaveData and not RoverGameData).ToList();
    }

    private static readonly AccessTools.FieldRef<List<Part>> Sources = AccessTools.StaticFieldRefAccess<List<Part>>(AccessTools.Field(typeof(PartCloner), "_sources"));
    private static readonly AccessTools.FieldRef<List<Part>> Clones = AccessTools.StaticFieldRefAccess<List<Part>>(AccessTools.Field(typeof(PartCloner), "_clones"));

    private static void Cloned()
    {
        List<Part> sources = Sources(), clones = Clones();
        for (int i = 0; i < sources.Count && i < clones.Count; i++)
        {
            WheelSettings.Copy(sources[i], clones[i]);
            if (Table.TryGetValue(sources[i], out var entry))
            {
                Table.AddOrUpdate(clones[i], entry);
                Interlocked.Increment(ref _version);
            }
        }
    }
}
