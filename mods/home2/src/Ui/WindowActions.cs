using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using KSA;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;

namespace MeowSci.Home2.Ui;

/// <summary>What came of the last button.</summary>
/// <param name="Section">The part of the window it belongs to.</param>
/// <param name="Flash">A place is taken: the text blinks at first.</param>
/// <param name="At">When, in <see cref="Environment.TickCount64"/>.</param>
internal sealed record Outcome(string Text, bool IsError, string Section, long At, bool Flash = false);

/// <summary>
/// What the window's buttons do. Each only queues to <see cref="SimPoint"/>; the work and its outcome come at the next
/// simulation point. Vehicles go by id, since one may be gone by then.
/// </summary>
internal static class WindowActions
{
    private static double _launchedAt = double.NaN;

    public static Outcome? Last { get; private set; }

    /// <summary>The body last spawned, for the window to select. Taken once.</summary>
    public static string? TakeMade()
    {
        string? made = _made;
        _made = null;
        return made;
    }

    private static string? _made;

    // ---- drum ---------------------------------------------------------------------------------------

    public static void Launch(string? body, double altitudeKm, double rpm) => Run("launch", () =>
    {
        // Every launch starts at the same point of the same orbit.
        double now = Universe.GetElapsedSeconds();
        if (now >= _launchedAt && now < _launchedAt + 1.0) throw new InvalidOperationException("The last drum is still in the way: let time run a second");
        DrumSpawner.Launched launched = DrumSpawner.Launch(body, altitudeKm, rpm);
        SledControl.Equip(launched.Drum);
        _launchedAt = now;
        StatusFeed.WantedDrum = launched.Drum.Id;
        return Text($"{launched.Drum.Id} is in orbit at {launched.AltitudeM / 1000.0:0} km");
    });

    /// <param name="rampSeconds">Simulated.</param>
    public static void Spin(string drum, double rpm, double rampSeconds) => Run("spin", () =>
    {
        SpinChange change = SpinControl.SetNow(FindDrum(drum), rpm, rampSeconds);
        return Text($"{drum} goes from {change.FromRpm:0.00} to {change.Rpm:0.00} rpm")
               + (change.Clamped ? ", the most it can turn" : "");
    });

    public static void Point(string drum, AttitudeWish wish) => Run("axis", () =>
    {
        AttitudeControl.SetNow(FindDrum(drum), wish);
        return wish switch
        {
            AttitudeWish.Free => $"Nothing turns the axis of {drum}",
            AttitudeWish.Hold => $"The axis of {drum} stays where it points",
            _ => $"End {(wish == AttitudeWish.Normal ? "B" : "A")} of {drum} goes to the orbit's normal",
        };
    });

    public static void Balance(bool on) => Run("balance", () =>
    {
        BalanceControl.IsOn = on;
        return on ? "The counterweights balance the drum" : "The counterweights go back to rest";
    });

    /// <summary>A load on the floor that is only a number; 0 t takes it away.</summary>
    public static void TestLoad(string drum, double tonnes, double x, double angleDeg) => Run("balance", () =>
    {
        BalanceControl.SetTest(FindDrum(drum), new TestLoad(tonnes * 1000.0, x, Mod.Dims!.FloorRadiusM, angleDeg));
        return tonnes > 0.0 ? Text($"{tonnes:0} t comes on at {x:0} m, {angleDeg:0} degrees") : "The load comes off";
    });

    public static void DeleteDrum(string id) => Run("drum", () => Remove(id));

    // ---- docks and lights ---------------------------------------------------------------------------

    public static void SendSled(string drum, string sled, string place) => Run("docks", () =>
    {
        Vehicle found = FindDrum(drum);
        SledView view = SledControl.Views(found).FirstOrDefault(s => s.Part.InstanceId.ToString(CultureInfo.InvariantCulture) == sled) ?? throw new ArgumentException("That sled is gone");
        SledControl.Order(found, view.Part, Mod.Dims!.Sleds.Place(place));
        return $"Sled {view.Name} goes to {StatusFeed.PlaceName(place)}";
    });

    public static void NewSled(string drum, EndId end, string place) => Run("docks", () =>
    {
        Part sled = SledControl.SledOf(SledControl.Add(FindDrum(drum), DrumEnd.Of(Mod.Dims!, end), Mod.Dims!.Sleds.Place(place), lockIt: true))!;
        return $"Sled {SledControl.NameOf(sled)} stands at {StatusFeed.PlaceName(place)}";
    });

    public static void StopSleds(string drum, EndId end) => Run("docks", () =>
    {
        SledControl.Cancel(FindDrum(drum), DrumEnd.Of(Mod.Dims!, end));
        return $"The sleds of end {end} stop";
    });

