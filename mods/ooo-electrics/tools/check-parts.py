"""Check the shipped Out of Power Systems art and native part contracts without KSA or Blender."""
import argparse
import json
import math
from pathlib import Path
import struct
import sys
import tomllib
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "art"))
from light_aim import clip

# W, kg. One switch powers the whole part, including both projectors on the twin.
RATINGS = {
    "LightAmber": (2, .32), "LightRed": (2, .32),
    "LightFlood": (20, .68), "LightTwin": (14, .85), "LightPod": (7, .32),
    "LightStripS": (2, .032), "LightStripL": (6, .105),
    "LightButtonAmber": (.6, .162), "LightButtonRed": (.6, .162), "LightFloodS": (10, .4),
}
# Lateral offsets, range, intensity per emitter, inner and outer half angles in degrees.
BEAMS = {
    "LightFlood": ([0], 10, 80, 28, 55), "LightFloodS": ([0], 7, 40, 28, 55),
    "LightTwin": ([-.084, .084], 20, 360, 8, 18), "LightPod": ([0], 25, 800, 5, 12),
    "LightStripS": ([0], 2.5, 5, 35, 65), "LightStripL": ([-.1, .1], 3, 7.5, 35, 65),
}


def check(ok, message):
    if not ok:
        raise ValueError(message)


def one(tree, path):
    hits = tree.findall(path)
    check(len(hits) == 1, f"Expected one {path} under {tree.get('Id', tree.tag)}, got {len(hits)}")
    return hits[0]


def vector(element):
    return [float(element.get(k, 0)) for k in "XYZ"]


def close(actual, expected, label):
    check(len(actual) == len(expected) and all(abs(a-b) < 1e-5 for a, b in zip(actual, expected)),
          f"{label} is {actual}, expected {expected}")


