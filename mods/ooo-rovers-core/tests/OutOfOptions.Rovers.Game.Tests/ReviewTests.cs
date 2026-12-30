using System.Text.Json;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers.Game.Tests;

/// <summary>The fixes of the a0ef723 review that can run without the game (findings 1, 2, 4, 9, 11, 14).</summary>
internal static class ReviewTests
{
    public static readonly (string, Action)[] All =
    [
        ("Review 1/2: a rover stands on its wheels only after a touching step, keeps it through a jump and on rails, loses it after 5 s in the air", On_wheels),
        ("Review 4: a rover without a rig keeps its set speed; off, lost control or off its wheels ends it", Reset_rule),
        ("Review 9: a number that is not finite refuses that part only", Part_json),
        ("Review 11: the contact reach grows with the length of the step to come", Contact_reach),
        ("Review 14: a save right after a load keeps settings not taken yet; onWheels round trip, missing reads as null", Save_merge),
        ("Steering modes: A/D steer, crab or spin; other keys untouched", Steer_modes),
        ("Saves: steering mode, aids and joint positions round trip; an old file reads as Steer, all aids, no joints", Save_settings),
        ("Keys: an upright, powered, controllable rover on its wheels takes them parked, asleep, on rails or just loaded", Keys_every_state),
        ("HUD: stays on however long and high a rover flies; a rocket with its own pod shows it near the ground only", Hud_in_flight),
    ];

    private static void Keys_every_state()
    {
        // Parked and put to sleep: the game has it on rails; OnWheels keeps its answer however long.
        double air = double.NaN;
        bool w = DriveRules.OnWheels(true, -1, ref air, 500, true, 400, false);
        Check.True(DriveRules.TakesKeys(true, true, true, true, true, w), "parked on rails (asleep): takes the keys");
        Check.True(DriveRules.WakeFromRails(true, true, true, false, false), "W on a parked rover takes it off rails");
        Check.True(DriveRules.WakeFromRails(true, true, false, true, false), "a kept set speed takes it off rails");
        Check.True(DriveRules.WakeFromRails(true, true, false, false, true), "a test drive takes it off rails (perf: a driven rover stayed on rails)");
        Check.True(!DriveRules.WakeFromRails(true, true, false, false, false), "nothing asked: it stays parked");
        Check.True(!DriveRules.WakeFromRails(true, false, true, false, false), "outside a bubble: not taken off rails");
        // On a planet the game's flag alone says whether a rover is parked; on a floor in orbit its steps do.
        foreach (bool lately in new[] { false, true })
        {
            Check.True(DriveRules.OnRails(true, false, false, lately) && !DriveRules.OnRails(false, false, false, lately), "planet: the game's flag");
            Check.True(DriveRules.OnRails(false, true, true, lately) && DriveRules.OnRails(true, true, true, lately), "held to the floor: parked");
        }
        Check.True(!DriveRules.OnRails(true, false, true, true), "in orbit, flagged as every coasting body, but stepping: awake");
        Check.True(DriveRules.OnRails(true, false, true, false), "in orbit, no steps any more: parked");
        // Just loaded: no step yet, saved on its wheels; the wait for a step counts from first sight, not from the start of time.
        double seen = double.NegativeInfinity;
        double since = DriveRules.SinceStep(ref seen, 1000);
        air = double.NaN;
        w = DriveRules.OnWheels(true, -1, ref air, 10, false, since, false);
        Check.True(w && since == 0, "just loaded, not stepped yet: still on its wheels");
        Check.True(DriveRules.TakesKeys(true, true, true, true, true, w), "just loaded: takes the keys");
        Check.True(DriveRules.SinceStep(ref seen, 1003) == 3, "then counts from first sight");
        // Driving off rails.
        Check.True(DriveRules.TakesKeys(true, true, true, true, true, true), "driving: takes the keys");
        // Refusals, each for its own reason.
        Check.True(!DriveRules.TakesKeys(true, true, true, false, true, true), "not controllable (no signal or no powered core): refuses");
        Check.True(!DriveRules.TakesKeys(true, true, true, true, false, true), "switched off or out of power: refuses");
        Check.True(!DriveRules.TakesKeys(true, true, true, true, true, false), "off its wheels: refuses");
        Check.True(!DriveRules.TakesKeys(false, true, true, true, true, true), "not the controlled vehicle: refuses");
    }

