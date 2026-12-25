using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HarmonyLib;
using KSA;
using StarMap.API;

namespace Foldpaw;

internal sealed class PortalPair(int channel)
{
    internal readonly int Channel = channel;
    // Pink and Yellow identify the first and second slots in the original save format.
    internal string? PinkOwner, YellowOwner;
    internal Mount? Pink, Yellow;
    internal bool NextPink = true;
}

[StarMapMod]
public sealed class Mod
{
    private static readonly Harmony Hooks = new("meow-sci.foldpaw");
    private static readonly ConditionalWeakTable<Vehicle, Traversal> Trips = new();
    private static readonly List<Link> Links = [];
    private static readonly List<(Surface Pink, Surface Yellow)> Ends = [];
    internal static readonly Dictionary<int, PortalPair> Pairs = [];
    internal static readonly Dictionary<string, int> Selections = new(StringComparer.Ordinal);
    internal static readonly Dictionary<int, float> Sizes = [];
    internal static int Channel => Program.ControlledVehicle is KittenEva k ? Selections.GetValueOrDefault(k.Id) : 0;
    internal static float SizeFor(int id) => Sizes.GetValueOrDefault(id, 1f);

    internal static void Tune(int channel)
    {
        if (Owner == null || Owner != Program.ControlledVehicle || Channel == channel ||
            (uint)channel >= ChannelColors.Pairs.Length) return;
        if (channel == 0) Selections.Remove(Owner.Id);
        else Selections[Owner.Id] = channel;
        _startYellow = false;
        Sight.Reset();
        SurfacePick.Reset();
    }

    internal static void Resize(int id, float scale)
    {
        if (!float.IsFinite(scale) || scale == 1) Sizes.Remove(id);
        else Sizes[id] = Math.Clamp(scale, .5f, 4f);
    }
    // Owner is only the live hand binding. EVADoor reuses the roster ID on later EVAs.
    internal static KittenEva? Owner { get; private set; }
    internal static Celestial? Body => (Program.ControlledVehicle as KittenEva)?.Parent as Celestial;
    internal static PortalPair? Current => Program.ControlledVehicle is KittenEva ? Pairs.GetValueOrDefault(Channel) : null;
    internal static Gate? Pink => Current?.Pink?.Resolve()?.Gate;
    internal static Gate? Yellow => Current?.Yellow?.Resolve()?.Gate;
    private static bool _startYellow;
    internal static bool NextPink => Current?.NextPink ?? !_startYellow;
    internal static void Swap()
    {
        if (Current is { } pair) pair.NextPink = !pair.NextPink;
        else _startYellow = !_startYellow;
    }
    internal static int Crossings { get; private set; }
    internal static int LastEntry { get; private set; }
    internal static string? LastTraveller { get; private set; }
    internal static double LastExitSpeed { get; private set; }
    internal static double LastEntrySpeed { get; private set; }
    internal static string? Fault { get; private set; }

