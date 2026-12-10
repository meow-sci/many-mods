#!/usr/bin/env python3
"""Game-free checks of Floaty McFloatface's content XML (CI runs this; standard library only).

    python3 mods/floaty-mcfloatface/tools/check_assets.py [--stage artifacts/stage/floaty-mcfloatface]

* the four parts exist, inherit the stock rows they should (Parent=) and use the ids src/Core/CabinLayout.cs uses;
* the pod drops the two opaque window covers, points its attached interior at the Floaty interior and replaces the
  stock hull collider with the generated block (present, non-empty, every shape inside the stock hull to 5 cm);
* each tin weighs CabinLayout.SardineMassKg, has a crash tolerance nothing reaches, and a collider box the size of
  its mass box (the stock mesh's bounds);
* every spawn point in CabinLayout.cs clears every collider by more than half a tin's length;
* with --stage, the staged mod ships the XML and mod.toml lists it under assets.
"""

import argparse
import math
import os
import re
import sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from capsule_geometry import Box, Cylinder, outside_hull, quat_from_xyz, rotate  # noqa: E402

MOD_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSET_FILE = os.path.join(MOD_DIR, "assets", "FloatyMcFloatface.xml")
LAYOUT_FILE = os.path.join(MOD_DIR, "src", "Core", "CabinLayout.cs")
BEGIN = "<!-- BEGIN generated colliders (tools/gen_colliders.py) -->"
END = "<!-- END generated colliders -->"
HULL_TOLERANCE = 0.05
TIN_HALF_LENGTH = 0.1506
MIN_CRASH_TOLERANCE = 1e9

failures = []


def check(condition, message):
    if not condition:
        failures.append(message)
    return condition


def layout():
    text = open(LAYOUT_FILE, encoding="utf-8").read()
    consts = dict(re.findall(r'const string (\w+) = "([^"]+)"', text))
    mass = float(re.search(r"SardineMassKg = ([\d.]+)", text).group(1))
    points = [tuple(float(v) for v in m) for m in re.findall(
        r"new\(\s*([-\d.]+)\s*,\s*([-\d.]+)\s*,\s*([-\d.]+)\s*\)", text.split("SpawnPoints =", 1)[1].split(";", 1)[0])]
    return consts, mass, points


def num(element, child, attribute="M"):
    node = element.find(child)
    return float(node.get(attribute)) if node is not None else None


def xyz(element, child, default=0.0):
    node = element.find(child)
    if node is None:
        return (default, default, default)
    return tuple(float(node.get(a, default)) for a in "XYZ")


def shape(element):
    """A Box or Cylinder from collider XML, as capsule_geometry models it (cylinders along the pod's X axis)."""
    centre = xyz(element, "LocationAsmb")
    euler = xyz(element, "Collider2Asmb")
    if element.tag == "Box":
        return Box(element.get("Key"), centre, (num(element, "LengthX"), num(element, "LengthY"), num(element, "LengthZ")),
                   euler)
    if element.tag == "Cylinder":
        axis = rotate(quat_from_xyz(euler), (0.0, 1.0, 0.0))
        check(abs(abs(axis[0]) - 1) < 1e-6 and abs(centre[1]) < 1e-9 and abs(centre[2]) < 1e-9,
              f"cylinder {element.get('Key')} is not on the pod's axis (the check only models those)")
        half = num(element, "LengthY") / 2
        return Cylinder(element.get("Key"), centre[0] - half, centre[0] + half, num(element, "Radius"))
    check(False, f"collider {element.get('Key')}: unexpected shape <{element.tag}>")
    return None


