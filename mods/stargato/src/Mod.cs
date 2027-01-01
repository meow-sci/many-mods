using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HarmonyLib;
using KSA;
using MeowSci.KsaAbstractions;
using StarMap.API;
using StarMap.API.Services;

namespace Stargato;

internal sealed class PortalPair(int channel)
{
    internal readonly int Channel = channel;
    internal string? SolidOwner, DashedOwner;
    internal Mount? Solid, Dashed;
    internal bool NextSolid = true;
    internal Mount? LastShot;
}

internal readonly record struct ClosingGate(Mount Mount, Mount? Exit, int Channel, bool Solid)
{
    internal float Scale => Mount.Scale;
}

[StarMapMod]
public sealed class Mod(IModMenuService menu)
{
    private IDisposable? _menuItem;
    internal static readonly List<ClosingGate> Closing = [];
    private static readonly Harmony Hooks = new("meow-sci.stargato");
    private static readonly ConditionalWeakTable<Vehicle, Traversal> Trips = new();
    private static readonly List<Link> Links = [];
    private static readonly List<(Surface Solid, Surface Dashed)> Ends = [];
    internal static readonly Dictionary<int, PortalPair> Pairs = [];
    internal static readonly Dictionary<string, int> Selections = new(StringComparer.Ordinal);
    internal static readonly Dictionary<int, float> Sizes = [];
    internal static int Channel => Program.ControlledVehicle is KittenEva k ? Selections.GetValueOrDefault(k.Id) : 0;
    internal static float SizeFor(int id) => Sizes.GetValueOrDefault(id, 1f);

    internal static void Tune(int channel)
    {
        if (Owner == null || Owner != Program.ControlledVehicle || Channel == channel ||
            (uint)channel >= ChannelColors.Palette.Length) return;
        if (channel == 0) Selections.Remove(Owner.Id);
        else Selections[Owner.Id] = channel;
        _startDashed = false;
        Sight.Reset();
        SurfacePick.Reset();
    }

    internal static void SetDefaultSize(int id, float scale)
    {
        scale = float.IsFinite(scale) ? Math.Clamp(scale, .5f, 5f) : 1;
        if (scale == 1) Sizes.Remove(id);
        else Sizes[id] = scale;
    }

