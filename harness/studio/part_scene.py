"""Make a studio scene from one flat KSA Part or StaticObject and its local assets."""
import argparse
import json
import math
from pathlib import Path
import struct
import xml.etree.ElementTree as ET


def glb_json(path):
    # Only the JSON chunk is needed to index the atlas. KSA itself reads the binary geometry.
    with path.open("rb") as stream:
        magic, version, total, size, kind = struct.unpack("<4sIII4s", stream.read(20))
        if magic != b"glTF" or version != 2 or kind != b"JSON" or size + 20 > total:
            raise ValueError(f"Expected a GLB 2.0 atlas in {path}")
        return json.loads(stream.read(size))


def animated_keys(path):
    # Match KeyframeAnimationData.Template.DoLoad. Channels target pivots. KSA exposes
    # the *named descendants* of those pivots as tracks, excluding channel targets.
    data = glb_json(path)
    nodes = data["nodes"]
    targets = {c["target"]["node"] for c in data["animations"][0]["channels"] if "node" in c["target"]}
    pending = list(targets)
    seen = set()
    names = set()
    while pending:
        index = pending.pop()
        if index in seen:
            continue
        seen.add(index)
        node = nodes[index]
        pending.extend(node.get("children", []))
        if index not in targets and node.get("name"):
            names.add(node["name"])
    if not names:
        raise ValueError(f"No native keyframe subpart tracks in {path}")
    return names


def transform(instance):
    result = {}
    for component in instance.findall("Transform/*"):
        if component.tag not in ("Position", "Rotation", "Scale"):
            raise ValueError(f"Unsupported transform {component.tag}")
        xyz = [float(component.get(axis, "0")) for axis in "XYZ"]
        if component.tag == "Scale":
            if not all(math.isfinite(value) and value > 0 for value in xyz):
                raise ValueError("Scale components must be finite and positive")
            result["scale"] = xyz[0] if max(xyz) - min(xyz) <= max(xyz) * 2e-5 else xyz
        elif component.tag == "Rotation":
            result["rotation"] = [math.degrees(angle) for angle in xyz]
        else:
            result["position"] = xyz
    return result


def emitter(component, pose):
    kind = component.findtext("Type", "Spot")
    if kind not in ("Point", "Spot"):
        raise ValueError(f"Expected a Point or Spot light, got {kind}")
    rgb = component.find("Color")
    if rgb is not None and rgb.get("Name"):
        raise ValueError("Indexed colors need explicit RGB in the studio scene")
    result = {"type": kind, "mount": pose, **transform(component)}
    if rgb is not None:
        result["color"] = [float(rgb.get(axis, "1")) for axis in "RGB"]
    else:
        result["color"] = [0.5] * 3
    for tag in ("Range", "Intensity", "InnerAngle", "OuterAngle"):
        field = component.find(tag)
        if field is not None:
            n = float(field.attrib["Value"])
            result[tag[0].lower() + tag[1:]] = math.degrees(n) if tag.endswith("Angle") else n
    return result


def scene(xml, part_id, materials=None):
    root = ET.parse(xml).getroot()
    if materials is not None:
        if materials.resolve().parent != xml.resolve().parent:
            raise ValueError("Place the material library in the same directory as the asset XML")
        root.extend(item for item in ET.parse(materials).getroot() if item.tag in ("Texture", "PbrMaterial"))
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
            for mesh in glb_json(path)["meshes"]:
                name = mesh.get("name")
                if name and not name.startswith("_Col") and (not allowed or name in allowed):
                    atlases.setdefault(name, []).append(path)

    def material(id_):
        pbr = assets["PbrMaterial", id_]
        result = {}
        for tag, field in (("Diffuse", "diffuse"), ("Normal", "normal"), ("AoRoughMetal", "orm"),
                           ("Emissive", "emissive"), ("ThinFilm", "thinFilm"), ("Alpha", "alpha")):
            link = pbr.find(tag)
            if link is None:
                if field in ("diffuse", "normal", "orm"):
                    raise ValueError(f"Missing {tag} on {id_}")
                continue
            texture = assets["Texture", link.attrib["Ref"]]
            result[field] = str((xml.parent / texture.attrib["Path"]).resolve(strict=True))
        return result

    draws, lights = [], []

    def add_components(owner, pose):
        if owner.get("Parent"):
            raise ValueError("Inherited parts need an explicit scene")
        facility = owner.tag == "StaticObject"
        for component in owner.findall("PartModels/*" if facility else "Components/*"):
            if component.tag == "PartModelDynamic":
                raise ValueError(f"Unsupported renderer {component.tag}")
            if component.tag == "Light":
                lights.append(emitter(component, pose))
                continue
            if component.tag not in ("PartModel", "PartModelGlass") or component.findtext("Internal", "").lower() == "true":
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
            kind = "static" if facility else "glass" if component.tag == "PartModelGlass" else "part"
            draws.append({"glb": str(paths[0]), "mesh": name, "renderer": kind, **pose, **material(mat.attrib["Ref"]),
                          "shadowCaster": component.findtext("ShadowCaster", "true").lower() == "true"})

    part = assets.get(("Part", part_id))
    if part is None:
        part = assets["StaticObject", part_id]
    add_components(part, {})
    animations = {}
    for ref in part.findall("Components/KeyframeAnimationModule/KeyframeAnimation"):
        clip = assets["KeyframeAnimation", ref.attrib["Ref"]]
        path = (xml.parent / clip.attrib["Path"]).resolve(strict=True)
        for name in animated_keys(path):
            if name in animations:
                raise ValueError(f"Ambiguous animation for {name}")
            animations[name] = str(path)
    for instance in part.findall("SubParts/SubPart"):
        subpart = assets["SubPart", instance.attrib["Ref"]]
        if subpart.find("SubParts") is not None or instance.find("SubParts") is not None or instance.get("Parent"):
            raise ValueError("Nested subparts need an explicit scene")
        pose = transform(instance)
        if key := instance.get("Key"):
            pose["key"] = key
            if key in animations:
                pose["animation"] = animations[key]
        add_components(subpart, pose)
    if not draws:
        raise ValueError(f"No visible PartModel in {part_id}")
    return {"models": draws, **({"lights": lights} if lights else {})}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("xml", type=Path)
    parser.add_argument("part_id")
    parser.add_argument("--materials", type=Path, help="Separate material library beside the XML")
    parser.add_argument("--out", required=True, type=Path)
    args = parser.parse_args()
    if args.out.suffix.lower() != ".json":
        parser.error("Choose a .json output file")
    try:
        text = json.dumps(scene(args.xml, args.part_id, args.materials), indent=2, allow_nan=False)
        args.out.parent.mkdir(parents=True, exist_ok=True)
        args.out.write_text(text + "\n", encoding="utf-8")
    except (KeyError, IndexError, OSError, ValueError, struct.error, ET.ParseError) as error:
        parser.error(f"Cannot resolve the local asset ({error}). Check its XML, atlas, animation and map references.")
