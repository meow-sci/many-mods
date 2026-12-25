using System;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;
using MeowSci.Ui;

namespace MeowSci.Home2.Ui;

/// <summary>The Drum tab: launch one, spin it, go to it; and the Warp tab with the debug settings.</summary>
internal sealed partial class Home2Window
{
    private const long SureMilliseconds = 3000;

    private readonly ConsoleFilterCombo _bodyPicker = new("h2Body", "Filter bodies...");
    private long _sureAt = -SureMilliseconds;

    public float AltitudeKm = (float)DrumSpawner.DefaultAltitudeKm, LaunchRpm = 2f, TargetRpm = 2f, RampSeconds;

    /// <summary>The body to launch round; null: the home body.</summary>
    public string? Around;

    private void DrawDrum(Status status)
    {
        ConsoleUi.Section("New drum", first: true);
        int around = status.HomeBody;
        for (int i = 0; i < status.OrbitBodies.Count; i++)
            if (status.OrbitBodies[i].Id == Around) around = i;
        if (_bodyPicker.Row("Around", status.OrbitBodies, b => b.Id, around, out int picked)) Around = status.OrbitBodies[picked].Id;
        ConsoleUi.DragRow("Altitude", "h2Altitude", ref AltitudeKm, 100f, 1_000_000f, 5f, 0, " km", "Drag, or double-click to type.");
        ConsoleUi.DragRow("Spin", "h2LaunchRpm", ref LaunchRpm, 0f, (float)Mod.Dims!.MaxRpm, 0.01f, 2, " rpm");
        double omega = DrumDims.RpmToOmega(LaunchRpm), rim = omega * Mod.Dims.FloorRadiusM, safe = 0.0;
        if (around < status.OrbitBodies.Count)
        {
            OrbitBody body = status.OrbitBodies[around];
            double most = SpinControl.Hundredths(DrumDims.OmegaToRpm(Inertia.FastestSafeRim(body.Mu, body.MeanRadius, body.AirHeight) / Mod.Dims.FloorRadiusM));
            TooFast(LaunchRpm, most, body.AirHeight > 0.0, $"around {body.Id}, at any height");
            if (LaunchRpm <= most + 0.005) safe = Inertia.MinSafeAltitude(body.Mu, body.MeanRadius, body.AirHeight, rim) / 1000.0;
        }
        ConsoleUi.Readout("Floor gravity", ConsoleUi.Number(omega * rim / 9.80665, 2, " g"));
        _notice = AltitudeKm < safe;
        if (_notice)
            ConsoleUi.Warning($"Too low for this spin: it goes to {Math.Ceiling(safe):0} km, where nothing on the turning floor dips into the air.");
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Launch to orbit", ConsoleUi.FullWidth, ConsoleButton.Primary, "h2Launch"))
            WindowActions.Launch(Around, AltitudeKm, LaunchRpm);
        Failure("launch");

        if (status.Current is not { } drum) return;
        ConsoleUi.Section("This drum");
        if (status.Drums.Count > 1) PickDrum(status);
        else ConsoleUi.Readout("Name", drum.Id);
        ConsoleUi.Readout("Turns at", drum.Spin);
        ConsoleUi.Readout("Floor gravity", drum.FloorG);
        ConsoleUi.Readout("Floor speed", drum.WallSpeed);
        ConsoleUi.Readout("Wobble", drum.Wobble, "Between the spin and the drum's axis.");
        ConsoleUi.Readout("Inertia", drum.Inertia, "Axisymmetric: nothing attached beside the axis. The Balance tab shows what the counterweights make of the rest.");
        ConsoleUi.Gap();
        float third = ConsoleUi.ButtonColumn(3);
        if (ConsoleUi.Button("Look at", third, id: "h2DrumLook")) WindowActions.LookAt(drum.Id);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Control", third, id: "h2DrumControl")) WindowActions.Control(drum.Id);
        ConsoleUi.SameLine();
        bool sure = Environment.TickCount64 - _sureAt < SureMilliseconds;
        if (ConsoleUi.Button(sure ? "Really?" : "Delete", third, ConsoleButton.Danger, "h2DrumDelete",
                tip: "Takes the drum away. What is inside stays and flies on."))
        {
            if (sure) WindowActions.DeleteDrum(drum.Id);
            _sureAt = sure ? -SureMilliseconds : Environment.TickCount64;
        }
        Failure("drum");

        ConsoleUi.Section("Change the spin");
        ConsoleUi.DragRow("New spin", "h2Rpm", ref TargetRpm, -(float)Mod.Dims.MaxRpm, (float)Mod.Dims.MaxRpm, 0.01f, 2, " rpm", "Below 0 turns the other way.");
        TooFast(Math.Abs(TargetRpm), drum.SafeRpm, drum.HasAir, "at this height");
        ConsoleUi.DragRow("Over", "h2Ramp", ref RampSeconds, 0f, 600f, 0.5f, 0, " s", "Simulated time. 0: at once.");
        ConsoleUi.Hint("Parked things go along. Loose ones feel the floor change speed under them.");
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Set the spin", ConsoleUi.FullWidth, id: "h2SetSpin")) WindowActions.Spin(drum.Id, TargetRpm, RampSeconds);
        Failure("spin");

        ConsoleUi.Section("Point the axis");
        ConsoleUi.Readout("Axis", drum.Axis, "The mode of the drum's flight computer; the navball sets it too.");
        ConsoleUi.Hint("It keeps spinning and turns 0.1 degrees a second. Loose things feel the floor sway.");
        ConsoleUi.Gap();
        float half = ConsoleUi.ButtonColumn(2);
        if (ConsoleUi.Button("Normal, as launched", half, id: "h2AxisNormal", tip: "End B looks along the normal of the orbit, end A the other way. A new drum starts like this."))
            WindowActions.Point(drum.Id, AttitudeWish.Normal);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Antinormal", half, id: "h2AxisAnti", tip: "End A looks along the normal of the orbit, end B the other way."))
            WindowActions.Point(drum.Id, AttitudeWish.AntiNormal);
        if (ConsoleUi.Button("Hold in ECL", half, id: "h2AxisHold", tip: "Keeps the axis as it points now against the stars, whatever the orbit does."))
            WindowActions.Point(drum.Id, AttitudeWish.Hold);
        ConsoleUi.SameLine();
        if (ConsoleUi.Button("Let go", half, id: "h2AxisFree", tip: "Nothing turns the drum. Alone it keeps its axis anyway."))
            WindowActions.Point(drum.Id, AttitudeWish.Free);
        Failure("axis");
    }

