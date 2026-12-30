using System.Text.Json;
using System.Xml.Serialization;
using HarmonyLib;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>
/// The rover part elements of the part XML (docs/rovers/making-parts.md): one element per family inside
/// <c>&lt;Part&gt;&lt;Components&gt;</c>, hardware metadata (the core also creates a launch defaults module). The game's XML reader only knows
/// module types of KSA.dll, so a postfix on <see cref="XmlHelper.BuildAttributeOverrides"/> teaches it ours; it must be in
/// place before the game first reads content (StarMap's BeforeMain). A postfix on <see cref="PartTemplate.OnDataLoad"/> collects
/// every loaded part that carries one, whichever mod brought it, and <see cref="ToJson"/> hands them to the catalogue in the
/// shape the physics reads.
/// </summary>
public static class RoverPartXml
{
    public const string HarmonyId = "MeowSci.OutOfOptions.PartXml";

    private static readonly Type[] Elements =
    [
        typeof(OutOfOptionsWheel), typeof(OutOfOptionsMotor), typeof(OutOfOptionsCorner), typeof(OutOfOptionsRockerBogie), typeof(OutOfOptionsCore),
        typeof(OutOfOptionsBattery), typeof(OutOfOptionsChassis), typeof(OutOfOptionsSeat),
    ];

    private static readonly object Gate = new();
    private static readonly Dictionary<string, (string Mod, OutOfOptionsPartElement Element, float Mass)> Parts = new(StringComparer.Ordinal);

    /// <summary>Set when the hooks could not be put in: no rover part will be known.</summary>
    public static string? Problem { get; private set; }