    /// <param name="cabin">Its slot, as in the two below.</param>
    public static void Elevator(string drum, int cabin, ElevatorStop goal) => Run("elevators", () =>
    {
        Vehicle found = FindDrum(drum);
        ElevatorControl.Send(found, cabin, goal);
        int riders = ElevatorControl.Views(found).ElementAt(cabin).Riders;
        return $"Elevator {NameOf(cabin)} goes to the {(goal == ElevatorStop.Hub ? "hub" : "drum")} {(riders == 0 ? "empty" : $"with {riders}")}";
    });

    public static void HoldElevator(string drum, int cabin) => Run("elevators", () => $"Elevator {NameOf(cabin)} {(ElevatorControl.Hold(FindDrum(drum), cabin) ? "waits" : "goes on")}");

    public static void StopElevator(string drum, int cabin) => Run("elevators", () =>
    {
        ElevatorControl.Stop(FindDrum(drum), cabin);
        return $"Elevator {NameOf(cabin)} stops";
    });

    private static string NameOf(int cabin) => ElevatorCabin.All(Mod.Dims!)[cabin].Name;

    public static void Light(BarLight mode) => Run("day", () =>
    {
        Daylight.Mode = mode;
        return mode switch { BarLight.AlwaysOn => "The light bar is on all round", BarLight.Off => "The light bar is off", _ => "The light bar makes day and night" };
    });

    public static void LitAngle(double degrees) => Run("day", () =>
    {
        Daylight.Cycle = Daylight.Cycle with { LitDeg = degrees };
        return Text($"{degrees:0} degrees of the drum have day");
    });

    public static void SafetyLights(bool on) => Run("day", () =>
    {
        Daylight.SafetyLights = on;
        return on ? "The safety lights come on where it is dark" : "The safety lights are off";
    });

    /// <summary>The game's own camera frames: one that turns with what it follows, or one that is level with what is under it.</summary>
    public static void CameraFollows(bool follows) => Run("camera", () =>
    {
        Vehicle mine = Program.ControlledVehicle is { IsDisposed: false } vehicle ? vehicle : throw new InvalidOperationException("You control nothing");
        mine.OrbitView.ReferenceFrame = follows ? CameraReferenceFrame.Chase : CameraReferenceFrame.Surface;
        if (follows) mine.OrbitView.Azimuth = 0.0;
        return follows ? $"The camera turns with {mine.Id}" : "The camera stays level";
    });

    public static void DayLength(double minutes) => Run("day", () =>
    {
        Daylight.Cycle = Daylight.Cycle.WithPeriod(minutes * 60.0, Universe.GetElapsedSeconds());
        return Text($"One day lasts {minutes:0} min");
    });

    public static void Brightness(double share) => Run("day", () =>
    {
        Daylight.Brightness = share;
        return Text($"The light bar shines at {share:0%}");
    });

    /// <summary>Turns the light bar so that it is this hour where the player is.</summary>
    public static void MakeIt(string drum, double hour) => Run("day", () =>
    {
        double now = Universe.GetElapsedSeconds();
        Daylight.Cycle = Daylight.Cycle.WithNoonAt(StatusFeed.AngleHere(FindDrum(drum)) + (hour - 12.0) * 15.0, now);
        return Text($"It is {hour:00}:00 here");
    });

    public static void Searchlight(string id, bool on) => Run("lights", () =>
    {
        Spotlights.Switch(Find(id), on);
        return on ? $"A searchlight follows {id}" : $"No searchlight on {id}";
    });

    public static void SearchlightsOff() => Run("lights", () =>
    {
        Spotlights.Clear();
        return "The searchlights are off";
    });

    public static void Disco(bool on, DiscoSettings settings) => Run("lights", () =>
    {
        bool was = DiscoShow.IsOn;
        DiscoShow.Set(on, settings);
        return on == was ? $"The disco has {DiscoShow.Settings.Lamps} searchlights" : on ? "Disco" : "The disco is over";
    });

    // ---- things inside ------------------------------------------------------------------------------

    public static void Spawn(string? drum, SpawnItem item, SpawnAnchor place, bool control) => Run("spawn", () =>
    {
        Vehicle made;
        try { made = InsideSpawner.Spawn(FindDrum(drum), item, place, keepClear: true); }
        catch (FileNotFoundException) { throw new InvalidOperationException($"{item.Label}: that mod is not installed"); }
        if (control) Follow(made, control: true);
        _made = made.Id;
        return $"{made.Id}: {place.Label}";
    });

    /// <summary>A ship that is docked to the sled at the hub of an end from the start.</summary>
    public static void SpawnDocked(string? drum, SpawnItem item, EndId end, bool control) => Run("spawn", () =>
    {
        Vehicle found = FindDrum(drum);
        SledView sled;
        try { sled = Docking.DockAtHub(found, DrumEnd.Of(Mod.Dims!, end), item); }
        catch (FileNotFoundException) { throw new InvalidOperationException($"{item.Label}: its design is missing"); }
        // Docked it is a part of the drum, and flies with it.
        if (control) Follow(found, control: true);
        return $"A ship is docked to Sled {sled.Name}";
    });

