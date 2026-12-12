#!/usr/bin/env python3
"""The Dish payload inventory and part consistency: run after the Release build.

    check-stage.py <artifacts/stage/the-dish>

- exactly one assembly, MeowSci.TheDish.dll (no game, StarMap or shared DLLs), and nothing unexpected beside it
- the craft the window opens in the editor is the test craft parkes-flyer byte for byte
- mod.toml lists TheDish.xml; the staged XML is the source XML byte for byte
- the six sub-parts are there in order; the four that tilt share one origin on part X, above the turret's, which
  src/Game/Dish.cs turns them about
- the 2 m part is the full-size one scaled: same sub-parts and meshes, every placement times one scale, 2 m across the
  model's widest point, and the same components but for the range
- only the full-size part is a rocket: the tank, a foot that passes its fuel on and a wall to stick solar panels on
- every texture, mesh and hull the XML names is in the payload, and every hull in the collision glb is used: a hull
  left out is a dish you can fly through
"""
from pathlib import Path
import json
import math
import struct
import sys
import xml.etree.ElementTree as ET

stage = Path(sys.argv[1])
mod = Path(__file__).resolve().parent.parent
SUB_PARTS = ["Tower", "Turret", "Hub", "Reflector", "BackStructure", "FocusCabin"]


def read_glb(glb):
    data = glb.read_bytes()
    assert data[:4] == b"glTF", f"{glb.name} is not a binary glTF"
    length = struct.unpack_from("<I", data, 12)[0]
    return json.loads(data[20:20 + length]), data[28 + length:]


def mesh_names(glb):
    document, _ = read_glb(glb)
    # The game names a mesh after its node or its mesh; the exporter keeps both the same.
    return [m["name"] for m in document.get("meshes", [])]


def width(glb, mesh):
    """Twice the furthest a mesh reaches from part +X, its axis."""
    document, binary = read_glb(glb)
    radius = 0.0
    for primitive in next(m for m in document["meshes"] if m["name"] == mesh)["primitives"]:
        accessor = document["accessors"][primitive["attributes"]["POSITION"]]
        view = document["bufferViews"][accessor["bufferView"]]
        start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        for i in range(accessor["count"]):
            _, y, z = struct.unpack_from("<3f", binary, start + i * view.get("byteStride", 12))
            radius = max(radius, math.hypot(y, z))
    return 2 * radius


dlls = sorted(p.name for p in stage.rglob("*.dll"))
assert dlls == ["MeowSci.TheDish.dll"], f"Unexpected assemblies: {dlls}"
assert 'assets = [ "TheDish.xml" ]' in (stage / "mod.toml").read_text(), "mod.toml must list TheDish.xml"
xml = mod / "assets" / "TheDish.xml"
assert (stage / "TheDish.xml").read_bytes() == xml.read_bytes(), "TheDish.xml differs from its source"
craft = mod / "tests" / "game" / "vehicles" / "parkes-flyer" / "vehicle.xml"
assert (stage / "Vehicles" / "OrbitalParkes.xml").read_bytes() == craft.read_bytes(), \
    "the editor button's craft is not the one the game tests fly"

root = ET.parse(xml).getroot()
files = {"mod.toml", "LICENSE", "MeowSci.TheDish.dll", "MeowSci.TheDish.deps.json", "TheDish.xml",
         "Vehicles/OrbitalParkes.xml"}
files |= {e.get("Path") for tag in ("MeshAtlas", "Texture") for e in root.findall(tag)}
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}
assert actual == files, f"Payload drift: missing {sorted(files - actual)}; unexpected {sorted(actual - files)}"

parts = root.findall("Part")
assert [p.get("Id") for p in parts] == ["TheDish_Prefab_ParkesTelescope", "TheDish_Prefab_ParkesTelescopeSmall"], \
    "part ids are in saved craft: never change them"