def part(root, part_id):
    found = [p for p in root.findall("Part") if p.get("Id") == part_id]
    check(len(found) == 1, f"part {part_id}: expected exactly one definition, found {len(found)}")
    return found[0] if found else None


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--stage", help="also check a staged mod folder")
    args = parser.parse_args()

    consts, mass, points = layout()
    text = open(ASSET_FILE, encoding="utf-8").read()
    root = ET.fromstring(text)

    interior = part(root, consts["InteriorPartId"])
    if interior is not None:
        check(interior.get("Parent") == "CoreIVASpaceA_Prefab_MediumCapsuleA", "the interior must inherit the stock one")

    pod = part(root, consts["PodPartId"])
    shapes = []
    if pod is not None:
        check(pod.get("Parent") == "CoreCommandA_Prefab_MediumCapsuleVariantA", "the pod must inherit the stock Mk1 pod")
        removed = {s.get("Key") for s in pod.findall("SubParts/SubPart") if s.get("Modify") == "Remove"}
        check(removed == {"CoreCommandA_Subpart_MediumCapsuleWindowA", "CoreCommandA_Subpart_MediumCapsuleWindowB"},
              f"the pod must remove exactly the two window covers, removes {sorted(removed)}")
        internal = pod.find("Components/AttachedInternal/Internal")
        check(internal is not None and internal.get("Ref") == consts["InteriorPartId"],
              "the pod's AttachedInternal must point at the Floaty interior")
        collider = pod.find("Components/Collider[@Key='Collider1']")
        if check(collider is not None and collider.get("Modify") == "Replace",
                 "the pod must replace the stock Collider1"):
            shapes = [shape(e) for e in collider.find("Colliders")]
            shapes = [s for s in shapes if s is not None]
        check(BEGIN in text and END in text and text.index(BEGIN) < text.index(END), "generated collider markers missing")
        check(len(shapes) >= 40, f"only {len(shapes)} pod colliders (run tools/gen_colliders.py)")
        keys = [s.key for s in shapes]
        check(len(keys) == len(set(keys)), "duplicate collider keys")
        for s in shapes:
            over = outside_hull(list(s.corners()), HULL_TOLERANCE)
            check(over == 0.0, f"collider {s.key} reaches {over * 100:.1f} cm outside the stock hull")

    for key in ("SardinePartIdA", "SardinePartIdB"):
        tin = part(root, consts[key])
        if tin is None:
            continue
        check(float(tin.get("CrashTolerance", "0")) >= MIN_CRASH_TOLERANCE,
              f"{consts[key]}: CrashTolerance must be at least {MIN_CRASH_TOLERANCE:g}")
        cuboid = tin.find("InertMasses/SolidCuboidMass")
        box = tin.find("Components/Collider/Colliders/Box")
        if check(cuboid is not None and box is not None, f"{consts[key]}: needs a SolidCuboidMass and a Box collider"):
            check(math.isclose(num(cuboid, "Mass", "Kg"), mass), f"{consts[key]}: mass must be {mass} kg")
            for axis in ("LengthX", "LengthY", "LengthZ"):
                check(math.isclose(num(cuboid, axis), num(box, axis)), f"{consts[key]}: {axis} of mass and box differ")
            check(abs(num(box, "LengthZ") / 2 - TIN_HALF_LENGTH) < 0.005, f"{consts[key]}: box length is not the tin's")
        subpart = tin.find("SubParts/SubPart")
        check(subpart is not None and subpart.get("Ref", "").startswith("FloatyMcFloatface_Subpart_DeanSardine"),
              f"{consts[key]}: must show a Floaty sardine subpart")

    for p in points:
        if shapes:
            clearance = min(s.distance_outside(p) for s in shapes)
            check(clearance > TIN_HALF_LENGTH, f"spawn point {p} is only {clearance * 100:.1f} cm from a collider")

    if args.stage:
        check(os.path.isfile(os.path.join(args.stage, "FloatyMcFloatface.xml")), "the stage lacks FloatyMcFloatface.xml")
        toml = open(os.path.join(args.stage, "mod.toml"), encoding="utf-8").read()
        check(re.search(r'assets\s*=\s*\[[^]]*"FloatyMcFloatface.xml"', toml) is not None,
              "the staged mod.toml does not list FloatyMcFloatface.xml under assets")

    if failures:
        for f in failures:
            print(f"FAIL: {f}")
        sys.exit(1)
    print(f"PASS: floaty-mcfloatface content: 4 parts, {len(shapes)} pod colliders inside the hull, "
          f"{len(points)} spawn points clear, tins {mass} kg")


if __name__ == "__main__":
    main()
