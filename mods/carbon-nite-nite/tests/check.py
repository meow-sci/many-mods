"""Check the chamber, animation slots and release payload using only Python."""
import json
import struct
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

root = Path(__file__).resolve().parents[1]
assets = root / "assets"
xml = ET.parse(assets / "CarbonNiteNite.xml")
for cue, clip in (
    ("CNN_Love", "i_love_you.ogg"), ("CNN_Know", "i_know.ogg"),
    ("CNN_Swish", "swish.ogg"), ("CNN_Reel", "reel.ogg"),
    ("CNN_Vacuum", "vacuum.ogg"), ("CNN_Ready", "ready.ogg"),
    ("CNN_Refill", "refill.ogg"), ("CNN_Awake", "awake.ogg"),
    ("CNN_Hinge", "hinge.ogg"),
):
    sound = xml.find(f"Sound[@Id='{cue}']")
    assert sound.get("SimSpeed") == "Ignore" and sound.find("Channel").get("Ref") == "SfxChannel"
    ref = sound.find("SoundFiles/SoundFile").get("Ref")
    source = xml.find(f"SoundFile[@Id='{ref}']")
    assert source.get("TwoD") == "true" and source.find("Loop") is None
    assert source.get("Path") == "Audio/" + clip
    data = (assets / source.get("Path")).read_bytes()
    assert data.startswith(b"OggS") and b"\x01vorbis" in data[:64]
assert xml.find("SoundFile[@Id='CNN_Love_File']").get("Volume") == "0.5775"
assert xml.find("SoundFile[@Id='CNN_Know_File']").get("Volume") == "0.75"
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
reliefs = variants | {"CNN_Imprint"}
far = {mesh+"Far":952 for mesh in reliefs}
far.update(CNN_WestFar=48, CNN_EastFar=48, CNN_NorthFar=32, CNN_SouthFar=32)
assert {v+"_Visual" for v in far} | {s.get("Ref") for s in slots} | {"CNN_Dot_Visual"} | {v+"_Visual" for v in variants} == {s.get("Id") for s in xml.findall("SubPart")}
assert {s.get("Key") for s in slots if s.find("Transform/Scale") is None} == {"Hatch","Hull","Vacant","Door","Pane"}
art = root / "art"
assert (art / "Library.blend").stat().st_size > 1024
assert struct.unpack_from(">II", (art / "cake-mask.png").read_bytes(), 16) == (368, 448)
grid = [list(map(float, line.split())) for line in (art / "relief.txt").read_text().splitlines()]
assert len(grid) == 57 and all(len(row) == 35 for row in grid)
# The high paw must project ahead of its opposite and still clear the pane.
high_paw = max(max(row[25:30]) for row in grid[23:30])
low_paw = max(max(row[6:11]) for row in grid[31:38])
assert high_paw > low_paw + .04
assert .15 < max(map(max, grid)) < .26
for texture in xml.findall("Texture"):
    png = (art / texture.get("Id")).with_suffix(".png").read_bytes()
    side = 256 if texture.get("Id").startswith("CNN_Arm_") else 2048
    assert struct.unpack_from(">II", png, 16) == (side,side)
print("Source checks passed")
if "--source-only" in sys.argv:
    sys.exit(0)

blob = (assets / xml.find("MeshAtlas").get("Path")).read_bytes()
assert blob[:4] == b"glTF" and struct.unpack_from("<I",blob,8)[0] == len(blob)
doc = json.loads(blob[20:20+struct.unpack_from("<I",blob,12)[0]])
binary = 28 + struct.unpack_from("<I", blob, 12)[0]


def texture_coords(primitive):
    accessor = doc["accessors"][primitive["attributes"]["TEXCOORD_0"]]
    view = doc["bufferViews"][accessor["bufferView"]]
    start = binary + view["byteOffset"] + accessor.get("byteOffset", 0)
    assert accessor["componentType"] == 5126 and view.get("byteStride", 8) == 8
    return struct.iter_unpack("<ff", blob[start:start + accessor["count"]*8])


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
    # The stencil shares a tile with the lamps and glass. Check the shipped UVs.
    if mesh["name"] in {"CNN_Dot", "CNN_Lights", "CNN_Vacant", "CNN_Occupied"}:
        assert all(512 < u*2048 < 560 and 1536 < v*2048 < 1920 for u,v in texture_coords(primitive))
    elif mesh["name"] == "CNN_Pane":
        assert all(v*2048 > 1920 for u,v in texture_coords(primitive))
    elif mesh["name"] == "CNN_Hull":
        assert sum(560 < u*2048 < 1024 and 1536 < v*2048 < 1920 for u,v in texture_coords(primitive)) == 11*5*4
    if mesh["name"] == "CNN_Dot":
        assert doc["accessors"][primitive["indices"]]["count"] == 6
    count = doc["accessors"][primitive["indices"]]["count"] // 3
    if mesh["name"] in far:
        assert count == far[mesh["name"]]
    elif mesh["name"] in variants:
        assert count == 3808
    elif mesh["name"] != "CNN_Dot":
        triangles += count
assert triangles == 7998
for texture in xml.findall("Texture"):
    path = assets / texture.get("Path")
    family, side = 6, 2048
    if path.stem.endswith("_Emissive"):
        family, side = 4, 512 if "Poses" in path.stem else 1024
    elif path.stem.endswith("_ORM"):
        side = 1024
    elif path.stem.endswith("_Normal"):
        family = 5
    if path.stem.startswith("CNN_Arm_"):
        side //= 8
    assert path.with_suffix(".toml").read_text().strip() == f"scblockformatfamily = {family}"
    with path.open("rb") as stream:
        header = stream.read(48)
    assert header.startswith(b"\xabKTX 20")
    assert struct.unpack_from("<II",header,20) == (side,side)
    assert struct.unpack_from("<I",header,40)[0] == side.bit_length()-2
print(f"Release assets passed, {triangles} placed triangles per tube plus two per lit dot")
