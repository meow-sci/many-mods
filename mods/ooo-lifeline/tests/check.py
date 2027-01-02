"""Guard anchor dimensions, material budget and mesh/pick consistency without KSA."""
import json
from pathlib import Path
import struct
import xml.etree.ElementTree as ET

assets = Path(__file__).resolve().parents[1] / "assets"
root = ET.parse(assets / "OutOfLifeline.xml")
collision = (assets / root.find("MeshAtlas[@HostOnly='true']").get("Path")).read_bytes()
hulls = json.loads(collision[20:20+struct.unpack_from("<I",collision,12)[0]])
hull, = hulls["meshes"]
assert hull["name"] == "_ColMesh_OL_Bracket"
assert hulls["accessors"][hull["primitives"][0]["attributes"]["POSITION"]]["count"] == 8
atlas = (assets / root.find("MeshAtlas[@Id='OL_Meshes']").get("Path")).read_bytes()
assert struct.unpack_from("<4sII", atlas) == (b"glTF", 2, len(atlas))
doc = json.loads(atlas[20:20+struct.unpack_from("<I",atlas,12)[0]])
meshes = {mesh["name"]: mesh for mesh in doc["meshes"]}
assert set(meshes) == {ref.get("Ref") for ref in root.findall("SubPart/Components/PartModel/Mesh")}
assert len(meshes) == 8 and len(root.findall("Part")) == 5
assert root.find("EditorTagDef").get("Id") == "Tethers"
for part in root.findall("Part"):
    assert [tag.get("Ref") for tag in part.findall("EditorTags/EditorTag")] == ["Tethers","Radial"]
    assert len(part.findall("SubParts/SubPart[@Ref='OL_Placard_Visual']")) == 1
    assert part.find(".//Flags").text == "ToSurface"
    if part.get("Id").endswith("Spool"):
        box, = part.findall(".//Box")
        assert [float(box.find("Length"+axis).get("M")) for axis in "XYZ"] == [.222,.392,.223]
        continue
    brackets = part.findall("SubParts/SubPart[@Ref='OL_Bracket_Visual']")
    wedges = part.findall(".//ConvexHull")
    assert len(brackets) == len(wedges) == 2
    for bracket, wedge in zip(brackets,wedges):
        assert bracket.find("Transform/Position").get("Y") == wedge.find("LocationAsmb").get("Y")
        assert wedge.find("Mesh").get("Ref") == hull["name"]

def bounds(name,budget):
    prim, = meshes[name]["primitives"]
    assert doc["accessors"][prim["indices"]]["count"] <= budget*3
    return doc["accessors"][prim["attributes"]["POSITION"]]

eye = bounds("OL_Harness",450)
assert abs(eye["min"][1]+.0539)<.00001 and abs(eye["max"][2]-.0462)<.00001
assert abs(eye["min"][2]+.0567)<.00001
assert abs(bounds("OL_Bracket",240)["min"][2]+.125)<.00001
assert abs(bounds("OL_Placard",100)["max"][0]-.025)<.00001
assert abs(bounds("OL_Spool",2000)["min"][2]+.223)<.00001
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
    assert 0 < triangles <= 64
    pos = doc["accessors"][prim["attributes"]["POSITION"]]
    assert abs(pos["max"][1]-pos["min"][1] - mm/1000) < .00001
    assert abs(pos["max"][2]+.075)<.00001 and abs(pos["min"][2]+.109)<.00001
    print(f"{mesh} {triangles} triangles, {mm} mm long")
textures = root.findall("Texture")
assert len(textures) == 6
for texture in textures:
    path = assets / texture.get("Path")
    header = path.read_bytes()[:48]
    assert header.startswith(b"\xabKTX 20")
    size = 256 if "Badge" in path.stem else 512
    assert struct.unpack_from("<II",header,20) == (size,size)
    assert struct.unpack_from("<I",header,40)[0] == size.bit_length()-2
    fmt = 5 if path.stem.endswith("_Normal") else 6
    assert path.with_suffix(".toml").read_text().strip() == f"scblockformatfamily = {fmt}"
print("Shared hardware and placard KTX2 maps with mip chains and correct sidecars")
