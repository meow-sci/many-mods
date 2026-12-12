#!/usr/bin/env python3
"""Flies the parkes-flyer test craft from the pad to orbit through the harness, on its own tank, by its own autopilot.

    fly-to-orbit.py <instance folder>      e.g. .harness/instances/the-dish, with the game running (ksa-agent launch)

About ten minutes of flight. It prints the ascent and fails if the craft breaks, runs dry or misses orbit. Controls are
never unlocked: what it does is what a player can do, the Parkes being the only command part on board. The profile:

- straight up to 25 km with the throttle where drag equals weight, some 70 m/s low down: faster is fuel thrown at 64 m
  of dish
- over to 35 degrees above the horizon by 50 km and 14 by 86 km, at full throttle from 45 km, where the second
  sequence (two LR91 Vac) joins in
- the four LR91 Sea off at about 125 t: near empty, their lowest throttle is more than the 5 g a craft this wide takes
- the two LR91 Vac the rest of the way
"""
import json
import math
from pathlib import Path
import socket
import sys

CRAFT = "parkes-flyer"
CONTROLLED = "KSA.Program.ControlledVehicle"
COMPUTER = CONTROLLED + ".FlightComputer"
SEA = range(2, 6)                       # the LR91 Sea in the craft's list of parts
TURN, OVER, FLAT, TARGET = 25e3, 50e3, 86e3, 200e3  # m
MU, EARTH = 3.986e14, 6.371e6
DRAG = 5200.0                           # m2 times its coefficient, as measured in flight
SEA_THRUST, SEA_LOSS, VAC_THRUST = 25.7e6, 1.3e6, 1.85e6  # N: four in vacuum, what the ground's air costs them, two


class Bridge:
    def __init__(self, instance):
        self.endpoint = json.loads((Path(instance) / "agent-bridge" / "endpoint.json").read_text("utf-8-sig"))
        self.stream = socket.create_connection((self.endpoint["host"], self.endpoint["port"])).makefile("rwb")
        self.count = 0

    def __call__(self, name, /, **params):
        self.count += 1
        request = dict(id=self.count, token=self.endpoint["token"], method=name, params=params, timeoutMs=120000)
        self.stream.write((json.dumps(request) + "\n").encode())
        self.stream.flush()
        reply = json.loads(self.stream.readline())
        if not reply["ok"]:
            raise SystemExit(f"FAIL: {name}: {reply['error']}")
        return reply["result"]


def between(x, x0, x1, y0, y1):
    return y0 + (y1 - y0) * (x - x0) / (x1 - x0)


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    game = Bridge(sys.argv[1])
    # Launched from the editor, as a player does: it mixes the tank's contents a little differently than a spawn.
    game("vehicle.spawn", save=CRAFT, id=CRAFT, replace=True, clearSite=True)
    game("vehicle.destroy", id=CRAFT)
    game("editor.open")
    game("editor.load", name=CRAFT)
    flown = game("editor.exit", launch=True)["controlledVehicle"]
    game("time.advance", seconds=3)
    for name, value in (("AttitudeFrame", "EnuBody"), ("AttitudeMode", "Auto"), ("AttitudeTrackTarget", "Custom")):
        game("reflect.set", path=f"{COMPUTER}.{name}", value=value)

    def pitch_to(degrees):  # due east
        game("reflect.set", path=COMPUTER + ".CustomAttitudeTarget", value={"x": 0, "y": math.radians(degrees), "z": 0})

    pitch_to(90)
    game("vehicle.engine", on=True, throttle=1)
    game("vehicle.stage")
    sea, vac, start, printed, most = True, False, None, -99.0, 0.0
    while True:
        v = game("vehicle.info", id=flown)
        if v["parts"] < 11:
            sys.exit("FAIL: it broke up")
        start = v["simTime"] if start is None else start
        time, height, mass, orbit = v["simTime"] - start, v["altitude"], v["mass"]["total"], v["orbit"]
        up, speed, load = v["speed"]["vertical"], v["speed"]["inertial"], v["loads"]["g"]
        low = orbit["periapsisAltitude"] or -EARTH
        most = max(most, load)
        radius = EARTH + height
        gravity = MU / radius ** 2
        weight, drag = mass * gravity, DRAG * v["loads"]["dynamicPressure"]
        thrust = (SEA_THRUST - SEA_LOSS * math.exp(-height / 7600) if sea else 0) + (VAC_THRUST if vac else 0)
        throttle = (drag + weight * (1 + 2.5 * (1 - drag / weight))) / thrust if height < 45e3 else 1.0
        throttle = max(0.1, min(1.0, throttle))
        if height < TURN:
            pitch = 90.0
        elif height < OVER:
            pitch = between(height, TURN, OVER, 90, 35)
        elif height < FLAT and sea:
            pitch = between(height, OVER, FLAT, 35, 14)
        else:  # hold a climb that fades out at the target height
            needed = gravity - (speed ** 2 - up ** 2) / radius + ((TARGET - height) / 100 - up) / 30
            pitch = math.degrees(math.asin(max(-0.5, min(0.9, needed / (thrust * throttle / mass)))))
        pitch_to(pitch)
        game("vehicle.engine", throttle=throttle)
        if not vac and height > 45e3:
            game("vehicle.stage")
            vac = True
        if sea and vac and mass < 125e3:
            for i in SEA:
                game("reflect.call", path=f"{CONTROLLED}.Parts._parts[{i}].PrimarySequenceModule", method="SetIsActive",
                     args=["@" + CONTROLLED, False])
            sea = False
        done = low > 150e3
        if done or time - printed >= 20:
            printed = time
            print(f"{time:4.0f} s  {height / 1e3:5.1f} km  {v['speed']['surface']:5.0f} m/s  {mass / 1e3:6.1f} t  "
                  f"throttle {throttle:.2f}  {load:.2f} g  pitch {v['attitude']['pitch']:.0f}  "
                  f"orbit {low / 1e3:.0f} x {(orbit['apoapsisAltitude'] or 0) / 1e3:.0f} km", flush=True)
        if done:
            break
        if v["mass"]["propellant"] < 50 or time > 900:
            sys.exit("FAIL: no orbit")
        game("time.advance", seconds=1 if low > -1.5e6 or (sea and height > 60e3) else 2, speed=2)
    game("vehicle.engine", on=False)
    print(f"PASS: in orbit with {v['mass']['propellant'] / 1e3:.1f} t of {v['mass']['total'] / 1e3:.1f} t left to burn, "
          f"{most:.2f} g at most")


if __name__ == "__main__":
    main()
