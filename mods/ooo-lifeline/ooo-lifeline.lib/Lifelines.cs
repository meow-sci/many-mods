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
    public double3 Point => new Anchor(Ship, Rail).Point;
    public bool IsSpool => Anchor.IsSpool(Rail);
    public bool Valid => Rail == null ? Ship is KittenEva eva && Lifelines.Live(eva)
        : (IsSpool || Anchor.IsRail(Rail)) && new Anchor(Ship, Rail).Valid;
    public double3 Offset => (Point - Ship.CenterOfMassAsmb).Transform(Ship.Body2Cce);
}

public readonly record struct Anchor(Vehicle Ship, Part? Rail)
{
    public double3 Point => At(0);
    internal double3 At(float slide) => Rail == null ? Lifelines.Harness :
        Rail.PositionVehicleAsmbOffset(IsSpool(Rail) ? new double3(0,0,-.215) : new double3(0,slide,-.092));
    public static bool IsSpool(Part? part) => part?.Template.Id == "OutOfOptions_TetherSpool";
    internal doubleQuat Orientation => Rail == null ? Ship.Body2Cce * Lifelines.Backwards :
        Ship.Body2Cce * Rail.Asmb2VehicleAsmb;
    internal double3 Axis => double3.UnitY.Transform(Orientation);
    internal float Travel => Rail?.Template.Id switch
    {
        "OutOfOptions_TetherAnchor250" => .125f-.062f,
        "OutOfOptions_TetherAnchor500" => .25f-.062f,
        "OutOfOptions_TetherAnchor1000" => .5f-.062f,
        "OutOfOptions_TetherAnchor2000" => 1f-.062f,
        _ => 0
    };
    public double3 Delta(Source source) => source.Ship.GetPositionEcl() - Ship.GetPositionEcl() + source.Offset
        - (Point - Ship.CenterOfMassAsmb).Transform(Ship.Body2Cce);

    public bool Valid => Rail == null ? Ship is KittenEva eva && Lifelines.Live(eva) :
        !Ship.IsDisposed && Rail.Tree?.OwningVehicle == Ship &&
        Universe.CurrentSystem?.All.Get<Vehicle>(Ship.Hash) == Ship;

    public static bool IsRail(Part part) => part.Template.Id is
        "OutOfOptions_TetherAnchor250" or "OutOfOptions_TetherAnchor500" or
        "OutOfOptions_TetherAnchor1000" or "OutOfOptions_TetherAnchor2000";
}

internal sealed class Line(Source source, Anchor anchor, float length)
{
    internal readonly Source Source = source;
    internal readonly Anchor Anchor = anchor;
    internal float Length = length, Target = length;
    internal float Slide, FromSlide;
    internal float MaxPaid = Lifelines.MaxLength;
    internal float Extra;
    internal bool Waiting;
    internal void PayOut(float needed)
    {
        if (needed <= Length) return;
        MaxPaid = Math.Max(MaxPaid,needed);
        Length = Target = needed;
    }
    internal bool Uses(Vehicle ship) => Source.Ship == ship || Anchor.Ship == ship;
    private float lastDetour, allowance;
    internal float SolverLength => Length+allowance;