    internal static void ApplySize()
    {
        if (Current is not { } pair) return;
        float scale = SizeFor(Channel);
        if (pair.Solid is { } a) a.Local = a.Local.Resize(scale);
        if (pair.Dashed is { } b) b.Local = b.Local.Resize(scale);
    }
    // Owner is only the live hand binding. EVADoor reuses the roster ID on later EVAs.
    internal static KittenEva? Owner { get; private set; }
    internal static Celestial? Body => (Program.ControlledVehicle as KittenEva)?.Parent as Celestial;
    internal static PortalPair? Current => Program.ControlledVehicle is KittenEva ? Pairs.GetValueOrDefault(Channel) : null;
    internal static Gate? Solid => Current?.Solid?.Resolve()?.Gate;
    internal static Gate? Dashed => Current?.Dashed?.Resolve()?.Gate;
    private static bool _startDashed;
    internal static bool NextSolid => Current?.NextSolid ?? !_startDashed;
    internal static void Swap()
    {
        if (Current is { } pair) pair.NextSolid = !pair.NextSolid;
        else _startDashed = !_startDashed;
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
            Performance.Rows.Register();
            Options.Load();
            HotkeyGuard.Patch(Hooks);
            Adjust.Install(Hooks);
            GateViews.Apply(Hooks);
            SurfacePick.Install(Hooks);
            Hooks.Patch(AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose)),
                prefix: new HarmonyMethod(typeof(Projector), nameof(Projector.Dispose)));
            Hooks.Patch(AccessTools.Method(typeof(Program), "OnFrameViewports"),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Frame)));
            Hooks.Patch(AccessTools.Method(typeof(Universe), nameof(Universe.ApplyVehicleSolvers)),
                postfix: new HarmonyMethod(typeof(Mod), nameof(Settled)));
            PortalSaves.Install(Hooks);
            _menuItem = menu.AddModMenuItem("Stargato", Options.Toggle);
        }
        catch (Exception e)
        {
            Hooks.UnpatchAll(Hooks.Id);
            Fail(e);
        }
    }

    private static KittenEva? EligibleKitten => !Program.EditorFlag &&
        Program.ControlledVehicle is KittenEva { IsDisposed: false, IsControllable: true, Parent: Celestial } kitten
            ? kitten : null;

    internal static bool CanEquip => EligibleKitten != null && Program.MainViewport.Mode != CameraMode.Map && !Program.IsModalOpen();
    internal static bool Enabled => Owner != null;
    internal static void ToggleEquip() => Equip(!Enabled);

    internal static void Equip(bool enabled)
    {
        if (!enabled)
        {
            if (Owner != null) PortalAudio.Power(false);
            Stow();
            return;
        }
        if (EligibleKitten is not { } kitten) return;
        if (Owner == kitten) return;
        Stow();
        Owner = kitten;
        PortalAudio.Power(true);
        Crossings = LastEntry = 0;
        LastTraveller = null;
        LastEntrySpeed = LastExitSpeed = 0;
    }

    internal static void Stow()
    {
        Projector.Unbind();
        Owner = null;
        _startDashed = false;
        Sight.Reset();
        SurfacePick.Reset();
    }

    private static void Retire(PortalPair pair, bool solid)
    {
        if ((solid ? pair.Solid : pair.Dashed) is not { } gate) return;
        gate.Animate(closing: true);
        Closing.Add(new(gate, solid ? pair.Dashed : pair.Solid, pair.Channel, solid));
    }

    internal static void Clear()
    {
        if (Program.ControlledVehicle is not KittenEva kitten) return;
        _startDashed = false;
        Sight.Reset();
        SurfacePick.Reset();
        if (Current is not { } pair) return;
        if (pair.SolidOwner == kitten.Id) Retire(pair, true);
        if (pair.DashedOwner == kitten.Id) Retire(pair, false);
        if (pair.SolidOwner == kitten.Id) { pair.Solid = null; pair.SolidOwner = null; }
        if (pair.DashedOwner == kitten.Id) { pair.Dashed = null; pair.DashedOwner = null; }
        if (pair.LastShot != pair.Solid && pair.LastShot != pair.Dashed) pair.LastShot = null;
        if (pair.Solid == null && pair.Dashed == null)
        {
            Pairs.Remove(Channel);
            if (Pairs.Count == 0) Trips.Clear();
        }
        else if (pair.Solid == null || pair.Dashed == null) pair.NextSolid = pair.Solid == null;
        GateViews.ResetCount();
    }

    internal static void ChangeWorld()
    {
        Stow();
        PortalAudio.Reset();
        Pairs.Clear();
        Closing.Clear();
        Sizes.Clear();
        Selections.Clear();
        Trips.Clear();
        Links.Clear();
        Ends.Clear();
        GateViews.ReleaseViews();
    }

    internal static bool Separated(Gate gate, Celestial body)
    {
        var other = (NextSolid ? Current?.Dashed : Current?.Solid)?.Resolve();
        return other == null || other.Value.Body != body || Placement.Separated(gate, other.Value.Gate);
    }

    internal static bool Fire(Gate gate) => Body is { } body && Fire(new Mount(body, gate.Resize(SizeFor(Channel))));

    internal static bool Fire(Mount mount)
    {
        if (Owner == null || Owner != Program.ControlledVehicle || mount.Resolve() is not { } placed ||
            !Separated(placed.Gate, placed.Body)) return false;
        var gate = placed.Gate;
        var pair = Current ?? (Pairs[Channel] = new(Channel) { NextSolid = !_startDashed });
        Retire(pair, pair.NextSolid);
        mount.Animate(closing: false);
        pair.LastShot = mount;
        if (pair.NextSolid) { pair.Solid = mount; pair.SolidOwner = Owner.Id; }
        else { pair.Dashed = mount; pair.DashedOwner = Owner.Id; }
        Sight.Shot(gate, pair.NextSolid);
        PortalAudio.Open(pair.NextSolid);
        pair.NextSolid = !pair.NextSolid;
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
            using var zone = Performance.Measure(Performance.Cpu.Traversal);
            foreach (var pair in Pairs.Values)
            {
                pair.Solid?.Advance();
                pair.Dashed?.Advance();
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
                    if (pair.Solid?.Physics is not { } a || pair.Dashed?.Physics is not { } b ||
                        a.Host == actor || b.Host == actor || (a.Body != actor.Parent && b.Body != actor.Parent)) continue;
                    Links.Add(new(a.Gate, b.Gate, pair.Solid.Previous?.Gate, pair.Dashed.Previous?.Gate,
                        a.Body == actor.Parent, b.Body == actor.Parent));
                    Ends.Add((a, b));
                }
                // Keep a sample while aiming the second end so a falling
                // shooter can cross on the first physics step after firing.
                if (Links.Count == 0 && actor != Owner) { Trips.Remove(actor); continue; }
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
            using (Performance.Measure(Performance.Cpu.Input)) Sight.Input();
            using (Performance.Measure(Performance.Cpu.Views))
            {
                long now = Stopwatch.GetTimestamp();
                foreach (var pair in Pairs.Values)
                {
                    pair.Solid?.Tick(now);
                    pair.Dashed?.Tick(now);
                }
                for (int i = Closing.Count - 1; i >= 0; i--)
                    if (Closing[i].Mount.Tick(now)) Closing.RemoveAt(i);
                GateViews.Update();
            }
            if (Owner != null)
            {
                using var zone = Performance.Measure(Performance.Cpu.Projector);
                Projector.Update(Owner, Sight.Target(Owner), NextSolid);
            }
        }
        catch (Exception e) { Fail(e); }
    }

    [StarMapAfterGui]
    public void Draw(double dt)
    {
        try
        {
            Options.Draw();
            if (Program.MainViewport.Mode == CameraMode.Map) return;
            using var zone = Performance.Measure(Performance.Cpu.Hud);
            GateViews.Draw();
            if (Owner != null) Sight.Draw();
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Fail(Exception e)
    {
        if (Fault == null) Console.WriteLine($"[stargato] {e}");
        Fault = e.Message;
        Stow();
    }

    [StarMapUnload]
    public void Unload()
    {
        Performance.Rows.Unregister();
        _menuItem?.Dispose();
        _menuItem = null;
        HotkeyGuard.Unpatch(Hooks);
        ChangeWorld();
        Projector.Dispose();
        GateViews.Clear();
        SurfacePick.Dispose();
        Hooks.UnpatchAll(Hooks.Id);
    }
}
