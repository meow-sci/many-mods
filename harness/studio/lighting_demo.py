"""Generate native studio scenes and shot lists for the electrics, including a neutral test chamber."""
import argparse
import json
from pathlib import Path
import struct
import xml.etree.ElementTree as ET

from part_scene import scene


FACILITY = Path(__file__).resolve().parents[2] / "mods/ooo-launch-complex/assets"
PROJECTORS = ["LightPod", "LightTwin", "LightFloodS", "LightFlood", "LightBar8"]
BUTTONS = ["LightButton" + c for c in ("Red", "Amber", "Green", "Blue", "White")]
STRIPS = ["LightRed", "LightAmber", "LightStripGreen", "LightStripBlue", "LightStripS", "LightStripL"]


def write_box(path, dimensions):
    """Write hard-edged GLB geometry with separate float position, normal and UV streams."""
    positions, normals, uvs, indices = [], [], [], []
    for axis in range(3):
        a, b = (axis + 1) % 3, (axis + 2) % 3
        for sign in (-1, 1):
            base = len(positions) // 3
            for u, v in ((0, 0), (1, 0), (1, 1), (0, 1)):
                normal = [0] * 3
                normal[axis] = sign
                vertex = [0] * 3
                vertex[axis] = sign * dimensions[axis] / 2
                vertex[a] = sign * (u - .5) * dimensions[a]
                vertex[b] = (v - .5) * dimensions[b]
                positions.extend(vertex)
                normals.extend(normal)
                uvs.extend((u * dimensions[a], v * dimensions[b]))
            indices.extend(base + i for i in (0, 1, 2, 2, 3, 0))

    views, accessors = [], []
    binary = bytearray()
    for data, kind, count, fmt in ((positions, "VEC3", 24, "f"), (normals, "VEC3", 24, "f"),
                                   (uvs, "VEC2", 24, "f"), (indices, "SCALAR", 36, "I")):
        accessors.append({"type": kind, "count": count, "componentType": 5126 if fmt == "f" else 5125,
                          "bufferView": len(views)})
        views.append({"buffer": 0, "byteOffset": len(binary), "byteLength": 4 * len(data)})
        binary.extend(struct.pack(f"<{len(data)}{fmt}", *data))
    accessors[0].update(min=[-d / 2 for d in dimensions], max=[d / 2 for d in dimensions])
    gltf = {"asset": {"version": "2.0"}, "buffers": [{"byteLength": len(binary)}],
            "accessors": accessors, "bufferViews": views, "nodes": [{"mesh": 0}],
            "scenes": [{"nodes": [0]}], "scene": 0,
            "meshes": [{"name": "Box", "primitives": [{"indices": 3,
                        "attributes": {"POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2}}]}]}
    header = json.dumps(gltf).encode("ascii")
    header += b" " * (-len(header) % 4)
    path.write_bytes(struct.pack("<4sIII4s", b"glTF", 2, 28 + len(header) + len(binary), len(header), b"JSON")
                     + header + struct.pack("<I4s", len(binary), b"BIN\0") + binary)


def place(source, position=(0, 0, 0)):
    parent = {"position": position, "rotation": [0, 0, 90]}
    return {"models": [dict(m, parent=parent) for m in source["models"]],
            "lights": [dict(light, mount=dict(light["mount"], parent=parent)) for light in source.get("lights", [])]}


def generate(xml, out, include_strips=True):
    out = out.resolve()
    out.mkdir(parents=True, exist_ok=True)

    def write(name, content):
        path = out / (name + ".json")
        path.write_text(json.dumps(content, indent=2, allow_nan=False) + "\n", encoding="utf-8")

    def box(size, position, material="CastConcrete"):
        path = out / ("box-" + "-".join(str(d) for d in size) + ".glb")
        write_box(path, size)
        texture = FACILITY / "Textures"
        return {"glb": str(path), "position": position, "focus": False,
                **{field: str(texture / f"Complex_{material}_{suffix}.ktx2")
                   for field, suffix in (("diffuse", "Diffuse"), ("normal", "Normal"), ("orm", "ORM"))}}

    def shots(name, entries, poses=False):
        record = {"studio": {"call": "studio.state"}}
        if poses:
            record["pose"] = {"call": "studio.pose"}
        defaults = {"settle": {"call": "studio.state", "until": [{"path": "frames", "min": 6}],
                               "holdFrames": 1, "timeoutSeconds": 12}, "record": record}
        items, current = [], None
        for label, file, view in entries:
            calls = []
            if file != current:
                calls.append({"call": "studio.load", "params": {"path": str(out / (file + ".json"))}})
                current = file
            calls.append({"call": "studio.view", "params": view})
            items.append({"name": label, "calls": calls})
        write(name, {"name": name, "fps": 0, "stopOnError": True, "defaults": defaults, "shots": items})

    ids = {item.attrib["Id"] for item in ET.parse(xml).findall("Part")}
    names = [n for n in PROJECTORS + BUTTONS + (STRIPS if include_strips else []) if "RoverLights_" + n in ids]
    parts = {name: scene(xml, "RoverLights_" + name) for name in names}
    for name, part in parts.items():
        write(name, place(part))
    shots("catalog", [(name, name, {"sunAzimuth": -35, "azimuth": 20, "elevation": 20}) for name in names])
    close = {"eye": [.236, .19, .297], "target": [0, .06, 0], "fov": 30, "sunAzimuth": 25, "sunElevation": 45}
    shots("poses", [("power-off", "LightTwin", dict(close, lightsOn=False))]
          + [(f"travel-{a:03}", "LightTwin", dict(close, actuation=a)) for a in (0, 90, 180, 270, 360)], True)
    travel = range(0, 360, 5)
    shots("turn", [(f"frame-{i:03}", "LightTwin", dict(close, actuation=a)) for i, a in enumerate(travel)])

    casts = []
    for row, markers, spacing in (("buttons", BUTTONS, .23), ("strips", STRIPS, .335)):
        markers = [name for name in markers if name in parts]
        if not markers:
            continue
        width = max(.75, len(markers) * spacing)
        rig = {"models": [box((width, .04, .42), (0, -.02, .21), "FloorConcrete"),
                          box((width, .36, .04), (0, .18, -.02))], "lights": []}
        for i, name in enumerate(markers):
            placed = place(parts[name], ((i - (len(markers) - 1) / 2) * spacing, .115, 0))
            for field in rig:
                rig[field].extend(placed[field])
        rig["view"] = {"eye": [width * .09, width * .38, width + .06], "target": [0, .12, .1],
                       "fov": 34, "sunAzimuth": -20, "irradiance": .11}
        write(row, rig)
        casts.extend([(row + "-off", row, {"lightsOn": False}), (row + "-emission", row, {"lightsOn": False, "emission": True}),
                      (row + "-on", row, {})])
    shots("colors", casts)

    # Four sloping walls face the camera and receive sunlight together. The hinge axis
    # runs out of the opening, leaving all four beam positions visible in one frame.
    room = place(parts["LightTwin"], (0, -.072, 0))
    for sign in (-1, 1):
        room["models"].append(dict(box((1.12, 1.62, .02), (0, 0, .56 * sign)), rotation=[0, -26.565 * sign, 0]))
        room["models"].append(dict(box((1.12, .02, 1.62), (0, .56 * sign, 0)), rotation=[0, 0, 26.565 * sign]))
    room["models"].append(box((.02, .61, .61), (-.51, 0, 0), "Asphalt"))
    room["view"] = {"eye": [1.85, 0, 0], "target": [0, 0, 0], "fov": 65, "sunAzimuth": 90,
                    "sunElevation": 0, "irradiance": .18, "lightScale": .012}
    write("chamber", room)
    shots("aim", [("off", "chamber", {"lightsOn": False})]
          + [(f"travel-{a:03}", "chamber", {"actuation": a}) for a in (0, 90, 180, 270, 360)], True)
    shots("sweep", [(f"frame-{i:03}", "chamber", {"actuation": a}) for i, a in enumerate(travel)])

    beam = place(parts["LightPod"], (0, -.072, 0))
    beam["models"] += [box((6, 3, .1), (0, 0, 3.05)), box((6, .1, 5), (0, -.85, .5), "FloorConcrete"),
                       box((.11, .97, .11), (0, -.315, 1.5)), box((.3, .1, .11), (0, .14, 1.5)),
                       box((.18, .728, .12), (0, -.436, 0))]
    beam["view"] = {"eye": [.97, .45, -1.25], "target": [0, 0, 1.6], "fov": 34, "sunAzimuth": 155,
                    "sunElevation": 35, "irradiance": .16, "actuation": 10, "lightScale": .035}
    write("wall", beam)
    shots("beam", [("off", "wall", {"lightsOn": False}), ("no-shadow", "wall", {"lightShadows": False}),
                   ("shadow", "wall", {}), ("down", "wall", {"actuation": 0}),
                   ("up", "wall", {"actuation": 20}), ("rated", "wall", {"lightScale": 1})], True)

    glass = place(scene(FACILITY / "PreGameComplex_Science.xml", "PreGameComplex_Prop_Glassware",
                        FACILITY / "PreGameComplex_Materials.xml"))
    glass["models"] += [box((1.4, .02, .7), (0, -.011, 0), "FloorConcrete"), box((1.4, .5, .02), (0, .25, -.22), "Asphalt")]
    glass["view"] = {"eye": [.27, .26, .52], "target": [0, .08, 0], "fov": 32, "sunAzimuth": 63}
    write("glassware", glass)
    for x, name in ((-.075, "LightButtonBlue"), (.075, "LightButtonAmber")):
        marker = place(parts.get(name, parts["LightButtonRed"]), (x, .09, -.209))
        for field in ("models", "lights"):
            glass[field].extend(marker[field])
    glass["view"].update(eye=[.108, .17, .48], target=[0, .09, 0], irradiance=.24)
    write("lab", glass)
    cabin = {"models": [{"coreMesh": "CoreIVASpaceA_Subpart_MediumCapsuleAWindowGlass",
                         "renderer": "glass", "material": "CoreIVASpaceA_Material"},
                        {"coreMesh": "CoreIVASpaceA_Subpart_MediumCapsuleA",
                         "material": "CoreIVASpaceA_Material", "focus": False}],
             "lights": [{"type": "Point", "position": [.05, 0, 0], "range": 2, "intensity": .7,
                         "color": [1, .8, .55]}],
             "view": {"preset": "earth-orbit", "eye": [-.45, -.22, -.36], "target": [.08, -.5, -.62],
                      "fov": 55, "up": [1, 0, 0]}}
    write("window", cabin)
    shots("glass", [("bench", "glassware", {"glass": False}), ("glassware", "glassware", {}),
                    ("lunar-lab", "lab", {"preset": "luna-surface", "lightScale": .28}),
                    ("window-off", "window", {"glass": False}), ("window", "window", {}),
                    ("horizon", "window", {"eye": [-.28, -.22, -.36]})])
    # Repeat in one process with no planetary cuts to check texture, slot and clip lifetimes.
    steps = [{"call": "studio.clear", "save": "empty"}, {"call": "game.state", "save": "before"}]
    for i in range(12):
        key = f"reload{i}"
        steps += [{"call": "studio.load", "params": {"path": str(out / "LightTwin.json")}, "save": key},
                  {"expect": {"path": key + ".registeredClips", "equals": "${empty.registeredClips}"}},
                  {"expect": {"path": key + ".slots", "equals": "${reload0.slots}"}},
                  {"expect": {"path": key + ".boundTextures", "equals": "${reload0.boundTextures}"}},
                  {"expect": {"path": key + ".spots", "equals": 2}},
                  {"log": "Twin projector load time in ms ${" + key + ".loadMs}"}]
    steps += [{"call": "studio.view", "params": {"actuation": 90}},
              {"shot": "upright", "warmFrames": 6}, {"call": "studio.clear", "save": "clear"},
              {"expect": {"path": "clear.boundTextures", "equals": "${empty.boundTextures}"}},
              {"call": "game.state", "save": "after"},
              {"expect": {"path": "after.controlledVehicle", "equals": "${before.controlledVehicle}"}}]
    write("reload", {"name": "reload", "steps": steps})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("xml", type=Path, help="Path to the exported electrics RoverLights.xml")
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--skip-strips", action="store_true", help="Use only button markers in the color test")
    args = parser.parse_args()
    generate(args.xml, args.out, not args.skip_strips)
