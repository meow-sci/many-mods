"""Make a studio scene from one flat, self-contained KSA <Assets> file."""
import argparse
import json
import math
from pathlib import Path
import struct
import xml.etree.ElementTree as ET


def mesh_names(path):
    # Only the JSON chunk is needed to index the atlas. KSA itself reads the binary geometry.
    with path.open("rb") as stream:
        magic, version, total, size, kind = struct.unpack("<4sIII4s", stream.read(20))
        if magic != b"glTF" or version != 2 or kind != b"JSON" or size + 20 > total:
            raise ValueError(f"Expected a GLB 2.0 atlas in {path}")
        return [mesh.get("name") for mesh in json.loads(stream.read(size))["meshes"]]


def transform(instance):
    result = {}
    for component in instance.findall("Transform/*"):
        if component.tag not in ("Position", "Rotation", "Scale"):
            raise ValueError(f"Unsupported transform {component.tag}")
        xyz = [float(component.get(axis, "0")) for axis in "XYZ"]
        if component.tag == "Scale":
            if xyz[0] <= 0 or len(set(xyz)) != 1:
                raise ValueError("Only positive uniform scale is supported")
            result["scale"] = xyz[0]
        elif component.tag == "Rotation":
            result["rotation"] = [math.degrees(angle) for angle in xyz]
        else:
            result["position"] = xyz
    return result


def scene(xml, part_id):
    root = ET.parse(xml).getroot()
    assets = {}
    atlases = {}
    for item in root:
        if "Id" not in item.attrib:
            continue
        key = item.tag, item.attrib["Id"]
        if key in assets:
            raise ValueError(f"Duplicate asset {key}")
        assets[key] = item
        if item.tag == "MeshAtlas" and item.get("HostOnly", "").lower() != "true":
            if item.get("Inverted", "").lower() == "true":
                continue
            allowed = {mesh.text for mesh in item.findall("Meshes/Mesh")}
            path = (xml.parent / item.attrib["Path"]).resolve(strict=True)
            for name in mesh_names(path):
                if name and not name.startswith("_Col") and (not allowed or name in allowed):
                    atlases.setdefault(name, []).append(path)

    def material(id_):
        pbr = assets["PbrMaterial", id_]
        result = {}
        for tag, field in (("Diffuse", "diffuse"), ("Normal", "normal"), ("AoRoughMetal", "orm"),
                           ("Emissive", "emissive"), ("ThinFilm", "thinFilm")):
            link = pbr.find(tag)
            if link is None:
                if field in ("diffuse", "normal", "orm"):
                    raise ValueError(f"Missing {tag} on {id_}")
                continue
            texture = assets["Texture", link.attrib["Ref"]]
            result[field] = str((xml.parent / texture.attrib["Path"]).resolve(strict=True))
        return result

    draws = []

    def add_components(owner, pose):
        if owner.get("Parent"):
            raise ValueError("Inherited parts need an explicit scene")
        for component in owner.findall("Components/*"):
            if component.tag in ("PartModelGlass", "PartModelDynamic"):
                raise ValueError(f"Unsupported renderer {component.tag}")
            if component.tag != "PartModel" or component.findtext("Internal", "").lower() == "true":
                continue
            if component.findtext("RayTracing") == "ShadowProxy":
                continue
            mesh = component.find("Mesh")
            mat = component.find("Material")
            if mesh is None or mat is None:
                raise ValueError(f"Incomplete PartModel in {owner.attrib['Id']}")
            name = mesh.attrib["Ref"]
            paths = atlases.get(name, [])
            if len(paths) != 1:
                raise ValueError(f"Expected one visible atlas mesh named {name}, found {len(paths)}")
            draws.append({"glb": str(paths[0]), "mesh": name, **pose, **material(mat.attrib["Ref"]),
                          "shadowCaster": component.findtext("ShadowCaster", "true").lower() == "true"})

    part = assets["Part", part_id]
    add_components(part, {})
    for instance in part.findall("SubParts/SubPart"):
        subpart = assets["SubPart", instance.attrib["Ref"]]
        if subpart.find("SubParts") is not None or instance.find("SubParts") is not None or instance.get("Parent"):
            raise ValueError("Nested subparts need an explicit scene")
        add_components(subpart, transform(instance))
    if not draws:
        raise ValueError(f"No visible opaque PartModel in {part_id}")
    return {"models": draws}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("xml", type=Path)
    parser.add_argument("part_id")
    parser.add_argument("--out", required=True, type=Path)
    args = parser.parse_args()
    if args.out.suffix.lower() != ".json":
        parser.error("Choose a .json output file")
    try:
        text = json.dumps(scene(args.xml, args.part_id), indent=2, allow_nan=False)
        args.out.parent.mkdir(parents=True, exist_ok=True)
        args.out.write_text(text + "\n", encoding="utf-8")
    except (KeyError, OSError, ValueError, struct.error, ET.ParseError) as error:
        parser.error(f"Cannot resolve the local static part ({error}). Check its XML, atlas and map references.")
