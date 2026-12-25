using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>What the bubble's thread needs to carry a sled, with all that is docked to it.</summary>
/// <param name="PartBody">The sled part's origin from the craft's centre of mass, in the craft's body frame.</param>
/// <param name="Part2Body">The sled part's axes in the craft's body frame.</param>
internal sealed record HeldSled(DrumEnd End, SledPath Path, double3 PartBody, doubleQuat Part2Body);

/// <summary>A sled as the window and tests see it.</summary>
/// <param name="Name">As on its label, "2B": number and end.</param>
internal sealed record SledView(Part Part, string Name, DrumEnd End, Vehicle Craft, bool IsLocked, SledPose Pose, SledPlace? Target, double SecondsLeft, double LockErrorM, double LockErrorDeg)
{
    public int Number => Name[0] - '0';
}

/// <summary>
/// The docking sleds. One that stands is locked into the drum as a docked ship is, by the game's own joining of two craft: its weight and
/// its ship's thrusters act on the drum. To run along a spoke it is split off as a craft of its own, which the bubble's
/// thread puts where its path says, turning with the drum, and at its place it is locked again. One that meets something on its way stops
/// before it and stands there, held but not locked, until it is sent on.
/// </summary>
/// <remarks>
/// Known by its part, not its craft: when a ship docks to a running sled, the heavier of the two stays and the other becomes part of it.
/// </remarks>
internal static class SledControl
{
    /// <summary>The sled's connector on its underside.</summary>
    private const string Bed = "Bed";

    /// <summary>A sled without a path, as from a save made on its way, is on the track when it is this near to it, and goes on to the nearest place.</summary>
    private const double AdoptM = 3.0;

    private sealed class State
    {
        public required SledPath Path;
        public SledPlace? Target;
        public bool LockThere;
        public bool StopAsked;
        public double ErrorM, ErrorDeg;
        public string? Problem;
    }

    /// <summary>One docking end of a drum: its turntable, and what its sleds are asked to do.</summary>
    private sealed class Yard
    {
        /// <summary>The turntable's track, as the pose of a sled in its middle.</summary>
        public required SledPath Table;
        public readonly List<(Part Sled, SledPlace Goal)> Orders = [];
        public string? Problem;
    }

    private static readonly ConditionalWeakTable<Part, State> States = [];
    /// <summary>By <see cref="EndId"/>.</summary>
    private static readonly ConditionalWeakTable<Part, Yard?[]> Yards = [];

    /// <summary>Drums just launched that still wait for their sleds.</summary>
    private static readonly HashSet<Vehicle> Bare = [];
    private static readonly ConcurrentDictionary<Vehicle, HeldSled> Held = new();

    public static void Reset()
    {
        Bare.Clear();
        States.Clear();
        Yards.Clear();
        Held.Clear();
    }

    /// <summary>What a sled's part says it is called: its number and its end.</summary>
    public static string NameOf(Part sled) => Mod.Dims!.Sleds.NameOf(sled.Template.Id) ?? throw new ArgumentException($"{sled.Template.Id} is no sled");

    public static DrumEnd EndOf(Part sled) => DrumEnd.Of(Mod.Dims!, NameOf(sled)[^1] == 'B' ? EndId.B : EndId.A);

    /// <summary>Where the turntable's track lies, in the end's frame.</summary>
    public static double TableDeg(Part drum, DrumEnd end, double now)
        => Known(drum, end)?.Table.At(now).AngleDeg ?? Mod.Dims!.SpokePhaseDeg;

    /// <summary>What is still to be done, and what went wrong last.</summary>
    public static (IReadOnlyList<(Part Sled, SledPlace Goal)> Orders, string? Problem) Work(Vehicle drum, DrumEnd end)
        => DrumIndex.TryGet(drum, out DrumInfo info) && Known(info.Part, end) is { } yard ? ([.. yard.Orders], yard.Problem) : ([], null);

