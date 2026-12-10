#!/usr/bin/env python3
"""Game-free checks of Floaty McFloatface's content XML (CI runs this; standard library only).

    python3 mods/floaty-mcfloatface/tools/check_assets.py [--stage artifacts/stage/floaty-mcfloatface]

* the four parts exist, inherit the stock rows they should (Parent=) and use the ids src/Core/CabinLayout.cs uses;
* the pod drops the two opaque window covers, points its attached interior at the Floaty interior and replaces the
  stock hull collider with the generated block (present, non-empty, every shape inside the stock hull to 5 cm);
  every convex-hull piece's mesh is in the host-only cabin collision atlas;
* wall and aft-wall pieces, and a head and a body hull for each seated kitten, are present;
* each tin weighs CabinLayout.SardineMassKg, has a crash tolerance nothing reaches, and a collider box the size of
  its mass box (the stock mesh's bounds);
* every spawn point in CabinLayout.cs clears every collider by more than half a tin's length;
* the indicators (assets/FloatyIndicators.xml): every part an indicator entry in CabinLayout.cs names is defined
  once, hidden from the editor, unbreakable, 10 to 200 g, with a sphere or convex-hull collider; every mesh it
  draws or collides with is in the GLB its atlas loads (collision atlas host-only), every material and texture is
  defined, every texture file exists, and part-model keys are unique;
* with --stage, the staged mod ships both XML files, the GLBs and the textures, and mod.toml lists both XML files.
"""

import argparse
import json
import math
import struct
import os
import re
import sys
import xml.etree.ElementTree as ET

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from capsule_geometry import Box, Capsule, Cylinder, Hull, outside_hull, quat_from_xyz, rotate  # noqa: E402

MOD_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSET_FILE = os.path.join(MOD_DIR, "assets", "FloatyMcFloatface.xml")
INDICATOR_FILE = os.path.join(MOD_DIR, "assets", "FloatyIndicators.xml")
INDICATOR_SCALE = 1.3  # the plushies and yarn, drawn 30 % larger than modelled (the sardines are not)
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


def glb_points(path):
    """Mesh name -> its POSITION points, for a binary glTF of float32 positions."""
    with open(path, "rb") as f:
        data = f.read()
    offset, js, binary = 12, None, None
    while offset < len(data):
        length, kind = struct.unpack_from("<II", data, offset)
        chunk = data[offset + 8:offset + 8 + length]
        offset += 8 + length
        if kind == 0x4E4F534A:
            js = json.loads(chunk)
        else:
            binary = chunk
    out = {}
    for mesh in js.get("meshes", []):
        pts = []
        for prim in mesh["primitives"]:
            acc = js["accessors"][prim["attributes"]["POSITION"]]
            view = js["bufferViews"][acc["bufferView"]]
            start = view.get("byteOffset", 0) + acc.get("byteOffset", 0)
            stride = view.get("byteStride", 12)
            pts += [struct.unpack_from("<3f", binary, start + i * stride) for i in range(acc["count"])]
        out[mesh.get("name")] = pts
    return out


def shape(element, hull_meshes=None):
    """A Box, Capsule, Cylinder or convex Hull from collider XML, as capsule_geometry models it (cylinders along the
    pod's X axis, hulls placed at the part origin as the generator writes them)."""
    if element.tag == "ConvexHull":
        ref = element.find("Mesh").get("Ref")
        points = (hull_meshes or {}).get(ref)
        if not check(points, f"collider {element.get('Key')}: mesh {ref} is not in the cabin collision atlas"):
            return None
        check(element.find("LocationAsmb") is None and element.find("Collider2Asmb") is None,
              f"collider {element.get('Key')}: the generated hulls sit at the part origin")
        return Hull(element.get("Key"), points, [])
    centre = xyz(element, "LocationAsmb")
    euler = xyz(element, "Collider2Asmb")
    if element.tag == "Box":
        return Box(element.get("Key"), centre, (num(element, "LengthX"), num(element, "LengthY"), num(element, "LengthZ")),
                   euler)
    if element.tag == "Capsule":
        return Capsule(element.get("Key"), centre, euler, num(element, "LengthY"), num(element, "Radius"))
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


def glb_meshes(path):
    """The mesh names of a binary glTF (its JSON chunk)."""
    with open(path, "rb") as f:
        magic, _, _ = struct.unpack("<4sII", f.read(12))
        length, kind = struct.unpack("<II", f.read(8))
        if magic != b"glTF" or kind != 0x4E4F534A:
            return set()
        return {m.get("name") for m in json.loads(f.read(length)).get("meshes", [])}