part, small = parts
placed = part.findall("SubParts/SubPart")
assert [s.get("Key") for s in placed] == SUB_PARTS, "sub-part order is in saved craft: never change it"
at = {s.get("Key"): [float(s.find("Transform/Position").get(a, "0")) for a in "XYZ"] for s in placed}
assert all(p[1] == 0 and p[2] == 0 for p in at.values()), "every sub-part sits on the azimuth axis"
assert at["Hub"] == at["Reflector"] == at["BackStructure"] == at["FocusCabin"], "the tilting sub-parts share one pivot"
assert 0 == at["Tower"][0] < at["Turret"][0] < at["Hub"][0], "tower, turret and elevation axis heights"

little = small.findall("SubParts/SubPart")
assert [s.get("Key") for s in little] == SUB_PARTS, "the 2 m part has the same sub-parts in the same order"
assert [s.get("Ref") for s in little] == [s.get("Ref") for s in placed[:-1]] + ["TheDish_Subpart_FocusCabinSmall"]
scales = {s.find("Transform/Scale").get(a) for s in little for a in "XYZ"}
assert len(scales) == 1, f"one scale for every sub-part, or the pieces part: {scales}"
scale = float(scales.pop())
for s in little:
    x = float(s.find("Transform/Position").get("X"))
    assert abs(x - scale * at[s.get("Key")][0]) < 1e-5, f"{s.get('Key')} is not at {scale} of its full-size place"
across = scale * width(stage / "Meshes" / "TheDish.glb", "TheDish_BackStructure")
assert 1.995 < across < 2.0005, f"the 2 m part is {across:.4f} m across"
# Links reach the root of the two ends' product: 16 times the power is 4 times the range to the same station.
power, little_power = (p.find("Components/Antenna/RangePower") for p in parts)
assert float(power.get("Km")) == 16 * float(little_power.get("Km")), "the full-size one reaches 4 times as far"
little_power.set("Km", power.get("Km"))
components = part.find("Components")
tanks = components.findall("Tank")
assert [t.get("Key") for t in tanks] == ["Tower"], "the tank's key is in saved craft: never change it"
assert components[0].tag == "Control", "the full-size part flies itself"
components.remove(tanks[0])
for name, path in (("fuel through the foot", "Connectors/Connector/Capabilities"), ("a wall for solar panels", "EditorTags/EditorTag[@Ref='Capsules']")):
    assert [p.find(path) is not None for p in parts] == [True, False], f"only the full-size part has {name}"
assert ET.canonicalize(ET.tostring(part.find("Components")), strip_text=True) \
    == ET.canonicalize(ET.tostring(small.find("Components")), strip_text=True), "apart from the tank and the range both sizes do the same"

visible = mesh_names(stage / "Meshes" / "TheDish.glb")
hulls = mesh_names(stage / "Meshes" / "TheDish_Collision.glb")
drawn = [m.get("Ref") for m in root.findall("SubPart/Components/PartModel/Mesh")]
picked = [m.get("Ref") for m in root.findall("SubPart/Components/MeshView/Mesh")]
solid = [m.get("Ref") for m in root.findall("SubPart/Components/Collider/Colliders/ConvexHull/Mesh")]
# The 2 m part's cabin is a sub-part of its own (its lights), made of the same meshes: the last of each list.
cabin = [h for h in hulls if "_FocusCabin_" in h]
assert [drawn.pop(), picked.pop()] == ["TheDish_FocusCabin", "TheDish_FocusCabin_VM"]
assert sorted(solid[-len(cabin):]) == sorted(cabin), "the small cabin's hulls"
del solid[-len(cabin):]
assert drawn == [f"TheDish_{s}" for s in SUB_PARTS], drawn
assert picked == [f"TheDish_{s}_VM" for s in SUB_PARTS], picked
missing = sorted(set(drawn + picked) - set(visible))
assert not missing, f"TheDish.glb lacks {missing}"
assert sorted(solid) == sorted(hulls), f"hulls only in the XML: {sorted(set(solid) - set(hulls))}; only in the glb: {sorted(set(hulls) - set(solid))}"
print(f"PASS: the-dish payload ({len(actual)} files), {len(SUB_PARTS)} sub-parts, {len(hulls)} hulls, small part {across:.3f} m across")
