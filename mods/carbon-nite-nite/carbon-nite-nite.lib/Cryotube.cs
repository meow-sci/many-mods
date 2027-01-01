using System.Xml.Serialization;
using HarmonyLib;
using KSA;

namespace OutOfOptions.CarbonNiteNite;

// These values are persisted. A missing attribute in an earlier save means Classic.
public enum Imprint : byte { Classic = 0, Reach = 1, Brace = 2, Catnap = 3, Flip = 4 }

public readonly record struct ChamberState(KeyHash Sleeper, bool ShowCone, Imprint Pattern);

public sealed partial class Cryotube : ModuleStateful<Cryotube, ChamberState, EmptyStruct, EmptyStruct>
{
    public const string PartId = "OutOfOptions_CarbonNiteNite";
    private const string Element = "OutOfOptionsCryotube";
    private const string Data = "OutOfOptionsCryotubeData";

    [XmlType(Element)]
    public sealed class Template : TemplateDataBase
    {
        [XmlAttribute] public float CycleSeconds = 7;
        [XmlAttribute] public float FreezeJoules = 100;
        [XmlAttribute] public float WakeJoules = 50;
    }

    [XmlType(Data)]
    public sealed class SaveData : SaveDataBase
    {
        [XmlAttribute] public bool ShowCone;
        [XmlAttribute, System.ComponentModel.DefaultValue((byte)0)] public byte Pattern;
        [XmlAttribute] public string Sleeper = "";
        public override void OnDataLoad(KSA.Mod mod) { }
    }

    private readonly double duration;
    private readonly double replyAt;
    public float FreezeJoules { get; }
    public float WakeJoules { get; }

    private Cryotube(Template template) : base(template.Key)
    {
        FreezeJoules = ValidCost(template.FreezeJoules, 100);
        WakeJoules = ValidCost(template.WakeJoules, 50);
        duration = float.IsFinite(template.CycleSeconds) ? Math.Clamp(template.CycleSeconds, 2, 30) : 7;
        // Let the last 200 ms of the reply overlap the foil roll. Keep
        // the two lines separate even on short custom cycles.
        replyAt = Math.Max(Contact + .97 / duration, RollStart - (.824 - .200) / duration);
    }

    private static float ValidCost(float value, float fallback) =>
        float.IsFinite(value) && value >= 0 ? value : fallback;

    public double AvailableJoules
    {
        get
        {
            if (Parent.Tree is not { } tree) return 0;
            var circuits = tree.ElectricalCircuits;
            double total = 0;
            foreach (var battery in circuits.Batteries(circuits.IndexFor(Parent)))
                total += tree.Batteries.GetState(battery).Charge.Value();
            return total;
        }
    }