    public static void Apply(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(XmlHelper), nameof(XmlHelper.BuildAttributeOverrides))
                ?? throw new MissingMethodException("XmlHelper.BuildAttributeOverrides"),
            postfix: new HarmonyMethod(typeof(RoverPartXml), nameof(AddElements)));
        RepairEarlySaveSerializers(harmony);
        harmony.Patch(AccessTools.Method(typeof(PartTemplate), nameof(PartTemplate.OnDataLoad))
                ?? throw new MissingMethodException("PartTemplate.OnDataLoad"),
            postfix: new HarmonyMethod(typeof(RoverPartXml), nameof(Collect)));
        harmony.Patch(AccessTools.Method(typeof(ModuleList), nameof(ModuleList.CreateModules)),
            postfix: new HarmonyMethod(typeof(RoverCoreModule), nameof(RoverCoreModule.Create)));
        MotorSettings.Apply(harmony);
    }

    public static void Failed(string why) => Problem = why;

    // Content uses a fresh map, but both save serializers snapshot the same static map.
    // Another BeforeMain can have initialized any or all of those three caches already.
    private static void RepairEarlySaveSerializers(Harmony harmony)
    {
        var elements = XmlHelper.AttributeOverrides[typeof(PartInstance), nameof(PartInstance.Components)]!.XmlElements;
        bool Knows(Type type) => elements.Cast<XmlElementAttribute>().Any(e => e.Type == type);
        if (Knows(typeof(MotorSettings.SaveData)) && Knows(typeof(WheelSettings.SaveData))
            && Knows(typeof(RoverCoreModule.SaveData)) && Knows(typeof(RoverGameData))) return;

        // Leave the shared map alone. Supply the corrected base serializer before other
        // postfixes (e.g. Spacecat Spiff) extend it using the patched builder themselves.
        harmony.Patch(AccessTools.PropertyGetter(typeof(VehicleSaves), nameof(VehicleSaves.VehicleSerializer)),
            postfix: new HarmonyMethod(typeof(RoverPartXml), nameof(VehicleSerializer)) { priority = Priority.First });
        harmony.Patch(AccessTools.PropertyGetter(typeof(GameSaves), nameof(GameSaves.UniverseSerializer)),
            postfix: new HarmonyMethod(typeof(RoverPartXml), nameof(UniverseSerializer)) { priority = Priority.First });
    }

    private static readonly Lazy<XmlSerializer> VehicleXml = new(() =>
        new XmlSerializer(typeof(VehicleSaveData), XmlHelper.BuildAttributeOverrides()));
    private static readonly Lazy<XmlSerializer> UniverseXml = new(() =>
        new XmlSerializer(typeof(UniverseData), XmlHelper.BuildAttributeOverrides()));

    private static void VehicleSerializer(ref XmlSerializer __result) => __result = VehicleXml.Value;
    private static void UniverseSerializer(ref XmlSerializer __result) => __result = UniverseXml.Value;

    private static void AddElements(XmlAttributeOverrides __result)
    {
        XmlArrayItemAttributes items = __result[typeof(PartTemplate), "Components"]!.XmlArrayItems;
        foreach (Type type in Elements) items.Add(new XmlArrayItemAttribute(type.Name, type));
        // Per-part settings in both designs and games.
        var components = __result[typeof(PartInstance), nameof(PartInstance.Components)]!.XmlElements;
        components.Add(new XmlElementAttribute("OutOfOptionsMotorSettings", typeof(MotorSettings.SaveData)));
        components.Add(new XmlElementAttribute(WheelSettings.Element, typeof(WheelSettings.SaveData)));
        components.Add(new XmlElementAttribute(RoverCoreModule.Element, typeof(RoverCoreModule.SaveData)));
        components.Add(new XmlElementAttribute(RoverGameData.Element, typeof(RoverGameData)));
    }

    private static void Collect(PartTemplate __instance, Mod mod)
    {
        OutOfOptionsPartElement? found = null;
        foreach (ModuleBase.TemplateDataBase component in __instance.Components)
            if (component is OutOfOptionsPartElement element) { found = element; break; }
        if (found is null) return;
        double mass = 0;
        foreach (AsmbMassTemplate m in __instance.InertMasses)
        {
            double kg = m.Mass;
            if (!double.IsNaN(kg)) mass += kg;
        }
        lock (Gate) Parts[__instance.Id] = (mod?.Id ?? "?", found, (float)mass);
    }

    /// <summary>The sounds of every loaded part that names one of its own, by part id.</summary>
    internal static Dictionary<string, PartSounds> OwnSounds(Action<string>? log)
    {
        var found = new Dictionary<string, PartSounds>(StringComparer.Ordinal);
        lock (Gate)
            foreach (var (id, part) in Parts)
                if (PartSounds.Of(part.Element, why => log?.Invoke($"rovers: {part.Mod}: part {id}: {why}")) is { } sounds) found[id] = sounds;
        return found;
    }

    /// <summary>How many loaded parts carry one of our elements.</summary>
    internal static int Count { get { lock (Gate) return Parts.Count; } }

    /// <summary>
    /// The collected parts as one document of the rover-parts.json shape (docs/rovers/parts.md) per mod, named by the mod's id,
    /// defaults filled in; a part that lacks a required attribute is left out with one problem line naming mod, part and attribute.
    /// </summary>
    internal static List<(string Mod, byte[] Json)> ToJson(List<string> problems)
    {
        (string Id, string Mod, OutOfOptionsPartElement Element, float Mass)[] parts;
        lock (Gate) parts = Parts.Select(p => (p.Key, p.Value.Mod, p.Value.Element, p.Value.Mass)).OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();
        var documents = new List<(string, byte[])>();
        foreach (string modId in parts.Select(p => p.Mod).Distinct().Order(StringComparer.Ordinal))
        {
            using var buffer = new MemoryStream();
            using (var w = new Utf8JsonWriter(buffer))
            {
                w.WriteStartObject();
                w.WriteNumber("schema", 1);
                foreach (string section in new[] { "wheels", "motors", "suspensions", "cores", "batteries", "chassis" })
                {
                    w.WriteStartObject(section);
                    foreach (var (id, mod, element, mass) in parts)
                    {
                        if (mod != modId || element.Section != section) continue;
                        string? missing = element.Missing();
                        if (missing != null)
                        {
                            problems.Add($"{mod}: part {id} has no {missing} on its <{element.GetType().Name}> and is not a rover part");
                            continue;
                        }
                        // Each part on its own first: a number that is not finite (INF, NaN) refuses that part only.
                        if (PartJson.One(pw => element.Write(pw, mass)) is not { } one)
                        {
                            problems.Add($"{mod}: part {id} has a number that is not finite on its <{element.GetType().Name}> (or its mass) and is not a rover part");
                            continue;
                        }
                        w.WritePropertyName(id);
                        w.WriteRawValue(one, skipInputValidation: true);
                    }
                    w.WriteEndObject();
                }
                w.WriteEndObject();
            }
            documents.Add((modId, buffer.ToArray()));
        }
        return documents;
    }
}

