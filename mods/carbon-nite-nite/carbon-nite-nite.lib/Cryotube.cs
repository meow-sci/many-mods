using System.Xml.Serialization;
using HarmonyLib;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

public readonly record struct ChamberState(KeyHash Sleeper);

public sealed partial class Cryotube : ModuleStateful<Cryotube, ChamberState, EmptyStruct, EmptyStruct>
{
    public const string PartId = "OutOfOptions_CarbonNiteNite";
    private const string Element = "OutOfOptionsCryotube";
    private const string Data = "OutOfOptionsCryotubeData";

    [XmlType(Element)]
    public sealed class Template : TemplateDataBase
    {
        [XmlAttribute] public float CycleSeconds = 7;
    }

    [XmlType(Data)]
    public sealed class SaveData : SaveDataBase
    {
        [XmlAttribute] public string Sleeper = "";
        public override void OnDataLoad(KSA.Mod mod) { }
    }

    private readonly double duration;
    private Cryotube(Template template) : base(template.Key) =>
        duration = float.IsFinite(template.CycleSeconds) ? Math.Clamp(template.CycleSeconds, 2, 30) : 7;

    public static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(XmlHelper), nameof(XmlHelper.BuildAttributeOverrides)),
            postfix: new HarmonyMethod(typeof(Cryotube), nameof(Register)));
        Register(XmlHelper.AttributeOverrides);
        harmony.Patch(AccessTools.Method(typeof(ModuleList), nameof(ModuleList.CreateModules)),
            postfix: new HarmonyMethod(typeof(Cryotube), nameof(Create)));
    }

    private static void Register(XmlAttributeOverrides __result)
    {
        var templates = __result[typeof(PartTemplate), nameof(PartTemplate.Components)]!.XmlArrayItems;
        if (!templates.Cast<XmlArrayItemAttribute>().Any(a => a.Type == typeof(Template)))
            templates.Add(new XmlArrayItemAttribute(Element, typeof(Template)));
        var saves = __result[typeof(PartInstance), nameof(PartInstance.Components)]!.XmlElements;
        if (!saves.Cast<XmlElementAttribute>().Any(a => a.Type == typeof(SaveData)))
            saves.Add(new XmlElementAttribute(Data, typeof(SaveData)));
    }

    private static void Create(Part part, PartTemplate template)
    {
        if (template.Id != PartId) return;
        foreach (var component in template.Components)
            if (component is Template data) part.Modules.Add(new Cryotube(data) { Parent = part });
    }

    public override void CreateStates(out ChamberState state, out EmptyStruct fxState)
    {
        state = default;
        fxState = default;
    }

    public override SaveDataBase? GetSaveData(ref uint localRunningId, ModuleStateList states)
    {
        if (!TryGetFrom(states, out var list)) return null;
        var hash = list.GetState(this).Sleeper;
        return new SaveData
        {
            InstanceOf = TemplateId, LocalInstanceId = localRunningId++,
            Sleeper = hash != KeyHash.Zero && hash == Seat.AssignedKittenHash
                ? Universe.KittenRoster.Find(hash)?.Name ?? "" : ""
        };
    }

    public override void ApplySaveData(SaveDataBase saveData, ModuleStateList states)
    {
        if (TryGetFrom(states, out var list))
            list.GetModuleAndAllMutableStatesForInitialization(this).State =
                new ChamberState(KeyHash.Make(((SaveData)saveData).Sleeper));
    }

    public IVASeat Seat => Parent.Modules.Get<IVASeat>()[0];
    public bool Frozen => Seat.AssignedKittenHash != KeyHash.Zero && Parent.Tree is { } tree &&
        TryGetFrom(tree.States, out var list) && list.GetState(this).Sleeper == Seat.AssignedKittenHash;
    public static Cryotube? For(Part part) =>
        part.Template.Id == PartId && part.Modules.Get<Cryotube>() is [var tube] ? tube : null;
    public KittenRosterEntryData? Occupant => Seat.AssignedKittenHash == KeyHash.Zero
        ? null : Universe.KittenRoster.Find(Seat.AssignedKittenHash);

    private void Set(KeyHash sleeper)
    {
        if (!TryGetFrom(Parent.Tree!.States, out var list)) throw new InvalidOperationException("Missing tube state");
        using var update = new StateUpdater(list);
        update.GetNewState(this) = new ChamberState(sleeper);
        update.UpdateBulkStates();
    }

    public bool CanBoard(IVASeat from)
    {
        if (Busy || Frozen || Parent.Tree is not { OwningVehicle: not null } tree ||
            from.Parent.Tree != tree || from.AssignedKittenHash == KeyHash.Zero ||
            (from != Seat && (Seat.AssignedKittenHash != KeyHash.Zero || For(from.Parent) is { Frozen: true } ||
                Vehicle.CompareZones(tree, from, Seat) != ZoneMatch.Same))) return false;
        return Universe.KittenRoster.Find(from.AssignedKittenHash) is { Kia: false, HasLethalDose: false } kitten &&
            (!Universe.Rules.LifeSupport || !kitten.Condition.IsIncapacitated(Universe.GetElapsedTime()));
    }

    public bool Sleep(IVASeat from)
    {
        if (!CanBoard(from)) return false;
        var hash = from.AssignedKittenHash;
        if (from != Seat && Vehicle.MoveCrew(Parent.Tree!, hash, Seat) != CrewMoveResult.Moved) return false;
        returnSeat = from == Seat ? null : from;
        Simulation.Suspend(Occupant!, entering: true);
        Set(hash);
        Start(hash, waking: false);
        return true;
    }

    public bool Wake()
    {
        if (Busy || !Frozen || Occupant == null || Parent.Tree?.OwningVehicle == null) return false;
        Start(Seat.AssignedKittenHash, waking: true);
        return true;
    }

    private IVASeat? returnSeat;
    private KeyHash passenger;
    public bool Busy => passenger != KeyHash.Zero;
    public bool Waking { get; private set; }
    public double Phase => Busy ? progress : Frozen ? 1 : 0;
    private double progress;
    private static readonly HashSet<Cryotube> Moving = [];

    private void Start(KeyHash hash, bool waking)
    {
        passenger = hash;
        Waking = waking;
        progress = waking ? 1 : 0;
        Moving.Add(this);
    }

    public static void Advance(double seconds)
    {
        if (Moving.Count == 0) return;
        foreach (var tube in Moving.ToArray()) tube.Step(seconds);
    }

    private void Step(double seconds)
    {
        if (Parent.Tree is { OwningVehicle: not null } tree && Seat.AssignedKittenHash == passenger && Frozen)
        {
            progress = Math.Clamp(progress + (Waking ? -1 : 1) * seconds / duration, 0, 1);
            if (Waking ? progress > 0 : progress < 1) return;
            if (Waking)
            {
                if (Occupant is { } kitten) Simulation.Suspend(kitten, entering: false);
                Set(KeyHash.Zero);
                if (returnSeat?.Parent.Tree != tree || Vehicle.MoveCrew(tree, passenger, returnSeat) != CrewMoveResult.Moved)
                    foreach (var other in tree.Modules.Get<IVASeat>())
                        if (other != Seat && For(other.Parent) == null && other.AssignedKittenHash == KeyHash.Zero &&
                            Vehicle.MoveCrew(tree, passenger, other) == CrewMoveResult.Moved) break;
                returnSeat = null;
            }
        }
        passenger = KeyHash.Zero;
        Waking = false;
        Moving.Remove(this);
    }

    public override void Dispose()
    {
        Moving.Remove(this);
        ReleaseAvatar();
        base.Dispose();
    }
}