    /// <summary>Red text for a spin over the recommended one: why, and what can happen. It stops nobody.</summary>
    private static void TooFast(double rpm, double orbitRpm, bool hasAir, string where)
    {
        bool falls = rpm > orbitRpm + 0.005, tumbles = rpm > DrumDims.WalkingRpm + 0.005;
        if (!falls && !tumbles) return;
        string text = FormattableString.Invariant($"Faster than the recommended {Math.Min(orbitRpm, DrumDims.WalkingRpm):0.00} rpm {where}.");
        if (falls)
            text += " The rim is so fast that what comes off the drum, such as a kitten falling from the outside deck, can be thrown out of orbit and "
                + (hasAir ? "fall into the atmosphere." : "crash into the ground.");
        if (tumbles) text += FormattableString.Invariant($" Above {DrumDims.WalkingRpm:0} rpm, 6 g at the floor, kittens fall over when they walk.");
        ConsoleUi.Error(text);
    }

    // ---- warp ---------------------------------------------------------------------------------------

    private void DrawWarp(Status status)
    {
        WarpLine warp = status.Warp;
        ConsoleUi.Section("Time warp", first: true);
        ConsoleUi.Readout("Asked for", warp.Requested);
        ConsoleUi.Readout("Reached", warp.Achieved, "The average over the last second. After a change of time warp the game takes a second or two to get there.");
        ConsoleUi.Readout("Held back by", warp.Limit);
        _notice = warp.Slowed && warp.Loose.Length > 0;
        if (_notice)
            ConsoleUi.Hint(warp.Loose + ": the game follows loose things step by step. At rest on the floor they park by themselves, and warp is free again.");

        ConsoleUi.Section("Things in the drum");
        ConsoleUi.Readout("Parked", status.Parked.ToString(), "At rest, and carried by the drum.");
        ConsoleUi.Readout("Settling", status.Resting.ToString(), "At rest for less than a second.");
        ConsoleUi.Readout("Loose", status.Awake.ToString());

        _debug = ConsoleUi.Fold("Debug", "h2Debug");
        if (!_debug) return;
        ConsoleUi.Readout("Physics steps a frame", warp.Steps);
        ConsoleUi.Readout("Shortest step", warp.ShortestStep);
        ConsoleUi.Readout("Faults", Hits.Faults.ToString(), Hits.LastFault);
        bool parking = ParkRegistry.ParkingEnabled, freeFlight = ParkRegistry.FreeFlightEnabled, walking = ParkRegistry.WalkingEnabled;
        if (ConsoleUi.CheckboxRow("Park things at rest", "h2Parking", ref parking, "Off: the game's own physics alone.")) ParkRegistry.ParkingEnabled = parking;
        if (ConsoleUi.CheckboxRow("True wall distance", "h2FreeFlight", ref freeFlight, "Off: anything inside counts as touching the drum.")) ParkRegistry.FreeFlightEnabled = freeFlight;
        if (ConsoleUi.CheckboxRow("Kittens walk the floor", "h2Walking", ref walking)) ParkRegistry.WalkingEnabled = walking;
        RestSettings rest = ParkRegistry.Settings;
        double energy = rest.RestEnergy, seconds = rest.RestSeconds, margin = rest.ThreatMarginM, threat = rest.ThreatSeconds;
        bool changed = ConsoleUi.DragRow("Rest energy", "h2Energy", ref energy, 0.0001, 1.0, 0.0005f, 4, "", "At rest below this: speed squared plus turn rate squared, against the floor.");
        changed |= ConsoleUi.DragRow("Rest time", "h2RestTime", ref seconds, 0.1, 60.0, 0.05f, 1, " s", "At rest for this long: parked.");
        changed |= ConsoleUi.DragRow("Wake distance", "h2Margin", ref margin, 0.0, 50.0, 0.05f, 1, " m", "Anything moving this close wakes a parked thing.");
        changed |= ConsoleUi.DragRow("Wake time", "h2Threat", ref threat, 0.0, 20.0, 0.05f, 1, " s", "So does anything that could be there in this time.");
        if (changed) ParkRegistry.Settings = new RestSettings(energy, seconds, margin, threat);
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Back to defaults", ConsoleUi.FullWidth, id: "h2Defaults"))
        {
            ParkRegistry.ParkingEnabled = ParkRegistry.FreeFlightEnabled = ParkRegistry.WalkingEnabled = true;
            ParkRegistry.Settings = RestSettings.Default;
        }
    }
}