/// <summary>A position or direction in the part's axes (+X up, +Y outboard, +Z forward), metres.</summary>
public sealed class OutOfOptionsVector
{
    [XmlAttribute] public float X;
    [XmlAttribute] public float Y;
    [XmlAttribute] public float Z;

    internal static void Write(Utf8JsonWriter w, string name, OutOfOptionsVector? v)
    {
        if (v is null) return;
        w.WriteStartArray(name);
        w.WriteNumberValue(v.X);
        w.WriteNumberValue(v.Y);
        w.WriteNumberValue(v.Z);
        w.WriteEndArray();
    }
}

/// <summary>
/// A part whose crew seats are open to space (making-parts.md, "OutOfOptionsSeat"): its <c>IVASeat</c>s show their kittens in
/// helmets, on every craft and in the editor (<see cref="OpenSeats"/>). Data only, no module, nothing in saves, not a rover
/// part (it is not in the rover catalogue). Written <c>&lt;OutOfOptionsSeat Key="OpenSeat" /&gt;</c>.
/// </summary>
public sealed class OutOfOptionsSeat : ModuleBase.TemplateDataBase
{
}

/// <summary>
/// A sound a part brings (making-parts.md, "Sounds"): <c>Ref</c> names any <c>&lt;Sound&gt;</c> of any mod. The game's own reference
/// type, so the game finds it after all mods are read and reports a name nobody has.
/// </summary>
public class OutOfOptionsSound : DataReference<SoundReference>
{
    /// <summary>Loudness against the default, 0 (silent) to 2.</summary>
    [XmlAttribute] public float Volume = 1;
}

/// <summary>A motor's running loop.</summary>
public sealed class OutOfOptionsMotorSound : OutOfOptionsSound
{
    /// <summary>The note the loop was recorded at, Hz; not given: the note of the default loop.</summary>
    [XmlAttribute] public float Hz = float.NaN;
}

/// <summary>What all rover part elements share: data only, no module.</summary>
public abstract class OutOfOptionsPartElement : ModuleBase.TemplateDataBase
{
    internal abstract string Section { get; }

    /// <summary>The first required attribute that is missing, or null.</summary>
    internal abstract string? Missing();

    internal abstract void Write(Utf8JsonWriter w, float mass);

    private protected static string? Need(params (string Name, bool Present)[] required)
    {
        foreach (var (name, present) in required)
            if (!present) return name;
        return null;
    }

    private protected static bool Has(float v) => !float.IsNaN(v);

    private protected static void Num(Utf8JsonWriter w, string name, float v) => w.WriteNumber(name, v);
}

/// <summary>A wheel (making-parts.md, "OutOfOptionsWheel"). Required: Radius, Width, RadialStiffness.</summary>
public sealed class OutOfOptionsWheel : OutOfOptionsPartElement
{
    [XmlAttribute] public float Radius = float.NaN;
    [XmlAttribute] public float Width = float.NaN;
    [XmlAttribute] public float RadialStiffness = float.NaN;
    [XmlAttribute] public float CrownDrop;
    [XmlAttribute] public float SpinInertia = float.NaN;
    [XmlAttribute] public float StopTravel;
    [XmlAttribute] public float StopStiffness;
    [XmlAttribute] public int Grousers;
    [XmlAttribute] public float GrouserHeight;
    [XmlAttribute] public float RockGrip = 0.7f;
    [XmlAttribute] public float RollingResistance = 0.01f;
    [XmlAttribute] public float CentreY;
    [XmlElement] public OutOfOptionsSound? HitSound;