    /// <summary>One ball of each kind beside the kitten under control, else the one nearest to the camera.</summary>
    public static void SpawnBalls(string? drum) => Run("spawn", () => Text($"{InsideSpawner.SpawnBalls(FindDrum(drum)).Count} balls beside the kitten"));

    /// <param name="selected">The body picked in the window's list.</param>
    /// <param name="heightM">How high it is to go.</param>
    /// <param name="sidewaysMps">Along the drum's axis, towards end B.</param>
    public static void PopUp(string? drum, PopUpTarget target, string? selected, double heightM, double sidewaysMps) => Run("pop", () =>
    {
        Vehicle? body = target == PopUpTarget.One ? Find(selected ?? throw new ArgumentException("Pick something in the list first")) : null;
        IReadOnlyList<PopUpRecord> sent = PopUps.Launch(FindDrum(drum), target, heightM, axialMps: sidewaysMps, body: body);
        string who = sent.Count == 1 ? $"{sent[0].Id} goes" : Text($"{sent.Count} go");
        return who + Text($" up {heightM:0.#} m, back on the floor in {sent.Max(r => r.Plan.Seconds):0.0} s");
    });

    public static void LookAt(string id) => Run("bodies", () =>
    {
        Follow(Find(id), control: false);
        return $"Looking at {id}";
    });

    public static void Control(string id) => Run("bodies", () =>
    {
        Follow(Find(id), control: true);
        return $"You have {id}";
    });

    public static void Delete(string id) => Run("bodies", () => Remove(id));

    public static void UnparkAll() => Run("bodies", () =>
    {
        int parked = StatusFeed.Now.Parked;
        ParkRegistry.RequestUnpark(null);
        return $"Let {parked} go; what lies still parks again in a second";
    });

    // ---- helpers ------------------------------------------------------------------------------------

    private static void Run(string section, Func<string> work) => SimPoint.Enqueue(() =>
    {
        try { Last = new Outcome(work(), false, section, Environment.TickCount64); }
        catch (Exception ex)
        {
            Last = new Outcome(ex.Message, true, section, Environment.TickCount64, Flash: ex is HubTakenException);
            if (ex is not HubTakenException) Console.WriteLine($"home2: window: {ex}");
        }
    });

    private static void Follow(Vehicle vehicle, bool control)
    {
        // The drum whole, over the planet; a body on the floor from a little above it. Up there is to the axis: CameraPatch.
        bool drum = DrumIndex.TryGet(vehicle, out _);
        if (drum || StandsInDrum(vehicle))
        {
            OrbitView view = vehicle.OrbitView;
            view.ReferenceFrame = CameraReferenceFrame.Surface;
            (view.Azimuth, view.Elevation, view.DistancePower) = drum ? (4.2, -0.5, 2.2) : (0.5, -0.2, vehicle is KittenEva ? 7.0 : 5.0);
        }
        if (Program.MainViewport.Mode != CameraMode.Orbit) Program.MainViewport.SetCameraMode(CameraMode.Orbit);
        if (control) Program.ControlledVehicle = vehicle;
        Program.MainViewport.BaseCamera.SetFollow(vehicle, tidalLocking: false, changeControl: control, alert: false);
    }

    private static bool StandsInDrum(Vehicle vehicle)
        => DrumIndex.Vehicles.FirstOrDefault(d => !d.IsDisposed && InsideSpawner.Worker(d).Bubble is { } bubble && InsideSpawner.Worker(vehicle).Bubble == bubble) is { } drum
           && Readout.Of(vehicle, drum) is { Height: > 0.0 and < 10.0 } at && Math.Abs(at.Position.X) < Mod.Dims!.LengthM / 2.0;

    /// <summary>As the game removes one: at its next simulation point, and control goes to a neighbour.</summary>
    private static string Remove(string id)
    {
        InputEvents.VehicleDestroyBuffer.Add(new InputEvents.VehicleDestroyData { Vehicle = Find(id), Recovered = false });
        return $"{id} is gone";
    }

    private static Vehicle Find(string id)
        => Universe.CurrentSystem is { } system && system.All.TryGet(id, out Astronomical? found) && found is Vehicle { IsDisposed: false } vehicle
            ? vehicle : throw new ArgumentException($"{id} is gone");

    private static Vehicle FindDrum(string? id)
        => DrumIndex.Vehicles.Where(v => !v.IsDisposed && (id == null || v.Id == id)).OrderBy(v => v.Id, StringComparer.Ordinal).FirstOrDefault()
           ?? throw new InvalidOperationException("There is no drum: launch one first");

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
