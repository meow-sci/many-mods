"""Writes the rover scenarios of Batch C (docs/game-tests.md): functions.json (keys, HUD drag, wait at zero, losing parts,
power, parking time) and the others below. Pass limits come from physics.md, parts.md and integration.md, written before
the run. Run: python3 tests/game/make-batch-c.py (from mods/pre-game)."""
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
    s += [log("wait at zero, forward to back and back to forward"), key(v, "Forward", "press", 3), wait(seconds=1.0),
          key(v, "Forward", "release", 3), state(v, "z0"), key(v, "Backward", "press", 3), wait(seconds=2.2),
          key(v, "Backward", "release", 3), state(v, "z1"), key(v, "Forward", "press", 3), wait(seconds=1.6),
          key(v, "Forward", "release", 3), state(v, "z2"),
          log("set speed ${z0.rovers.0.drive.setSpeed} -> ${z1.rovers.0.drive.setSpeed} (wait ${z1.rovers.0.drive.lastZeroWait} s) "
              "-> ${z2.rovers.0.drive.setSpeed} (wait ${z2.rovers.0.drive.lastZeroWait} s)"),
          expect("z0.rovers.0.drive.setSpeed", min=0.2), expect("z1.rovers.0.drive.setSpeed", max=-0.1),
          expect("z1.rovers.0.drive.lastZeroWait", min=0.2, max=0.35), expect("z2.rovers.0.drive.setSpeed", min=0.05),
          expect("z2.rovers.0.drive.lastZeroWait", min=0.2, max=0.35),
          call("rover.course", {"id": v, "legs": [{"brake": 1, "seconds": 2}]}, timeout=60000)]

    # HUD drag: grab the HUD away from its bar, move 300 px left and 200 px up, let go.
    s += [log("HUD drag"), call("rover.hudReset", optional=True), wait(frames=5), state(v, "h0"),
          call("ui.pointer", {"x": "${h0.rovers.0.drive.hudGrip.0}", "y": "${h0.rovers.0.drive.hudGrip.1}"}), wait(frames=3),
          call("ui.pointer", {"x": "${h0.rovers.0.drive.hudGrip.0}", "y": "${h0.rovers.0.drive.hudGrip.1}", "down": True}), wait(frames=3),
          call("ui.pointer", {"x": "${h0.rovers.0.drive.hudGripTarget.0}", "y": "${h0.rovers.0.drive.hudGripTarget.1}"}), wait(frames=3),
          call("ui.pointer", {"x": "${h0.rovers.0.drive.hudGripTarget.0}", "y": "${h0.rovers.0.drive.hudGripTarget.1}", "down": False}),
          wait(frames=5), call("ui.pointer", {"x": 20, "y": 20}), state(v, "h1"),
          log("HUD place ${h0.rovers.0.drive.hudPlace} -> ${h1.rovers.0.drive.hudPlace}, corner grip ${h0.rovers.0.drive.hudGrip} -> ${h1.rovers.0.drive.hudGrip}"),
          expect("h1.rovers.0.drive.hudPlace", exists=True), expect("h1.rovers.0.drive.hudGrip.0", max="${h0.rovers.0.drive.hudGripLess100.0}"),
          expect("h1.rovers.0.drive.hudGrip.1", max="${h0.rovers.0.drive.hudGripLess100.1}"),
          shot("hud-dragged", ui=True), call("rover.hudReset", optional=True)]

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


if __name__ == "__main__":
    functions()
