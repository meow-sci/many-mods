"""Guard anchor dimensions, material budget and mesh/pick consistency without KSA."""
import json
from pathlib import Path
import struct
import xml.etree.ElementTree as ET

assets = Path(__file__).resolve().parents[1] / "assets"
root = ET.parse(assets / "OutOfLifeline.xml")
atlas = (assets / root.find("MeshAtlas").get("Path")).read_bytes()
assert struct.unpack_from("<4sII", atlas) == (b"glTF", 2, len(atlas))
doc = json.loads(atlas[20:20+struct.unpack_from("<I",atlas,12)[0]])
meshes = {mesh["name"]: mesh for mesh in doc["meshes"]}
assert set(meshes) == {ref.get("Ref") for ref in root.findall(".//Mesh")}
assert len(meshes) == len(root.findall("Part")) == 4
for mm in (250, 500, 1000, 2000):
    part = root.find(f"Part[@Id='OutOfOptions_TetherAnchor{mm}']")
    name = part.find("SubParts/SubPart").get("Ref")
    visual = root.find(f"SubPart[@Id='{name}']/Components")
    mesh = visual.find("PartModel/Mesh").get("Ref")
    assert mesh == visual.find("MeshView/Mesh").get("Ref")
    assert visual.find("PartModel/Material").get("Ref") == root.find("PbrMaterial").get("Id")
    prim, = meshes[mesh]["primitives"]
    assert set(prim["attributes"]) == {"POSITION","NORMAL","TEXCOORD_0"}
    triangles = doc["accessors"][prim["indices"]]["count"] // 3
    assert 0 < triangles <= 550
    pos = doc["accessors"][prim["attributes"]["POSITION"]]
    assert abs(pos["max"][1]-pos["min"][1] - mm/1000) < .00001
    assert abs(pos["max"][2]) < .00001 and abs(pos["min"][2]+.125) < .00001
    print(f"{mesh} {triangles} triangles, {mm} mm long")
textures = root.findall("Texture")
assert len(textures) == 3
for texture in textures:
    path = assets / texture.get("Path")
    header = path.read_bytes()[:48]
    assert header.startswith(b"\xabKTX 20")
    assert struct.unpack_from("<II",header,20) == (512,512)
    assert struct.unpack_from("<I",header,40)[0] == 8
    fmt = 5 if path.stem.endswith("_Normal") else 6
    assert path.with_suffix(".toml").read_text().strip() == f"scblockformatfamily = {fmt}"
print("Three shared 512px KTX2 maps with mip chains and correct sidecars")