    internal override string Section => "wheels";

    internal override string? Missing() => Need(("Radius", Has(Radius)), ("Width", Has(Width)), ("RadialStiffness", Has(RadialStiffness)));

    internal override void Write(Utf8JsonWriter w, float mass)
    {
        Num(w, "radius", Radius); Num(w, "width", Width); Num(w, "crownDrop", CrownDrop); Num(w, "mass", mass);
        // Unless given: a rim-heavy wheel, 0.7 m r².
        Num(w, "spinInertia", Has(SpinInertia) ? SpinInertia : 0.7f * mass * Radius * Radius);
        Num(w, "radialStiffness", RadialStiffness); Num(w, "stopTravel", StopTravel); Num(w, "stopStiffness", StopStiffness);
        w.WriteNumber("grousers", Grousers); Num(w, "grouserHeight", GrouserHeight); Num(w, "rockGrip", RockGrip);
        Num(w, "rollingResistance", RollingResistance); Num(w, "centreY", CentreY);
    }
}

/// <summary>A hub motor. Required: StallTorque, PeakPower, NoLoadSpeed.</summary>
public sealed class OutOfOptionsMotor : OutOfOptionsPartElement
{
    [XmlAttribute] public float StallTorque = float.NaN;
    [XmlAttribute] public float PeakPower = float.NaN;
    [XmlAttribute] public float NoLoadSpeed = float.NaN;
    [XmlAttribute] public float Efficiency = 0.8f;
    [XmlAttribute] public float BrakeTorque = float.NaN;
    [XmlAttribute] public float CopperLoss;
    [XmlAttribute] public float Diameter;
    [XmlAttribute] public float Length;
    [XmlAttribute] public float SpeedChange = float.NaN;
    [XmlElement] public OutOfOptionsMotorSound? LowSound;
    [XmlElement] public OutOfOptionsMotorSound? HighSound;

    /// <summary>Default of the player's speed change, m/s per second at the tread, when the part gives none.</summary>
    public const float DefaultSpeedChange = 1;

    internal override string Section => "motors";

    internal override string? Missing() =>
        Need(("StallTorque", Has(StallTorque)), ("PeakPower", Has(PeakPower)), ("NoLoadSpeed", Has(NoLoadSpeed)));

    internal override void Write(Utf8JsonWriter w, float mass)
    {
        Num(w, "stallTorque", StallTorque); Num(w, "peakPower", PeakPower); Num(w, "noLoadSpeed", NoLoadSpeed);
        Num(w, "efficiency", Efficiency); Num(w, "brakeTorque", Has(BrakeTorque) ? BrakeTorque : 2 * StallTorque);
        Num(w, "copperLoss", CopperLoss); Num(w, "mass", mass); Num(w, "diameter", Diameter); Num(w, "length", Length);
        Num(w, "speedChange", float.IsFinite(SpeedChange) ? Math.Clamp(SpeedChange, MotorSettings.LeastChange, MotorSettings.MostChange) : DefaultSpeedChange);
    }
}

/// <summary>A corner suspension. Required: Hub, Pivot, PivotAxis, TravelUp, TravelDown, WheelRateMin, WheelRateMax.</summary>
public sealed class OutOfOptionsCorner : OutOfOptionsPartElement
{
    [XmlAttribute] public float TravelUp = float.NaN;
    [XmlAttribute] public float TravelDown = float.NaN;
    [XmlAttribute] public float WheelRateMin = float.NaN;
    [XmlAttribute] public float WheelRateMax = float.NaN;
    [XmlAttribute] public float DampingBump = 0.3f;
    [XmlAttribute] public float DampingRebound = 0.5f;
    [XmlAttribute] public float SteerMax;
    [XmlAttribute] public float SteerRate;
    [XmlAttribute] public string HubConnector = "Hub";
    [XmlAttribute] public float MassMoving;
    [XmlElement] public OutOfOptionsVector? Hub;
    [XmlElement] public OutOfOptionsVector? Pivot;
    [XmlElement] public OutOfOptionsVector? PivotAxis;
    [XmlElement] public OutOfOptionsVector? SteerPivot;
    [XmlElement] public OutOfOptionsVector? SteerAxis;
    [XmlElement] public OutOfOptionsVector? MassCentreMoving;
    [XmlElement] public OutOfOptionsVector? TieOuter;

