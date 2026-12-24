"""Verify a native lighting_demo.py poses capture using recorded scene-space transforms."""
import argparse
import json
import math
from pathlib import Path


def check(path):
    report = json.loads(path.read_text(encoding="utf-8"))
    samples = {shot["name"]: shot["record"] for shot in report["shots"] if shot["ok"]}
    reference = samples["travel-000"]["pose"]
    pivot = next(m["origin"] for m in reference["models"] if m["key"].startswith("Head"))
    zero = [0, 0, 0]
    moving = sum(m["animated"] for m in reference["models"])
    if not moving or moving == len(reference["models"]) or len(reference["lights"]) != 2:
        raise ValueError("Expected a twin projector with both moving and fixed components")
    if any(light["intensity"] for light in samples["power-off"]["pose"]["lights"]):
        raise ValueError("Light present while switched off")

    for angle in (0, 90, 180, 270, 360):
        current = samples[f"travel-{angle:03}"]["pose"]
        a = math.radians(angle)
        s, c = math.sin(a), math.cos(a)

        def compare(name, actual, initial, center, moves):
            # The placed rig's hinge is parallel to scene -X. KSA samples subpart matrices
            # in native +X-up space. Check origins about the hinge and unit axes about zero.
            x, y, z = (v - p for v, p in zip(initial, center))
            expected = [initial[0], center[1] + c * y + s * z, center[2] - s * y + c * z] if moves else initial
            if not math.dist(actual, expected) < 2e-5:
                raise ValueError(f"{name}, {angle} degrees: got {actual}, expected {expected}")

        for initial, model in zip(reference["models"], current["models"], strict=True):
            key = initial["key"]
            moves = key.startswith(("Head", "Cooler", "BoltHead", "Spacer", "Plate"))
            if model["key"] != key or model["animated"] != moves:
                raise ValueError(f"Wrong track binding for {key}")
            compare(key, model["origin"], initial["origin"], pivot, moves)
            compare(key, model["forward"], initial["forward"], zero, moves)
        for initial, light in zip(reference["lights"], current["lights"], strict=True):
            if light["intensity"] <= 0:
                raise ValueError("Missing beam intensity")
            compare("beam", light["origin"], initial["origin"], pivot, True)
            compare("beam", light["direction"], initial["direction"], zero, True)
    return f"Five poses passed for {moving} moving and {len(reference['models']) - moving} fixed meshes and two beams."


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("shots", type=Path, help="Path to poses/shots.json")
    print(check(parser.parse_args().shots))
