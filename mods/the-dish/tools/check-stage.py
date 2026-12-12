#!/usr/bin/env python3
"""The Dish payload inventory and part consistency: run after the Release build.

    check-stage.py <artifacts/stage/the-dish>

- exactly one assembly, MeowSci.TheDish.dll (no game, StarMap or shared DLLs), and nothing unexpected beside it
- mod.toml lists TheDish.xml; the staged XML is the source XML byte for byte
- the six sub-parts are there in order; the four that tilt share one origin on part X, above the turret's, which
  src/Game/Dish.cs turns them about
- every texture, mesh and hull the XML names is in the payload, and every hull in the collision glb is used: a hull
  left out is a dish you can fly through
"""
from pathlib import Path
import json
import struct
import sys
import xml.etree.ElementTree as ET

stage = Path(sys.argv[1])
mod = Path(__file__).resolve().parent.parent
SUB_PARTS = ["Tower", "Turret", "Hub", "Reflector", "BackStructure", "FocusCabin"]


def mesh_names(glb):
    data = glb.read_bytes()
    assert data[:4] == b"glTF", f"{glb.name} is not a binary glTF"
    length = struct.unpack_from("<I", data, 12)[0]
    document = json.loads(data[20:20 + length])
    # The game names a mesh after its node or its mesh; the exporter keeps both the same.
    return [m["name"] for m in document.get("meshes", [])]


dlls = sorted(p.name for p in stage.rglob("*.dll"))
assert dlls == ["MeowSci.TheDish.dll"], f"Unexpected assemblies: {dlls}"
assert 'assets = [ "TheDish.xml" ]' in (stage / "mod.toml").read_text(), "mod.toml must list TheDish.xml"
xml = mod / "assets" / "TheDish.xml"
assert (stage / "TheDish.xml").read_bytes() == xml.read_bytes(), "TheDish.xml differs from its source"

root = ET.parse(xml).getroot()
files = {"mod.toml", "LICENSE", "MeowSci.TheDish.dll", "MeowSci.TheDish.deps.json", "TheDish.xml"}
files |= {e.get("Path") for tag in ("MeshAtlas", "Texture") for e in root.findall(tag)}
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}
assert actual == files, f"Payload drift: missing {sorted(files - actual)}; unexpected {sorted(actual - files)}"

part = root.find("Part")
assert part.get("Id") == "TheDish_Prefab_ParkesTelescope", "the part id is in saved craft: never change it"
placed = part.findall("SubParts/SubPart")
assert [s.get("Key") for s in placed] == SUB_PARTS, "sub-part order is in saved craft: never change it"
at = {s.get("Key"): [float(s.find("Transform/Position").get(a, "0")) for a in "XYZ"] for s in placed}
assert all(p[1] == 0 and p[2] == 0 for p in at.values()), "every sub-part sits on the azimuth axis"
assert at["Hub"] == at["Reflector"] == at["BackStructure"] == at["FocusCabin"], "the tilting sub-parts share one pivot"
assert 0 == at["Tower"][0] < at["Turret"][0] < at["Hub"][0], "tower, turret and elevation axis heights"

visible = mesh_names(stage / "Meshes" / "TheDish.glb")
hulls = mesh_names(stage / "Meshes" / "TheDish_Collision.glb")
drawn = [m.get("Ref") for m in root.findall("SubPart/Components/PartModel/Mesh")]
picked = [m.get("Ref") for m in root.findall("SubPart/Components/MeshView/Mesh")]
solid = [m.get("Ref") for m in root.findall("SubPart/Components/Collider/Colliders/ConvexHull/Mesh")]
assert drawn == [f"TheDish_{s}" for s in SUB_PARTS], drawn
assert picked == [f"TheDish_{s}_VM" for s in SUB_PARTS], picked
missing = sorted(set(drawn + picked) - set(visible))
assert not missing, f"TheDish.glb lacks {missing}"
assert sorted(solid) == sorted(hulls), f"hulls only in the XML: {sorted(set(solid) - set(hulls))}; only in the glb: {sorted(set(hulls) - set(solid))}"
print(f"PASS: the-dish payload ({len(actual)} files), {len(SUB_PARTS)} sub-parts, {len(hulls)} hulls")