def meshes(path):
    data = path.read_bytes()
    magic, version, length, size, kind = struct.unpack_from("<4sIII4s", data)
    check((magic, version, length, kind) == (b"glTF", 2, len(data), b"JSON"), f"Invalid GLB {path}")
    glb = json.loads(data[20:20+size])
    access = glb["accessors"]
    found = {}
    for mesh in glb["meshes"]:
        name = mesh["name"]
        prim, = mesh["primitives"]
        attrs = prim["attributes"]
        check(name not in found and {"POSITION", "NORMAL", "TEXCOORD_0"} <= attrs.keys(),
              f"{path} has duplicate or incomplete mesh {name}")
        xyz = access[attrs["POSITION"]]
        count = access[prim["indices"]]["count"]
        check(prim.get("mode", 4) == 4 and count and count % 3 == 0, f"{name} is not a triangle list")
        found[name] = (xyz["min"], xyz["max"], count // 3)
    return found


def check_beams(name, beams, lens):
    if name in ("LightAmber", "LightRed", "LightButtonAmber", "LightButtonRed"):
        check(len(beams) == 1, f"{name}: one native marker glow")
        glow, = beams
        check(glow.findtext("Type") == "Point", f"{name}: marker glow type")
        button = "Button" in name
        close(vector(one(glow, "Transform/Position")), [0, 0, .082 if button else .11], f"{name}: emitter position")
        close([float(one(glow, k).get("Value")) for k in ("Range", "Intensity")],
              [.28, .25] if button else [.42, .45], f"{name}: low-range glow")
        color = one(glow, "Color")
        close([float(color.get(k)) for k in "RGB"], [1, .25, .015] if "Amber" in name else [1, .018, .008], f"{name}: glow color")
        return
    offsets, reach, power, inner, outer = BEAMS.get(name, ([], 0, 0, 0, 0))
    check(len(beams) == len(offsets), f"{name} beam count")
    for beam, y in zip(beams, offsets):
        check(beam.findtext("Type") == "Spot", f"{name} beam type")
        close(vector(one(beam, "Transform/Position")), [0, y, lens + .004], f"{name} emitter")
        # KSA starts beams along +X. The twin is splayed six degrees either side of +Z.
        rotation = [0, -math.pi / 2, 0]
        if name == "LightTwin":
            rotation = [0, math.radians(-84), math.copysign(math.pi / 2, y)]
        close(vector(one(beam, "Transform/Rotation")), rotation, f"{name} rotation")
        values = [float(one(beam, k).get("Value")) for k in ("Range", "Intensity", "InnerAngle", "OuterAngle")]
        close(values, [reach, power, math.radians(inner), math.radians(outer)], f"{name} beam")


def check_aim(path, pivot):
    data = path.read_bytes()
    size = struct.unpack_from("<I", data, 12)[0]
    doc = json.loads(data[20:20 + size])
    payload = data[28 + size:]
    animation, = doc["animations"]
    channel, = animation["channels"]
    sampler = animation["samplers"][channel["sampler"]]
    check(channel["target"]["path"] == "rotation", f"{path}: hinge rotation channel")
    close(doc["nodes"][channel["target"]["node"]]["translation"], pivot, f"{path}: hinge pivot")

    def values(index, width):
        accessor = doc["accessors"][index]
        view = doc["bufferViews"][accessor["bufferView"]]
        offset = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        return list(struct.iter_unpack("<" + "f" * width, payload[offset:offset + accessor["count"] * width * 4]))

    times = [t[0] for t in values(sampler["input"], 1)]
    rotations = values(sampler["output"], 4)
    close(times, [0, .5, 1, 1.5, 2], f"{path}: rotation times")
    check(len(rotations) == len(times), f"{path}: missing rotation keys")
    angles = []
    for x, y, z, w in rotations:
        close([x, z, y*y + w*w], [0, 0, 1], f"{path}: normalized Y-axis rotation")
        angles.append(math.degrees(2 * math.atan2(y, w)))
    check(all(abs(a - b) < .001 for a, b in zip(angles, [-10, 80, 170, 260, 350])),
          f"{path}: expected full continuous rotation, got {angles}")


def check_part(folder, root, name, spec, files):
    prefix = "RoverLights_" + name
    part = one(root, f"Part[@Id='{prefix}']")
    one(part, "EditorTags/EditorTag[@Ref='Lights']")
    power = one(part, "Components/PowerConsumer[@LightSwitch='true']/Consumed")
    mass = one(part, "InertMasses/CustomMass/Mass")
    close([float(power.get("W")), float(mass.get("Kg"))], RATINGS[name], f"{name} W/kg")
    head = spec.get("headSize")
    for key in ("Mount", "Node"):
        connector = one(part, f"Connectors/Connector[@Key='{key}']")
        expected = "ToSurface" if key == "Mount" else None
        check(connector.findtext("Flags") == expected, f"{name} {key} attachment mode")
        close(vector(one(connector, "Transform/Position")), spec["connectors"]["Mount"]["at"], f"{name} anchor")
        close(vector(one(connector, "Transform/Rotation")), [0, 0, math.pi] if head else [0, math.pi/2, 0],
              f"{name} mount direction")
    for suffix, atlas in (("", "_Atlas"), ("_Collision", "_CollisionAtlas")):
        resource = one(root, f"MeshAtlas[@Id='{prefix}{atlas}']")
        path = f"Meshes/{name}{suffix}.glb"
        check(resource.get("Path") == path and resource.get("HostOnly", "false") == ("true" if suffix else "false"),
              f"{name} atlas {atlas}")
        files.add(path)
    models = meshes(folder / f"Meshes/{name}.glb")
    colliders = meshes(folder / f"Meshes/{name}_Collision.glb")
    hull, = spec["hulls"]
    collision_name = f"_ColMesh_{name}_1"
    low, high, count = colliders[collision_name]
    check(len(colliders) == 1 and count == 12, f"{name} must use one box hull")
    close(low, hull["box"]["min"], f"{name} hull min")
    close(high, hull["box"]["max"], f"{name} hull max")

    total = 0
    bounds = []
    check(len(part.findall("SubParts/SubPart")) == len(spec["subparts"]), f"{name} subpart count")
    for piece in spec["subparts"]:
        key = piece["name"]
        model = f"{name}_{key}"
        ref = f"{prefix}_{key}"
        link = one(part, f"SubParts/SubPart[@Key='{key}'][@Ref='{ref}']")
        close(vector(one(link, "Transform/Position")), piece["pivot"], f"{name} {key} pivot")
        node = one(root, f"SubPart[@Id='{ref}']/Components")
        one(node, f"PartModel/Mesh[@Ref='{model}']")
        one(node, f"PartModel/Material[@Ref='RoverLights_{spec['set']}']")
        one(node, f"MeshView/Mesh[@Ref='{model}_VM']")
        low, high, count = models.pop(model)
        total += count
        models.pop(model + "_VM")
        bounds.append([[v+p for v, p in zip(end, piece["pivot"])] for end in (low, high)])
        if key == hull["on"]:
            one(node, f"Collider/Colliders/ConvexHull/Mesh[@Ref='{collision_name}']")
        else:
            check(node.find("Collider") is None, f"{name} moving collider")
        if key == "Base":
            check(not node.findall("Light"), f"{name} fixed beam under moving head")
        else:
            check_beams(name, node.findall("Light"), head[2]/2 if head else spec["size"][2])
        if key == "Head":
            close(low, [-x/2 for x in head], f"{name} head min")
            close(high, [x/2 for x in head], f"{name} head max")
            check(math.hypot(head[0], head[2])/2 < piece["pivot"][0], f"{name} can foul its mount")
    check(not models and 0 < total <= spec["budget"], f"{name} unexpected meshes or {total} triangles")
    x, y, z = spec["size"]
    close([min(t[0][i] for t in bounds) for i in range(3)], [0, -y/2, -z/2] if head else [-x/2, -y/2, 0],
          f"{name} lower bounds")
    close([max(t[1][i] for t in bounds) for i in range(3)], [x, y/2, z/2] if head else [x/2, y/2, z],
          f"{name} upper bounds")
    if head:
        aim = one(part, "Components/KeyframeAnimationModule")
        check(aim.get("ShowDeployRetract", "false") == "false", f"{name} must use the Actuate slider")
        one(aim, f"KeyframeAnimation[@Ref='{prefix}_Aim']")
        path = f"Animations/{name}.glb"
        files.add(path)
        one(root, f"KeyframeAnimation[@Id='{prefix}_Aim'][@Path='{path}']")
        check_aim(folder / path, spec["subparts"][1]["pivot"])
        check((folder / path).read_bytes() == clip(spec["subparts"][1]["pivot"]),
              f"Stale {path}, rebuild with art/light_aim.py")
    else:
        check(part.find("Components/KeyframeAnimationModule") is None, f"{name} unexpected tilt")
    print(f"{name:<18} {total:>4}/{spec['budget']:>4} visible triangles")
    return total


def check_maps(folder, root, name, spec, files):
    material = one(root, f"PbrMaterial[@Id='RoverLights_{name}']")
    block_bytes = 0
    for channel in ("Diffuse", "Normal", "ORM", "Emissive"):
        key = f"RoverLights_{name}_{channel}"
        one(material, f"{'AoRoughMetal' if channel == 'ORM' else channel}[@Ref='{key}']")
        base = f"Textures/PreGame_Rover_{name}_{channel}"
        one(root, f"Texture[@Id='{key}'][@Path='{base}.ktx2'][@Category='Vessel']")
        files.update((base + ".ktx2", base + ".toml"))
        data = (folder / (base + ".ktx2")).read_bytes()
        check(data.startswith(b"\xabKTX 20\xbb\r\n\x1a\n"), f"Invalid KTX2 {key}")
        width, height, depth, layers, faces, levels = struct.unpack_from("<6I", data, 20)
        side = spec.get("ship", {}).get(channel, spec["size"])
        check((width, height, depth, layers, faces) == (side, side, 0, 0, 1) and levels == side.bit_length() - 2
              and side >= 4 and side & (side - 1) == 0 and side <= 1024,
              f"{key} expected {side}px with mips through 4px, got {width}x{height}, {levels} levels")
        settings = tomllib.loads((folder / (base + ".toml")).read_text(encoding="utf-8-sig"))
        check(settings.get("scblockformatfamily") == (5 if channel == "Normal" else 6), f"{key} block format")
        # BC5 and BC7 store one 16-byte block per 4x4 texels, independently for each mip.
        block_bytes += sum(16 * (((side >> level) + 3) // 4) ** 2 for level in range(levels))
        print(f"{key:<36} {width:>4}px {levels} levels {len(data):>8,} bytes")
    return block_bytes


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", nargs="?", type=Path, help="the unpacked release mod directory")
    args = parser.parse_args()
    folder = args.stage or ROOT / "assets"
    manifest = tomllib.loads(((args.stage or ROOT) / "mod.toml").read_text(encoding="utf-8-sig"))
    check(manifest["name"] == "Out of Power Systems" and manifest["assets"] == ["RoverLights.xml"], "Unexpected manifest")
    dims = json.loads((ROOT / "art/dims.json").read_text(encoding="utf8"))
    root = ET.parse(folder / "RoverLights.xml").getroot()
    ids = [node.get("Id") for node in root]
    check(len(ids) == len(set(ids)) and all(i and i.startswith("RoverLights_") for i in ids), "Invalid asset IDs")
    check(dims["parts"].keys() == RATINGS.keys() and len(root.findall("Part")) == len(RATINGS), "Unexpected roster")
    check({t.get("Ref") for t in root.findall(".//EditorTag")} == {"Lights"}, "Unexpected category dependency")
    check(set(dims["sets"]) == {"Lights", "LightsMini"}, "Unexpected atlases")
    files = {"RoverLights.xml"}
    total = sum(check_part(folder, root, name, spec, files) for name, spec in dims["parts"].items())
    block_bytes = sum(check_maps(folder, root, name, spec, files) for name, spec in dims["sets"].items())
    print(f"BC5/BC7 data including mipmaps: {block_bytes:,} bytes")
    check(block_bytes <= 7 * 1024**2, "Shared atlases exceed 7 MiB of texture blocks")
    if args.stage:
        files.update(("mod.toml", "LICENSE"))
    present = {f.relative_to(folder).as_posix() for f in folder.rglob("*") if f.is_file()}
    check(files == present, f"Missing {sorted(files-present)}, unexpected {sorted(present-files)}")
    print(f"PASS {len(RATINGS)} fixtures, {total:,} visible triangles, {len(files)} files")


if __name__ == "__main__":
    try:
        main()
    except (OSError, KeyError, ValueError, TypeError, ET.ParseError, struct.error) as exc:
        sys.exit(f"FAIL {exc}")
