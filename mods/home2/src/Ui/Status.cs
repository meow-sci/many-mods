using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using KSA;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;

namespace MeowSci.Home2.Ui;

/// <summary>One body in the drum's bubble, as the window lists it.</summary>
/// <param name="NearKitten">It goes up with <see cref="PopUpTarget.NearKitten"/>.</param>
internal sealed record BodyLine(string Id, ParkPhase Phase, LandingKind Kind, bool NearKitten, bool Controlled, string State, string FeltG, string Slip);

/// <summary>One drum, as the window shows it.</summary>
internal sealed record DrumLine(string Id, double Rpm, double SafeRpm, bool HasAir, string Spin, string FloorG, string WallSpeed, string Inertia, string Wobble, BalanceView? Balance, string Axis);

/// <summary>A docking sled. <paramref name="Id"/> is that of its part, <paramref name="Place"/> the nearest.</summary>
/// <param name="IsThere">Whether it is at that place, not between two.</param>
/// <param name="Target">Where it is on its way to, or null.</param>
/// <param name="Options">The places it can be sent to now.</param>
internal sealed record SledLine(string Id, int Number, string Name, string Place, bool IsThere, double RadiusM, double AngleDeg, bool IsLocked, bool HasShip, string? Target, double SecondsLeft,
    IReadOnlyList<string> Options);

/// <summary>The docking end that the window is about, <see cref="StatusFeed.WantedEnd"/>. Angles and places are in the end's frame.</summary>
internal sealed record DockLine(EndId End, IReadOnlyList<SledLine> Sleds, double TableDeg, bool IsBusy, string Work, string? Problem, IReadOnlyList<CabinView> Cabins)
{
    public static readonly DockLine None = new(EndId.A, [], 0.0, false, "-", null, []);
}

/// <summary>Something in the drum that a searchlight can follow.</summary>
internal sealed record LitLine(string Id, bool IsWanted, bool IsLit);

/// <summary>The time of day where the player is, and the searchlights.</summary>
internal sealed record LightLine(string Hour, IReadOnlyList<LitLine> Bodies)
{
    public static readonly LightLine None = new("-", []);
}

/// <summary>The camera on the craft or kitten under control: whether it turns with it.</summary>
internal sealed record CameraLine(string Id, bool Follows);

/// <summary>A body a drum can be put round. Lengths in metres.</summary>
internal sealed record OrbitBody(string Id, double Mu, double MeanRadius, double AirHeight);

/// <summary>What the time warp does, over the last second.</summary>
internal sealed record WarpLine(string Requested, string Achieved, bool Slowed, string Limit, string Loose, string Steps, string ShortestStep)
{
    public static readonly WarpLine None = new("-", "-", false, "-", "", "-", "-");
}

/// <summary>Everything the window shows, built at the simulation point and read by the window. Never changed once made.</summary>
internal sealed record Status(IReadOnlyList<OrbitBody> OrbitBodies, int HomeBody, IReadOnlyList<DrumLine> Drums, int Drum,
    IReadOnlyList<BodyLine> Bodies, int Parked, int Resting, int Awake, WarpLine Warp, DockLine Docks, LightLine Lights, CameraLine? Camera)
{
    public static readonly Status Empty = new([], 0, [], -1, [], 0, 0, 0, WarpLine.None, DockLine.None, LightLine.None, null);

    public DrumLine? Current => Drum >= 0 && Drum < Drums.Count ? Drums[Drum] : null;
}

/// <summary>
/// Fills <see cref="Status"/> while the window is open: a look at the solver's own counters each frame, new texts four times a
/// second. Runs at the simulation point, where vehicles may be read; the window only takes the finished record.
/// </summary>
internal static class StatusFeed
{
    private const double TextSeconds = 0.25, WarpSeconds = 1.0;

    /// <summary>After a new warp the game works its way up, a frame at a time, for most of this long. That is no hold, so it is not measured.</summary>
    private const double SpeedUpSeconds = 1.0;

    private static readonly Dictionary<PhysicsStepLimit, long> Limits = [];
    private static long _textAt, _warpAt, _speedAt, _substeps;
    private static double _simAt, _speed, _minStep;
    private static int _frames;
    private static bool _touching;
    private static CelestialSystem? _system;
    private static IReadOnlyList<OrbitBody> _orbitBodies = [];
    private static int _homeBody;
    private static WarpLine _warp = WarpLine.None;

    public static Status Now { get; private set; } = Status.Empty;

    /// <summary>The drum the window is about; null or gone: the first.</summary>
    public static string? WantedDrum { get; set; }

    /// <summary>And which of its ends.</summary>
    public static EndId WantedEnd { get; set; }