    // PowerManager can partially satisfy a request. Only publish its staged
    // battery states when the whole operation has been paid for.
    private bool TrySpend(float cost)
    {
        using var zone = Performance.Measure(Performance.Cpu.Power);
        if (cost == 0) return true;
        if (Parent.Tree is not { } tree || !(AvailableJoules >= cost)) return false;
        using var power = new PowerManager(Parent);
        using var update = new Battery.StateUpdater(tree.Batteries);
        if (!power.Consume(update.GetNewStates(), new Joules(cost), out _)) return false;
        update.UpdateBulkStates();
        return true;
    }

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
        var (hash, showCone, pattern) = list.GetState(this);
        bool sealedSeat = hash != KeyHash.Zero && hash == Seat.AssignedKittenHash;
        return new SaveData
        {
            InstanceOf = TemplateId, LocalInstanceId = localRunningId++,
            ShowCone = showCone,
            Pattern = sealedSeat ? (byte)pattern : (byte)0,
            Sleeper = sealedSeat
                ? Universe.KittenRoster.Find(hash)?.Name ?? "" : ""
        };
    }

    public override void ApplySaveData(SaveDataBase saveData, ModuleStateList states)
    {
        var saved = (SaveData)saveData;
        if (TryGetFrom(states, out var list))
            list.GetModuleAndAllMutableStatesForInitialization(this).State =
                new ChamberState(KeyHash.Make(saved.Sleeper), saved.ShowCone,
                    saved.Pattern <= (byte)Imprint.Flip ? (Imprint)saved.Pattern : Imprint.Classic);
    }

    public IVASeat Seat => Parent.Modules.Get<IVASeat>()[0];
    private ChamberState CurrentState => Parent.Tree is { } tree && TryGetFrom(tree.States, out var list)
        ? list.GetState(this) : default;
    public bool Frozen
    {
        get
        {
            var hash = Seat.AssignedKittenHash;
            return hash != KeyHash.Zero && CurrentState.Sleeper == hash;
        }
    }
    public static Cryotube? For(Part part) =>
        part.Template.Id == PartId && part.Modules.Get<Cryotube>() is [var tube] ? tube : null;
    public KittenRosterEntryData? Occupant
    {
        get
        {
            var hash = Seat.AssignedKittenHash;
            return hash == KeyHash.Zero ? null : Universe.KittenRoster.Find(hash);
        }
    }

    public Imprint Pattern => CurrentState.Pattern;

    // The game harness can inspect each approved casting on an already sealed tube.
    public void PreviewImprint(Imprint pattern)
    {
        if (Busy || !Frozen || pattern > Imprint.Flip) throw new InvalidOperationException("Seal the tube first");
        if (pattern != Pattern) SetState(CurrentState with { Pattern = pattern });
    }

    public bool ShowCone => CurrentState.ShowCone;

    public void ToggleCone() => SetState(CurrentState with { ShowCone = !ShowCone });

    private void SetState(ChamberState state)
    {
        if (!TryGetFrom(Parent.Tree!.States, out var list)) throw new InvalidOperationException("Missing tube state");
        using var update = new StateUpdater(list);
        update.GetNewState(this) = state;
        update.UpdateBulkStates();
    }

    private void Seal()
    {
        Simulation.Suspend(Occupant!, entering: true);
        SetState(CurrentState with
        {
            Sleeper = Seat.AssignedKittenHash,
            Pattern = (Imprint)Random.Shared.Next((int)Imprint.Flip + 1)
        });
    }

    // Only the stock EVA check and the final synchronous handoff can pass
    // the stasis guard. No other seat or vessel is unlocked during thaw.
    internal bool CheckingExit { get; private set; }

    private string? WakeBlockReason(out EVADoor? door)
    {
        door = null;
        if (Busy || !Frozen || Occupant is not { Kia: false } kitten ||
            Parent.Tree?.OwningVehicle is not { IsDisposed: false } vessel)
            return "Tube is empty or cycling.";
        door = Hatch();
        if (door == null) return "Cryotube hatch unavailable.";
        CheckingExit = true;
        try
        {
            return vessel.CheckEva(kitten, Seat) switch
            {
                EvaCheck.Ready => null,
                EvaCheck.NoSuitSupply => "Low suit supplies",
                _ => "Too unwell for EVA"
            };
        }
        finally { CheckingExit = false; }
    }

    public string? CheckWake(double charge) => WakeBlockReason(out _) ??
        (WakeJoules == 0 || charge >= WakeJoules ? null : "Low battery");

    public bool Wake() => Wake(out _);

    public bool Wake(out string? reason)
    {
        reason = WakeBlockReason(out var door);
        if (reason != null) return false;
        if (!TrySpend(WakeJoules))
        {
            reason = "Low battery";
            return false;
        }
        exitWaist = ExitWaist(door!);
        Start(Seat.AssignedKittenHash, waking: true);
        return true;
    }

    private KeyHash passenger;
    public bool Busy => Waking || passenger != KeyHash.Zero;
    public bool Waking { get; private set; }
    public double Phase => Busy ? progress : Frozen ? 1 : 0;
    private double progress;
    private static readonly HashSet<Cryotube> Moving = [];

    private static readonly List<Cryotube> Pending = [];

    private void Start(KeyHash hash, bool waking)
    {
        passenger = hash;
        Waking = waking;
        progress = waking ? 1 : 0;
        Moving.Add(this);
        FocusChamber();
    }

    // Like stock boarding, mutate the vessel list on the main thread between physics steps.
    [HarmonyPatch(typeof(InputEvents), nameof(InputEvents.ApplyInputEvents))]
    private static class Clock
    {
        static void Postfix() => Advance(Math.Clamp(Program.GetPlayerDeltaTime(), 0, .1));
    }

    public static void Advance(double seconds)
    {
        // Seated callbacks stop as soon as the player changes vessels.
        for (int i = Avatars.Count - 1; i >= 0; --i)
        {
            var tube = Avatars[i];
            if (tube.Parent.Tree?.OwningVehicle != Program.ControlledVehicle ||
                tube.Seat.AssignedKittenHash != tube.drawn) tube.ReleaseAvatar();
        }
        if (Moving.Count == 0) return;
        using var zone = Performance.Measure(Performance.Cpu.Cycle);
        // Boarding and disposal can remove tubes during Step.
        foreach (var tube in Moving) Pending.Add(tube);
        try
        {
            foreach (var tube in Pending)
                if (tube.Busy && Moving.Contains(tube)) tube.Step(seconds);
        }
        finally { Pending.Clear(); }
    }

    private static void PlayCue(string id)
    {
        if (ModLibrary.TryGet<SoundBehavior>(id, out var sound) && sound != null)
            GameAudio.Play2DSound(sound, out _, 1f);
    }

    private bool ExitToEva(Vehicle vessel)
    {
        if (Hatch() is not { } door || Occupant is not { Kia: false } kitten) return false;
        Simulation.Suspend(kitten, entering: false);
        // We are already on the stock input thread. Spawn through this exact
        // hatch now, so the real EVA replaces the temporary suit in one frame.
        CheckingExit = true;
        try { door.SpawnEva(vessel, Seat, kitten, Program.MainViewport.BaseCamera); }
        finally { CheckingExit = false; }
        if (Seat.AssignedKittenHash != KeyHash.Zero) return false;

        // Stock free-float spawns inherit the ship's axes, which need not
        // match this mount. Set the initial attitude only. Keep KSA's spawn
        // position, orbit, suit, controls and all subsequent motion untouched.
        if (Universe.CurrentSystem?.All.Get<KittenEva>(passenger) is { IsDisposed: false } eva)
        {
            var local = Parent.Asmb2VehicleAsmb * Upright;
            eva.Teleport(null, vessel.Body2Cce * local, vessel.BodyRates.Transform(local.Inverse()));
        }
        SetState(CurrentState with { Sleeper = KeyHash.Zero, Pattern = Imprint.Classic });
        ReleaseAvatar();
        passenger = KeyHash.Zero;
        PlayCue("CNN_Reel");
        return true;
    }

    private void FinishRelease()
    {
        PlayCue("CNN_Awake");
        PlayCue("CNN_Hinge");
    }

    private void Step(double seconds)
    {
        double previous = progress;
        if (target != null)
        {
            if (Track(seconds)) return;
        }
        else if (Waking && passenger == KeyHash.Zero)
        {
            // The empty arm retracts from the saved release point. KSA owns the EVA.
            progress = Math.Max(0, progress - seconds / duration);
            if (previous > ReachStart && progress <= ReachStart) FinishRelease();
            if (progress > 0) return;
        }
        else if (Parent.Tree?.OwningVehicle is { IsDisposed: false } vessel &&
                 Seat.AssignedKittenHash == passenger && Frozen)
        {
            progress = Math.Clamp(progress + (Waking ? -1 : 1) * seconds / duration, 0, 1);
            if (Waking)
            {
                if (previous > VacuumEnd && progress <= VacuumEnd) PlayCue("CNN_Refill");
                if (previous > DoorClosed && progress <= DoorClosed) PlayCue("CNN_Hinge");
                if (previous > Docked && progress <= Docked) PlayCue("CNN_Swish");
                if (progress > Contact) return;
                if (!ExitToEva(vessel))
                    TimedAlert.CreateWarning("EVA unavailable. The kitten remains in stasis.");
                else
                {
                    if (progress <= ReachStart) FinishRelease();
                    if (progress > 0) return;
                }
            }
            else
            {
                // Wait until the suit has cleared the original reach before
                // zooming closer, so the camera never overtakes the kitten.
                if (previous < .266 && progress >= .266) FrameBoarding(vessel);
                if (previous < Docked && progress >= Docked) PlayCue("CNN_Hinge");
                if (previous < replyAt && progress >= replyAt) PlayCue("CNN_Know");
                if (previous < VacuumStart && progress >= VacuumStart) PlayCue("CNN_Vacuum");
                if (progress >= HideSuit && avatar != null) ReleaseAvatar();
                if (progress < 1) return;
                PlayCue("CNN_Ready");
            }
        }
        ReleaseTarget();
        ReleaseAvatar();
        passenger = KeyHash.Zero;
        Waking = false;
        Moving.Remove(this);
    }

    public override void Dispose()
    {
        Moving.Remove(this);
        ReleaseTarget();
        ReleaseAvatar();
        base.Dispose();
    }
}