def indicator_parts():
    """The window's indicators: key -> the part id one press releases."""
    text = open(LAYOUT_FILE, encoding="utf-8").read()
    consts = dict(re.findall(r'const string (\w+) = "([^"]+)"', text))
    block = text.split("Indicators =", 1)[1].split("];", 1)[0]
    return {key: consts.get(ident, ident) for key, ident in re.findall(r'new\("([^"]+)",\s*"[^"]+",\s*(\w+)\)', block)}


def check_indicators(main_root):
    """Checks the indicators' XML; returns (parts checked, meshes)."""
    root = ET.parse(INDICATOR_FILE).getroot()
    atlases = {}
    for atlas in root.findall("MeshAtlas"):
        path = os.path.join(MOD_DIR, "assets", atlas.get("Path"))
        if check(os.path.isfile(path), f"mesh atlas {atlas.get('Path')} is missing (run art/make_indicators.py)"):
            atlases[atlas.get("Id")] = (glb_meshes(path), atlas.get("HostOnly") == "true")
    drawn = set().union(*(m for m, host in atlases.values() if not host)) if atlases else set()
    collision = set().union(*(m for m, host in atlases.values() if host)) if atlases else set()
    check(collision and all(n.startswith("_ColMesh_") for n in collision),
          "the collision atlas must be host-only and hold only _ColMesh_ meshes")
    textures = {}
    for t in root.findall("Texture"):
        textures[t.get("Id")] = t.get("Path")
        check(os.path.isfile(os.path.join(MOD_DIR, "assets", t.get("Path"))), f"texture file {t.get('Path')} is missing")
    materials = set()
    for m in root.findall("PbrMaterial"):
        materials.add(m.get("Id"))
        for slot in ("Diffuse", "Normal", "AoRoughMetal"):
            ref = m.find(slot)
            check(ref is not None and ref.get("Ref") in textures, f"material {m.get('Id')}: {slot} is not a defined texture")
    subparts = {s.get("Id"): s for s in root.findall("SubPart")}
    keys = [k.get("Key") for r in (root, main_root) for k in r.iter("PartModel")]
    check(len(keys) == len(set(keys)), "PartModel keys must be unique (KSA caches part models by key)")
    for sub in subparts.values():
        for model in sub.iter("PartModel"):
            check(model.find("Mesh").get("Ref") in drawn, f"{sub.get('Id')}: mesh {model.find('Mesh').get('Ref')} is not in the atlas")
            check(model.find("Material").get("Ref") in materials, f"{sub.get('Id')}: material is not defined")

    entries = indicator_parts()
    check({"sardines-a", "sardines-b", "yarn-red", "yarn-yellow", "yarn-blue", "kiwi", "shark", "kiwi-shark", "teddy",
           "wide-dean"}
          <= set(entries), f"indicators in CabinLayout.cs: {sorted(entries)}")
    check(len(set(entries.values())) == len(entries), "two indicator entries release the same part")
    main_ids = {p.get("Id") for p in main_root.findall("Part")}
    parts = {p.get("Id"): p for p in root.findall("Part")}
    wanted = sorted(set(entries.values()) - main_ids)
    for part_id in wanted:
        p = parts.get(part_id)
        if not check(p is not None and len([q for q in root.findall("Part") if q.get("Id") == part_id]) == 1,
                     f"indicator part {part_id}: expected exactly one definition"):
            continue
        check(float(p.get("CrashTolerance", "0")) >= MIN_CRASH_TOLERANCE, f"{part_id}: CrashTolerance too low")
        check(any(t.get("Ref") == "Hidden" for t in p.findall("EditorTags/EditorTag")), f"{part_id}: not Hidden")
        masses = [float(m.get("Kg")) for m in p.findall("InertMasses/*/Mass")]
        check(len(masses) == 1 and 0.01 <= masses[0] <= 0.2, f"{part_id}: mass {masses} not 10 to 200 g")
        sub = p.find("SubParts/SubPart")
        if not check(sub is not None and sub.get("Ref") in subparts, f"{part_id}: subpart is not defined"):
            continue
        # The drawn size: the part scales its one subpart, which carries mesh and colliders alike.
        scale = sub.find("Transform/Scale")
        check(scale is not None and len({scale.get(a) for a in "XYZ"}) == 1 and float(scale.get("X")) == INDICATOR_SCALE,
              f"{part_id}: its subpart needs a uniform Scale of {INDICATOR_SCALE}")
        check(p.find("Components/Collider") is None, f"{part_id}: colliders belong on the subpart, so they scale with it")
        colliders = subparts[sub.get("Ref")].find("Components/Collider/Colliders")
        shapes = list(colliders) if colliders is not None else []
        check(shapes and all(e.tag in ("Sphere", "ConvexHull") for e in shapes), f"{part_id}: needs sphere or hull colliders")
        for e in shapes:
            if e.tag == "ConvexHull":
                check(e.find("Mesh").get("Ref") in collision, f"{part_id}: hull mesh {e.find('Mesh').get('Ref')} missing")
    return len(wanted), len(drawn)


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--stage", help="also check a staged mod folder")
    args = parser.parse_args()

    consts, mass, points = layout()
    text = open(ASSET_FILE, encoding="utf-8").read()
    root = ET.fromstring(text)

    interior = part(root, consts["InteriorPartId"])
    if interior is not None:
        check(interior.get("Parent") == consts["StockInteriorPartId"],
              "the interior must inherit the stock one (the pod swap trades one for the other)")

    pod = part(root, consts["PodPartId"])
    shapes = []
    if pod is not None:
        check(pod.get("Parent") == consts["StockPodPartId"],
              "the pod must inherit the stock Mk1 pod (the pod swap trades one for the other)")
        removed = {s.get("Key") for s in pod.findall("SubParts/SubPart") if s.get("Modify") == "Remove"}
        check(removed == {"CoreCommandA_Subpart_MediumCapsuleWindowA", "CoreCommandA_Subpart_MediumCapsuleWindowB"},
              f"the pod must remove exactly the two window covers, removes {sorted(removed)}")
        internal = pod.find("Components/AttachedInternal/Internal")
        check(internal is not None and internal.get("Ref") == consts["InteriorPartId"],
              "the pod's AttachedInternal must point at the Floaty interior")
        atlases = [a for a in root.findall("MeshAtlas") if a.get("Id") == "FloatyMcFloatface_CabinCollisionAtlas"]
        hull_meshes = {}
        if check(len(atlases) == 1 and atlases[0].get("HostOnly") == "true",
                 "the cabin collision atlas must be declared once, host-only"):
            path = os.path.join(MOD_DIR, "assets", atlases[0].get("Path"))
            if check(os.path.isfile(path), f"{atlases[0].get('Path')} is missing (run tools/gen_colliders.py)"):
                hull_meshes = glb_points(path)
                check(all(n.startswith("_ColMesh_") for n in hull_meshes), "the cabin collision atlas holds a non-_ColMesh_ mesh")
        collider = pod.find("Components/Collider[@Key='Collider1']")
        if check(collider is not None and collider.get("Modify") == "Replace",
                 "the pod must replace the stock Collider1"):
            shapes = [shape(e, hull_meshes) for e in collider.find("Colliders")]
            shapes = [s for s in shapes if s is not None]
        check(BEGIN in text and END in text and text.index(BEGIN) < text.index(END), "generated collider markers missing")
        check(len(shapes) >= 40, f"only {len(shapes)} pod colliders (run tools/gen_colliders.py)")
        keys = {s.key for s in shapes}
        check({"KittenAHead", "KittenABody", "KittenBHead", "KittenBBody"} <= keys,
              "expected a head and a body hull for each seated kitten")
        check(sum(1 for k in keys if k.startswith("Wall")) >= 100 and any(k.startswith("Aft") for k in keys),
              "the wall and aft-wall pieces are missing (run tools/gen_colliders.py)")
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

    indicator_parts, indicator_meshes = check_indicators(root)

    for p in points:
        if shapes:
            clearance = min(s.distance_outside(p) for s in shapes)
            check(clearance > TIN_HALF_LENGTH, f"spawn point {p} is only {clearance * 100:.1f} cm from a collider")

    if args.stage:
        check(os.path.isfile(os.path.join(args.stage, "FloatyMcFloatface.xml")), "the stage lacks FloatyMcFloatface.xml")
        toml = open(os.path.join(args.stage, "mod.toml"), encoding="utf-8").read()
        for xml in ("FloatyMcFloatface.xml", "FloatyIndicators.xml"):
            check(os.path.isfile(os.path.join(args.stage, xml)), f"the stage lacks {xml}")
            check(re.search(r'assets\s*=\s*\[[^]]*"' + re.escape(xml) + '"', toml) is not None,
                  f"the staged mod.toml does not list {xml} under assets")
        for folder in ("Meshes", "Textures"):
            src = sorted(os.listdir(os.path.join(MOD_DIR, "assets", folder)))
            staged = sorted(os.listdir(os.path.join(args.stage, folder))) if os.path.isdir(os.path.join(args.stage, folder)) else []
            check(src == staged, f"the stage's {folder}/ differs from assets/{folder}/")

    if failures:
        for f in failures:
            print(f"FAIL: {f}")
        sys.exit(1)
    print(f"PASS: floaty-mcfloatface content: 4 parts, {len(shapes)} pod colliders inside the hull, "
          f"{len(points)} spawn points clear, tins {mass} kg; {indicator_parts} indicator parts, "
          f"{indicator_meshes} indicator meshes")


if __name__ == "__main__":
    main()
