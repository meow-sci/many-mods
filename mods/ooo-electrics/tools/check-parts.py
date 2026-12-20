"""Check the shipped Out of Power Systems art and native part contracts without KSA or Blender."""
import argparse
from collections import Counter
import hashlib
from itertools import product
import json
import math
from pathlib import Path
import struct
import sys
import tomllib
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]

# W, kg. The modular lamps all use 7 W per head and one switch per assembly.
HEAD_COUNTS = {"LightPod": 1, "LightTwin": 2, "LightFloodS": 4, "LightFlood": 6, "LightBar8": 8}
HEAD_NAMES = {"LightPod": "Rover LED Spotlight", "LightTwin": "Rover LED Twin Headlight Bar",
              "LightFloodS": "Rover LED Quad Headlight Bar", "LightFlood": "Rover LED Six-Head Headlight Bar",
              "LightBar8": "Rover LED Eight-Head Headlight Bar"}
PITCH = .125
HINGE_HEIGHT = .072
HEAD_SIZE = (.09, .097, .084)
STRIP_SIZE = (.034, .250, .020)
WARM_WHITE = (1, .417266, .100008)
MARKER_COLORS = {
    "Amber": (1, .25, .015), "Red": (1, .018, .008), "Green": (.025, 1, .045),
    "Blue": (.02, .19, 1), "White": WARM_WHITE,
}
STRIP_COLORS = {"LightAmber": "Amber", "LightRed": "Red", "LightStripGreen": "Green",
                "LightStripBlue": "Blue", "LightStripS": "White"}