    internal override string Section => "suspensions";

    internal override string? Missing() => Need(("Hub", Hub != null), ("Pivot", Pivot != null), ("PivotAxis", PivotAxis != null),
        ("TravelUp", Has(TravelUp)), ("TravelDown", Has(TravelDown)), ("WheelRateMin", Has(WheelRateMin)),
        ("WheelRateMax", Has(WheelRateMax)));

    internal override void Write(Utf8JsonWriter w, float mass)
    {
        w.WriteString("kind", "corner"); Num(w, "mass", mass);
        OutOfOptionsVector.Write(w, "hub", Hub); OutOfOptionsVector.Write(w, "pivot", Pivot); OutOfOptionsVector.Write(w, "pivotAxis", PivotAxis);
        Num(w, "travelUp", TravelUp); Num(w, "travelDown", TravelDown); Num(w, "wheelRateMin", WheelRateMin);
        Num(w, "wheelRateMax", WheelRateMax); Num(w, "dampingBump", DampingBump); Num(w, "dampingRebound", DampingRebound);
        Num(w, "steerMax", SteerMax); Num(w, "steerRate", SteerRate); w.WriteString("hubConnector", HubConnector);
        OutOfOptionsVector.Write(w, "steerPivot", SteerPivot ?? Hub);
        OutOfOptionsVector.Write(w, "steerAxis", SteerAxis ?? new OutOfOptionsVector { X = 1 });
        Num(w, "massMoving", MassMoving); OutOfOptionsVector.Write(w, "massCentreMoving", MassCentreMoving ?? Hub);
        OutOfOptionsVector.Write(w, "tieOuter", TieOuter);
    }
}

/// <summary>One side of a rocker-bogie. Required: Side, the pivots and hubs, the limits, MassRocker, MassBogie, Wheelbase.</summary>
public sealed class OutOfOptionsRockerBogie : OutOfOptionsPartElement
{
    [XmlAttribute] public string? Side;
    [XmlAttribute] public string Size = "";
    [XmlAttribute] public float RockerLimit = float.NaN;
    [XmlAttribute] public float BogieLimit = float.NaN;
    [XmlAttribute] public float SteerMax;
    [XmlAttribute] public float SteerRate;
    [XmlAttribute] public float MassRocker = float.NaN;
    [XmlAttribute] public float MassBogie = float.NaN;
    [XmlAttribute] public float MassBase;
    [XmlAttribute] public float CentreOfMassBehindPivot;
    [XmlAttribute] public float Wheelbase = float.NaN;
    [XmlElement] public OutOfOptionsVector? Pivot;
    [XmlElement] public OutOfOptionsVector? PivotAxis;
    [XmlElement] public OutOfOptionsVector? BogiePivot;
    [XmlElement] public OutOfOptionsVector? HubFront;
    [XmlElement] public OutOfOptionsVector? HubMiddle;
    [XmlElement] public OutOfOptionsVector? HubRear;
    [XmlElement] public OutOfOptionsVector? SteerPivotFront;
    [XmlElement] public OutOfOptionsVector? SteerPivotRear;
    [XmlElement] public OutOfOptionsVector? SteerAxis;
    [XmlElement] public OutOfOptionsVector? MassCentreRocker;
    [XmlElement] public OutOfOptionsVector? MassCentreBogie;

    internal override string Section => "suspensions";

