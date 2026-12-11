#!/usr/bin/env python3
"""Spacecat Spiff's thrust-to-weight table (docs/parts-and-tuning.md is generated from its output by hand).

    python3 tools/twr.py [--kitten-kg 170]

Reads the engine numbers from src/Core/SpiffLayout.cs (thrust per rocket at scale 1, minimum throttle, target TWR,
scale limits) and the tank from assets/SpacecatSpiff.xml (outer radius, wall), and prints, per body: the engine
scale SpiffFitting picks, full- and minimum-throttle TWR, the hover throttle and burn times. Game-free: the in-game
numbers come from spiff.state (tests/game/scenarios/transmogrify.json logs them).
"""
from math import pi, sqrt
from pathlib import Path
import argparse
import re
import xml.etree.ElementTree as ET

mod = Path(__file__).resolve().parent.parent
layout = (mod / "src/Core/SpiffLayout.cs").read_text()
def const(name):
    return float(re.search(rf"const double {name} = ([0-9.]+);", layout).group(1))

THRUST_SL, THRUST_VAC = const("EngineThrustSeaLevel"), const("EngineThrustVacuum")
MIN_THROTTLE, TARGET, SMIN, SMAX = const("MinimumThrottle"), const("TargetMaxTwr"), const("MinEngineScale"), const("MaxEngineScale")
FITTED = float(re.search(r"const double FittedMassKg = ([0-9.]+);", (mod / "src/Game/SpiffFitting.cs").read_text()).group(1))

xml = ET.parse(mod / "assets/SpacecatSpiff.xml").getroot()
tank = xml.find(".//SphericalTank")
outer = float(tank.find("OuterRadius").get("M"))
wall = float(tank.find("WallThickness").get("Mm")) / 1000
inert_engine = float(xml.find(".//Part[@Id='SpacecatSpiff_Prefab_FootRocket']/InertMasses/SolidSphereMass/Mass").get("Kg"))
MMH, NTO, MR = 875.0, 1440.0, 1.6            # kg/m3 at room temperature; MMH/NTO mixture ratio (oxidiser/fuel)
density = (1 + MR) / (1 / MMH + MR / NTO)
fuel = 4 / 3 * pi * (outer - wall) ** 3 * density
shell = 4 * pi * outer ** 2 * wall * 2800    # aluminium 2014
ISP_SL, ISP_VAC, G0 = 266.0, 280.0, 9.80665   # from the rocket model (research/engine.py), MMH/NTO at 50 bar, AR 4

BODIES = [  # name, surface gravity m/s2, atmosphere at the surface
    ("Earth", 9.81, True), ("Luna", 1.62, False), ("Mars", 3.71, True), ("Mercury", 3.70, False),
    ("Ceres-sized", 0.28, False),
]

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--kitten-kg", type=float, default=170.0, help="EVA kitten with a full MMU, before fitting")
    args = parser.parse_args()
    wet = args.kitten_kg + shell + fuel + 2 * inert_engine
    print(f"tank: {fuel:.1f} kg MMH/NTO (density {density:.0f} kg/m3), shell {shell:.1f} kg; rockets {inert_engine} kg each;"
          f" kitten {args.kitten_kg:.0f} kg -> {wet:.1f} kg fitted (SpiffFitting assumes +{FITTED:.0f} kg)")
    print("| Body | g (m/s²) | Engine scale | TWR full | TWR min | Hover throttle | Full burn (s) | Hover burn (s) |")
    print("|---|---|---|---|---|---|---|---|")
    for name, g, atmosphere in BODIES:
        per = THRUST_SL if atmosphere else THRUST_VAC
        isp = ISP_SL if atmosphere else ISP_VAC
        scale = min(max(sqrt(TARGET * (args.kitten_kg + FITTED) * g / (2 * per)), SMIN), SMAX)
        thrust = 2 * per * scale ** 2
        twr = thrust / (wet * g)
        hover = 1 / twr
        mdot_full = thrust / (isp * G0)
        burn_full = fuel / mdot_full
        burn_hover = fuel / (mdot_full * hover) if hover <= 1 else float("nan")
        hover_text = f"{hover:.2f}" if hover >= MIN_THROTTLE else f"below min ({hover:.2f})"
        print(f"| {name} | {g:.2f} | {scale:.2f} | {twr:.2f} | {twr * MIN_THROTTLE:.2f} | {hover_text} | {burn_full:.0f} | {burn_hover:.0f} |")
    dv = ISP_VAC * G0 * __import__("math").log(wet / (wet - fuel))
    print(f"vacuum delta-v with a full tank: {dv:.0f} m/s")

if __name__ == "__main__":
    main()