    public static void Reset()
    {
        _textAt = 0;
        _warp = WarpLine.None;
        RestartWarp(Stopwatch.GetTimestamp());
    }

    public static void Sample()
    {
        long now = Stopwatch.GetTimestamp();
        List<Vehicle> drums = DrumIndex.Vehicles.Where(v => !v.IsDisposed).OrderBy(v => v.Id, StringComparer.Ordinal).ToList();
        int index = drums.FindIndex(v => v.Id == WantedDrum);
        if (index < 0 && drums.Count > 0) index = 0;
        Vehicle? drum = index < 0 ? null : drums[index];
        CountSteps(drum);
        bool warpDue = Stopwatch.GetElapsedTime(_warpAt, now).TotalSeconds >= WarpSeconds;
        if (!warpDue && _textAt != 0 && Stopwatch.GetElapsedTime(_textAt, now).TotalSeconds < TextSeconds) return;
        _textAt = now;

        var bodies = new List<BodyLine>();
        int parked = 0, resting = 0, awake = 0;
        var loose = new List<string>();
        HashSet<Vehicle> near = drum != null && InsideSpawner.LooseIn(drum).Any(v => v is KittenEva)
            ? PopUps.Near(InsideSpawner.FindKitten(drum), drum).ToHashSet() : [];
        if (drum != null && InsideSpawner.Worker(drum).Bubble is { } bubble)
            foreach (Vehicle body in ParkPatches.VehiclesOf(bubble).Select(v => v.ReadOnlyVehicle).Where(v => v != drum && !v.IsDisposed)
                         .OrderBy(v => v.Id, StringComparer.Ordinal))
            {
                ParkPhase phase = ParkRegistry.View(body)?.Phase ?? ParkPhase.Awake;
                if (phase == ParkPhase.Parked) parked++;
                else if (phase == ParkPhase.Resting) resting++;
                else awake++;
                if (phase != ParkPhase.Parked) loose.Add(body.Id);
                bodies.Add(Line(body, drum, phase, near.Contains(body)));
            }
        if (warpDue) FinishWarp(now, loose);
        FindOrbitBodies();
        Now = new Status(_orbitBodies, _homeBody, drums.Select(Line).ToList(), index, bodies, parked, resting, awake, _warp,
            drum == null ? DockLine.None : Docks(drum), drum == null ? LightLine.None : Lights(drum),
            Program.ControlledVehicle is { IsDisposed: false } mine ? new CameraLine(mine.Id, mine.OrbitView.ReferenceFrame == CameraReferenceFrame.Chase) : null);
    }

    private static DockLine Docks(Vehicle drum)
    {
        if (!DrumIndex.TryGet(drum, out DrumInfo info)) return DockLine.None;
        DrumEnd end = DrumEnd.Of(Mod.Dims!, WantedEnd);
        SledSystem system = Mod.Dims!.Sleds;
        List<SledView> sleds = [.. SledControl.Views(drum, end)];
        var (orders, problem) = SledControl.Work(drum, end);
        double left = sleds.Count == 0 ? 0.0 : sleds.Max(s => s.SecondsLeft);
        string work = orders.Count == 0 && left <= 0.0 ? "Nothing"
            : (orders.Count > 0 ? $"Sled {sleds.Find(s => s.Part == orders[0].Sled)?.Name} to {PlaceName(orders[0].Goal.Id)}" : "Last run")
              + (left > 0.0 ? Text($", this run {left:0} s") : "") + (orders.Count > 1 ? $", {orders.Count - 1} more" : "");
        return new DockLine(end.Id, [.. sleds.OrderBy(s => s.Number).Select(s =>
            {
                (SledPlace place, double away) = system.Nearest(s.Pose);
                string? target = orders.Where(o => o.Sled == s.Part).Select(o => o.Goal.Id).FirstOrDefault() ?? (s.SecondsLeft > 0.0 ? s.Target?.Id : null);
                return new SledLine(s.Part.InstanceId.ToString(CultureInfo.InvariantCulture), s.Number, s.Name, place.Id, away < 1.0, s.Pose.RadiusM, s.Pose.AngleDeg, s.IsLocked,
                    Docking.PortOf(s.Part).Docked, target, s.SecondsLeft, [.. SledControl.Reachable(drum, s).Select(p => p.Id)]);
            })],
            SledControl.TableDeg(info.Part, end, Universe.GetElapsedSeconds()), orders.Count > 0, work, problem, [.. ElevatorControl.Views(drum).Where(c => c.Cabin.End == end)]);
    }