    [StarMapAllModsLoaded]
    public void Load()
    {
        try
        {
            GateViews.Apply(Hooks);
            SurfacePick.Install(Hooks);
            Hooks.Patch(AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose)),
                prefix: new HarmonyMethod(typeof(Projector), nameof(Projector.Dispose)));
            Hooks.Patch(AccessTools.Method(typeof(Program), "OnFrameViewports"),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Frame)));
            Hooks.Patch(AccessTools.Method(typeof(Universe), nameof(Universe.ApplyVehicleSolvers)),
                postfix: new HarmonyMethod(typeof(Mod), nameof(Settled)));
            PortalSaves.Install(Hooks);
        }
        catch (Exception e)
        {
            Hooks.UnpatchAll(Hooks.Id);
            Fail(e);
        }
    }

    internal static void Equip(bool enabled)
    {
        if (!enabled) { Stow(); return; }
        if (Program.EditorFlag || Program.ControlledVehicle is not KittenEva { IsDisposed: false, IsControllable: true, Parent: Celestial } kitten)
            return;
        if (Owner == kitten) return;
        Stow();
        Owner = kitten;
        Resize(Channel, 1);
        Crossings = LastEntry = 0;
        LastTraveller = null;
        LastEntrySpeed = LastExitSpeed = 0;
    }

    internal static void Stow()
    {
        Projector.Unbind();
        Owner = null;
        _startYellow = false;
        Sight.Reset();
        SurfacePick.Reset();
    }

    internal static void Clear()
    {
        if (Program.ControlledVehicle is not KittenEva kitten) return;
        _startYellow = false;
        Sight.Reset();
        SurfacePick.Reset();
        if (Current is not { } pair) return;
        if (pair.PinkOwner == kitten.Id) { pair.Pink = null; pair.PinkOwner = null; }
        if (pair.YellowOwner == kitten.Id) { pair.Yellow = null; pair.YellowOwner = null; }
        if (pair.Pink == null && pair.Yellow == null)
        {
            Pairs.Remove(Channel);
            if (Pairs.Count == 0) Trips.Clear();
        }
        else if (pair.Pink == null || pair.Yellow == null) pair.NextPink = pair.Pink == null;
        GateViews.ResetCount();
    }

    internal static void ChangeWorld()
    {
        Stow();
        Pairs.Clear();
        Sizes.Clear();
        Selections.Clear();
        Trips.Clear();
        Links.Clear();
        Ends.Clear();
        GateViews.ReleaseViews();
    }

    internal static bool Separated(Gate gate, Celestial body)
    {
        var other = (NextPink ? Current?.Yellow : Current?.Pink)?.Resolve();
        return other == null || other.Value.Body != body || Placement.Separated(gate, other.Value.Gate);
    }

    internal static bool Fire(Gate gate) => Body is { } body && Fire(new Mount(body, gate));

    internal static bool Fire(Mount mount)
    {
        if (Owner == null || Owner != Program.ControlledVehicle || mount.Resolve() is not { } placed ||
            !Separated(placed.Gate, placed.Body)) return false;
        var gate = placed.Gate;
        var pair = Current ?? (Pairs[Channel] = new(Channel) { NextPink = !_startYellow });
        if (pair.NextPink) { pair.Pink = mount; pair.PinkOwner = Owner.Id; }
        else { pair.Yellow = mount; pair.YellowOwner = Owner.Id; }
        Sight.Shot(gate, pair.NextPink);
        pair.NextPink = !pair.NextPink;
        return true;
    }

    // Between worker result application and dispatch of the next physics step.
    private static void Settled()
    {
        try
        {
            if (Owner is { } owner && (owner.IsDisposed || Program.ControlledVehicle != owner || Program.EditorFlag ||
                owner.System != Universe.CurrentSystem || !owner.IsControllable)) Stow();
            if (Pairs.Count == 0 || Program.EditorFlag || Universe.CurrentSystem is not { } system) return;
            foreach (var pair in Pairs.Values)
            {
                pair.Pink?.Advance();
                pair.Yellow?.Advance();
            }
            foreach (var item in system.All.AsSpan())
            {
                if (item is not Vehicle { IsDisposed: false } actor) continue;
                if (!actor.HasPhysicsBubble || actor.Situation.IsOnRails())
                {
                    Trips.Remove(actor);
                    continue;
                }
                Links.Clear();
                Ends.Clear();
                foreach (var pair in Pairs.Values)
                {
                    if (pair.Pink?.Physics is not { } a || pair.Yellow?.Physics is not { } b ||
                        a.Host == actor || b.Host == actor || (a.Body != actor.Parent && b.Body != actor.Parent)) continue;
                    Links.Add(new(a.Gate, b.Gate, pair.Pink.Previous?.Gate, pair.Yellow.Previous?.Gate,
                        a.Body == actor.Parent, b.Body == actor.Parent));
                    Ends.Add((a, b));
                }
                if (Links.Count == 0) { Trips.Remove(actor); continue; }
                var travel = Trips.GetValue(actor, static _ => new Traversal());
                int entry = travel.Step(actor, CollectionsMarshal.AsSpan(Links), CollectionsMarshal.AsSpan(Ends));
                if (entry == 0) continue;
                LastTraveller = actor.Id;
                LastEntrySpeed = travel.RelativeIn;
                LastExitSpeed = travel.RelativeOut;
                LastEntry = entry;
                Crossings++;
            }
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Frame()
    {
        try
        {
            if (Owner != null && Owner != Program.ControlledVehicle) Stow();
            Sight.Input();
            GateViews.Update();
            if (Owner != null) Projector.Update(Owner, Sight.Target(Owner), NextPink);
        }
        catch (Exception e) { Fail(e); }
    }

    [StarMapAfterGui]
    public void Draw(double dt)
    {
        if (Program.MainViewport.Mode == CameraMode.Map) return;
        try
        {
            GateViews.Draw();
            if (Owner != null) Sight.Draw();
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Fail(Exception e)
    {
        if (Fault == null) Console.WriteLine($"[foldpaw] {e}");
        Fault = e.Message;
        Stow();
    }

    [StarMapUnload]
    public void Unload()
    {
        ChangeWorld();
        Projector.Dispose();
        GateViews.Clear();
        SurfacePick.Dispose();
        Hooks.UnpatchAll(Hooks.Id);
    }
}
