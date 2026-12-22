using System.Runtime.CompilerServices;
using System.Xml.Serialization;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The wheel owns its settings, even when edited through the adjacent motor. The part's own saved components
/// carry them across loads and editor snapshots. Each edit replaces the entry so cloned parts can change independently.
/// </summary>
public static class WheelSettings
{
    public const int SchemaNow = 2;
    internal const string Element = "OutOfOptionsWheelSettings";

    [XmlType(Element)]
    public sealed class SaveData : ModuleBase.SaveDataBase
    {
        [XmlAttribute] public int Schema = SchemaNow;
        [XmlAttribute] public string Mode = nameof(WheelMode.Drive);
        [XmlAttribute] public float TorquePercent = 100;
        [XmlAttribute] public bool Steering = true;
        [XmlAttribute] public float SteeringRatePercent = 100;

        // Preserve additions from a newer schema when passing its component back to the game.
        [XmlAnyAttribute] public System.Xml.XmlAttribute[]? ExtraAttributes;
        [XmlAnyElement] public System.Xml.XmlElement[]? ExtraElements;

        public override void OnDataLoad(Mod mod) { }
    }

    // KSA's editor compares components by identity first. Keep one unchanged component across snapshots,
    // including for newer schemas whose unknown XML can't be compared field by field.
    private sealed record Entry(WheelControl Control, SaveData Saved);
    private static readonly ConditionalWeakTable<Part, Entry> Table = new();
    private static int _version;

    internal static int Version => Volatile.Read(ref _version);
    internal static WheelControl Of(Part part) => Table.TryGetValue(part, out var entry) ? entry.Control : default;

    internal static void Edit(Part part, in WheelMount mount, WheelControl control)
    {
        WheelControl original = Of(part);
        WheelControl shown = original.ForMount(mount);
        if (control == shown) return;
        // Editing a different field on a fixed or unpowered wheel must not switch off an actuator
        // that becomes available later, for example when a motor is fitted in the editor.
        if (control.Mode == shown.Mode) control = control with { Mode = original.Mode };
        if (control.Steering == shown.Steering) control = control with { Steering = original.Steering };
        Set(part, control);
    }

    private static void Set(Part part, WheelControl control)
    {
        if (control == default) Table.Remove(part);
        else Table.AddOrUpdate(part, new Entry(control, new SaveData
        {
            InstanceOf = Element, Mode = control.Mode.ToString(), TorquePercent = control.TorquePercent, Steering = control.Steering,
            SteeringRatePercent = control.SteeringRatePercent,
        }));
        Interlocked.Increment(ref _version);
    }

    internal static void Write(Part part, PartInstance instance)
    {
        if (Table.TryGetValue(part, out var entry)) instance.Components.Add(entry.Saved);
    }

    internal static void Read(Part part, SaveData saved)
    {
        if (saved.Schema > SchemaNow)
        {
            Table.AddOrUpdate(part, new Entry(default, saved));
            Interlocked.Increment(ref _version);
            return;
        }
        WheelMode mode = saved.Mode switch
        {
            nameof(WheelMode.Freespin) => WheelMode.Freespin,
            nameof(WheelMode.Locked) => WheelMode.Locked,
            _ => WheelMode.Drive,
        };
        Set(part, new WheelControl(mode, saved.TorquePercent, saved.Steering, saved.SteeringRatePercent));
    }

    internal static void Copy(Part source, Part clone)
    {
        if (!Table.TryGetValue(source, out var entry)) return;
        Table.AddOrUpdate(clone, entry);
        Interlocked.Increment(ref _version);
    }
}