    private static void Hud_in_flight()
    {
        // A long, high jump: off its wheels by the keys' rule, still a rover for the HUD.
        double air = double.NaN;
        bool w = DriveRules.OnWheels(true, 0, ref air, 0, false, 0, true);
        w = DriveRules.OnWheels(w, -1, ref air, 60, false, 60, false);
        Check.True(!w && !DriveRules.TakesKeys(true, true, true, true, true, w), "a minute in the air: the keys are the craft's");
        Check.True(DriveRules.ShowsHud(true, true, true, otherControl: false, stood: true, nearGround: false), "and the HUD stays on");
        Check.True(DriveRules.ShowsHud(true, true, true, otherControl: true, stood: true, nearGround: false), "also with a command pod for a body");
        Check.True(DriveRules.ShowsHud(true, true, true, otherControl: false, stood: false, nearGround: false), "a rover core alone, dropped from high up: on before it ever stood");
        // Carried by a rocket with its own pod.
        Check.True(!DriveRules.ShowsHud(true, true, true, otherControl: true, stood: false, nearGround: false), "a rocket with its own pod: off in flight");
        Check.True(DriveRules.ShowsHud(true, true, true, otherControl: true, stood: false, nearGround: true), "and on near the ground, as before");
        // Never without the core, the rig or control.
        Check.True(!DriveRules.ShowsHud(false, true, true, false, true, true), "not the controlled vehicle: off");
        Check.True(!DriveRules.ShowsHud(true, false, true, false, true, true), "no rover core: off");
        Check.True(!DriveRules.ShowsHud(true, true, false, false, true, true), "no rig: off");
    }

    private static void On_wheels()
    {
        double air = double.NaN;
        bool w = DriveRules.OnWheels(false, 0, ref air, 0, false, 0, true);
        Check.True(!w, "a craft whose wheels never touched does not stand on them (a rover in a rocket on the pad)");
        air = double.NaN;
        w = DriveRules.OnWheels(false, 3, ref air, 1, false, 0, true);
        Check.True(w && double.IsNaN(air), "a touching step: on its wheels");
        w = DriveRules.OnWheels(w, 0, ref air, 2, false, 0, true);
        w = DriveRules.OnWheels(w, -1, ref air, 5.5, false, 0.1, true);
        Check.True(w, "3.5 s into a jump still on its wheels");
        w = DriveRules.OnWheels(w, 2, ref air, 6, false, 0, true);
        Check.True(w && double.IsNaN(air), "landed");
        w = DriveRules.OnWheels(w, -1, ref air, 1000, true, 500, false);
        Check.True(w, "parked on rails: unchanged however long");
        w = DriveRules.OnWheels(w, 0, ref air, 1001, false, 0, true);
        w = DriveRules.OnWheels(w, 0, ref air, 1006.5, false, 0, true);
        Check.True(!w, "5.5 s without a touching wheel: the craft's keys are its own");
        air = double.NaN;
        w = DriveRules.OnWheels(true, -1, ref air, 10, false, 6, false);
        Check.True(!w, "no step for 6 s and far from the ground (in orbit): off its wheels");
    }

    private static void Reset_rule()
    {
        Check.True(!DriveRules.ResetSetSpeed(true, false, false, false), "no rig yet: kept (finding 4)");
        Check.True(!DriveRules.ResetSetSpeed(true, false, true, true), "on and on its wheels: kept");
        Check.True(DriveRules.ResetSetSpeed(false, false, true, true), "off: ends");
        Check.True(DriveRules.ResetSetSpeed(true, true, true, true), "lost control: ends");
        Check.True(DriveRules.ResetSetSpeed(true, false, false, true), "flying or carried for long: ends (finding 2)");
    }

