using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HarmonyLib;
using KSA;
using StarMap.API;

namespace Foldpaw;

internal sealed class PortalPair(string ownerId, Celestial body)
{
    internal readonly string OwnerId = ownerId;
    internal readonly Celestial Body = body;
    internal Gate? Pink, Yellow;
    internal bool NextPink = true;
}

[StarMapMod]
public sealed class Mod
{
    private static readonly Harmony Hooks = new("meow-sci.foldpaw");
    private static readonly ConditionalWeakTable<Vehicle, Traversal> Trips = new();
    private static readonly List<Link> Links = [];
    internal static readonly Dictionary<string, PortalPair> Pairs = new(StringComparer.Ordinal);
    internal static readonly Dictionary<string, float> Sizes = new(StringComparer.Ordinal);
    internal static float SizeFor(string id) => Sizes.GetValueOrDefault(id, 1f);

    internal static void Resize(string id, float scale)
    {
        if (!float.IsFinite(scale) || scale == 1) Sizes.Remove(id);
        else Sizes[id] = Math.Clamp(scale, .5f, 4f);
    }
    // Owner is only the live hand binding. EVADoor reuses the roster ID on later EVAs.
    internal static KittenEva? Owner { get; private set; }
    internal static Celestial? Body => (Program.ControlledVehicle as KittenEva)?.Parent as Celestial;
    internal static PortalPair? Current => Program.ControlledVehicle is KittenEva k ? Pairs.GetValueOrDefault(k.Id) : null;
    internal static Gate? Pink => Current?.Pink;
    internal static Gate? Yellow => Current?.Yellow;
    internal static bool NextPink => Current?.NextPink ?? true;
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
        Crossings = LastEntry = 0;
        LastTraveller = null;
        LastEntrySpeed = LastExitSpeed = 0;
    }

    internal static void Stow()
    {
        Projector.Unbind();
        Owner = null;
        Sight.Reset();
        SurfacePick.Reset();
    }

    internal static void Clear()
    {
        if (Program.ControlledVehicle is not KittenEva kitten) return;
        Sight.Reset();
        SurfacePick.Reset();
        if (Pairs.Remove(kitten.Id) && Pairs.Count == 0) Trips.Clear();
        GateViews.ResetCount();
    }

    internal static void ChangeWorld()
    {
        Stow();
        Pairs.Clear();
        Sizes.Clear();
        Trips.Clear();
        GateViews.ReleaseViews();
    }

    internal static bool Fire(Gate gate)
    {
        if (Owner == null || Owner != Program.ControlledVehicle || Body is not { } body ||
            !Placement.Separated(gate, NextPink ? Yellow : Pink)) return false;
        var pair = Current ?? (Pairs[Owner.Id] = new(Owner.Id, body));
        if (pair.Body != body) return false;
        if (pair.NextPink) pair.Pink = gate;
        else pair.Yellow = gate;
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
            foreach (var item in system.All.AsSpan())
            {
                if (item is not Vehicle { IsDisposed: false } actor) continue;
                if (!actor.HasPhysicsBubble || actor.Situation.IsOnRails())
                {
                    Trips.Remove(actor);
                    continue;
                }
                Links.Clear();
                foreach (var pair in Pairs.Values)
                    if (pair.Body == actor.Parent && pair.Pink is { } a && pair.Yellow is { } b)
                        Links.Add(new(a, b));
                if (Links.Count == 0) { Trips.Remove(actor); continue; }
                var travel = Trips.GetValue(actor, static _ => new Traversal());
                actor.GetPhysicsStates().GetStatesCcf(out _, out var velocity, out _);
                int entry = travel.Step(actor, CollectionsMarshal.AsSpan(Links));
                if (entry == 0) continue;
                LastTraveller = actor.Id;
                LastEntrySpeed = velocity.Length();
                actor.GetPhysicsStates().GetStatesCcf(out _, out velocity, out _);
                LastExitSpeed = velocity.Length();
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