    /// <summary>As the buttons name a place for the sleds: the spokes' nodes count from the hub.</summary>
    public static string PlaceName(string place) => place == "hub" ? "Hub" : $"Spoke {place[0]} node {(place.EndsWith("near", StringComparison.Ordinal) ? 1 : 2)}";

    private static LightLine Lights(Vehicle drum)
    {
        double hour = Daylight.Cycle.HourAt(AngleHere(drum), Universe.GetElapsedSeconds());
        HashSet<Vehicle> lit = [.. Spotlights.Lit.Where(l => l.Drum == drum).Select(l => l.Target).OfType<Vehicle>()], waiting = [.. Spotlights.WaitingIn(drum)];
        return new LightLine(Daylight.Mode switch { BarLight.AlwaysOn => "Always day", BarLight.Off => "Always night", _ => Text($"{(int)hour:00}:{(int)(hour % 1.0 * 60.0):00}") },
            [.. InsideSpawner.LooseIn(drum).OrderBy(v => v.Id, StringComparer.Ordinal).Select(v => new LitLine(v.Id, lit.Contains(v) || waiting.Contains(v), lit.Contains(v)))]);
    }

    /// <summary>Round the axis: where the craft under control is, or at the first spoke.</summary>
    public static double AngleHere(Vehicle drum)
        => Program.ControlledVehicle is { IsDisposed: false } mine && mine != drum && InsideSpawner.LooseIn(drum).Contains(mine)
            ? Readout.Of(mine, drum).AngleDeg : Mod.Dims!.SpokePhaseDeg;

