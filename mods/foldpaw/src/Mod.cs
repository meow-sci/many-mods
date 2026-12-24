using HarmonyLib;
using KSA;
using StarMap.API;

namespace Foldpaw;

[StarMapMod]
public sealed class Mod
{
    private static readonly Harmony Hooks = new("meow-sci.foldpaw");
    private static readonly Traversal Travel = new();
    internal static KittenEva? Owner { get; private set; }
    internal static Celestial? Body { get; private set; }
    internal static Gate? Pink { get; private set; }
    internal static Gate? Yellow { get; private set; }
    internal static bool NextPink { get; private set; } = true;
    internal static int Crossings { get; private set; }
    internal static int LastEntry { get; private set; }
    internal static double LastExitSpeed { get; private set; }
    internal static double LastEntrySpeed { get; private set; }
    internal static string? Fault { get; private set; }

    [StarMapAllModsLoaded]
    public void Load()
    {
        try
        {
            GateViews.Apply(Hooks);
            Hooks.Patch(AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose)),
                prefix: new HarmonyMethod(typeof(Projector), nameof(Projector.Dispose)));
            Hooks.Patch(AccessTools.Method(typeof(Program), "OnFrameViewports"),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Frame)));
            Hooks.Patch(AccessTools.Method(typeof(Universe), nameof(Universe.ApplyVehicleSolvers)),
                postfix: new HarmonyMethod(typeof(Mod), nameof(Settled)));
            Hooks.Patch(AccessTools.Method(typeof(Universe), nameof(Universe.DeserializeSave), [typeof(UniverseData)]),
                prefix: new HarmonyMethod(typeof(Mod), nameof(Stow)));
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
        if (Program.EditorFlag || Program.ControlledVehicle is not KittenEva { IsDisposed: false, IsControllable: true, Parent: Celestial body } kitten)
            return;
        if (Owner == kitten && Body == body) return;
        Stow();
        Body = body;
        Owner = kitten;
        Crossings = LastEntry = 0;
        LastEntrySpeed = LastExitSpeed = 0;
    }

    internal static void Stow()
    {
        Projector.Unbind();
        Owner = null;
        Body = null;
        Clear();
    }

    internal static void Clear()
    {
        Sight.Reset();
        Pink = Yellow = null;
        NextPink = true;
        Travel.Reset();
        GateViews.ResetCount();
    }

    internal static bool Fire(Gate gate)
    {
        if (Owner == null || !Placement.Separated(gate, NextPink ? Yellow : Pink)) return false;
        if (NextPink) Pink = gate;
        else Yellow = gate;
        Sight.Shot(gate, NextPink);
        NextPink = !NextPink;
        Travel.Reset();
        return true;
    }

    // Between worker result application and dispatch of the next physics step.
    private static void Settled()
    {
        if (Owner is not { } kitten) return;
        try
        {
            if (kitten.IsDisposed || Program.ControlledVehicle != kitten || Program.EditorFlag ||
                kitten.Parent != Body || kitten.System != Universe.CurrentSystem || !kitten.IsControllable)
            {
                Stow();
                return;
            }
            if (Pink is not { } a || Yellow is not { } b) return;
            kitten.GetPhysicsStates().GetStatesCcf(out _, out var velocity, out _);
            int entry = Travel.Step(kitten, a, b);
            if (entry == 0) return;
            LastEntrySpeed = velocity.Length();
            kitten.GetPhysicsStates().GetStatesCcf(out _, out velocity, out _);
            LastExitSpeed = velocity.Length();
            LastEntry = entry;
            Crossings++;
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Frame()
    {
        try
        {
            Sight.Input();
            GateViews.Update(Body, Pink, Yellow);
            if (Owner != null) Projector.Update(Owner, Sight.Target(Owner), NextPink);
        }
        catch (Exception e) { Fail(e); }
    }

    [StarMapAfterGui]
    public void Draw(double dt)
    {
        if (Owner == null || Program.MainViewport.Mode == CameraMode.Map) return;
        try
        {
            GateViews.Draw();
            Sight.Draw();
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
        Stow();
        Projector.Dispose();
        GateViews.Clear();
        Hooks.UnpatchAll(Hooks.Id);
    }
}