BUTTON_COLORS = {f"LightButton{color}": color for color in MARKER_COLORS}
FIXED_COLORS = {**STRIP_COLORS, **BUTTON_COLORS}
RATINGS = {
    **{name: (1, .04) for name in STRIP_COLORS},
    **{name: (.6, .162) for name in BUTTON_COLORS},
    **{name: (7*n, .12 + .20*n + .04*(n-1)) for name, n in HEAD_COUNTS.items()},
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


def placed_bounds(low, high, position, rotation, scale):
    """KSA XYZ Euler rotation and translation of the local mesh AABB."""
    sx, sy, sz = (math.sin(angle) for angle in rotation)
    cx, cy, cz = (math.cos(angle) for angle in rotation)
    points = []
    for x, y, z in product(*zip(low, high)):
        x, y, z = x*scale[0], y*scale[1], z*scale[2]
        y, z = cx*y-sx*z, sx*y+cx*z
        x, z = cy*x+sy*z, -sy*x+cy*z
        x, y = cz*x-sz*y, sz*x+cz*y
        points.append((x+position[0], y+position[1], z+position[2]))
    return [[min(axis) for axis in zip(*points)], [max(axis) for axis in zip(*points)]]


def rotation_quaternion(rotation):
    sx, sy, sz = (math.sin(angle/2) for angle in rotation)
    cx, cy, cz = (math.cos(angle/2) for angle in rotation)
    return [sx*cy*cz-cx*sy*sz, cx*sy*cz+sx*cy*sz, cx*cy*sz-sx*sy*cz, cx*cy*cz+sx*sy*sz]


def meshes(path):
    data = path.read_bytes()
    magic, version, length, size, kind = struct.unpack_from("<4sIII4s", data)
    check((magic, version, length, kind) == (b"glTF", 2, len(data), b"JSON"), f"Invalid GLB {path}")
    glb = json.loads(data[20:20+size])
    access = glb["accessors"]
    payload = data[28+size:]

    def values(index, width):
        item = access[index]
        view = glb["bufferViews"][item["bufferView"]]
        offset = view.get("byteOffset", 0) + item.get("byteOffset", 0)
        kind = {5126: "f", 5125: "I", 5123: "H", 5121: "B"}[item["componentType"]]
        row = struct.Struct("<" + kind * width)
        return list(row.iter_unpack(payload[offset:offset + item["count"] * row.size]))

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
        positions = values(attrs["POSITION"], 3)
        normals = values(attrs["NORMAL"], 3)
        uvs = values(attrs["TEXCOORD_0"], 2)
        check(all(math.isfinite(v) for p in positions for v in p), f"{name}: invalid vertex")
        check(all(-1e-5 <= v <= 1.00001 for uv in uvs for v in uv), f"{name}: UV outside atlas")
        indices = [value[0] for value in values(prim["indices"], 1)]
        # GLB splits vertices at UV seams and sharp normal edges. Weld positions for the
        # same closed-shell check used by the original art pipeline.
        welded = [tuple(round(v / 1e-5) for v in p) for p in positions]
        if name == "LightPod_Cooler":
            # Chipped and bent fins break the lateral mirror symmetry of the rear
            # cassette. Check real mesh vertices so a texture alone cannot satisfy it.
            vertices = set(welded)
            asymmetric_rear = [p for p in vertices if p[2] < -2500 and (p[0], -p[1], p[2]) not in vertices]
            check(len(asymmetric_rear) >= 8, f"{name}: missing asymmetric rear-fin geometry")
        edges = Counter()
        solid_bolt_face = False
        for i in range(0, len(indices), 3):
            triangle = indices[i:i+3]
            corners = [welded[index] for index in triangle]
            edges.update(tuple(sorted((a, b))) for a, b in zip(corners, corners[1:] + corners[:1]) if a != b)
            if not name.endswith(("_VM", "_Collision")):
                a, b, c = (positions[index] for index in triangle)
                u, v = tuple(y-x for x, y in zip(a, b)), tuple(y-x for x, y in zip(a, c))
                face = (u[1]*v[2]-u[2]*v[1], u[2]*v[0]-u[0]*v[2], u[0]*v[1]-u[1]*v[0])
                length = math.sqrt(sum(x*x for x in face))
                check(length > 1e-13, f"{name}: degenerate visible triangle")
                for index in triangle:
                    normal = normals[index]
                    check(abs(sum(x*x for x in normal)-1) < 1e-4 and
                          sum(x*y for x, y in zip(face, normal))/length > .55,
                          f"{name}: invalid or reversed vertex normal")
                a, b, c = (uvs[index] for index in triangle)
                area = (b[0]-a[0])*(c[1]-a[1]) - (b[1]-a[1])*(c[0]-a[0])
                check(abs(area) > 1e-12, f"{name}: degenerate visible UV triangle")
            if name == "LightBolt":
                # The outward face is normal to native +X. A solid hex cap must cover
                # its axis at the maximum height, whereas a recessed socket has a hole there.
                cap = [positions[index] for index in triangle]
                if all(abs(point[0]-xyz["max"][0]) < 1e-6 for point in cap):
                    signs = [a[1]*b[2]-a[2]*b[1] for a, b in zip(cap, cap[1:]+cap[:1])]
                    solid_bolt_face |= min(signs) >= -1e-10 or max(signs) <= 1e-10
        check(all(count == 2 for count in edges.values()), f"{name}: open or non-manifold shell")
        expected_shells = {"LightBracket": 1, "LightStrip_Housing": 1, "LightPod_Head": 6, "LightOopsPlacard": 1}
        if name in expected_shells:
            # The bracket and strip housing are each a single casting. The
            # projector has one continuous casing shell across its front/rear
            # seam and five optical shells. The plate is a separate reusable shell.
            neighbors = {}
            for a, b in edges:
                neighbors.setdefault(a, set()).add(b)
                neighbors.setdefault(b, set()).add(a)
            unseen = set(neighbors)
            shells = 0
            while unseen:
                shells += 1
                stack = [unseen.pop()]
                while stack:
                    connected = neighbors[stack.pop()] & unseen
                    unseen.difference_update(connected)
                    stack.extend(connected)
            check(shells == expected_shells[name],
                  f"{name}: unexpected connected shell count {shells}")
        if name == "LightBolt":
            check(solid_bolt_face, f"{name}: solid hex head must cover its axial center")
        found[name] = (xyz["min"], xyz["max"], count // 3)
    return found


def check_marker_glow(name, beams):
    check(len(beams) == 1, f"{name}: one native marker glow")
    glow, = beams
    check(glow.findtext("Type") == "Point", f"{name}: marker glow type")
    button = name in BUTTON_COLORS
    close(vector(one(glow, "Transform/Position")), [0, 0, .082 if button else .055], f"{name}: emitter position")
    close([float(one(glow, k).get("Value")) for k in ("Range", "Intensity")],
          [.28, .25] if button else [.35, .35], f"{name}: low-range glow")
    color = one(glow, "Color")
    close([float(color.get(k)) for k in "RGB"], MARKER_COLORS[FIXED_COLORS[name]], f"{name}: glow color")


def check_modular_beams(name, beams, index, count):
    check(len(beams) == 1, f"{name}: each head must own one beam")
    beam, = beams
    check(beam.findtext("Type") == "Spot", f"{name}: expected native spotlight")
    close(vector(one(beam, "Transform/Position")), [0, 0, .046], f"{name}: emitter ahead of lens")
    rotation = [0, -math.pi/2, 0]
    if count > 1 and index in (0, count-1):
        rotation = [0, math.radians(-84), -math.pi/2 if index == 0 else math.pi/2]
    close(vector(one(beam, "Transform/Rotation")), rotation, f"{name}: beam direction")
    reach, intensity, inner, outer = (25, 800, 5, 12) if count == 1 else (20, 360, 8, 18)
    close([float(one(beam, k).get("Value")) for k in ("Range", "Intensity", "InnerAngle", "OuterAngle")],
          [reach, intensity, math.radians(inner), math.radians(outer)], f"{name}: beam settings")
    color = one(beam, "Color")
    close([float(color.get(k)) for k in "RGB"], WARM_WHITE, f"{name}: 2700 K color")


def check_modular_layout(name, spec, part):
    """Independent design contract, even if the XML and dims drift together."""
    count = HEAD_COUNTS[name]
    width = PITCH * count
    close(spec["size"], [.117, width, .084], f"{name}: full mount width")
    close(spec["headSize"], [HEAD_SIZE[0], PITCH*(count-1) + HEAD_SIZE[1], HEAD_SIZE[2]], f"{name}: head envelope")
    check(part.get("DisplayName") == HEAD_NAMES[name], f"{name}: expected published modular display name")
    pieces = {piece["name"]: piece for piece in spec["subparts"]}
    stationary = {"Base", "BracketLeft", "BracketRight", "PivotLeft", "PivotRight"}
    expected = set(stationary)
    expected.update(f"BoltPivot{side}" for side in ("Left", "Right"))
    expected.update(f"BoltFoot{side}{i:02}" for side in ("Left", "Right") for i in (1, 2))
    for key in ("Bracket", "Pivot"):
        for side, sign in (("Left", -1), ("Right", 1)):
            piece = pieces[key + side]
            check(piece.get("template") == "RoverLights_" + key and piece.get("model") == "Light" + key and
                  not piece.get("turns"), f"{name}: stationary shared {key}")
            close(piece["pivot"], [0, sign*(width/2-.010), 0], f"{name} {key}{side}: mount position")
    for side, sign in (("Left", -1), ("Right", 1)):
        close(pieces["BoltPivot"+side]["pivot"], [HINGE_HEIGHT, sign*(width/2-.00635), 0],
              f"{name}: {side} hex head retains nominal mount width")
    for i in range(count):
        suffix = "" if count == 1 else f"{i+1:02}"
        y = (i-(count-1)/2) * PITCH
        head_template = "LightPod_Head" if count == 1 else "Projector_Bar" + (
            "Left" if i == 0 else "Right" if i == count-1 else "Center")
        layout = [("Head"+suffix, "LightPod_Head", head_template, y),
                  ("Cooler"+suffix, "LightPod_Cooler", "Projector_Cooler", y)]
        if i < count-1:
            layout.append(("Spacer"+suffix, "LightBar_Spacer", "Projector_Spacer", y+PITCH/2))
        for key, model, template, offset in layout:
            expected.add(key)
            piece = pieces[key]
            check(piece.get("model") == model and piece.get("template") == "RoverLights_" + template and
                  piece.get("turns") == "Y", f"{name} {key}: shared moving model")
            close(piece["pivot"], [HINGE_HEIGHT, offset, 0], f"{name} {key}: 125 mm pitch")
            close(piece.get("rotation", [0, 0, 0]), [0, 0, 0], f"{name} {key}: neutral rotation")
        key = f"Plate{i+1:02}"
        expected.add(key)
        placard = pieces[key]
        check(placard.get("model") == "LightOopsPlacard" and placard.get("template") == "RoverLights_OopsPlacardPart"
              and placard.get("turns") == "Y" and not placard.get("picking", True), f"{name}: reusable placard")
        close(placard["pivot"], [HINGE_HEIGHT + .03905, y, -.008], f"{name} {key}: service plate on housing")
        close(placard.get("rotation", [0, 0, 0]), [-math.pi, 0, 0], f"{name} {key}: readable from rear")
        expected.update(f"BoltHead{i+1:02}Plate{j:02}" for j in range(1, 5))
    check(pieces.keys() == expected, f"{name}: incorrect modular roster")


def check_strip_layout(name, spec, part):
    """Independent geometry and native connector contract for the five-color marker family."""
    color = STRIP_COLORS[name]
    label = "Warm White" if color == "White" else color
    check(part.get("DisplayName") == f"Rover LED Marker Strip ({label})", f"{name}: editor name")
    close(spec["size"], STRIP_SIZE, f"{name}: 250 mm marker strip")
    pieces = {piece["name"]: piece for piece in spec["subparts"]}
    check(pieces.keys() == {"Body", "Lens", "BoltLeft", "BoltRight"}, f"{name}: common strip assembly roster")
    body, lens = pieces["Body"], pieces["Lens"]
    check(body.get("model") == "LightStrip_Housing" and body.get("template") == "RoverLights_LightStrip_Housing",
          f"{name}: one shared strip housing")
    check(lens.get("model") == "LightStrip_Lens" and lens.get("template") == f"RoverLights_Strip{color}_Lens" and
          lens.get("material") == f"Strip{color}", f"{name}: shared lens with correct color wrapper")
    for piece in (body, lens):
        close(piece["pivot"], [0, 0, 0], f"{name}: {piece['name']} centered placement")
        close(piece.get("rotation", [0, 0, 0]), [0, 0, 0], f"{name}: {piece['name']} neutral rotation")
    for side, sign in (("Left", -1), ("Right", 1)):
        bolt = pieces["Bolt"+side]
        close(bolt["pivot"], [0, sign*.1145, .01180555], f"{name}: {side} bolt placement")
        close(bolt.get("rotation", [0, 0, 0]), [0, -math.pi/2, 0], f"{name}: {side} bolt orientation")
    for connector in part.findall("Connectors/Connector"):
        close(vector(one(connector, "Transform/Scale")), [.035]*3, f"{name}: connector scale")
    mass = one(part, "InertMasses/CustomMass")
    close(vector(one(mass, "LocationAsmb")), [0, 0, .010], f"{name}: center of mass")
    inertia = one(mass, "MassSpecificInertia")
    close([float(inertia.get(axis)) for axis in ("Ixx", "Iyy", "Izz")],
          [.0052417, .0001297, .0053047], f"{name}: shared specific inertia")


def check_bolt_layout(name, spec):
    bolts = [piece for piece in spec["subparts"] if piece["name"].startswith("Bolt")]
    if name.startswith("LightButton"):
        check(not bolts, f"{name}: captive round marker has no visible bolts")
        return
    count = HEAD_COUNTS.get(name, 0)
    check(len(bolts) == (6 + 4*count if count else 2), f"{name}: bolt count")
    if not count:
        check({piece["name"] for piece in bolts} == {"BoltLeft", "BoltRight"}, f"{name}: fixed bolt placement keys")
    for piece in bolts:
        key = piece["name"]
        check(piece["model"] == "LightBolt" and piece["template"] == "RoverLights_Bolt" and
              not piece.get("picking", True), f"{name} {key}: canonical shared hex-head bolt")
        radius = (1.4 if "Plate" in key else 4.7 if "Foot" in key
                  else 8.1 if "Pivot" in key else 4.5)
        close(piece["scale"], [radius / 8.1]*3, f"{name} {key}: uniform scaled bolt radius")
        check(bool(piece.get("turns")) == key.startswith("BoltHead"), f"{name} {key}: bolt hinge membership")


def check_aim(path, pivot, children):
    data = path.read_bytes()
    size = struct.unpack_from("<I", data, 12)[0]
    doc = json.loads(data[20:20 + size])
    payload = data[28 + size:]
    animation, = doc["animations"]
    channel, = animation["channels"]
    sampler = animation["samplers"][channel["sampler"]]
    check(channel["target"]["path"] == "rotation", f"{path}: hinge rotation channel")
    hinge = doc["nodes"][channel["target"]["node"]]
    check(hinge["name"] == "Hinge" and sampler["interpolation"] == "LINEAR", f"{path}: expected linear Hinge")
    close(hinge["translation"], pivot, f"{path}: hinge pivot")
    nodes = {doc["nodes"][index]["name"]: doc["nodes"][index] for index in hinge["children"]}
    check(nodes.keys() == children.keys(), f"{path}: animation does not drive every head")
    for key, piece in children.items():
        close(nodes[key].get("translation", [0, 0, 0]), [a-b for a, b in zip(piece["pivot"], pivot)],
              f"{path}: {key} local pivot")
        actual = nodes[key].get("rotation", [0, 0, 0, 1])
        expected = rotation_quaternion(piece.get("rotation", [0, 0, 0]))
        check(abs(abs(sum(a*b for a, b in zip(actual, expected))) - 1) < 1e-5,
              f"{path}: {key} rest orientation")
        close(nodes[key].get("scale", [1, 1, 1]), piece.get("scale", [1, 1, 1]), f"{path}: {key} rest scale")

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


def check_part(folder, root, name, spec, files, models, colliders, used_models, used_colliders):
    prefix = "RoverLights_" + name
    part = one(root, f"Part[@Id='{prefix}']")
    one(part, "EditorTags/EditorTag[@Ref='Lights']")
    power = one(part, "Components/PowerConsumer[@LightSwitch='true']/Consumed")
    mass = one(part, "InertMasses/CustomMass/Mass")
    close([float(power.get("W")), float(mass.get("Kg"))], RATINGS[name], f"{name} W/kg")
    head = spec.get("headSize")
    if name in HEAD_COUNTS:
        check_modular_layout(name, spec, part)
    elif name in STRIP_COLORS:
        check_strip_layout(name, spec, part)
    check_bolt_layout(name, spec)
    for key in ("Mount", "Node"):
        connector = one(part, f"Connectors/Connector[@Key='{key}']")
        expected = "ToSurface" if key == "Mount" else None
        check(connector.findtext("Flags") == expected, f"{name} {key} attachment mode")
        close(vector(one(connector, "Transform/Position")), spec["connectors"]["Mount"]["at"], f"{name} anchor")
        close(vector(one(connector, "Transform/Rotation")), [0, 0, math.pi] if head else [0, math.pi/2, 0],
              f"{name} mount direction")
    hull, = spec["hulls"]
    total = 0
    bounds = []
    moving_bounds = []
    beams = []
    moving = {}
    links = part.findall("SubParts/SubPart")
    check([link.get("Key") for link in links] == [piece["name"] for piece in spec["subparts"]],
          f"{name} subpart order")
    check([connector.get("Key") for connector in part.findall("Connectors/Connector")] == ["Mount", "Node"],
          f"{name} connector order")
    for piece in spec["subparts"]:
        key = piece["name"]
        model = piece.get("model", f"{name}_{key}")
        ref = piece.get("template", f"{prefix}_{key}")
        link = one(part, f"SubParts/SubPart[@Key='{key}'][@Ref='{ref}']")
        close(vector(one(link, "Transform/Position")), piece["pivot"], f"{name} {key} pivot")
        scale = piece.get("scale", [1, 1, 1])
        transform_scale = link.find("Transform/Scale")
        actual_scale = vector(transform_scale) if transform_scale is not None else [1, 1, 1]
        close(actual_scale, scale, f"{name} {key} scale")
        if not key.startswith("Bolt"):
            close(scale, [1, 1, 1], f"{name} {key}: unscaled prototype")
        rotation = piece.get("rotation", [0, 0, 0])
        transform_rotation = link.find("Transform/Rotation")
        actual = vector(transform_rotation) if transform_rotation is not None else [0, 0, 0]
        close([math.sin(a-b) for a, b in zip(actual, rotation)], [0]*3, f"{name} {key} rotation")
        close([math.cos(a-b) for a, b in zip(actual, rotation)], [1]*3, f"{name} {key} rotation")
        node = one(root, f"SubPart[@Id='{ref}']/Components")
        if piece.get("render", True):
            one(node, f"PartModel/Mesh[@Ref='{model}']")
            material = piece.get("material", piece.get("set", spec["set"]))
            one(node, f"PartModel/Material[@Ref='RoverLights_{material}']")
            low, high, count = models[model]
            total += count
            used_models.add(model)
            if piece.get("picking", True):
                picking = model + "_VM"
                one(node, f"MeshView/Mesh[@Ref='{picking}']")
                check(models[picking][2] <= 400, f"{name} {key} picking budget")
                used_models.add(picking)
            else:
                check(node.find("MeshView") is None, f"{name} {key} duplicate picking mesh")
            positioned = placed_bounds(low, high, piece["pivot"], rotation, scale)
            bounds.append(positioned)
            if piece.get("turns"):
                moving[key] = piece
                moving_bounds.append(positioned)
                check(math.hypot(max(abs(b[0]-HINGE_HEIGHT) for b in positioned), max(abs(b[2]) for b in positioned))
                      < HINGE_HEIGHT, f"{name} {key} can foul its mount")
        else:
            check(node.find("PartModel") is None and node.find("MeshView") is None,
                  f"{name} {key}: collision guard must not render")
        if key == hull["on"]:
            collision_name = model + "_Collision"
            one(node, f"Collider/Colliders/ConvexHull/Mesh[@Ref='{collision_name}']")
            hull_low, hull_high, hull_count = colliders[collision_name]
            check(hull_count == 12, f"{name} must use one box hull")
            close(hull_low, hull["box"]["min"], f"{name} hull min")
            close(hull_high, hull["box"]["max"], f"{name} hull max")
            used_colliders.add(collision_name)
        else:
            check(node.find("Collider") is None, f"{name} unexpected collider on {key}")
        lights = node.findall("Light")
        if name in HEAD_COUNTS:
            count = HEAD_COUNTS[name]
            if key.startswith("Head"):
                index = int(key.removeprefix("Head") or "1") - 1
                check_modular_beams(f"{name} {key}", lights, index, count)
            else:
                check(not lights, f"{name} {key}: only heads emit light")
        elif key != "Lens":
            check(not lights, f"{name} {key}: only marker lenses emit light")
        beams.extend(lights)
    if name in HEAD_COUNTS:
        check(len(beams) == HEAD_COUNTS[name], f"{name}: beam count")
    else:
        check_marker_glow(name, beams)
    check(0 < total <= spec["budget"], f"{name} {total} triangles exceeds budget")
    if head:
        pivot = [HINGE_HEIGHT, 0, 0]
        close([min(t[0][i] for t in moving_bounds) - pivot[i] for i in range(3)],
              [-x/2 for x in head], f"{name} head min")
        close([max(t[1][i] for t in moving_bounds) - pivot[i] for i in range(3)],
              [x/2 for x in head], f"{name} head max")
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
        check_aim(folder / path, [HINGE_HEIGHT, 0, 0], moving)
    else:
        check(part.find("Components/KeyframeAnimationModule") is None, f"{name} unexpected tilt")
    print(f"{name:<18} {total:>4}/{spec['budget']:>4} visible triangles")
    return total


def check_maps(folder, root, name, spec, sets, files, encoded):
    channels = spec.get("maps", ["Diffuse", "Normal", "ORM", "Emissive"])
    master_size = spec.get("dimensions", [spec["size"]]*2)
    check(len(master_size) == 2 and max(master_size) == spec["size"] and
          all(side >= 4 and side & (side-1) == 0 for side in master_size), f"{name}: master map dimensions")
    block_bytes = 0
    if "Diffuse" in channels:
        material = one(root, f"PbrMaterial[@Id='RoverLights_{name}']")
        for channel in ("Diffuse", "Normal", "ORM", "Emissive"):
            if channel not in channels and "shared" not in spec:
                check(material.find("AoRoughMetal" if channel == "ORM" else channel) is None,
                      f"{name}: unexpected {channel} map")
                continue
            owner = name if channel in channels else spec["shared"]
            check(channel in sets[owner].get("maps", ["Diffuse", "Normal", "ORM", "Emissive"]),
                  f"{name}: missing shared {channel} map")
            key = f"RoverLights_{owner}_{channel}"
            one(material, f"{'AoRoughMetal' if channel == 'ORM' else channel}[@Ref='{key}']")
    for channel in channels:
        key = f"RoverLights_{name}_{channel}"
        base = f"Textures/PreGame_Rover_{name}_{channel}"
        one(root, f"Texture[@Id='{key}'][@Path='{base}.ktx2'][@Category='Vessel']")
        files.update((base + ".ktx2", base + ".toml"))
        data = (folder / (base + ".ktx2")).read_bytes()
        check(data.startswith(b"\xabKTX 20\xbb\r\n\x1a\n"), f"Invalid KTX2 {key}")
        width, height, depth, layers, faces, levels = struct.unpack_from("<6I", data, 20)
        side = spec.get("ship", {}).get(channel, spec["size"])
        ship_width, ship_height = [dimension*side // spec["size"] for dimension in master_size]
        stem = Path(base).name
        png = (ROOT / "art/textures" / f"{stem}.png").read_bytes()
        check(png.startswith(b"\x89PNG\r\n\x1a\n") and struct.unpack_from(">II", png, 16) == tuple(master_size),
              f"{key} invalid master dimensions")
        fingerprint = encoded[stem]
        check(fingerprint.startswith(hashlib.sha256(png).hexdigest()[:20] + " ")
              and fingerprint.endswith(f" size-{side}"), f"{key} master or size changed; run art/make.ps1")
        quality = spec.get("uastc", {}).get(channel)
        if quality is not None:
            check(f" force-uastc-{quality} " in fingerprint and struct.unpack_from("<I", data, 44)[0] == 2,
                  f"{key} must use the configured UASTC / Zstandard encoding")
        check((width, height, depth, layers, faces) == (ship_width, ship_height, 0, 0, 1) and
              levels == min(ship_width, ship_height).bit_length()-2 and min(ship_width, ship_height) >= 4 and
              side & (side-1) == 0 and side <= min(spec["size"], 1024),
              f"{key} expected {ship_width}x{ship_height}px with mips through a 4px short edge, got {width}x{height}, {levels} levels")
        settings = tomllib.loads((folder / (base + ".toml")).read_text(encoding="utf-8-sig"))
        check(settings.get("scblockformatfamily") == (5 if channel == "Normal" else 6), f"{key} block format")
        # BC5 and BC7 store one 16-byte block per 4x4 texels, independently for each mip.
        block_bytes += sum(16 * (((width >> level) + 3) // 4) * (((height >> level) + 3) // 4)
                           for level in range(levels))
        print(f"{key:<36} {width:>4}x{height:<4}px {levels} levels {len(data):>8,} bytes")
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
    check({"Lights", "LightsMini", "ButtonLens", "StripLens"} <= dims["sets"].keys(), "Missing shared atlases")
    files = {"RoverLights.xml"}
    for suffix, atlas in (("", "_Atlas"), ("_Collision", "_CollisionAtlas")):
        resource = one(root, f"MeshAtlas[@Id='RoverLights_Shared{atlas}']")
        path = f"Meshes/RoverLights_Shared{suffix}.glb"
        check(resource.get("Path") == path and resource.get("HostOnly", "false") == ("true" if suffix else "false"),
              f"Shared atlas {atlas}")
        files.add(path)
    models = meshes(folder / "Meshes/RoverLights_Shared.glb")
    colliders = meshes(folder / "Meshes/RoverLights_Shared_Collision.glb")
    used_models, used_colliders = set(), set()
    total = sum(check_part(folder, root, name, spec, files, models, colliders, used_models, used_colliders)
                for name, spec in dims["parts"].items())
    check(used_models == models.keys() and used_colliders == colliders.keys(), "Unused meshes or collision hulls")
    wrappers = [one(root, f"SubPart[@Id='RoverLights_{key}']/Components/PartModel")
                for key in ("LightPod_Head", "Projector_BarLeft", "Projector_BarCenter", "Projector_BarRight")]
    check(len({ET.tostring(wrapper) for wrapper in wrappers}) == 1,
          "All heads must share exactly the same model key, mesh and material")
    one(wrappers[0], "Mesh[@Ref='LightPod_Head']")
    bolt = one(root, "SubPart[@Id='RoverLights_Bolt']/Components/PartModel[@Key='RoverLights_Bolt_Model']")
    one(bolt, "Mesh[@Ref='LightBolt']")
    low, high, triangles = models["LightBolt"]
    close(low, [0, -.0070148, -.0081], "Canonical hex-head bolt min")
    close(high, [.00635, .0070148, .0081], "Canonical hex-head bolt max")
    check(triangles == 32, "Canonical chamfered solid hex-head geometry")
    check(len(root.findall("SubPart/Components/PartModel/Mesh[@Ref='LightBolt']")) == 1,
          "All visible hex-head bolts must share exactly one PartModel wrapper")
    # Front and cooler together must be one exact canonical 97 x 90 x 84 mm head.
    head_meshes = [models[key] for key in ("LightPod_Head", "LightPod_Cooler")]
    check(head_meshes[0][2] == 700, "Expected the continuous chamfered projector casing")
    close([min(t[0][i] for t in head_meshes) for i in range(3)], [-x/2 for x in HEAD_SIZE], "Canonical head min")
    close([max(t[1][i] for t in head_meshes) for i in range(3)], [x/2 for x in HEAD_SIZE], "Canonical head max")
    low, high, triangles = models["LightBar_Spacer"]
    close(low, [-.016, -.017, -.014], "Canonical plain spacer min")
    close(high, [.016, .017, .014], "Canonical plain spacer max")
    check(triangles == 44, "Expected the plain spacer without raised face detail")
    low, high, triangles = models["LightOopsPlacard"]
    close(low, [0, -.025, -.009], "Square placard min")
    close(high, [.001, .025, .009], "Square placard max")
    check(triangles == 12, "Expected the square-edged 12-triangle service plate")
    low, high, triangles = models["LightStrip_Housing"]
    close(low, [-.017, -.125, 0], "Canonical strip housing min")
    close(high, [.017, .125, .0151], "Canonical strip housing max")
    check(triangles == 188, "Expected the continuous strip casting with integral fastener seats")
    check(not any("Flood" in key for key in models), "Obsolete flood render meshes")
    housing = one(root, "SubPart[@Id='RoverLights_LightButton_Housing']/Components")
    check(not housing.findall("Light"), "Only the marker lenses own the colored lights")
    strip_housing = one(root, "SubPart[@Id='RoverLights_LightStrip_Housing']/Components")
    check(not strip_housing.findall("Light"), "Only the strip lens owns the colored light")
    # The same two exact render templates are reused on all five tilting fixtures.
    for key, model in (("Bracket", "LightBracket"), ("Pivot", "LightPivot")):
        template = f"RoverLights_{key}"
        node = one(root, f"SubPart[@Id='{template}']/Components")
        one(node, f"PartModel[@Key='{template}_Model']/Mesh[@Ref='{model}']")
        check(len(root.findall(f".//SubParts/SubPart[@Ref='{template}']")) == 10,
              f"{key}: expect two placements on each of five light assemblies")
    check(models["LightBracket"][2] == 112 and models["LightPivot"][2] == 120,
          "Expected the unified chamfered bracket and separate pin/collar")
    # Lens geometry is reused across five colors; color variations have their own
    # material/template keys, with the same native mesh ID in each family.
    for family in ("Button", "Strip"):
        lens_models = [node for node in root.findall("SubPart/Components/PartModel")
                       if node.find(f"Mesh[@Ref='Light{family}_Lens']") is not None]
        check(len(lens_models) == 5 and len({node.get("Key") for node in lens_models}) == 5,
              f"{family}: five distinct color models sharing one geometry")
        check({node.find("Material").get("Ref") for node in lens_models} ==
              {f"RoverLights_{family}{color}" for color in MARKER_COLORS},
              f"{family}: wrong or duplicated color materials")
    unique_triangles = sum(mesh[2] for name, mesh in models.items() if not name.endswith("_VM"))
    print(f"Shared assets: {unique_triangles:,} unique visible triangles, {total:,} placed across {len(RATINGS)} fixtures")
    encoded = json.loads((ROOT / "art/textures/encoded.json").read_text(encoding="utf-8"))
    block_bytes = sum(check_maps(folder, root, name, spec, dims["sets"], files, encoded)
                      for name, spec in dims["sets"].items())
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
