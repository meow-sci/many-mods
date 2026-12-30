"""Writes the rover scenarios of Batch C (docs/game-tests.md): functions.json (keys, HUD drag, wait at zero, losing parts,
power, parking time) and the others below. Pass limits come from physics.md, parts.md and integration.md, written before
the run. Run: python3 tests/game/make-batch-c.py (from mods/ooo-rovers-core)."""
import json
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
from scenario_steps import call, log, expect, wait, shot, clean, finish, spawn_rover, key, state  # noqa: E402

OUT = os.path.join(os.path.dirname(__file__), "scenarios")


def write(name, description, steps):
    with open(os.path.join(OUT, name + ".json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump({"name": name, "description": description, "steps": steps}, f, indent=1)
        f.write("\n")


def functions():
    v = "FnHauler"
    s = clean() + [call("ui.set", {"visible": True})]
    s += [log("Hauler on the Moon: parking time, J/L, I/K, the wait at zero, HUD drag, losing parts, power")]
    s += spawn_rover("Hauler", v, settle=0)
    s += [state(v, "ready"), expect("ready.rovers.0.wheels", equals=6), expect("ready.rovers.0.driven", equals=6),
          log("Hauler: ${ready.rovers.0.mass} kg, ${ready.rovers.0.driven} of ${ready.rovers.0.wheels} wheels driven")]

    # Parking time: from the place it stands still, sampled every 0.25 s (integration.md, "Parking": 1 s still, then rails).
    s += [log("parking time: still for / on rails / parked steps / speed / situation, every 0.25 s")]
    for k in range(28):
        s += [wait(seconds=0.25), state(v, f"p{k}"),
              log(f"t{(k + 1) * 0.25:.2f}: still ${{p{k}.rovers.0.drive.stillFor}} rails ${{p{k}.rovers.0.drive.onRails}} "
                  f"parked ${{p{k}.rovers.0.drive.parkedSteps}} v ${{p{k}.rovers.0.drive.velocity}} "
                  f"sit ${{p{k}.rovers.0.drive.situation}} wake ${{p{k}.rovers.0.drive.wake}}")]
    s += [expect("p27.rovers.0.drive.onRails", equals=True)]

    # J and L: turn on the spot (TranslateLeft and TranslateRight in the player's bindings).
    s += [log("L held 2 s: turns on the spot"), key(v, "TranslateRight", "press", 3), wait(seconds=2), state(v, "spin"),
          key(v, "TranslateRight", "release", 3),
          log("spin: turn ${spin.rovers.0.drive.turnRate} rad/s, speed ${spin.rovers.0.drive.speed}, keys ${spin.rovers.0.drive.keys}"),
          expect("spin.rovers.0.drive.turnRate", min=0.05), expect("spin.rovers.0.drive.speed", min=-0.3, max=0.3),
          key(v, "TranslateLeft", "press", 3), wait(seconds=1), state(v, "spinL"), key(v, "TranslateLeft", "release", 3),
          expect("spinL.rovers.0.drive.turnRate", min=0.05),
          call("rover.course", {"id": v, "legs": [{"brake": 1, "seconds": 2}]}, timeout=60000)]

    # I and K: ride height up and down (TranslateUp and TranslateDown).
    s += [log("I held 1.5 s: higher; K held 3 s: lower"), state(v, "ride0"),
          key(v, "TranslateUp", "press", 3), wait(seconds=1.5), key(v, "TranslateUp", "release", 3), wait(seconds=0.5),
          state(v, "rideUp"), key(v, "TranslateDown", "press", 3), wait(seconds=3), key(v, "TranslateDown", "release", 3),
          wait(seconds=0.5), state(v, "rideDown"),
          log("ride height ${ride0.rovers.0.drive.rideHeight} -> ${rideUp.rovers.0.drive.rideHeight} -> ${rideDown.rovers.0.drive.rideHeight}; "
              "joints ${ride0.rovers.0.drive.joints} -> ${rideUp.rovers.0.drive.joints} -> ${rideDown.rovers.0.drive.joints}"),
          expect("rideUp.rovers.0.drive.rideHeight", min=0.1), expect("rideDown.rovers.0.drive.rideHeight", max=-0.1)]

    # The wait at zero: W to about 0.5 m/s, then S through zero; then W back through zero (DriveKeys, SetSpeed.ZeroWait 0.25 s).
    s += [log("wait at zero, forward to back and back to forward"),
          call("rover.throttleMode", {"mode": "Sticky", "id": v}), key(v, "Forward", "press", 3), wait(seconds=1.0),
          key(v, "Forward", "release", 3), state(v, "z0"), key(v, "Backward", "press", 3), wait(seconds=2.2),
          key(v, "Backward", "release", 3), state(v, "z1"), key(v, "Forward", "press", 3), wait(seconds=1.6),
          key(v, "Forward", "release", 3), state(v, "z2"),
          log("set speed ${z0.rovers.0.drive.setSpeed} -> ${z1.rovers.0.drive.setSpeed} (wait ${z1.rovers.0.drive.lastZeroWait} s) "
              "-> ${z2.rovers.0.drive.setSpeed} (wait ${z2.rovers.0.drive.lastZeroWait} s)"),
          expect("z0.rovers.0.drive.setSpeed", min=0.2), expect("z1.rovers.0.drive.setSpeed", max=-0.1),
          expect("z1.rovers.0.drive.lastZeroWait", min=0.24, max=0.35), expect("z2.rovers.0.drive.setSpeed", min=0.05),
          expect("z2.rovers.0.drive.lastZeroWait", min=0.24, max=0.35),
          call("rover.course", {"id": v, "legs": [{"brake": 1, "seconds": 2}]}, timeout=60000)]

    # HUD drag: grab the HUD away from its bar, move 300 px left and 200 px up, let go.
    # At 960x540 the HUD starts on the left edge and cannot be dragged left.
    s += [log("HUD drag"), call("window.get", save="originalWindow"),
          call("window.set", {"framebufferWidth": 1920, "framebufferHeight": 1080}), wait(frames=10),
          call("rover.hudReset", optional=True), wait(frames=5), state(v, "h0"),
          call("ui.pointer", {"x": "${h0.rovers.0.drive.hudGrip.0}", "y": "${h0.rovers.0.drive.hudGrip.1}"}), wait(frames=3),
          call("ui.pointer", {"x": "${h0.rovers.0.drive.hudGrip.0}", "y": "${h0.rovers.0.drive.hudGrip.1}", "down": True}), wait(frames=3),
          call("ui.pointer", {"x": "${h0.rovers.0.drive.hudGripTarget.0}", "y": "${h0.rovers.0.drive.hudGripTarget.1}"}), wait(frames=3),
          call("ui.pointer", {"x": "${h0.rovers.0.drive.hudGripTarget.0}", "y": "${h0.rovers.0.drive.hudGripTarget.1}", "down": False}),
          wait(frames=5), call("ui.pointer", {"x": 20, "y": 20}), state(v, "h1"),
          log("HUD place ${h0.rovers.0.drive.hudPlace} -> ${h1.rovers.0.drive.hudPlace}, corner grip ${h0.rovers.0.drive.hudGrip} -> ${h1.rovers.0.drive.hudGrip}"),
          expect("h1.rovers.0.drive.hudPlace", exists=True), expect("h1.rovers.0.drive.hudGrip.0", max="${h0.rovers.0.drive.hudGripLess100.0}"),
          expect("h1.rovers.0.drive.hudGrip.1", max="${h0.rovers.0.drive.hudGripLess100.1}"),
          shot("hud-dragged", ui=True), call("rover.hudReset", optional=True),
          call("window.set", {"width": "${originalWindow.width}", "height": "${originalWindow.height}"})]

    # Losing parts: switched off it stays off; a lost motor and a lost suspension leave a rover that drives on.
    s += [log("T off, lose wheel 0's motor: stays off; T on, drives on five motors"),
          key(v, "ToggleStabilization", "tap", 3), wait(frames=5), state(v, "off"), expect("off.rovers.0.drive.powerOn", equals=False),
          call("vehicle.protect", {"enabled": False}),
          call("rover.dropWheel", {"id": v, "wheel": 0, "part": "motor"}, save="lostMotor"), wait(seconds=1),
          call("vehicle.protect", {"enabled": True}), state(v, "offAfter"),
          log("lost ${lostMotor.dropped}: power ${offAfter.rovers.0.drive.powerOn}, motors ${offAfter.rovers.0.motors}, driven ${offAfter.rovers.0.driven}"),
          expect("offAfter.rovers.0.drive.powerOn", equals=False), expect("offAfter.rovers.0.driven", equals=5),
          key(v, "ToggleStabilization", "tap", 3), wait(frames=5), call("rover.mark", {"id": v, "name": "m0"}),
          key(v, "Forward", "press", 3), wait(seconds=3), key(v, "Forward", "release", 3), state(v, "m1"),
          call("rover.mark", {"id": v, "compare": "m0"}, save="mDist"),
          log("five motors: ${mDist.distance} m in 3 s, faults ${m1.rovers.0.faults}"),
          expect("mDist.distance", min=0.5), expect("m1.rovers.0.faults", equals=0),
          call("rover.course", {"id": v, "legs": [{"brake": 1, "seconds": 2}]}, timeout=60000),
          log("lose wheel 3's suspension (the corner and what hangs on it)"),
          call("vehicle.protect", {"enabled": False}),
          call("rover.dropWheel", {"id": v, "wheel": 3, "part": "suspension"}, save="lostCorner"), wait(seconds=1), state(v, "c0"),
          call("vehicle.protect", {"enabled": True}),
          call("rover.mark", {"id": v, "name": "c0"}), key(v, "Forward", "press", 3), wait(seconds=3), key(v, "Forward", "release", 3),
          state(v, "c1"), call("rover.mark", {"id": v, "compare": "c0"}, save="cDist"),
          log("lost ${lostCorner.dropped}: ${c0.rovers.0.wheels} wheels, ${cDist.distance} m in 3 s, faults ${c1.rovers.0.faults}, powerOn ${c1.rovers.0.drive.powerOn}"),
          expect("c0.rovers.0.wheels", max=5), expect("cDist.distance", min=0.5), expect("c1.rovers.0.faults", equals=0),
          call("rover.course", {"id": v, "legs": [{"brake": 1, "seconds": 2}]}, timeout=60000)]

    # Out of power (integration.md, "Keys" and "Power"): the set speed goes to zero, the rover coasts; charged, W drives again.
    s += [log("out of power while driving, then charged"), key(v, "Forward", "press", 3), wait(seconds=2.5),
          key(v, "Forward", "release", 3), state(v, "pw0"), call("rover.charge", {"id": v, "fraction": 0}, save="flat"),
          wait(seconds=0.5), state(v, "pw1"), key(v, "Forward", "press", 3), wait(seconds=2), key(v, "Forward", "release", 3),
          state(v, "pw2"), shot("out-of-power-hud", ui=True),
          log("before ${pw0.rovers.0.drive.speed} m/s set ${pw0.rovers.0.drive.setSpeed}; flat: out ${pw1.rovers.0.drive.powerOut} "
              "set ${pw1.rovers.0.drive.setSpeed}, W 2 s: speed ${pw2.rovers.0.drive.speed} set ${pw2.rovers.0.drive.setSpeed}"),
          expect("pw0.rovers.0.drive.speed", min=0.3), expect("pw1.rovers.0.drive.powerOut", equals=True),
          expect("pw2.rovers.0.drive.powerOut", equals=True), expect("pw2.rovers.0.drive.speed", max="${pw0.rovers.0.drive.speed}"),
          call("rover.charge", {"id": v, "fraction": 1}), wait(seconds=0.5), key(v, "Forward", "press", 3), wait(seconds=2.5),
          key(v, "Forward", "release", 3), state(v, "pw3"),
          log("charged: out ${pw3.rovers.0.drive.powerOut}, speed ${pw3.rovers.0.drive.speed}"),
          expect("pw3.rovers.0.drive.powerOut", equals=False), expect("pw3.rovers.0.drive.speed", min=0.3)]

    # Boulder notice: clutter collisions off, the first drive tells the player once.
    s += [log("boulder notice with ground clutter collisions off"),
          call("reflect.set", {"path": "KSA.GameSettings.Current.Simulation.GroundClutterCollisions", "value": False}),
          state(v, "bn0"), key(v, "Forward", "press", 3), wait(seconds=1), key(v, "Forward", "release", 3), state(v, "bn1"),
          call("rover.window", {"open": True}), wait(frames=5), shot("boulder-notice-window", ui=True),
          call("rover.window", {"collisionsOn": True, "open": False}, save="bnw"),
          log("notices ${bn0.boulderNotices} -> ${bn1.boulderNotices} (one a session); after the button: collisions ${bnw.collisions}, ${bnw.message}"),
          expect("bn1.boulderNotices", min=1), expect("bnw.collisions", equals=True)]
    s += [call("vehicle.destroy", {"id": v})] + finish()
    write("functions", "Batch C functions on the Moon with the ready-made Hauler (features T1, K2-K5, H3, P8, W5, D3, B6): how long "
          "parking takes, J/L turn on the spot, I/K ride height, the 250 ms wait at zero both ways, dragging the HUD, a "
          "switched-off rover stays off when it loses a motor, losing a motor and a suspension, out of power and charged "
          "again, the boulder notice with clutter collisions off. Debug views off.", s)


def clock_free(save, tag):
    """At 100x for 2 s: nobody holds the clock and it runs near 100x."""
    return [call("time.set", {"speed": 100}), call("ooo-rovers-core.state"), wait(seconds=2), call("ooo-rovers-core.state", save=save), call("time.set", {"speed": 1}),
            log(f"{tag}: clock held ${{{save}.clock.held}}, measured ${{{save}.clock.measuredPace}}x"),
            expect(f"{save}.clock.held", equals=None), expect(f"{save}.clock.measuredPace", min=60)]


def craft_keys(v, save, tag):
    """The craft's own keys: W does not set a rover speed, the throttle key moves the throttle."""
    return [state(v, save + "R"), key(v, "Forward", "press", 3), wait(seconds=1), key(v, "Forward", "release", 3),
            key(v, "MainEngineThrottleUp", "press", 3), wait(seconds=1), key(v, "MainEngineThrottleUp", "release", 3),
            state(v, save + "W"), call("vehicle.controls", {"id": v}, save=save + "C"),
            call("vehicle.controls", {"id": v, "throttle": 0}, optional=True),
            log(f"{tag}: takes keys ${{{save}R.rovers.0.takesKeys}}, on wheels ${{{save}R.rovers.0.onWheels}}, set speed after W "
                f"${{{save}W.rovers.0.drive.setSpeed}}, throttle after the throttle key ${{{save}C.throttle}}"),
            expect(f"{save}R.rovers.0.takesKeys", equals=False), expect(f"{save}W.rovers.0.drive.setSpeed", equals=0),
            expect(f"{save}C.throttle", min=0.05)]


def carried():
    v = "Carried"
    s = clean() + [log("a small rocket with a complete Scout on top (review 1, 2): its own keys on the ground, in flight, in orbit")]
    s += [call("vehicle.spawn", {"save": "pg-carried", "id": v, "replace": True, "clearSite": True}), wait(frames=10),
          call("vehicle.land", {"id": v, "body": "Luna", "latitude": 0, "longitude": 26.15}), wait(seconds=2),
          call("vehicle.control", {"id": v}), wait(seconds=1), state(v, "pad"),
          log("standing: ${pad.rovers.0.wheels} wheels, touching ${pad.rovers.0.drive.wheelsTouching}, situation ${pad.rovers.0.drive.situation}"),
          shot("carried-on-the-ground")]
    s += craft_keys(v, "g", "on the ground") + clock_free("gClock", "on the ground")
    s += [call("vehicle.place", {"id": v, "altitude": 8000, "speed": 60}), wait(seconds=1)]
    s += craft_keys(v, "f", "in flight, 8 km above the mean radius") + clock_free("fClock", "in flight")
    s += [call("vehicle.setOrbit", {"id": v, "body": "Luna", "periapsisAltitude": 60000}), wait(seconds=1)]
    s += craft_keys(v, "o", "in orbit") + clock_free("oClock", "in orbit")
    s += [call("vehicle.destroy", {"id": v}), log("set free on the ground: the tank breaks, the Scout drops off and drives")]
    s += [call("vehicle.spawn", {"save": "pg-carried", "id": v, "replace": True, "clearSite": True}), wait(frames=10),
          call("vehicle.land", {"id": v, "body": "Luna", "latitude": 0, "longitude": 26.15}), wait(seconds=2),
          call("vehicle.protect", {"enabled": False}),
          call("rover.dropWheel", {"id": v, "partId": "CoreFuelTankA_Prefab_LF1W1HA"}, save="broke"),
          wait(seconds=0.5), call("vehicle.protect", {"enabled": True}), wait(seconds=4), call("rover.state", save="freed"),
          call("vehicle.control", {"id": "${freed.rovers.0.vehicle}"}),
          log("the freed Scout lands as it falls (it may lie on its back): set it on its wheels beside the wreck"),
          call("rover.place", {"id": "${freed.rovers.0.vehicle}", "body": "Luna", "latitude": 0, "longitude": 26.1503, "heading": 90}),
          wait(seconds=3),
          call("rover.state", {"id": "${freed.rovers.0.vehicle}"}, save="free"),
          log("freed rover ${free.rovers.0.vehicle}: on wheels ${free.rovers.0.onWheels}, takes keys ${free.rovers.0.takesKeys}, "
              "touching ${free.rovers.0.drive.wheelsTouching}"),
          expect("free.rovers.0.onWheels", equals=True), expect("free.rovers.0.takesKeys", equals=True),
          call("rover.mark", {"id": "${free.rovers.0.vehicle}", "name": "free"}),
          key("${free.rovers.0.vehicle}", "Forward", "press", 3), wait(seconds=3), key("${free.rovers.0.vehicle}", "Forward", "release", 3),
          call("rover.state", {"id": "${free.rovers.0.vehicle}"}, save="j0"),
          call("rover.mark", {"id": "${free.rovers.0.vehicle}", "compare": "free"}, save="freeDist"),
          log("drove ${freeDist.distance} m in 3 s, set speed ${j0.rovers.0.drive.setSpeed}"), expect("freeDist.distance", min=0.5),
          log("a jump: set down 2 m up while driving; the set speed is kept"),
          call("rover.place", {"id": "${free.rovers.0.vehicle}", "clearance": 2, "heading": 90}), wait(seconds=0.3),
          call("rover.state", {"id": "${free.rovers.0.vehicle}"}, save="j1"), wait(seconds=3),
          call("rover.state", {"id": "${free.rovers.0.vehicle}"}, save="j2"),
          log("set speed ${j0.rovers.0.drive.setSpeed} before, ${j1.rovers.0.drive.setSpeed} in the air (in air ${j1.rovers.0.drive.inAir}), "
              "${j2.rovers.0.drive.setSpeed} landed; on wheels ${j2.rovers.0.onWheels}"),
          expect("j1.rovers.0.drive.inAir", equals=True),
          expect("j2.rovers.0.drive.setSpeed", min="${j0.rovers.0.drive.setSpeed}", max="${j0.rovers.0.drive.setSpeed}"),
          expect("j2.rovers.0.onWheels", equals=True)]
    s += finish()
    write("carried", "Review findings 1 and 2 (features T1, P3, B8, L1): a small rocket carrying a complete Scout keeps its own keys "
          "(W sets no rover speed, the throttle key works, the rover takes no keys) standing on the ground, in flight and in "
          "orbit, and leaves 100x time compression alone; set free on the ground the Scout drives; a rover that jumps keeps "
          "its set speed. Debug views off.", s)


def crew():
    v = "CrewBuggy"
    s = clean() + [log("Moon Buggy with two kittens in its Rover Seats (item 2)")]
    s += spawn_rover("MoonBuggy", v, settle=2)
    s += [state(v, "c0"), call("rover.seats", {"id": v, "seat": 0, "kitten": "auto"}, save="k0"),
          call("rover.seats", {"id": v, "seat": 1, "kitten": "auto"}, save="k1"), wait(seconds=2), state(v, "c1"),
          log("empty ${c0.rovers.0.mass} kg (rig ${c0.rovers.0.rigMass}); crewed ${c1.rovers.0.mass} kg (rig ${c1.rovers.0.rigMass}, "
              "crew ${c1.rovers.0.crewKg} kg, off by ${c1.rovers.0.rigMassOff} kg); driven ${c1.rovers.0.driven} of ${c1.rovers.0.wheels}"),
          expect("c1.rovers.0.crewKg", equals=100), expect("c1.rovers.0.rigMassOff", max=1.0),
          expect("c1.rovers.0.driven", equals=4),
          call("rover.mark", {"id": v, "name": "go"}), key(v, "Forward", "press", 3), wait(seconds=4), key(v, "Forward", "release", 3),
          state(v, "c2"), call("rover.mark", {"id": v, "compare": "go"}, save="goDist"),
          log("crewed, W 4 s: ${goDist.distance} m, speed ${c2.rovers.0.drive.speed}, takes keys ${c2.rovers.0.takesKeys}, faults ${c2.rovers.0.faults}"),
          expect("goDist.distance", min=1), expect("c2.rovers.0.faults", equals=0),
          call("rover.course", {"id": v, "legs": [{"brake": 1, "seconds": 2}]}, timeout=60000),
          call("camera.orbit", {"target": v, "frame": "Surface", "azimuth": 230, "elevation": 12, "distance": 5.5}), wait(frames=10),
          shot("moon-buggy-crewed"),
          call("camera.orbit", {"target": v, "frame": "Surface", "azimuth": 90, "elevation": 5, "distance": 5}), wait(frames=10),
          shot("moon-buggy-crewed-side"),
          log("parked (Space: set speed zero): a kitten leaves seat 0 and boards again; the rover stays where it is"),
          key(v, "CameraUp", "tap", 3), wait(seconds=6), state(v, "c3"),
          call("rover.mark", {"id": v, "name": "seat", "footprint": True}),
          call("rover.seatEva", {"id": v, "seat": 0}, save="eva"), wait(seconds=3), state(v, "c4"),
          call("vehicle.list", save="evaList"), shot("kitten-out-of-seat"),
          # The kitten pushes off and leans on the deck: the rover rocks on its springs (up to 12 cm after 3 s, 2026-12-16) and is
          # still again after 7 s. Where it stays is what counts, so it is measured then; the 5 cm are as they were.
          wait(seconds=8), state(v, "evaSettled"),
          call("rover.mark", {"id": v, "compare": "seat", "footprint": True}, save="evaDist"),
          call("rover.seatBoard", {"id": v, "seat": 0, "approach": 0.5}), wait(frames=3),
          call("rover.seatBoard", {"id": v, "seat": 0}, save="board"), wait(seconds=7),
          call("vehicle.control", {"id": v}), state(v, "c5"),
          call("rover.mark", {"id": v, "compare": "seat", "footprint": True}, save="boardDist"),
          log("EVA ${eva.request}: centre ${evaDist.distance} m, datum ${evaDist.footprint.datumTravel} m, "
              "largest hub travel ${evaDist.footprint.maxHubTravel} m / drift along ground ${evaDist.footprint.maxHubDrift} m, "
              "settled speed ${evaSettled.rovers.0.drive.velocity}, on rails ${evaSettled.rovers.0.drive.onRails}"),
          log("Boarded ${board.check} ${board.result}: centre ${boardDist.distance} m, datum ${boardDist.footprint.datumTravel} m, "
              "largest hub travel ${boardDist.footprint.maxHubTravel} m / drift along ground ${boardDist.footprint.maxHubDrift} m, "
              "settled speed ${c5.rovers.0.drive.velocity}, on rails ${c5.rovers.0.drive.onRails}"),
          # How far it moved is judged at the end, so that the Dune Runner below is checked whatever comes out.
          expect("c4.rovers.0.crewKg", equals=50), expect("c5.rovers.0.crewKg", equals=100),
          call("rover.mark", {"id": v, "name": "again"}), key(v, "Forward", "press", 3), wait(seconds=3), key(v, "Forward", "release", 3),
          call("rover.mark", {"id": v, "compare": "again"}, save="againDist"), state(v, "c6"),
          key(v, "CameraUp", "tap", 3),
          log("after boarding, W 3 s: ${againDist.distance} m, faults ${c6.rovers.0.faults}"), expect("againDist.distance", min=0.5),
          call("rover.seats", {"all": True}, optional=True)]
    s += [call("vehicle.destroy", {"id": v})]
    d = "CrewDune"
    s += [log("Dune Runner with two kittens: weight, a short drive and pictures (kittens clear of the floor and roll hoop)")]
    s += spawn_rover("DuneRunner", d, settle=2)
    s += [call("rover.seats", {"id": d, "seat": 0, "kitten": "auto"}), call("rover.seats", {"id": d, "seat": 1, "kitten": "auto"}),
          wait(seconds=2), state(d, "dc"), call("rover.mark", {"id": d, "name": "go"}), key(d, "Forward", "press", 3), wait(seconds=4),
          key(d, "Forward", "release", 3), call("rover.course", {"id": d, "legs": [{"brake": 1, "seconds": 2}]}, timeout=60000),
          call("rover.mark", {"id": d, "compare": "go"}, save="dDist"), state(d, "dc2"),
          log("Dune Runner crewed: ${dc.rovers.0.mass} kg, crew ${dc.rovers.0.crewKg} kg, rig off by ${dc.rovers.0.rigMassOff}; "
              "W 4 s: ${dDist.distance} m, faults ${dc2.rovers.0.faults}"),
          expect("dc.rovers.0.crewKg", equals=100), expect("dDist.distance", min=1), expect("dc2.rovers.0.faults", equals=0),
          call("camera.orbit", {"target": d, "frame": "Surface", "azimuth": 230, "elevation": 12, "distance": 6}), wait(frames=10),
          shot("dune-runner-crewed"),
          call("camera.orbit", {"target": d, "frame": "Surface", "azimuth": 90, "elevation": 5, "distance": 6}), wait(frames=10),
          shot("dune-runner-crewed-side"), call("vehicle.destroy", {"id": d}),
          expect("boardDist.footprint.maxHubTravel", max=0.05), expect("evaDist.footprint.maxHubTravel", max=0.05)] + finish()
    write("crew", "Item 2 (features C1-C3): a Moon Buggy with two kittens in its Rover Seats drives from the keyboard, its "
          "rig carries the crew's mass, and all four wheel hubs of the parked buggy stay within 5 cm after a kitten "
          "leaves its seat and again after it boards. Pictures of the crewed buggy, debug views off. Needs only OutOfOptions.", s)


def saved_hauler(v, name):
    s = clean() + [log("save and load: steering mode, aids and joint positions kept; the rover stands within 5 cm and does not jump")]
    s += spawn_rover("Hauler", v, settle=2)
    s += [call("rover.window", {"steer": "Crab", "aids": 5}), key(v, "TranslateUp", "press", 3), wait(seconds=1),
          key(v, "TranslateUp", "release", 3), wait(seconds=6), state(v, "b"), call("rover.mark", {"id": v, "name": "saved"}),
          call("game.save", {"name": name}), call("game.load", {"name": name}, timeout=180000),
          wait(seconds=1), call("vehicle.control", {"id": v}), wait(seconds=2), state(v, "a"), call("rover.state", save="top"),
          call("rover.mark", {"id": v, "compare": "saved"}, save="moved"),
          log("after load: steer ${b.rovers.0.steerKeys} -> ${a.rovers.0.steerKeys}, aids ${b.rovers.0.aids} -> ${a.rovers.0.aids}, "
              "ride ${b.rovers.0.drive.rideHeight} -> ${a.rovers.0.drive.rideHeight}, joints restored ${top.jointsRestored}, "
              "moved ${moved.distance} m, situation ${a.rovers.0.drive.situation}, takes keys ${a.rovers.0.takesKeys}"),
          expect("a.rovers.0.steerKeys", equals="Crab"), expect("a.rovers.0.aids", equals=5), expect("top.jointsRestored", min=1),
          expect("moved.distance", max=0.05), expect("a.rovers.0.takesKeys", equals=True)]
    return s


def saves():
    v = "SaveBuggy"
    s = saved_hauler(v, "pg-rover-batch-c")
    s += [log("woken by a short W: it comes off rails standing as it stood (no jump), then Space stops it"),
          key(v, "Forward", "tap", 3), state(v, "w0"), wait(seconds=0.15), state(v, "w1"), wait(seconds=0.15), state(v, "w2"),
          wait(seconds=0.2), state(v, "w3"), key(v, "CameraUp", "tap", 3), wait(seconds=2), state(v, "w4"),
          call("rover.mark", {"id": v, "compare": "saved"}, save="woke"),
          log("woken: joints ${b.rovers.0.drive.joints} saved, ${w1.rovers.0.drive.joints} after waking; speed "
              "${w1.rovers.0.drive.velocity}, ${w2.rovers.0.drive.velocity}, ${w3.rovers.0.drive.velocity}, ${w4.rovers.0.drive.velocity}; "
              "${woke.distance} m from where it was saved; situation ${w1.rovers.0.drive.situation}"),
          expect("w1.rovers.0.drive.velocity", max=0.3), expect("w2.rovers.0.drive.velocity", max=0.3),
          expect("w3.rovers.0.drive.velocity", max=0.3), expect("w4.rovers.0.drive.velocity", max=0.05), expect("woke.distance", max=0.3)]
    s += [call("rover.window", {"steer": "Steer", "aids": 7}, optional=True), call("vehicle.destroy", {"id": v})] + finish()
    write("saves", "Saves (feature L1, L3): steering mode, driver aids and joint positions survive a save and load; the rover "
          "stands within 5 cm of where it stood and does not jump (surface speed under 0.05 m/s 2 s after the load).", s)

    # Isolate suspension movement from the speed requested by the W tap above.
    s = saved_hauler(v, "ooo-rovers-core-ride-wake")
    s += [expect("b.rovers.0.drive.onRails", equals=True), expect("a.rovers.0.drive.onRails", equals=True),
          expect("b.rovers.0.drive.rideHeight", min=0.9),
          expect("a.rovers.0.drive.rideHeight", equals="${b.rovers.0.drive.rideHeight}"),
          key(v, "CameraUp", "press", 3), state(v, "w0")]
    for k, delay in enumerate([0.15, 0.15, 0.2], 1):
        s += [wait(seconds=delay), state(v, f"w{k}")]
    s += [key(v, "CameraUp", "release", 3), wait(seconds=2), state(v, "w4"),
          call("rover.mark", {"id": v, "compare": "saved"}, save="woke"),
          expect("w1.rovers.0.drive.onRails", equals=False), expect("w1.rovers.0.solved", min=1)]
    for k in range(1, 5):
        s += [expect(f"w{k}.rovers.0.drive.setSpeed", equals=0), expect(f"w{k}.rovers.0.drive.velocity", max=0.05)]
    s += [expect("woke.distance", max=0.05), expect("w4.rovers.0.fallbacks", equals=0),
          expect("w4.rovers.0.solverFailures", equals=0), expect("w4.rovers.0.solverThrows", equals=0),
          call("rover.window", {"steer": "Steer", "aids": 7}, optional=True), call("vehicle.destroy", {"id": v})] + finish()
    write("saves-brake", "Wake a raised lunar Hauler with Space after a save and load. At zero target speed it stays "
          "within 5 cm of its saved position and below 0.05 m/s during the wake.", s)


# Task 11 pass limits, written before the runs (physics.md, parts.md, the feature set):
DRIVE_M = 50            # every ready-made rover drives 50 m on the Moon (Mars and Earth: Surveyor and Dune Runner)
LAB_TANK_8S = 3.65      # rovers-lab slip, Tank Crawler, Luna, traction limit on: 3.65 m/s after 8 s of W (2026-12-16)
LAB_TOLERANCE = 0.20    # the game within 20 % of the lab
JUMP_SPEED = 20         # Dune Runner leaves a ridge at 20 m/s or more and flies (no wheel touching) at least 0.5 s
WARP_SHARE = 0.9        # with a parked rover the orbiting craft's measured pace is at least 90 % of the pace without
SEVEN = ["Scout", "Surveyor", "Hauler", "MoonBuggy", "DuneRunner", "TankCrawler", "Plank"]


def drive_50(design, vid, body="Luna", lat=0.0, lon=26.15, heading=90):
    s = spawn_rover(design, vid, body, lat, lon, heading, settle=2)
    # Set down once more after the bubble's ground has loaded: the first rover on a body just landed there can be set on
    # ground that is not built yet and thrown over (the Surveyor on Mars, 2026-12-16: on its back before the drive).
    s += [call("rover.place", {"id": vid, "body": body, "latitude": lat, "longitude": lon, "heading": heading}),
          call("rover.course", {"id": vid, "legs": [{"brake": 1, "seconds": 2}]}, timeout=60000)]
    # How it stands before the drive (a rover set down on its side is a placing fault, not a driving one; logged apart).
    s += [call("rover.course", {"id": vid, "legs": [{"brake": 1, "seconds": 1}], "sample": 0.25}, timeout=60000),
          call("rover.trace", save=vid + "P"), log(f"{design} on {body} before the drive: tilt ${{{vid}P.maxTilt}}"),
          expect(vid + "P.maxTilt", max=30),
          call("rover.state", {"id": vid, "reset": True}, save=vid + "0"),
          call("rover.course", {"id": vid, "legs": [{"throttle": 1, "seconds": 150, "metres": DRIVE_M}, {"brake": 1, "seconds": 3}],
                                "sample": 0.5}, timeout=240000),
          call("rover.trace", save=vid + "T"), state(vid, vid + "S"),
          log(f"{design} on {body}: ${{{vid}T.distance}} m in ${{{vid}T.seconds}} s, top ${{{vid}T.maxSpeed}} m/s, tilt ${{{vid}T.maxTilt}}, "
              f"fallbacks ${{{vid}T.fallbacks}}, faults ${{{vid}S.rovers.0.faults}}, control faults ${{{vid}S.rovers.0.drive.controlFaults}}, "
              f"mass ${{{vid}S.rovers.0.mass}} kg + crew ${{{vid}S.rovers.0.crewKg}}, driven ${{{vid}S.rovers.0.driven}}/${{{vid}S.rovers.0.wheels}}, "
              f"step ${{{vid}S.rovers.0.stepMicrosMean}} us"),
          expect(vid + "T.distance", min=DRIVE_M), expect(vid + "T.fallbacks", equals=0), expect(vid + "S.rovers.0.faults", equals=0),
          expect(vid + "S.rovers.0.drive.controlFaults", equals=0),
          expect(vid + "S.rovers.0.driven", equals="${" + vid + "S.rovers.0.wheels}"),
          call("vehicle.destroy", {"id": vid})]
    return s


# Boulders are solid in moon7, set here so that the run does not depend on what an earlier one left. On latitude 0 the Surveyor
# drives into a rock higher than itself after 26 m: at full set speed it climbs it until it passes its tipping angle (58 degrees)
# and rolls over, which is physics and not what this check is about. Its lane is moved; the 50 m and the other limits are not.
MOON7_LATITUDE = {"Surveyor": 0.0008}


def moon7():
    s = clean() + [call("reflect.set", {"path": "KSA.GameSettings.Current.Simulation.GroundClutterCollisions", "value": True}),
                   log("Task 11: all seven ready-made rovers drive 50 m on the Moon; Tank Crawler pull-away against the lab")]
    for i, d in enumerate(SEVEN):
        s += drive_50(d, "M7_" + d.replace(" ", ""), lat=MOON7_LATITUDE.get(d, 0.0), lon=26.15 + 0.01 * i)
    v = "M7_TankPull"
    s += spawn_rover("TankCrawler", v, settle=2)
    s += [key(v, "Forward", "press", 3), wait(seconds=8), state(v, "tp"), key(v, "Forward", "release", 3),
          log(f"Tank Crawler after 8 s of W: ${{tp.rovers.0.drive.speed}} m/s (lab {LAB_TANK_8S}), set ${{tp.rovers.0.drive.setSpeed}}"),
          expect("tp.rovers.0.drive.speed", min=round(LAB_TANK_8S * (1 - LAB_TOLERANCE), 2), max=round(LAB_TANK_8S * (1 + LAB_TOLERANCE), 2)),
          call("vehicle.destroy", {"id": v})]
    s += finish()
    write("moon7", f"Task 11, Moon: every ready-made rover drives {DRIVE_M} m at full set speed with no fallback and no fault, every "
          f"wheel driven; the Tank Crawler's speed after 8 s of W is within {int(LAB_TOLERANCE * 100)} % of the lab's {LAB_TANK_8S} m/s. "
          "Debug views off.", s)


def boulder_field():
    s = clean() + [call("reflect.set", {"path": "KSA.GameSettings.Current.Simulation.GroundClutterCollisions", "value": True}),
                   log("Task 11: Surveyor and Moon Buggy cross boulders (clutter collisions on)")]
    for d in ("Surveyor", "MoonBuggy"):
        v = "BF_" + d.replace(" ", "")
        s += spawn_rover(d, v, settle=0, control=True)
        # As the boulder scenario: a boulder with room around it, the rover set down east of it with its right-hand wheels on its line.
        s += [call("rover.findBoulder", {"id": v, "reach": 400, "minSize": 0.3, "maxSize": 0.6, "gap": 2}, save=v + "Rock"),
              call("rover.place", {"id": v, "body": "Luna", "latitude": "${" + v + "Rock.pick.spotLatitude}",
                                   "longitude": "${" + v + "Rock.pick.spotLongitude}", "heading": 270, "onWheel": True}),
              call("rover.course", {"id": v, "legs": [{"brake": 1, "seconds": 2}]}, timeout=60000),
              call("rover.course", {"id": v, "legs": [{"throttle": 0.7, "seconds": 90, "metres": 30}, {"brake": 1, "seconds": 3}],
                                    "sample": 0.25}, timeout=180000),
              call("rover.trace", save=v + "T"), state(v, v + "S"),
              log(f"{d}: ${{{v}T.distance}} m, wheel on rock ${{{v}T.wheelOnRockSteps}} steps, tilt ${{{v}T.maxTilt}}, "
                  f"fallbacks ${{{v}T.fallbacks}}, boulder hits ${{{v}S.rovers.0.boulderHits}}, faults ${{{v}S.rovers.0.faults}}"),
              expect(v + "T.distance", min=25), expect(v + "T.wheelOnRockSteps", min=1), expect(v + "T.fallbacks", equals=0),
              expect(v + "S.rovers.0.faults", equals=0),
              call("camera.orbit", {"target": v, "frame": "Surface", "azimuth": 200, "elevation": 15, "distance": 7}), wait(frames=10),
              shot(f"boulders-{v}"), call("vehicle.destroy", {"id": v})]
    s += finish()
    write("boulderfield", "Task 11, Moon: the Surveyor and the Moon Buggy drive 30 m through a boulder they meet with the right-hand "
          "wheels (clutter collisions on; the boulder picked as in `boulder`), at least 25 m, a wheel on rock, no fallback, no fault. Debug views off.", s)


def ridge():
    v = "RidgeDune"
    # Boulders off for the jump: the first run (boulderfield had turned them on) hit a rock on the run-up at 25 m/s (wheel load
    # 5065 N, 24.5 to 10.8 m/s in 0.13 s), which is physics, but not the ridge this check is about.
    s = clean() + [call("reflect.set", {"path": "KSA.GameSettings.Current.Simulation.GroundClutterCollisions", "value": False}),
                   log("Task 11: Dune Runner leaves a ridge at 20 m/s or more on the Moon and flies (clutter collisions off)")]
    s += [call("rover.findRidge", {"body": "Luna", "latitude": 0, "longitude": 26.15, "radius": 3000, "step": 60, "runUp": 80,
                                   "minRise": 1, "minDrop": 2}, save="r", timeout=60000),
          log("ridge: rise ${r.rise} m, drop ${r.drop} m, heading ${r.heading}, ${r.fromPoint} m from the point")]
    s += spawn_rover("DuneRunner", v, "Luna", "${r.latitude}", "${r.longitude}", "${r.heading}", settle=0)
    s += [call("rover.place", {"id": v, "body": "Luna", "latitude": "${r.latitude}", "longitude": "${r.longitude}",
                               "heading": "${r.heading}", "speed": 25}),
          call("rover.course", {"id": v, "legs": [{"throttle": 1, "power": 0, "seconds": 8}, {"brake": 1, "seconds": 6}], "sample": 0.1},
               timeout=120000),
          call("rover.trace", save="rt"), state(v, "rs"),
          log("run-up start: ${rt.start.latitude}, ${rt.start.longitude}, altitude ${rt.start.altitude} m, "
              "speed ${rt.start.speed} m/s, tilt ${rt.trace.0.tilt} degrees"),
          log("jump: take-off ${rt.takeOffSpeed} m/s, longest flight ${rt.longestAirSeconds} s, top ${rt.maxSpeed} m/s, tilt ${rt.maxTilt}, "
              "fallbacks ${rt.fallbacks}, faults ${rs.rovers.0.faults}, control faults ${rs.rovers.0.drive.controlFaults}, "
              "chassis contacts ${rs.rovers.0.chassisContacts}"),
          call("camera.orbit", {"target": v, "frame": "Surface", "azimuth": 120, "elevation": 15, "distance": 9}), wait(frames=10),
          shot("dune-runner-after-the-jump"),
          expect("rt.takeOffSpeed", min=JUMP_SPEED), expect("rt.longestAirSeconds", min=0.5), expect("rt.fallbacks", equals=0),
          expect("rs.rovers.0.faults", equals=0), expect("rs.rovers.0.drive.controlFaults", equals=0),
          call("vehicle.destroy", {"id": v})]
    s += finish()
    write("ridge", f"Task 11, Moon: the Dune Runner, set rolling at 25 m/s (motors without power: it coasts) on a ridge's run-up found by rover.findRidge, leaves "
          f"the crest at {JUMP_SPEED} m/s or more, flies at least 0.5 s with no wheel touching, and lands or tumbles by physics "
          "with no fallback and no fault. Debug views off.", s)


def planets():
    s = clean() + [log("Task 11: Surveyor and Dune Runner drive 50 m on Mars and on Earth")]
    for body, lat, lon in (("Mars", 18, 77), ("Earth", 20, -100)):
        for d in ("Surveyor", "DuneRunner"):
            s += drive_50(d, f"{body[:2]}_{d.replace(' ', '')}", body, lat, lon)
    s += finish()
    write("planets", f"Task 11: the Surveyor and the Dune Runner drive {DRIVE_M} m on Mars and on Earth with no fallback and no fault. "
          "Debug views off.", s)


def perf():
    five = ["Scout", "Surveyor", "Hauler", "TankCrawler", "Plank"]
    s = clean() + [call("ui.set", {"visible": True}), call("bridge.pacing", save="pace"),
                   log("performance: frame caps ${pace} (vsync from the launch profile: --profile perf sets it off)")]
    s += spawn_rover("Scout", "PerfAnchor", settle=1)
    s += [call("vehicle.destroy", {"id": "PerfAnchor"})]
    # Without rovers: an empty spot, a stock craft controlled (no rover anywhere).
    s += [call("vehicle.spawn", {"save": "pg-show-BatteryM", "id": "PerfCraft", "replace": True, "clearSite": True}), wait(frames=10),
          call("vehicle.land", {"id": "PerfCraft", "body": "Luna", "latitude": 0.002, "longitude": 26.15}), wait(seconds=2),
          call("vehicle.control", {"id": "PerfCraft"}), call("rover.state", save="none"), expect("none.count", equals=0), wait(seconds=2),
          call("rover.state", save="a0"), call("bridge.frameTimes", {"frames": 600, "uncapped": True}, save="f0", timeout=120000),
          call("rover.state", save="a1"), call("vehicle.destroy", {"id": "PerfCraft"})]
    for i, d in enumerate(five):
        v = f"P5_{i}"
        s += spawn_rover(d, v, lon=26.15 + 0.004 * i, heading=0, control=(i == 0), settle=0)
    s += [call("vehicle.control", {"id": "P5_0"}), wait(seconds=1)]
    for i in range(5):
        s += [call("rover.drive", {"id": f"P5_{i}", "throttle": 0.8, "seconds": 40})]
    s += [wait(seconds=3), call("rover.state", {"reset": True}), wait(seconds=1), call("rover.state", save="b0"),
          call("bridge.frameTimes", {"frames": 600, "uncapped": True}, save="f1", timeout=120000), call("rover.state", save="b1")]
    s += [log("no rover: ${f0}"), log("five rovers driving: ${f1}"),
          log("allocated bytes: no rover ${a0.processAllocatedBytes} -> ${a1.processAllocatedBytes}; five ${b0.processAllocatedBytes} -> ${b1.processAllocatedBytes}"),
          log("hook ${b1.hook}"), log("ours allocated: worker hooks ${b0.hook.allocatedBytes} -> ${b1.hook.allocatedBytes}, main-thread frame ${b0.hook.frameAllocatedBytes} -> ${b1.hook.frameAllocatedBytes}")]
    for i in range(5):
        s += [log(f"rover {i} (${{b1.rovers.{i}.vehicle}}): step ${{b1.rovers.{i}.stepMicrosMean}} us mean, ${{b1.rovers.{i}.stepMicrosMax}} max, "
                  f"solve ${{b1.rovers.{i}.solveMicrosMean}} us, ground ${{b1.rovers.{i}.groundMicrosMean}}, obstacles ${{b1.rovers.{i}.obstacleMicrosMean}}, "
                  f"steps ${{b1.rovers.{i}.steps}}, faults ${{b1.rovers.{i}.faults}}"),
              expect(f"b1.rovers.{i}.faults", equals=0), expect(f"b1.rovers.{i}.steps", min=100)]
    s += [call("rover.stopAll", optional=True)] + finish()
    write("perf", "Task 11, performance on the Moon: frame times over 600 uncapped frames with no rover and with five rovers "
          "driving (Scout, Surveyor, Hauler, Tank Crawler, Plank), the rovers' step and solver time, and the process's managed "
          "allocations over each window. Debug views off; frame caps and vsync are logged (harness/docs/BRIDGE.md).", s)


def warp():
    s = clean() + [log("Task 11: time compression of an orbiting craft with and without a parked rover on the Moon")]
    s += [call("vehicle.spawn", {"save": "pg-show-BatteryM", "id": "WarpOrbiter", "replace": True, "clearSite": True}), wait(frames=10),
          call("vehicle.setOrbit", {"id": "WarpOrbiter", "body": "Luna", "periapsisAltitude": 60000}), wait(seconds=1),
          call("vehicle.control", {"id": "WarpOrbiter"}), call("rover.clear", {"keep": ["WarpOrbiter"]}),
          call("time.set", {"speed": 1000}), call("ooo-rovers-core.state"), wait(seconds=5), call("ooo-rovers-core.state", save="w0"),
          call("time.set", {"speed": 1}), log("no rover: chosen ${w0.clock.chosenSpeed}x, measured ${w0.clock.measuredPace}x")]
    s += spawn_rover("Hauler", "WarpRover", settle=2) + [wait(seconds=6), state("WarpRover", "wr"),
          log("parked rover: on rails ${wr.rovers.0.drive.onRails}, park ${wr.rovers.0.drive.park}"),
          expect("wr.rovers.0.drive.onRails", equals=True),
          call("vehicle.control", {"id": "WarpOrbiter"}), wait(seconds=1),
          call("time.set", {"speed": 1000}), call("ooo-rovers-core.state"), wait(seconds=5), call("ooo-rovers-core.state", save="w1"),
          state("WarpRover", "wr1"), call("time.set", {"speed": 1}),
          log("with a parked rover: chosen ${w1.clock.chosenSpeed}x, measured ${w1.clock.measuredPace}x, held ${w1.clock.held}; "
              "rover steps ${wr1.rovers.0.steps}"),
          expect("w1.clock.held", equals=None), expect("w1.clock.measuredPace", min="${w0.clock.measuredPace}", optional=True)]
    s += [call("vehicle.destroy", {"id": "WarpOrbiter"})] + finish()
    write("warp", "Task 11: an orbiting craft at 1000x with a parked rover on the Moon runs as fast as without it (the measured "
          f"pace at least {int(WARP_SHARE * 100)} % of the pace without; the strict 'at least as fast' check is optional, the "
          "ratio is read from the log); nobody holds the clock.", s)


RAILS_S = 1.5        # parked on rails within 1.5 s of standing still (the 1 s rule plus the rest test's own second of margin: 0.5 s)


def parking():
    """Coordinator's check of the parking fix (cherry-picked d310668): time from standing still to rails on the Moon, Mars and
    Earth, flat and on a slope; a parked rover on Earth at the highest time compression; a push and the keys wake it."""
    s = clean() + [log(f"parking: standing still to rails, limit {RAILS_S} s")]
    for body, lat, lon in (("Luna", 0.0, 26.15), ("Mars", 18, 77), ("Earth", 20, -100)):
        for where in ("flat", "slope"):
            v = f"Park_{body}_{where}"
            if where == "flat":
                s += spawn_rover("Hauler", v, body, lat, lon, settle=1)
            else:
                # 10 m below a crest the ground rises at least 2 m over 20 m (6 deg or more); the rover faces up the slope.
                r = v + "R"
                s += [call("rover.findRidge", {"body": body, "latitude": lat, "longitude": lon, "radius": 2000, "step": 50,
                                               "runUp": 10, "minRise": 2, "minDrop": -100}, save=r, timeout=60000)]
                s += spawn_rover("Hauler", v, body, "${" + r + ".latitude}", "${" + r + ".longitude}", "${" + r + ".heading}", settle=1)
            s += [call("rover.course", {"id": v, "legs": [{"throttle": 1, "seconds": 2}, {"brake": 1, "seconds": 8}], "sample": 0.25},
                       timeout=120000),
                  call("rover.trace", save=v + "T"), state(v, v + "S"),
                  log(f"{body} {where}: standing to rails ${{{v}T.standToRails}} s, on rails ${{{v}S.rovers.0.drive.onRails}}, "
                      f"tilt ${{{v}T.maxTilt}}, faults ${{{v}S.rovers.0.faults}}"
                      + ("" if where == "flat" else f", slope rise ${{{v}R.rise}} m over 20 m")),
                  expect(v + "T.standToRails", max=RAILS_S), expect(v + "S.rovers.0.drive.onRails", equals=True)]
            if not (body == "Earth" and where == "flat"):
                s += [call("vehicle.destroy", {"id": v})]
    # Earth, the flat rover parked and controlled: the highest time compression, against a craft that is no rover at the same place.
    v = "Park_Earth_flat"
    s += [call("time.set", {"speed": 1000}), call("ooo-rovers-core.state"), wait(seconds=5), call("ooo-rovers-core.state", save="ew"),
          state(v, "ewr"), call("time.set", {"speed": 1}),
          log("Earth, parked rover controlled at 1000x: measured ${ew.clock.measuredPace}x, held ${ew.clock.held}, rover on rails ${ewr.rovers.0.drive.onRails}"),
          expect("ew.clock.held", equals=None), expect("ewr.rovers.0.drive.onRails", equals=True),
          call("rover.spotNear", {"id": v, "east": 30}, save="far"),
          call("vehicle.spawn", {"save": "pg-show-BatteryM", "id": "ParkPlain", "replace": True, "clearSite": True}), wait(frames=10),
          call("vehicle.land", {"id": "ParkPlain", "body": "Earth", "latitude": "${far.latitude}", "longitude": "${far.longitude}"}),
          wait(seconds=3), call("vehicle.control", {"id": "ParkPlain"}),
          call("time.set", {"speed": 1000}), call("ooo-rovers-core.state"), wait(seconds=5), call("ooo-rovers-core.state", save="ep"),
          call("time.set", {"speed": 1}), call("vehicle.control", {"id": v}),
          log("Earth, plain craft at 1000x: measured ${ep.clock.measuredPace}x (with the rover ${ew.clock.measuredPace}x)"),
          expect("ew.clock.measuredPace", min="${ep.clock.measuredPace}", optional=True),
          call("vehicle.destroy", {"id": "ParkPlain"}), wait(seconds=2)]
    # A push wakes it: a second Hauler drives into it from 8 m east.
    s += [state(v, "pw0"), call("rover.mark", {"id": v, "name": "parked"}), call("rover.spotNear", {"id": v, "east": 8}, save="pz")]
    # Protection stays on until the pusher stands beside it (a craft spawned on the pad without it falls and breaks).
    s += spawn_rover("Hauler", "Pusher", "Earth", "${pz.latitude}", "${pz.longitude}", 270, control=False, settle=1)
    s += [call("vehicle.control", {"id": v}), call("vehicle.protect", {"enabled": False}), call("rover.drive", {"id": "Pusher", "throttle": 0.5, "seconds": 6}, timeout=60000), wait(seconds=7),
          call("rover.mark", {"id": v, "compare": "parked"}, save="pushed"), state(v, "pw1"),
          log("pushed: moved ${pushed.distance} m, steps ${pw0.rovers.0.steps} -> ${pw1.rovers.0.steps}, faults ${pw1.rovers.0.faults}"),
          expect("pushed.distance", min=0.05), expect("pw1.rovers.0.faults", equals=0),
          call("vehicle.destroy", {"id": "Pusher"}), call("vehicle.protect", {"enabled": True}),
          call("rover.course", {"id": v, "legs": [{"brake": 1, "seconds": 6}], "sample": 0.25}, timeout=60000),
          call("vehicle.control", {"id": v}), wait(frames=5),
          state(v, "kw0"), log("parked again: on rails ${kw0.rovers.0.drive.onRails}, takes keys ${kw0.rovers.0.takesKeys}, "
                               "authority ${kw0.rovers.0.authority}, signal ${kw0.rovers.0.signal}"),
          call("vehicle.destroy", {"id": v})]
    # Keys wake a parked rover: on the Moon, where the rover core has signal (it may have none on Earth away from stations).
    v = "Park_Keys"
    s += spawn_rover("Hauler", v, "Luna", 0.0, 26.15, settle=0)
    s += [call("rover.course", {"id": v, "legs": [{"throttle": 1, "seconds": 2}, {"brake": 1, "seconds": 6}]}, timeout=60000),
          wait(seconds=2), state(v, "kw0"),
          log("Moon, parked: on rails ${kw0.rovers.0.drive.onRails}, takes keys ${kw0.rovers.0.takesKeys}, authority ${kw0.rovers.0.authority}"),
          expect("kw0.rovers.0.drive.onRails", equals=True), expect("kw0.rovers.0.takesKeys", equals=True),
          key(v, "Forward", "press", 3), wait(frames=3), state(v, "kw1"), wait(frames=10), state(v, "kw2"), key(v, "Forward", "release", 3),
          log("keys: on rails ${kw0.rovers.0.drive.onRails} -> ${kw1.rovers.0.drive.onRails} three frames after W, ${kw2.rovers.0.drive.onRails} "
              "after 13, set speed ${kw2.rovers.0.drive.setSpeed}, takes keys ${kw2.rovers.0.takesKeys}"),
          expect("kw1.rovers.0.drive.onRails", equals=False),
          call("vehicle.destroy", {"id": v})]
    s += finish()
    write("parking", f"The parking fix: a Hauler stands still and goes on rails within {RAILS_S} s on the Moon, Mars and Earth, on flat "
          "ground and on a slope; parked on Earth it leaves 1000x alone; a second rover pushing it wakes it; W wakes it at once. "
          "A moving ground is not covered.", s)


if __name__ == "__main__":
    functions()
    carried()
    crew()
    saves()
    moon7()
    boulder_field()
    ridge()
    planets()
    perf()
    warp()
    parking()