    internal override string? Missing() => Need(("Side", Side != null), ("Pivot", Pivot != null), ("PivotAxis", PivotAxis != null),
        ("BogiePivot", BogiePivot != null), ("HubFront", HubFront != null), ("HubMiddle", HubMiddle != null),
        ("HubRear", HubRear != null), ("RockerLimit", Has(RockerLimit)), ("BogieLimit", Has(BogieLimit)),
        ("MassRocker", Has(MassRocker)), ("MassBogie", Has(MassBogie)), ("Wheelbase", Has(Wheelbase)));

    // The part's own mass is the three pieces together (the catalogue adds them up), so it is not written.
    internal override void Write(Utf8JsonWriter w, float mass)
    {
        w.WriteString("kind", "rockerBogie"); w.WriteString("size", Size); w.WriteString("side", Side);
        OutOfOptionsVector.Write(w, "pivot", Pivot); OutOfOptionsVector.Write(w, "pivotAxis", PivotAxis);
        OutOfOptionsVector.Write(w, "bogiePivot", BogiePivot); OutOfOptionsVector.Write(w, "hubFront", HubFront);
        OutOfOptionsVector.Write(w, "hubMiddle", HubMiddle); OutOfOptionsVector.Write(w, "hubRear", HubRear);
        OutOfOptionsVector.Write(w, "steerPivotFront", SteerPivotFront ?? HubFront);
        OutOfOptionsVector.Write(w, "steerPivotRear", SteerPivotRear ?? HubRear);
        OutOfOptionsVector.Write(w, "steerAxis", SteerAxis ?? new OutOfOptionsVector { X = 1 });
        Num(w, "rockerLimit", RockerLimit); Num(w, "bogieLimit", BogieLimit); Num(w, "steerMax", SteerMax);
        Num(w, "steerRate", SteerRate); Num(w, "massRocker", MassRocker); Num(w, "massBogie", MassBogie); Num(w, "massBase", MassBase);
        OutOfOptionsVector.Write(w, "massCentreRocker", MassCentreRocker ?? Pivot);
        OutOfOptionsVector.Write(w, "massCentreBogie", MassCentreBogie ?? BogiePivot);
        Num(w, "centreOfMassBehindPivot", CentreOfMassBehindPivot); Num(w, "wheelbase", Wheelbase);
    }
}

/// <summary>What cores, batteries and chassis share: an outer size for the debug views and the build checks.</summary>
public abstract class OutOfOptionsBody : OutOfOptionsPartElement
{
    [XmlElement] public OutOfOptionsVector? Size;

    internal override string? Missing() => null;

    internal override void Write(Utf8JsonWriter w, float mass)
    {
        Num(w, "mass", mass);
        OutOfOptionsVector.Write(w, "size", Size ?? new OutOfOptionsVector());
        WriteMore(w);
    }

    private protected virtual void WriteMore(Utf8JsonWriter w) { }
}

/// <summary>A rover core: what makes a craft a rover you can drive. Nothing is required.</summary>
public sealed class OutOfOptionsCore : OutOfOptionsBody
{
    [XmlAttribute] public float Battery;
    [XmlAttribute] public float Draw;

    internal override string Section => "cores";

    private protected override void WriteMore(Utf8JsonWriter w) { Num(w, "battery", Battery); Num(w, "draw", Draw); }
}

/// <summary>A battery block (its energy is the game's own Battery module; this element says what it is).</summary>
public sealed class OutOfOptionsBattery : OutOfOptionsBody
{
    [XmlAttribute] public float Energy;

    internal override string Section => "batteries";

    private protected override void WriteMore(Utf8JsonWriter w) => Num(w, "energy", Energy);
}

/// <summary>A chassis.</summary>
public sealed class OutOfOptionsChassis : OutOfOptionsBody
{
    [XmlElement] public OutOfOptionsSound? LightCrunchSound;
    [XmlElement] public OutOfOptionsSound? HeavyCrunchSound;
    [XmlElement] public OutOfOptionsSound? ScrapeSound;

    internal override string Section => "chassis";
}
