"""Check the chamber, animation slots and release payload using only Python."""
import json
import struct
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

root = Path(__file__).resolve().parents[1]
assets = root / "assets"
xml = ET.parse(assets / "CarbonNiteNite.xml")
part = xml.find("Part[@Id='OutOfOptions_CarbonNiteNite']")
collar, *nodes = part.findall("Connectors/Connector")
assert collar.get("Key") == "PressureCollar" and collar.findtext("Flags") == "ToSurface"
assert [node.get("Key") for node in nodes] == ["Top", "Bottom", "Left", "Right", "Back"]
assert len(part.findall("Components/IVASeat")) == 1
assert part.find("Components/Habitat").get("PassesSurfaceAttachments") == "true"
assert part.find("Components/OutOfOptionsCryotube").attrib == {"Key":"Cryostasis", "CycleSeconds":"7", "FreezeJoules":"100", "WakeJoules":"50"}
assert len(xml.findall(".//MeshView")) == len(xml.findall(".//PartModelGlass")) == 1
assert xml.find(".//Light").get("Key") == "CNN_Interior"
assert xml.find(".//EVADoor").get("SeatId") == part.find("Components/IVASeat").get("Key")
slots = part.findall("SubParts/SubPart")
keys = {s.get("Key") for s in slots}
assert len(keys) == len(slots)
assert keys == set("Hatch Hull Vacant Occupied Door Pane Lights West East North South Film Roll Imprint".split())
assert xml.find("SubPart[@Id='CNN_Dot_Visual']/Components/PartModel/ShadowCaster").text == "false"
variants = {"CNN_Reach", "CNN_Brace", "CNN_Catnap", "CNN_Flip"}
assert {s.get("Ref") for s in slots} | {"CNN_Dot_Visual"} | {v+"_Visual" for v in variants} == {s.get("Id") for s in xml.findall("SubPart")}
assert {s.get("Key") for s in slots if s.find("Transform/Scale") is None} == {"Hatch","Hull","Vacant","Door","Pane"}
art = root / "art"
assert (art / "Library.blend").stat().st_size > 1024
grid = [list(map(float, line.split())) for line in (art / "relief.txt").read_text().splitlines()]
assert len(grid) == 57 and all(len(row) == 35 for row in grid)
# The high paw must project ahead of its opposite and still clear the pane.
high_paw = max(max(row[25:30]) for row in grid[23:30])
low_paw = max(max(row[6:11]) for row in grid[31:38])
assert high_paw > low_paw + .04
assert .15 < max(map(max, grid)) < .26
for texture in xml.findall("Texture"):
    png = (art / texture.get("Id")).with_suffix(".png").read_bytes()
    assert struct.unpack_from(">II", png, 16) == (2048,2048)
print("Source checks passed")
if "--source-only" in sys.argv:
    sys.exit(0)

blob = (assets / xml.find("MeshAtlas").get("Path")).read_bytes()
assert blob[:4] == b"glTF" and struct.unpack_from("<I",blob,8)[0] == len(blob)
doc = json.loads(blob[20:20+struct.unpack_from("<I",blob,12)[0]])
assert {m["name"] for m in doc["meshes"]} == {n.get("Ref") for n in xml.findall(".//Mesh")}
# Verify that the snap planes still meet the outer metalwork after re-export.
hull = next(mesh for mesh in doc["meshes"] if mesh["name"] == "CNN_Hull")
bounds = doc["accessors"][hull["primitives"][0]["attributes"]["POSITION"]]
for node, axis, end in zip(nodes, "XXYYZ", ["max", "min", "min", "max", "max"], strict=True):
    position = node.find("Transform/Position")
    value = float(position.get(axis, "0")) if position is not None else 0
    assert abs(value - bounds[end]["XYZ".index(axis)]) < .00001, node.get("Key")
triangles = 0
for mesh in doc["meshes"]:
    primitive, = mesh["primitives"]
    assert set(primitive["attributes"]) == {"POSITION","NORMAL","TEXCOORD_0"}
    if mesh["name"] == "CNN_Dot":
        assert doc["accessors"][primitive["indices"]]["count"] == 6
    count = doc["accessors"][primitive["indices"]]["count"] // 3
    if mesh["name"] in variants:
        assert count == 3808
    elif mesh["name"] != "CNN_Dot":
        triangles += count
assert triangles < 9000
for texture in xml.findall("Texture"):
    path = assets / texture.get("Path")
    assert path.with_suffix(".toml").is_file() and path.read_bytes().startswith(b"\xabKTX 20")
print(f"Release assets passed, {triangles} placed triangles per tube plus two per lit dot")