    /// <summary>
    /// Wants a sled at a place. The turntable turns as needed, one run after another; the orders are followed in turn, and a new one for the
    /// same sled takes the place of the old. When something is in the way, the sled stops and the order is dropped.
    /// </summary>
    public static void Order(Vehicle drum, Part sled, SledPlace goal)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info)) throw new ArgumentException($"{drum.Id} holds no drum");
        Yard yard = YardOf(info.Part, EndOf(sled), null);
        yard.Orders.RemoveAll(o => o.Sled == sled);
        yard.Orders.Add((sled, goal));
        yard.Problem = null;
    }

    /// <summary>Forgets what is still to be done, and a sled on its way stops as soon as it is on a spoke's track.</summary>
    public static void Cancel(Vehicle drum, DrumEnd end)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info) || Known(info.Part, end) is not { } yard) return;
        yard.Orders.Clear();
        yard.Problem = null;
        double now = Universe.GetElapsedSeconds();
        foreach (SledView sled in Views(drum, end))
            if (!sled.IsLocked && States.TryGetValue(sled.Part, out State? state) && now < state.Path.EndTime) state.StopAsked = true;
    }

    /// <summary>
    /// The places each sled can be sent to as things are: free, and nothing on the way. One that is moving is asked about from where it is going.
    /// </summary>
    public static IReadOnlyList<SledPlace> Reachable(Vehicle drum, SledView sled)
    {
        SledPose from = Standing(sled, sled.SecondsLeft > 0.0 && States.TryGetValue(sled.Part, out State? state) ? state.Path.End : sled.Pose);
        string[] promised = [.. Views(drum, sled.End).Where(s => s.Part != sled.Part && s is { SecondsLeft: > 0.0, Target: not null }).Select(s => s.Target!.Id),
            .. Work(drum, sled.End).Orders.Where(o => o.Sled != sled.Part).Select(o => o.Goal.Id)];
        return [.. SledWay.Reachable(Mod.Dims!.Sleds, Mod.Dims.TurntableRadiusM, from, InTheWay(drum, sled.End, sled.Part), promised)];
    }

    /// <summary>A sled's pose as the track has it: on the axis or on a spoke's line.</summary>
    private static SledPose Standing(SledView sled, SledPose pose)
    {
        SledSystem system = Mod.Dims!.Sleds;
        // Locked it stands exactly at its place.
        if (sled.IsLocked) pose = system.Nearest(pose).Place is { IsHub: false } place ? place.Pose : pose with { RadiusM = 0.0 };
        return new SledPose(pose.RadiusM < SledWay.AtHubM ? 0.0 : pose.RadiusM, system.NearestSpokeDeg(pose.AngleDeg));
    }

    /// <summary>Whatever a sled could run into on the end's face: the other sleds, and what stands or floats low there.</summary>
    private static List<Blocker> InTheWay(Vehicle drum, DrumEnd end, Part sled)
    {
        const double lowM = 2.0;
        DrumDims dims = Mod.Dims!;
        var found = new List<Blocker>();
        foreach (SledView other in Views(drum, end))
            if (other.Part != sled) found.Add(new Blocker($"Sled {other.Name}", other.Pose.RadiusM, other.Pose.AngleDeg, SledWay.HalfLengthM, IsSled: true));
        if (InsideSpawner.Worker(drum).Bubble is not { } bubble) return found;
        foreach (VehicleUpdateState member in ParkPatches.VehiclesOf(bubble))
        {
            Vehicle craft = member.ReadOnlyVehicle;
            if (craft == drum || craft.IsDisposed || SledOf(craft) != null) continue;
            Readout at = Readout.Of(craft, drum);
            double height = -end.Turn(at.Position).X - dims.SpokeOuterX, reach = craft.BoundingSphereRadiusBody;
            if (height > 0.0 && height - reach < lowM && at.Radius < dims.Sleds.OutermostM + 2.0 * SledWay.HalfLengthM + reach)
                found.Add(new Blocker(craft.Id, at.Radius, end.TurnDeg(at.AngleDeg), reach, IsSled: false));
        }
        return found;
    }

    /// <summary>Stops a sled that runs towards something, or that is asked to.</summary>
    private static void Watch(Vehicle drum, Yard yard, Vehicle craft, Part sled, State state, double now)
    {
        if (now >= state.Path.EndTime) return;
        double speed = state.Path.SpeedAt(now);
        if (Math.Abs(speed) < 0.05) return;
        SledPose at = state.Path.At(now);
        double ahead = Math.Min(StopsWithinM, Math.Abs(state.Path.End.RadiusM - at.RadiusM));
        Blocker? met = SledWay.InLane(at.AngleDeg, at.RadiusM, at.RadiusM + Math.Sign(speed) * ahead, InTheWay(drum, EndOf(sled), sled));
        if (met == null && !state.StopAsked) return;
        state.Path = state.Path.Brake(now);
        state.LockThere = state.StopAsked = false;
        state.Target = null;
        yard.Orders.Clear();
        if (met is { } blocker) yard.Problem = $"Sled {NameOf(sled)} stopped: {blocker.Name} is in the way";
        Hold(craft, sled, state);
    }

    /// <summary>A sled at its fastest needs 3 m to stop.</summary>
    private const double StopsWithinM = 4.0;

    private static Yard? Known(Part drum, DrumEnd end) => Yards.TryGetValue(drum, out Yard?[]? both) ? both[(int)end.Id] : null;

    private static Yard YardOf(Part drum, DrumEnd end, SledPose? onTable)
        => Yards.GetValue(drum, static _ => new Yard?[2])[(int)end.Id]
            ??= new Yard { Table = SledPath.Standing(new SledPose(0.0, onTable?.AngleDeg ?? Mod.Dims!.SpokePhaseDeg)) };

    // ---- main thread, at the simulation point ---------------------------------------------------------

    /// <summary>After <see cref="DrumIndex.Refresh"/>.</summary>
    public static void Frame()
    {
        foreach (Vehicle craft in Held.Keys)
            if (craft.IsDisposed || SledOf(craft) == null) Held.TryRemove(craft, out _);
        if (DrumIndex.IsEmpty || Mod.Dims?.Sleds is not { } system) return;
        EquipNew();
        double now = Universe.GetElapsedSeconds();
        foreach (Vehicle drum in new List<Vehicle>(DrumIndex.Vehicles))
        {
            if (drum.IsDisposed || InsideSpawner.Worker(drum).Bubble is not { } bubble || !DrumIndex.TryGet(drum, out DrumInfo info)) continue;
            foreach (VehicleUpdateState member in new List<VehicleUpdateState>(ParkPatches.VehiclesOf(bubble)))
            {
                Vehicle craft = member.ReadOnlyVehicle;
                if (craft == drum || craft.IsDisposed || SledOf(craft) is not { } sled) continue;
                if (!States.TryGetValue(sled, out State? state))
                {
                    SledPose found = PoseOf(drum, info, craft, sled, out double height);
                    (SledPlace near, _) = system.Nearest(found);
                    SledPose to = near.IsHub ? new SledPose(0.0, system.NearestSpokeDeg(found.AngleDeg)) : near.Pose;
                    if (Math.Abs(height - system.LiftM) > AdoptM || found.RadiusM > system.OutermostM + AdoptM) continue;
                    States.Add(sled, state = new State { Path = SledPath.Plan(found, to, now, system.SpeedMps, system.TurnDegPerSecond), Target = near, LockThere = true });
                    if (found.RadiusM < Mod.Dims.TurntableRadiusM)
                        YardOf(info.Part, EndOf(sled), found).Table = SledPath.Plan(found with { RadiusM = 0.0 }, to with { RadiusM = 0.0 }, now, system.SpeedMps, system.TurnDegPerSecond);
                }
                if (state is { LockThere: true, Target: { } target } && now >= state.Path.EndTime && state.Problem == null)
                {
                    state.Problem = Lock(drum, info, craft, sled, target, state);
                    if (state.Problem == null)
                    {
                        Held.TryRemove(craft, out _);
                        DrumIndex.Refresh();
                        break;
                    }
                    Console.WriteLine($"home2: sled {NameOf(sled)} at {target.Id}: {state.Problem}");
                }
                Watch(drum, YardOf(info.Part, EndOf(sled), null), craft, sled, state, now);
                Hold(craft, sled, state);
            }
            foreach (DrumEnd end in DrumEnd.Both(Mod.Dims)) Advance(drum, info, end, now);
        }
    }

    /// <summary>Starts the next run of an end's sleds when none is under way. The way is worked out anew before each: whatever was moved by hand is taken in.</summary>
    private static void Advance(Vehicle drum, DrumInfo info, DrumEnd end, double now)
    {
        SledSystem system = Mod.Dims!.Sleds;
        List<SledView> sleds = [.. Views(drum, end)];
        if (sleds.Count == 0) return;
        SledView? inHub = sleds.Find(s => s.Pose.RadiusM < Mod.Dims.TurntableRadiusM);
        Yard yard = YardOf(info.Part, end, inHub?.Pose);
        yard.Orders.RemoveAll(o => sleds.TrueForAll(s => s.Part != o.Sled));
        if (yard.Orders.Count == 0 || yard.Table.EndTime > now) return;
        foreach (SledView sled in sleds)
        {
            if (sled.IsLocked || !States.TryGetValue(sled.Part, out State? state)) continue;
            if (state.Problem != null) Fail($"a sled could not lock: {state.Problem}");
            if (state.LockThere || now < state.Path.EndTime) return;
        }

        (Part wanted, SledPlace goal) = yard.Orders[0];
        SledView runner = sleds.Find(s => s.Part == wanted)!;
        SledPose from = Standing(runner, runner.Pose);
        IReadOnlyList<SledPlace> runs = SledWay.Runs(system, from, goal);
        if (runs.Count == 0)
        {
            yard.Orders.RemoveAt(0);
            // Stopped just at its place it is still to lock.
            if (!runner.IsLocked) Send(drum, wanted, goal, goal.IsHub ? from : goal.Pose, true, now);
            return;
        }
        if (SledWay.InWay(system, Mod.Dims.TurntableRadiusM, from, goal, InTheWay(drum, end, wanted)) is { } blocker)
        {
            Fail($"Sled {runner.Name} stays: {blocker.Name} is in the way");
            return;
        }

        SledPlace next = runs[0];
        double table = yard.Table.At(now).AngleDeg;
        SledPath Turned(double to) => SledPath.Plan(new SledPose(0.0, table), new SledPose(0.0, to), now, system.SpeedMps, system.TurnDegPerSecond);
        if (next.IsHub)
        {
            // Onto the table: first its track is turned to the sled's spoke.
            yard.Table = Turned(Turntable.Aligned(table, from.AngleDeg));
            Send(drum, wanted, next, new SledPose(0.0, from.AngleDeg), true, yard.Table.EndTime);
        }
        else
        {
            // Off the table: it turns with the sled on it, as the sled's own path does.
            if (from.RadiusM == 0.0) yard.Table = Turned(table + SledPath.Turn(runner.Pose.AngleDeg, next.AngleDeg));
            Send(drum, wanted, next, next.Pose, true, now);
        }

        void Fail(string why)
        {
            yard.Orders.Clear();
            yard.Problem = why;
        }
    }

    /// <summary>Gives both ends of a new drum their sleds, as soon as it can hold them: one in the middle, and one waiting on each spoke but the first, which
    /// stays free for the one in the middle.</summary>
    public static void Equip(Vehicle drum) => Bare.Add(drum);

    private static void EquipNew()
    {
        foreach (Vehicle drum in new List<Vehicle>(Bare))
        {
            if (!drum.IsDisposed && (InsideSpawner.Worker(drum).Bubble == null || !DrumIndex.TryGet(drum, out _))) continue;
            Bare.Remove(drum);
            if (drum.IsDisposed) continue;
            foreach (DrumEnd end in DrumEnd.Both(Mod.Dims!))
                foreach (string place in (string[])["hub", "2-near", "3-near", "4-near"]) Add(drum, end, Mod.Dims!.Sleds.Place(place), lockIt: true);
        }
    }

    /// <summary>Makes a sled at a place of an end, held there and not yet locked. It gets the lowest number that is free there.</summary>
    public static Vehicle Add(Vehicle drum, DrumEnd end, SledPlace place, bool lockIt)
    {
        SledSystem system = Mod.Dims!.Sleds;
        if (!DrumIndex.TryGet(drum, out DrumInfo info)) throw new ArgumentException($"{drum.Id} holds no drum");
        SledView[] others = [.. Views(drum, end)];
        if (Array.Find(others, s => system.Nearest(s.Pose).Place == place) is { } there) throw new InvalidOperationException($"Sled {there.Name} stands at {place.Id}");
        string name = system.NamesAt(end).FirstOrDefault(n => Array.TrueForAll(others, s => s.Name != n)) ?? throw new InvalidOperationException($"End {end.Letter} has all its {system.PerEnd} sleds");
        // An empty table is turned to the new sled at once.
        if (place.IsHub) YardOf(info.Part, end, null).Table = SledPath.Standing(place.Pose);
        string file = Path.Combine(Mod.Folder, "Vehicles", $"{system.DesignId}-{name.ToLowerInvariant()}.xml");
        Vehicle craft = InsideSpawner.Spawn(drum, new SpawnItem($"sled-{name.ToLowerInvariant()}", $"Sled {name}", SpawnKind.Design, file, new Vec3(1, 0, 0)),
            new SpawnAnchor("sled", "Sled", end.Turn(new Vec3(-Mod.Dims.SpokeOuterX - 2.0, 0, 0)).X, place.RadiusM, end.TurnDeg(place.AngleDeg), Corotate: true), keepClear: false);
        Part sled = SledOf(craft) ?? throw new InvalidOperationException($"the sled's design holds no {system.PartId}");
        // A moment for the bubble's thread to put it there.
        var state = new State { Path = SledPath.Standing(place.Pose, Universe.GetElapsedSeconds() + 0.1), Target = place, LockThere = lockIt };
        States.Add(sled, state);
        Hold(craft, sled, state);
        return craft;
    }

    /// <summary>Sends a sled straight to a place, whatever is in between. A locked one is released first.</summary>
    /// <param name="to">The pose it has there: on the turntable that of the spoke it came from.</param>
    /// <param name="start">When it sets off.</param>
    private static void Send(Vehicle drum, Part sled, SledPlace place, SledPose to, bool lockThere, double start)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info)) throw new ArgumentException($"{drum.Id} holds no drum");
        SledSystem system = Mod.Dims!.Sleds;
        Vehicle craft = sled.Tree?.OwningVehicle ?? throw new InvalidOperationException("the sled is on no craft");
        double now = Universe.GetElapsedSeconds();
        States.TryGetValue(sled, out State? state);
        SledPose from = state?.Path.At(now) ?? PoseOf(drum, info, craft, sled, out _);
        if (craft == drum)
        {
            // Locked it stands exactly at its place; only its angle on the turntable is its own.
            SledPose near = system.Nearest(PoseOf(drum, info, craft, sled, out _)).Place.Pose;
            from = near.RadiusM > 0.0 ? near : near with { AngleDeg = system.NearestSpokeDeg(PoseOf(drum, info, craft, sled, out _).AngleDeg) };
        }
        if (craft == drum)
        {
            craft = Release(drum, sled);
            DrumIndex.Refresh();
        }
        if (state == null) States.Add(sled, state = new State { Path = SledPath.Standing(from) });
        state.Path = SledPath.Plan(from, to, start, system.SpeedMps, system.TurnDegPerSecond);
        state.Target = place;
        state.LockThere = lockThere;
        state.StopAsked = false;
        state.Problem = null;
        Hold(craft, sled, state);
    }

    public static IEnumerable<SledView> Views(Vehicle drum, DrumEnd end) => Views(drum).Where(s => s.End == end);

    /// <summary>The sleds of both ends.</summary>
    public static IEnumerable<SledView> Views(Vehicle drum)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info) || Mod.Dims?.Sleds is not { } system || InsideSpawner.Worker(drum).Bubble is not { } bubble) yield break;
        double now = Universe.GetElapsedSeconds();
        foreach (VehicleUpdateState member in new List<VehicleUpdateState>(ParkPatches.VehiclesOf(bubble)))
        {
            Vehicle craft = member.ReadOnlyVehicle;
            if (craft.IsDisposed) continue;
            foreach (Part part in craft.Parts.Parts.ToArray())
            {
                if (system.NameOf(part.Template.Id) is not { } name) continue;
                States.TryGetValue(part, out State? state);
                yield return new SledView(part, name, EndOf(part), craft, craft == drum, PoseOf(drum, info, craft, part, out _), state?.Target,
                    craft == drum || state == null ? 0.0 : Math.Max(state.Path.EndTime - now, 0.0), state?.ErrorM ?? 0.0, state?.ErrorDeg ?? 0.0);
            }
        }
    }

    public static Part? SledOf(Vehicle craft)
    {
        if (Mod.Dims?.Sleds is not { } system) return null;
        foreach (Part part in craft.Parts.Parts)
            if (system.NameOf(part.Template.Id) != null) return part;
        return null;
    }

    private static void Hold(Vehicle craft, Part sled, State state)
        => Held[craft] = new HeldSled(EndOf(sled), state.Path, sled.PositionVehicleAsmb - craft.CenterOfMassAsmb, sled.Asmb2VehicleAsmb);

    /// <summary>Joins the sled's craft to the drum. Null when it is done, else why not.</summary>
    private static string? Lock(Vehicle drum, DrumInfo info, Vehicle craft, Part sled, SledPlace place, State state)
    {
        Part.Connector drumSide = info.Part.GetConnectorInstance(place.ConnectorAt(state.Path.End.AngleDeg, EndOf(sled))), own = sled.GetConnectorInstance(Bed);
        if (drumSide.Connection != null) return "the place is taken";
        (state.ErrorM, state.ErrorDeg) = LockError(drum, craft, drumSide, own);

        OffRails(drum);
        OffRails(craft);
        // The two speeds are averaged by mass: the craft's is first made exactly that of the turning drum at its place.
        KinematicStates d = drum.GetPhysicsStatesMutable().Kinematic;
        PhysicsStates mine = craft.GetPhysicsStatesMutable();
        double3 centre = drumSide.PositionVehicleAsmb + (craft.CenterOfMassAsmb - own.PositionVehicleAsmb).Transform(Snap(drumSide, own)) - drum.CenterOfMassAsmb;
        mine.Kinematic.VelocityPhys = d.VelocityPhys + double3.Cross(d.AngularVelocityPhys, centre.Transform(d.Body2Phys));
        mine.Kinematic.AngularVelocityPhys = d.AngularVelocityPhys;

        RememberRoot(craft, sled);
        Camera camera = Program.GetMainCamera();
        bool followed = camera.Following == craft, controlled = Program.ControlledVehicle == craft;
        if (!drum.MergeFrom(drumSide, craft, own, out PoseChange change)) return "the game did not join them";
        if (followed)
        {
            camera.SetFollow(drum, tidalLocking: true, changeControl: false);
            Program.GetOrbitController().SetPoseChange(in change);
        }
        if (controlled) Program.ControlledVehicle = drum;
        return null;
    }

    private static Vehicle Release(Vehicle drum, Part sled)
    {
        Part.Connector own = sled.GetConnectorInstance(Bed);
        if (own.Connection == null) throw new InvalidOperationException("the sled is not locked");
        return drum.Split(own, 0.0, out _, DrumSpawner.UniqueId(drum.System, $"{Mod.Dims!.Sleds.DesignId}-{NameOf(sled).ToLowerInvariant()}"))
               ?? throw new InvalidOperationException("the game did not split the sled off");
    }

    /// <summary>
    /// A ship heavier than the sled is the craft the sled is part of, and joining the drum turns its parts' tree over to hang from the sled.
    /// The game's own note for undocking says what its root was, so that it leaves as it came.
    /// </summary>
    private static void RememberRoot(Vehicle craft, Part sled)
    {
        Part root = craft.Parts.Root;
        if (root == sled || root.TreeChildren.Contains(sled)) return;
        foreach (Part part in craft.Parts.Parts)
            foreach (DockingPort port in part.Modules.Get<DockingPort>())
                if (port is { Docked: true, PreDock: null, DockedToPart: { } other } && IsOnSled(other, sled) && !IsOnSled(part, sled))
                    port.PreDock = new DockingPort.PreDockRecord { RootPart = root, RootPositionParentAsmb = root.PositionParentAsmb, RootAsmb2ParentAsmb = root.Asmb2ParentAsmb };

        static bool IsOnSled(Part part, Part sled)
        {
            foreach (Part.Connector connector in part.Connectors)
                if (connector.Connection?.OtherPart(part) == sled) return true;
            return false;
        }
    }

    private static void OffRails(Vehicle craft)
    {
        if (craft.Situation.IsOnRails())
            craft.GetPhysicsStatesMutable().UpdateFromAnalytic(craft.Orbit, in craft.Orbit.StateVectors, craft.Body2Cce, craft.BodyRates, Situation.Maneuvering);
    }

    /// <summary>How the game turns a craft when it joins it to another at two connectors (<c>Part.Connector.ConnectAndMerge</c>).</summary>
    private static doubleQuat Snap(Part.Connector host, Part.Connector own)
        => own.Asmb2VehicleAsmb.Inverse().Concatenate(doubleQuat.CreateFromAxisAngle(double3.UnitZ, Math.PI)).Concatenate(host.Asmb2VehicleAsmb);

    /// <summary>How far the join will move the sled.</summary>
    private static (double Metres, double Degrees) LockError(Vehicle drum, Vehicle craft, Part.Connector host, Part.Connector own)
    {
        doubleQuat toDrum = doubleQuat.Concatenate(craft.Body2Cce, drum.Body2Cce.Inverse());
        double3 at = (craft.GetPositionCce() - drum.GetPositionCce()).Transform(drum.Body2Cce.Inverse()) + (own.PositionVehicleAsmb - craft.CenterOfMassAsmb).Transform(toDrum);
        doubleQuat off = doubleQuat.Concatenate(toDrum, Snap(host, own).Inverse());
        return ((at - (host.PositionVehicleAsmb - drum.CenterOfMassAsmb)).Length(), 2.0 * Math.Acos(Math.Min(Math.Abs(off.W), 1.0)) * 180.0 / Math.PI);
    }

    /// <summary>In the frame of its end.</summary>
    /// <param name="height">Of the sled's origin over the end's face.</param>
    private static SledPose PoseOf(Vehicle drum, DrumInfo info, Vehicle craft, Part sled, out double height)
    {
        double3 inDrum;
        doubleQuat toDrum = info.ToBody(EndOf(sled)).Inverse();
        doubleQuat sled2Drum;
        if (craft == drum)
        {
            inDrum = (sled.PositionVehicleAsmb - info.Part.PositionVehicleAsmb).Transform(toDrum);
            sled2Drum = doubleQuat.Concatenate(sled.Asmb2VehicleAsmb, toDrum);
        }
        else
        {
            doubleQuat craft2Drum = doubleQuat.Concatenate(doubleQuat.Concatenate(craft.Body2Cce, drum.Body2Cce.Inverse()), toDrum);
            double3 away = (craft.GetPositionCce() - drum.GetPositionCce()).Transform(drum.Body2Cce.Inverse()) - info.CentreBody;
            inDrum = away.Transform(toDrum) + (sled.PositionVehicleAsmb - craft.CenterOfMassAsmb).Transform(craft2Drum);
            sled2Drum = doubleQuat.Concatenate(sled.Asmb2VehicleAsmb, craft2Drum);
        }
        height = -Mod.Dims!.SpokeOuterX - inDrum.X;
        double radius = Math.Sqrt(inDrum.Y * inDrum.Y + inDrum.Z * inDrum.Z);
        // On the axis only which way it lies tells the angle.
        double3 along = radius > 1.0 ? inDrum : (-double3.UnitY).Transform(sled2Drum);
        return new SledPose(radius, Math.Atan2(along.Z, along.Y) * 180.0 / Math.PI);
    }

    // ---- the bubble's thread, at the park tick --------------------------------------------------------

    public static HeldSled? HeldBy(VehicleUpdateState body) => Held.IsEmpty ? null : Held.GetValueOrDefault(body.ReadOnlyVehicle);

    /// <summary>Freezes the body to the drum at the place its path has for this time.</summary>
    public static void Place(ParkEntry entry, HeldSled held, DrumInfo info, double time)
    {
        DrumDims dims = Mod.Dims!;
        SledPose pose = held.Path.At(time);
        double angle = pose.AngleDeg * Math.PI / 180.0;
        // Upright out of the end, its length along the spoke: turned by half a turn about Z as the end's connectors are, then round the axis.
        doubleQuat sled2Drum = doubleQuat.Concatenate(doubleQuat.CreateFromAxisAngle(double3.UnitZ, Math.PI), doubleQuat.CreateFromAxisAngle(double3.UnitX, angle));
        var origin = new double3(-dims.SpokeOuterX - dims.Sleds.LiftM, pose.RadiusM * Math.Cos(angle), pose.RadiusM * Math.Sin(angle));
        doubleQuat body2Drum = doubleQuat.Concatenate(doubleQuat.Concatenate(held.Part2Body.Inverse(), sled2Drum), info.ToBody(held.End));
        entry.Offset = info.CentreBody + origin.Transform(info.ToBody(held.End)) - held.PartBody.Transform(body2Drum);
        entry.Body2Drum = body2Drum;
    }
}