    // A contact appearing at the edge of the bar must not inject an entire
    // hull detour in one solve. Ease only new geometric error, never movement
    // away from the ship. A disappearing bend returns its allowance at once.
    internal void TakeUp(float routed, float direct, float dt)
    {
        float detour = Math.Max(0,routed-direct);
        float excess = Math.Min(routed-Length,allowance+detour-lastDetour);
        allowance = Math.Max(0,excess-1.5f*Math.Min(dt,.05f));
        lastDetour = detour;
    }
    internal double3 Begin => Source.Rail == null ? Source.Point : new Anchor(Source.Ship,Source.Rail).At(FromSlide);
    internal double3 Point => Anchor.At(Slide);
    internal double3 Delta => Source.Ship.GetPositionEcl()-Anchor.Ship.GetPositionEcl() +
        (Begin-Source.Ship.CenterOfMassAsmb).Transform(Source.Ship.Body2Cce) -
        (Point-Anchor.Ship.CenterOfMassAsmb).Transform(Anchor.Ship.Body2Cce);
    internal static float Reel(float current, float requested, float dt, float max = Lifelines.MaxLength) =>
        current + Math.Clamp(Math.Clamp(requested,.5f,max)-current,-1.5f*dt,5*dt);
    internal static float Glide(float position, float pull, float limit, float dt)
    {
        float target = Math.Clamp(position+pull,-limit,limit);
        return position + (target-position)*(1-MathF.Exp(-7*dt));
    }
    internal double3 Move(float dt)
    {
        if (!Latched || dt <= 0) return Delta;
        Length = Reel(Length,Target,Math.Min(dt,.1f),MaxPaid);
        var delta = Delta;
        // A loose clip stays put. A loaded one follows the outgoing tangent.
        var path = Cable.Route;
        float load = Math.Clamp(1+(Math.Max(path.Distance,(float)delta.Length())-Length)/.35f,0,1);
        if (load == 0) return delta;
        var pull = path.Count > 2 ? double3.Unpack(path.Points[1]) : delta;
        if (Anchor.Rail != null) Slide = Glide(Slide,(float)double3.Dot(pull,Anchor.Axis),Anchor.Travel,dt*load);
        if (Source.Rail == null || Source.IsSpool) return Delta;
        Anchor start = new(Source.Ship,Source.Rail);
        var back = path.Count > 2 ? double3.Unpack(path.Points[path.Count-2])-delta : -delta;
        FromSlide = Glide(FromSlide,(float)double3.Dot(back,start.Axis),start.Travel,dt*load);
        return Delta;
    }
    internal readonly Cable Cable = new();
    internal readonly Contacts Scene = new();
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
            foreach (var part in tree.Parts) if (Anchor.IsRail(part) || Anchor.IsSpool(part)) index.Parts.Add(part);
            index.Count = tree.Count;
            index.States = tree.States;
        }
        return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(index.Parts);
    }

    // The plate's normal (-Z in the hardware library) faces aft (-X on an EVA).
    internal static readonly doubleQuat Backwards = doubleQuat.CreateFromAxisAngle(double3.UnitY,Math.PI/2);
    internal static readonly double3 Plate = new(-.332,0,-.32);
    internal static readonly double3 Harness = Plate - double3.UnitX*(.072*.70);
    private static readonly Contacts SpoolSight = new();
    internal static readonly List<Rewind> Returns = [];
    internal static readonly List<Line> Lines = [];
    internal static readonly ProfilerRows Rows = new(["Lifeline.Step", "Lifeline.Search", "Lifeline.Sweeps", "Lifeline.Map", "Lifeline.Contacts", "Lifeline.Sight"], []);
    public static float Frequency = 4f, Damping = .24f;
    public static float Rigidity = .68f;
    public const int Capacity = 4;
    internal const int DefaultReach = 25, MinReach = 1, MaxLength = 50;
    private static int initialReach = DefaultReach;
    internal static int InitialReach
    {
        get => initialReach;
        set => initialReach = Math.Clamp(value,MinReach,MaxLength);
    }

    // One extra metre for the broad phase includes the EVA eye-to-harness offset.
    internal static double SearchRadius => InitialReach+1;
    internal static bool WithinReach(double distance) => distance <= InitialReach;

    internal static float SlackLimit(double distance) => (float)Math.Clamp(MaxLength-distance,0,5);

    internal static int Used(Source source)
    {
        int count = 0;
        foreach (var l in Lines) if (l.Source == source || (source.Ship is KittenEva && l.Anchor.Ship == source.Ship)) count++;
        return count;
    }
    public static bool Live(KittenEva eva) => !eva.IsDisposed && Universe.CurrentSystem?.All.Get<KittenEva>(eva.Hash) == eva;

    public static void Nearby(KittenEva eva, List<Anchor> result) => Nearby(new Source(eva), result);

    public static void Nearby(Source source, List<Anchor> result)
    {
        result.Clear();
        if (!source.Valid) return;
        using var zone = Rows.Cpu(1);
        bool spool = source.IsSpool;
        if (spool) SpoolSight.PrepareSight(source);
        foreach (var ship in source.Ship.NearbyVehicles)
        {
            if (ship == source.Ship || ship.IsDisposed) continue;
            if ((source.Ship.GetPositionEcl()-ship.GetPositionEcl()).Length() >
                SearchRadius+ship.BoundingSphereRadiusBody+source.Ship.BoundingSphereRadiusBody) continue;
            if (ship is KittenEva eva)
            {
                if (spool && Live(eva) && Used(new Source(eva)) < Capacity) Consider(new Anchor(eva,null));
                continue;
            }
            foreach (var part in Rails(ship))
                if (Anchor.IsRail(part)) Consider(new Anchor(ship,part));
        }
        if (spool) SpoolSight.Reset();

        void Consider(Anchor point)
        {
            if (WithinReach(point.Delta(source).Length()) && (!spool || SpoolSight.Visible(point))) result.Add(point);
        }
    }

    internal static bool Connected(Source source, Anchor anchor)
    {
        foreach (var line in Lines)
            if ((line.Source == source && line.Anchor == anchor) ||
                (line.Source.Ship == anchor.Ship && line.Anchor.Ship == source.Ship &&
                 line.Source.Rail == anchor.Rail && line.Anchor.Rail == source.Rail)) return true;
        return false;
    }

    public static bool Throw(Source source, Anchor anchor, float extra, bool add = true)
    {
        if (!source.Valid || source.Ship == anchor.Ship || !anchor.Valid || !float.IsFinite(extra)) return false;
        bool spool = source.IsSpool;
        if (anchor.Rail == null ? !spool || Used(new Source(anchor.Ship)) >= Capacity : !Anchor.IsRail(anchor.Rail))
            return false;
        double distance = anchor.Delta(source).Length();
        if (!WithinReach(distance)) return false;
        if (source.Rail == null && !add) Release(source.Ship);
        else if (Connected(source,anchor) || (source.Rail == null && Used(source) >= Capacity)) return false;
        if (spool)
        {
            // Check once more on release. After acceptance a moving target owns
            // the reservation, even if the suit or ship leaves sight or reach.
            SpoolSight.PrepareSight(source);
            bool visible = SpoolSight.Visible(anchor);
            SpoolSight.Reset();
            if (!visible) return false;
            for (int i = Lines.Count-1; i >= 0; --i)
                if (Lines[i].Source == source) Unclip(i);
        }
        var line = new Line(source,anchor,(float)distance) { Extra = Math.Clamp(extra,0,5) };
        line.Waiting = spool && Returning(source);
        if (!line.Waiting) Launch(line,false);
        Lines.Add(line);
        return true;
    }

    private static bool Returning(Source source)
    {
        foreach (var reel in Returns) if (reel.Source == source) return true;
        return false;
    }

    private static void Launch(Line line, bool recast)
    {
        line.Waiting = false;
        var delta = float3.Pack(line.Delta);
        var scene = Contacts.Scene;
        scene.Gather(line.Source,line.Anchor,line.Point,Math.Max(InitialReach,delta.Length()));
        line.Cable.Route.Trace(scene,delta);
        scene.Reset();
        float needed = Math.Max(delta.Length(),line.Cable.Route.Distance);
        if (recast) line.MaxPaid = Math.Max(MaxLength,needed);
        line.Length = line.Target = Math.Clamp(needed+line.Extra,.5f,line.MaxPaid);
        Click("LedButtonDown");
    }

    internal static void Unclip(int i)
    {
        var line = Lines[i];
        if (line.Source.IsSpool && line.Progress > 0 && line.Source.Valid && line.Anchor.Valid)
            Returns.Add(new Rewind(line));
        Lines.RemoveAt(i);
    }

    public static void Release(Vehicle source, Part? rail = null)
    {
        for (int i = Lines.Count - 1; i >= 0; --i)
            if ((Lines[i].Source.Ship == source || (source is KittenEva && Lines[i].Anchor.Ship == source)) &&
                (rail == null || Lines[i].Anchor.Rail == rail)) Unclip(i);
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
        private static readonly Cable.Batch Batch = new();

        static void Prefix(SimStep simStep)
        {
            HullIndex.Stamp++;
            if (Lines.Count == 0 && Tension.Count == 0 && Returns.Count == 0) return;
            using var zone = Rows.Cpu(0);
            Tension.Reset();
            try
            {
                float dt = (float)Math.Clamp(simStep.DeltaTime, 0, 1);
                for (int i = Returns.Count-1; i >= 0; --i)
                    if (!Returns[i].Source.Valid || Returns[i].Advance(dt)) Returns.RemoveAt(i);
                for (int i = Lines.Count - 1; i >= 0; --i)
                {
                    var line = Lines[i];
                    if (!line.Source.Valid || !line.Anchor.Valid)
                    {
                        Lines.RemoveAt(i);
                        continue;
                    }
                    if (line.Waiting)
                    {
                        if (Returning(line.Source)) continue;
                        Launch(line,true);
                        continue;
                    }
                    float oldSlide = line.Slide;
                    var delta = float3.Pack(line.Move(dt));
                    float distance = delta.Length();
                    if (!float.IsFinite(distance) || distance > Math.Max(100,line.MaxPaid+50))
                    {
                        // A teleport across the system must never yank a stale body.
                        Lines.RemoveAt(i);
                        continue;
                    }
                    if (!line.Latched)
                    {
                        line.Progress = Math.Min(1, line.Progress + dt / (.38f + .025f * line.Length));
                        if (line.Latched)
                        {
                            if (line.Source.IsSpool) line.PayOut(distance);
                            Click("LedButtonDown", .9f);
                        }
                    }
                    if (!line.Latched) line.Cable.Step(delta,line.Length,dt);
                    else
                    {
                        using var contact = Rows.Cpu(4);
                        var scene = line.Scene;
                        double3 glide = dt > 0 && oldSlide != line.Slide
                            ? line.Anchor.Axis*((line.Slide-oldSlide)/dt) : default;
                        scene.Gather(line.Source,line.Anchor,line.Point,Math.Max(line.Length,distance),glide);
                        Batch.Add(line.Cable,delta,line.Length,dt,scene,Rigidity);
                        line.TakeUp(line.Cable.Route.Distance,distance,dt);
                    }
                    if (line.Latched) Tension.Publish(line);
                }
                if (Batch.Pending)
                {
                    using var contact = Rows.Cpu(4);
                    Batch.Flush(Rigidity);
                }
                foreach (var line in Lines) line.Scene.Reset();
            }
            catch (Exception e)
            {
                Batch.Reset();
                Clear();
                Console.WriteLine($"Out of Lifeline released lines after dispatch failure: {e}");
            }
        }
    }

    internal static void Clear()
    {
        Lines.Clear();
        Returns.Clear();
        Contacts.Scene.Reset();
        Tension.Reset();
    }
}
