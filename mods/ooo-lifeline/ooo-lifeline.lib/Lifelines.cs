using System.Runtime.CompilerServices;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.GameProfiler;

[assembly: InternalsVisibleTo("MeowSci.OutOfLifeline")]
[assembly: InternalsVisibleTo("OutOfLifeline.HostChecks")]

namespace OutOfOptions.Lifeline;

public readonly record struct Source(Vehicle Ship, Part? Rail = null)
{
    public double3 Point => Rail == null ? Lifelines.Harness : new Anchor(Ship, Rail).Point;
    public bool Valid => Rail == null ? Ship is KittenEva eva && Lifelines.Live(eva)
        : Anchor.IsRail(Rail) && new Anchor(Ship, Rail).Valid;
    public double3 Offset => (Point - Ship.CenterOfMassAsmb).Transform(Ship.Body2Cce);
}

public readonly record struct Anchor(Vehicle Ship, Part Rail)
{
    public double3 Point => Rail.PositionVehicleAsmbOffset(new double3(0, 0, -.092));
    public double3 Delta(Source source) => source.Ship.GetPositionEcl() - Ship.GetPositionEcl() + source.Offset
        - (Point - Ship.CenterOfMassAsmb).Transform(Ship.Body2Cce);

    public bool Valid => !Ship.IsDisposed && Rail.Tree?.OwningVehicle == Ship &&
        Universe.CurrentSystem?.All.Get<Vehicle>(Ship.Hash) == Ship;

    public static bool IsRail(Part part) => part.Template.Id is
        "OutOfOptions_TetherAnchor250" or "OutOfOptions_TetherAnchor500" or
        "OutOfOptions_TetherAnchor1000" or "OutOfOptions_TetherAnchor2000";
}

internal sealed class Line(Source source, Anchor anchor, float length)
{
    internal readonly Source Source = source;
    internal readonly Anchor Anchor = anchor;
    internal readonly float Length = length;
    internal readonly Cable Cable = new();
    internal float Progress;
    internal bool Latched => Progress >= 1;
}

public static class Lifelines
{
    // Staging replaces States. A weak key keeps destroyed stations collectible.
    private sealed class RailIndex
    {
        internal ModuleStateList? States;
        internal int Count = -1;
        internal readonly List<Part> Parts = [];
    }
    private static readonly ConditionalWeakTable<PartTree, RailIndex> Cache = new();
    internal static ReadOnlySpan<Part> Rails(Vehicle ship)
    {
        var tree = ship.Parts;
        var index = Cache.GetValue(tree, static _ => new RailIndex());
        if (index.States != tree.States || index.Count != tree.Count)
        {
            index.Parts.Clear();
            foreach (var part in tree.Parts) if (Anchor.IsRail(part)) index.Parts.Add(part);
            index.Count = tree.Count;
            index.States = tree.States;
        }
        return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(index.Parts);
    }

    internal static readonly double3 Harness = new(-.17, 0, -.435);
    internal static readonly List<Line> Lines = [];
    internal static readonly ProfilerRows Rows = new(["Lifeline.Step", "Lifeline.Search", "Lifeline.Sweeps", "Lifeline.Map"], []);
    public static float Frequency = 4f, Damping = .24f;
    public static bool Dual;
    public static bool Live(KittenEva eva) => !eva.IsDisposed && Universe.CurrentSystem?.All.Get<KittenEva>(eva.Hash) == eva;

    public static void Nearby(KittenEva eva, List<Anchor> result) => Nearby(new Source(eva), result);

    public static void Nearby(Source source, List<Anchor> result)
    {
        result.Clear();
        if (!source.Valid) return;
        using var zone = Rows.Cpu(1);
        foreach (var ship in source.Ship.NearbyVehicles)
        {
            if (ship == source.Ship || ship is KittenEva || ship.IsDisposed) continue;
            foreach (var part in Rails(ship))
            {
                Anchor anchor = new(ship, part);
                if (anchor.Delta(source).Length() <= 10) result.Add(anchor);
            }
        }
    }

    public static bool Throw(Source source, Anchor anchor, float extra, bool add = false)
    {
        if (!source.Valid || source.Ship == anchor.Ship || !anchor.Valid || !Anchor.IsRail(anchor.Rail) || !float.IsFinite(extra)) return false;
        double distance = anchor.Delta(source).Length();
        if (!(distance <= 10)) return false;
        if (source.Rail != null)
        {
            // An anchor can form a hub. Reject duplicate edges in either direction.
            foreach (var line in Lines)
                if ((line.Source == source && line.Anchor == anchor) ||
                    (line.Source.Rail == anchor.Rail && line.Anchor.Rail == source.Rail)) return false;
        }
        else if (add && Dual)
        {
            int existing = 0;
            foreach (var line in Lines)
                if (line.Source == source && (++existing > 1 || line.Anchor == anchor || line.Anchor.Ship != anchor.Ship))
                    return false;
        }
        else Release(source.Ship);
        Lines.Add(new Line(source, anchor, Math.Max(.02f, (float)distance + Math.Clamp(extra, 0, 5))));
        Click("LedButtonDown");
        return true;
    }

    public static void Release(Vehicle source, Part? rail = null)
    {
        for (int i = Lines.Count - 1; i >= 0; --i)
            if (Lines[i].Source.Ship == source && (rail == null || Lines[i].Anchor.Rail == rail)) Lines.RemoveAt(i);
    }

    private static void Click(string id, float volume = .45f)
    {
        if (ModLibrary.TryGet<SoundBehavior>(id, out var cue) && cue != null)
            GameAudio.Play2DSound(cue, out _, volume);
    }

    // Dispatch is the last main-thread point before workers start. UI edits during
    // the step never touch the links being read by any physics bubble.
    [HarmonyPatch(typeof(Universe), nameof(Universe.ExecuteNextVehicleSolvers))]
    private static class Dispatch
    {
        static void Prefix(SimStep simStep)
        {
            if (Lines.Count == 0 && Tension.Count == 0) return;
            using var zone = Rows.Cpu(0);
            Tension.Reset();
            try
            {
                float dt = (float)Math.Clamp(simStep.DeltaTime, 0, 1);
                for (int i = Lines.Count - 1; i >= 0; --i)
                {
                    var line = Lines[i];
                    if (!line.Source.Valid || !line.Anchor.Valid)
                    {
                        Lines.RemoveAt(i);
                        continue;
                    }
                    var delta = float3.Pack(line.Anchor.Delta(line.Source));
                    if (!float.IsFinite(delta.Length()) || delta.Length() > 100)
                    {
                        // A teleport across the system must never yank a stale body.
                        Lines.RemoveAt(i);
                        continue;
                    }
                    if (!line.Latched)
                    {
                        line.Progress = Math.Min(1, line.Progress + dt / (.38f + .025f * line.Length));
                        line.Cable.Step(delta, line.Length, dt);
                        if (line.Latched) Click("LedButtonDown", .9f);
                    }
                    else line.Cable.Step(delta, line.Length, dt);
                    if (line.Latched) Tension.Publish(line);
                }
            }
            catch (Exception e)
            {
                Clear();
                Console.WriteLine($"Out of Lifeline released lines after dispatch failure: {e}");
            }
        }
    }

    internal static void Clear()
    {
        Lines.Clear();
        Tension.Reset();
    }
}