    private static void Part_json()
    {
        Check.True(PartJson.One(w => w.WriteNumber("radius", float.PositiveInfinity)) == null, "INF refused");
        Check.True(PartJson.One(w => w.WriteNumber("radius", float.NaN)) == null, "NaN refused");
        byte[]? ok = PartJson.One(w => w.WriteNumber("radius", 0.4f));
        Check.True(ok != null && JsonDocument.Parse(ok).RootElement.GetProperty("radius").GetSingle() == 0.4f, "a finite number written");
    }

    private static void Contact_reach()
    {
        Check.Near("at 60 Hz, 30 m/s", DriveRules.ContactReach(30, 1 / 60f), 6, 1e-4);
        Check.Near("a 2 s step at 30 m/s", DriveRules.ContactReach(30, 2), 125, 1e-3);
    }

    private static void Save_merge()
    {
        RoverSaved live = new("A", true, 0, 0, 0, 10, true), loaded = new("A", true, 0, 2.5f, 0, 50, true), other = new("B", false, 1, 1, 0, 3, false);
        var merged = RoverSaveFile.Merge([live], new Dictionary<string, RoverSaved> { ["A"] = loaded, ["B"] = other });
        Check.True(merged.Count == 2 && merged.Contains(loaded) && merged.Contains(other), "pending settings written back, none lost");
        merged = RoverSaveFile.Merge([live], new Dictionary<string, RoverSaved>());
        Check.True(merged.Count == 1 && merged[0] == live, "nothing pending: the rovers as they are");
        var read = RoverSaveFile.Read(RoverSaveFile.Write([live, other]), out _, out _);
        Check.True(read["A"].OnWheels == true && read["B"].OnWheels == false, "onWheels round trip");
        read = RoverSaveFile.Read("{\"schema\":1,\"rovers\":{\"vehicles\":[{\"vehicle\":\"X\"}]}}", out _, out _);
        Check.True(read["X"].OnWheels == null, "a file from before: null, decided from the situation");
    }

    private static void Steer_modes()
    {
        DriveKey held = DriveKey.Left | DriveKey.Up;
        Check.True(DriveKeys.MapSteer(held, SteerKeys.Steer) == held, "Steer: as pressed");
        Check.True(DriveKeys.MapSteer(held, SteerKeys.Crab) == (DriveKey.CrabLeft | DriveKey.Up), "Crab: A crabs left, W kept");
        Check.True(DriveKeys.MapSteer(DriveKey.Right, SteerKeys.Spin) == DriveKey.SpinRight, "Spin: D spins right");
    }

    private static void Save_settings()
    {
        RoverSaved a = new("A", true, 0, 1, 0, 0, true, 1, 5, [0.1f, -0.2f, 0.3f]);
        var read = RoverSaveFile.Read(RoverSaveFile.Write([a]), out _, out _)["A"];
        Check.True(read.Steer == 1 && read.Aids == 5 && read.Joints is { Length: 3 } j && MathF.Abs(j[1] + 0.2f) < 1e-6f, "steer, aids, joints back");
        read = RoverSaveFile.Read("{\"schema\":1,\"rovers\":{\"vehicles\":[{\"vehicle\":\"X\"}]}}", out _, out _)["X"];
        Check.True(read.Steer == 0 && read.Aids == 7 && read.Joints == null, "old file: defaults");
        Check.True(read.Assists == new AidSettings(2, 2, true), "new default strengths");
        read = RoverSaveFile.Read("""{"schema":1,"rovers":{"vehicles":[{"vehicle":"X","aids":2}]}}""", out _, out _)["X"];
        Check.True(read.Assists == new AidSettings(0, 2, false), "old file preserves disabled aids");
        var mixed = a with { Aids = 3, TractionLevel = 1, SteeringLevel = 3 };
        read = RoverSaveFile.Read(RoverSaveFile.Write([mixed]), out _, out _)["A"];
        Check.True(read.Assists == new AidSettings(1, 3, false), "independent strengths survive reload");
    }
}