    private static BodyLine Line(Vehicle body, Vehicle drum, ParkPhase phase, bool near)
    {
        string felt = "-", slip = "-";
        try
        {
            Readout r = Readout.Of(body, drum);
            felt = Text($"{r.FeltG:0.00} g");
            slip = Text($"{(phase == ParkPhase.Parked ? 0.0 : r.Slip):0.0} m/s");
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { /* just left the drum's frame */ }
        string state = phase switch { ParkPhase.Parked => "Parked", ParkPhase.Resting => "Settling", _ => "Loose" };
        LandingKind kind = body is KittenEva ? LandingKind.Kitten : BallRolling.RadiusOf(body) != null ? LandingKind.Ball : LandingKind.Craft;
        return new BodyLine(body.Id, phase, kind, near, body == Program.ControlledVehicle, state, felt, slip);
    }

    private static DrumLine Line(Vehicle drum)
    {
        double omega = drum.BodyRates.Length(), radius = Mod.Dims!.FloorRadiusM;
        double rpm = DrumDims.OmegaToRpm(omega);
        ReadOnlyPhysicsStates states = drum.GetPhysicsStates();
        InertiaType inertia = VehiclePropertiesEx.SolvePrincipalAxes(in states.Props.TotalMassPropsAsmb.Props.Inertia).InertiaType;
        double wobble = Math.Atan2(Math.Sqrt(drum.BodyRates.Y * drum.BodyRates.Y + drum.BodyRates.Z * drum.BodyRates.Z), Math.Abs(drum.BodyRates.X))
                        * 180.0 / Math.PI;
        return new DrumLine(drum.Id, rpm, SpinControl.SafeRpm(drum), (double)drum.Parent.GetAtmosphereRadius() > drum.Parent.MeanRadius, Text($"{rpm:0.000} rpm"), Text($"{DrumFrame.SpinGravity(omega, radius) / 9.80665:0.00} g"),
            Text($"{omega * radius:0.0} m/s"), inertia.ToString(), omega > 1e-6 ? Text($"{wobble:0.000} deg") : "-", BalanceControl.View(drum), Axis(AttitudeControl.View(drum)));
    }

    private static string Axis(AttitudeView view)
    {
        string name = view.Target switch
        {
            FlightComputerAttitudeTrackTarget.None => "Free",
            FlightComputerAttitudeTrackTarget.Normal => "Normal",
            FlightComputerAttitudeTrackTarget.AntiNormal => "Antinormal",
            FlightComputerAttitudeTrackTarget.Custom => view.Frame == VehicleReferenceFrame.EclBody ? "Held in ECL" : "Custom",
            var other => other.ToString(),
        };
        if (view.Target == FlightComputerAttitudeTrackTarget.None) return name;
        if (!view.HasAim) return name + ", no target";
        if (view.IsThere) return name + ", on target";
        double seconds = SteerPlan.SecondsToGo(view.ToGo, view.Rate);
        return name + Text($", {view.ToGo * 180.0 / Math.PI:0.0} deg to go, ") + (seconds < 90.0 ? Text($"{seconds:0} s") : Text($"{seconds / 60.0:0} min"));
    }

    // ---- time warp ----------------------------------------------------------------------------------

    private static void CountSteps(Vehicle? drum)
    {
        double speed = Universe.GetSimulationSpeed();
        if (speed != _speed || Universe.GetElapsedSeconds() < _simAt)
        {
            // A second of two speeds is a measure of neither.
            string change = !(speed > 0.0) ? "-" : speed > _speed ? "Speeding up" : "Slowing down";
            _speed = speed;
            _speedAt = Stopwatch.GetTimestamp();
            RestartWarp(_speedAt);
            _warp = new WarpLine(Speed(speed), change, false, "-", "", "-", "-");
            return;
        }
        if (Stopwatch.GetElapsedTime(_speedAt).TotalSeconds < SpeedUpSeconds)
        {
            RestartWarp(Stopwatch.GetTimestamp());
            return;
        }
        _frames++;
        if (drum == null || InsideSpawner.Worker(drum).Bubble is not { } bubble) return;
        ref readonly PhysicsBubbleStepDetail detail = ref bubble.FrameStepDetail;
        _substeps += detail.Substeps;
        _minStep = Math.Min(_minStep, detail.MinStep);
        _touching |= bubble.ConstraintSim?.IsAnyConstrained ?? false;
        for (PhysicsStepLimit limit = PhysicsStepLimit.FreefallEvent; limit < PhysicsStepLimit.EnumCount; limit++)
            if (detail.SubstepsByLimit[limit] is > 0 and var count) Limits[limit] = Limits.GetValueOrDefault(limit) + count;
    }

    private static void RestartWarp(long now)
    {
        _warpAt = now;
        _simAt = Universe.GetElapsedSeconds();
        _substeps = _frames = 0;
        _minStep = double.PositiveInfinity;
        _touching = false;
        Limits.Clear();
    }

    private static void FinishWarp(long now, List<string> loose)
    {
        double achieved = (Universe.GetElapsedSeconds() - _simAt) / Stopwatch.GetElapsedTime(_warpAt, now).TotalSeconds;
        bool slowed = _speed > 0.0 && achieved < 0.95 * _speed;
        string who = loose.Count switch { 0 => "", 1 => loose[0], 2 => $"{loose[0]} and {loose[1]}", _ => $"{loose[0]} and {loose.Count - 1} more" };
        PhysicsStepLimit most = Limits.Count == 0 ? PhysicsStepLimit.None : Limits.MaxBy(kv => kv.Value).Key;
        bool contact = _touching || most is PhysicsStepLimit.CollisionPrediction or PhysicsStepLimit.CollisionPhysics;
        // Part of the second went by before the last of them came to rest: the next second is free.
        string limit = !slowed ? "Nothing" : contact && loose.Count == 0 ? "Things that have just parked" : _touching ? "Things touching" : most switch
        {
            PhysicsStepLimit.CollisionPrediction or PhysicsStepLimit.CollisionPhysics => "Loose near something",
            PhysicsStepLimit.FreefallEvent => "An orbit event ahead",
            PhysicsStepLimit.Buoyancy or PhysicsStepLimit.Chute => "Air or water",
            PhysicsStepLimit.None => "This PC",
            _ => "Engines or controls",
        };
        _warp = new WarpLine(Speed(_speed), _speed > 0.0 ? Text($"{Speed(achieved)} ({Math.Min(achieved / _speed, 9.99):0%})") : "-", slowed, limit, who,
            _frames > 0 ? Text($"{(double)_substeps / _frames:0.0}") : "-", double.IsFinite(_minStep) ? Text($"{_minStep:0.0000} s") : "-");
        RestartWarp(now);
    }

    private static string Speed(double speed) => speed <= 0.0 ? "Paused" : Text(speed < 100.0 ? $"{speed:0.##}x" : (FormattableString)$"{speed:#,0}x");

    // ---- where a drum can go ------------------------------------------------------------------------

    private static void FindOrbitBodies()
    {
        CelestialSystem? system = Universe.CurrentSystem;
        if (ReferenceEquals(system, _system)) return;
        _system = system;
        var found = new List<OrbitBody>();
        _homeBody = 0;
        if (system != null)
            foreach (Astronomical each in system.All.AsSpan())
            {
                if (each is not IParentBody body || each is Vehicle) continue;
                if (ReferenceEquals(body, system.HomeBody)) _homeBody = found.Count;
                found.Add(new OrbitBody(each.Id, body.Mu, body.MeanRadius, Math.Max(body.GetAtmosphereRadius() - body.MeanRadius, 0.0)));
            }
        _orbitBodies = found;
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
