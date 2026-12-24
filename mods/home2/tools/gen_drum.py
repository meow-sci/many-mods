#!/usr/bin/env python3
"""Generates everything about the drum part that follows from assets/home2-dims.json. Plain Python 3, no packages.

  python tools/gen_drum.py write      colliders and mass into assets/Home2.xml, the design file, the blockout mesh
  python tools/gen_drum.py check      asserts the geometry and that the committed files are what 'write' would make (CI)
  python tools/gen_drum.py mass       prints the mass model beside the declared numbers
  python tools/gen_drum.py colliders  prints the collider blocks

Axes (part frame): +X the spin axis, open end at +X, origin the centre of the cylinder. Angle t about +X from +Y
towards +Z. The hub's docking ports (work package 2) are not in the design file yet.
"""
import json
import math
import re
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DIMS = ROOT / "assets" / "home2-dims.json"
XML = ROOT / "assets" / "Home2.xml"
GLB = ROOT / "assets" / "Meshes" / "Home2_Blockout.glb"
DESIGN = ROOT / "tests" / "game" / "vehicles" / "home2-drum" / "vehicle.xml"

FLOOR_BOX_WIDTH = 10.0      # a facet is 9.774 m wide: neighbours overlap a little (src/Math/DrumDims.cs knows the half)
LIP_BOX_WIDTH = 29.5
SPOKE_BOX_DEPTH = 10.0      # along the axis, centred in the 12 m slab

# The steel mass model (src/Math/Inertia.cs holds the same).
SHELL_KG_PER_M2 = 1500.0
SPOKES_KG = 14.7e6
HUB_KG = 3.0e6


def load():
    return json.loads(DIMS.read_text(encoding="utf-8"))


# ---- colliders ------------------------------------------------------------------------------------------------------

def colliders(d):
    """{sub-part: [shape]}; a shape is a dict with key, kind, centre, turn (XYZ radians) and lengths."""
    r, length, t = d["floorRadiusM"], d["lengthM"], d["shellThicknessM"]

    def ring(name, count, phase, digits, x, radius, size):
        out = []
        for i in range(count):
            a = math.radians(phase) + 2 * math.pi * i / count
            out.append({"key": f"{name}_{i:0{digits}d}", "kind": "Box", "angle": a, "turn": (a, 0, 0),
                        "centre": (x, radius * math.cos(a), radius * math.sin(a)), "size": size})
        return out

    lip_r = r - d["lipHeightM"] / 2
    slab = (d["spokeSlabMinX"] + d["spokeSlabMaxX"]) / 2
    slab_len = d["spokeSlabMaxX"] - d["spokeSlabMinX"]
    hub = d["hubRadiusM"]
    return {
        "Shell": ring("Floor", d["floorFacets"], d["floorFacetPhaseDeg"], 3, 0.0, r + t / 2, (length, t, FLOOR_BOX_WIDTH)),
        "OpenRing": ring("Lip", d["lipFacets"], 0.0, 2, length / 2 - d["lipThicknessM"] / 2, lip_r,
                         (d["lipThicknessM"], d["lipHeightM"], LIP_BOX_WIDTH)),
        "SpokeEnd": ring("Spoke", d["spokeCount"], d["spokePhaseDeg"], 1, slab, (r + hub) / 2,
                         (SPOKE_BOX_DEPTH, r - hub, d["spokeWidthM"]))
                    + [{"key": "Hub", "kind": "Cylinder", "angle": 0.0, "turn": (0, 0, math.pi / 2),
                        "centre": (slab, 0.0, 0.0), "size": (hub, slab_len)}],
    }


def num(v, digits=6):
    text = f"{v:.{digits}f}".rstrip("0").rstrip(".")
    return "0" if text in ("-0", "") else text


def collider_xml(sub, shapes):
    lines = [f'<Collider Key="Home2_{sub}_Collider">', "  <Colliders>"]
    for s in shapes:
        c, t = s["centre"], s["turn"]
        place = (f'<LocationAsmb X="{num(c[0])}" Y="{num(c[1])}" Z="{num(c[2])}" />'
                 f'<Collider2Asmb X="{num(t[0], 9)}" Y="{num(t[1], 9)}" Z="{num(t[2], 9)}" />')
        if s["kind"] == "Box":
            x, y, z = s["size"]
            size = f'<LengthX M="{num(x)}" /><LengthY M="{num(y)}" /><LengthZ M="{num(z)}" />'
        else:
            size = f'<LengthY M="{num(s["size"][1])}" /><Radius M="{num(s["size"][0])}" />'
        lines.append(f'    <{s["kind"]} Key="{s["key"]}">{place}{size}</{s["kind"]}>')
    return lines + ["  </Colliders>", "</Collider>"]


# ---- mass -----------------------------------------------------------------------------------------------------------

def mass_model(d):
    """Thin shell; spokes (rods) and hub (disc) at one end, a ring of their mass at the other. The end masses are taken
    at plus and minus half the length, which is what the declared numbers hold."""
    r, length, hub = d["floorRadiusM"], d["lengthM"], d["hubRadiusM"]
    shell = 2 * math.pi * r * length * SHELL_KG_PER_M2
    ring = SPOKES_KG + HUB_KG
    lip = r - d["lipHeightM"]
    spokes_axial = SPOKES_KG * (r ** 3 - hub ** 3) / (3 * (r - hub))
    hub_axial = HUB_KG * hub ** 2 / 2
    ring_axial = ring * (lip ** 2 + r ** 2) / 2
    mass = shell + ring + SPOKES_KG + HUB_KG
    axial = shell * r ** 2 + spokes_axial + hub_axial + ring_axial
    transverse = (shell * (r ** 2 / 2 + length ** 2 / 12) + (spokes_axial + hub_axial + ring_axial) / 2
                  + 2 * ring * (length / 2) ** 2)
    return mass, axial / mass, transverse / mass


def mass_xml(d):
    # The same text for both transverse moments: the game's solver for a turning body needs them equal.
    return ["<CustomMass>", '  <LocationAsmb X="0" Y="0" Z="0" />', f'  <Mass Kg="{num(d["massKg"])}" />',
            f'  <MassSpecificInertia Ixx="{num(d["ixxPerKg"])}" Iyy="{num(d["iyyPerKg"])}" Izz="{num(d["izzPerKg"])}" />',
            "</CustomMass>"]


# ---- files ----------------------------------------------------------------------------------------------------------

def fill_xml(text, d):
    """Replaces what stands between <!-- gen:NAME --> and <!-- /gen:NAME -->."""
    blocks = {sub: collider_xml(sub, shapes) for sub, shapes in colliders(d).items()}
    blocks["Mass"] = mass_xml(d)
    for name, lines in blocks.items():
        pattern = re.compile(rf"([ \t]*)<!-- gen:{name} -->.*?<!-- /gen:{name} -->", re.S)
        if len(pattern.findall(text)) != 1:
            raise SystemExit(f"{XML.name}: expected one <!-- gen:{name} --> block")

        def put(match, lines=lines, name=name):
            pad = match.group(1)
            return "\n".join([f"{pad}<!-- gen:{name} -->", *(pad + line for line in lines), f"{pad}<!-- /gen:{name} -->"])

        text = pattern.sub(put, text)
    return text


def design_xml(d):
    subs = "\n".join(f'    <SubPartRef InstanceOf="Home2_Subpart_{s}" LocalInstanceId="{i}" Stage="0" />'
                     for i, s in enumerate(("Shell", "SpokeEnd", "OpenRing"), 2))
    return f"""<?xml version="1.0" encoding="utf-8"?>
<VehicleSaveData Id="{d['designId']}" ActiveSequence="0">
  <RootPartRef InstanceOf="{d['partId']}" LocalInstanceId="1" Stage="0">
    <Transform>
      <Position X="0" Y="0" Z="0" />
      <Rotation X="0" Y="0" Z="0" />
      <Scale X="1" Y="1" Z="1" />
    </Transform>
{subs}
  </RootPartRef>
</VehicleSaveData>
"""


# ---- blockout mesh --------------------------------------------------------------------------------------------------

class Mesh:
    """Flat-shaded polygons, counter-clockwise from the side they are seen from."""

    def __init__(self):
        self.positions, self.normals, self.uvs, self.indices = [], [], [], []

    def quad(self, a, b, c, e, uv=((0, 0), (1, 0), (1, 1), (0, 1))):
        u = [b[i] - a[i] for i in range(3)]
        v = [e[i] - a[i] for i in range(3)]
        n = (u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0])
        size = math.sqrt(sum(k * k for k in n))
        base = len(self.positions)
        self.positions += [a, b, c, e]
        self.normals += [tuple(k / size for k in n)] * 4
        self.uvs += uv
        self.indices += [base, base + 1, base + 2, base, base + 2, base + 3]

    def tube(self, x0, x1, inner, outer, sides, phase=0.0, tile=0.05, rings=1):
        """A ring of flat sides whose middles lie at the given radii: inner skin facing in, outer skin facing out, ends."""
        half = math.pi / sides
        def at(x, r, a):
            r /= math.cos(half)
            return (x, r * math.cos(a), r * math.sin(a))
        for i in range(sides):
            a, b = phase + 2 * half * i - half, phase + 2 * half * i + half
            for k in range(rings):
                xa, xb = x0 + (x1 - x0) * k / rings, x0 + (x1 - x0) * (k + 1) / rings
                # Each sixth of the round takes the next strip of the texture, so the turning shows in a picture.
                u = ((xa * tile, i * .5), (xb * tile, i * .5), (xb * tile, i * .5 + .5), (xa * tile, i * .5 + .5))
                if inner > 0:
                    self.quad(at(xa, inner, b), at(xb, inner, b), at(xb, inner, a), at(xa, inner, a), u)
                self.quad(at(xa, outer, a), at(xb, outer, a), at(xb, outer, b), at(xa, outer, b), u)
            self.quad(at(x1, inner, a), at(x1, outer, a), at(x1, outer, b), at(x1, inner, b)) if inner > 0 else \
                self.quad(at(x1, 0, a), at(x1, outer, a), at(x1, outer, b), at(x1, outer, b))
            self.quad(at(x0, inner, b), at(x0, outer, b), at(x0, outer, a), at(x0, inner, a)) if inner > 0 else \
                self.quad(at(x0, 0, a), at(x0, outer, b), at(x0, outer, a), at(x0, outer, a))

    def box(self, centre, size, turn):
        """An oriented box, turned about X, as the colliders are."""
        cs, sn = math.cos(turn), math.sin(turn)
        def at(i, j, k):
            x, y, z = i * size[0] / 2, j * size[1] / 2, k * size[2] / 2
            return (centre[0] + x, centre[1] + y * cs - z * sn, centre[2] + y * sn + z * cs)
        for f in (((1, -1, -1), (1, 1, -1), (1, 1, 1), (1, -1, 1)), ((-1, -1, 1), (-1, 1, 1), (-1, 1, -1), (-1, -1, -1)),
                  ((-1, 1, -1), (-1, 1, 1), (1, 1, 1), (1, 1, -1)), ((1, -1, -1), (1, -1, 1), (-1, -1, 1), (-1, -1, -1)),
                  ((-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)), ((1, -1, -1), (-1, -1, -1), (-1, 1, -1), (1, 1, -1))):
            self.quad(*(at(*c) for c in f))


def blockout(d):
    r, half = d["floorRadiusM"], d["lengthM"] / 2
    shell = Mesh()
    shell.tube(-half, half, r, r + d["shellThicknessM"], d["floorFacets"], math.radians(d["floorFacetPhaseDeg"]), rings=14)
    ring = Mesh()
    ring.tube(half - d["lipThicknessM"], half, r - d["lipHeightM"], r, d["lipFacets"])
    spokes = Mesh()
    for s in colliders(d)["SpokeEnd"]:
        if s["kind"] == "Box":
            spokes.box(s["centre"], s["size"], s["angle"])
    spokes.tube(d["spokeSlabMinX"], d["spokeSlabMaxX"], 0.0, d["hubRadiusM"], 48)
    return {"Home2_Shell": shell, "Home2_SpokeEnd": spokes, "Home2_OpenRing": ring}


def glb_bytes(meshes):
    doc = {"asset": {"version": "2.0", "generator": "gen_drum.py"}, "scene": 0, "scenes": [{"nodes": []}], "nodes": [],
           "meshes": [], "accessors": [], "bufferViews": [], "buffers": []}
    blob = bytearray()

    def view(data, component, kind, count, **extra):
        while len(blob) % 4:
            blob.append(0)
        doc["bufferViews"].append({"buffer": 0, "byteOffset": len(blob), "byteLength": len(data)})
        blob.extend(data)
        doc["accessors"].append({"bufferView": len(doc["bufferViews"]) - 1, "componentType": component, "count": count,
                                 "type": kind, **extra})
        return len(doc["accessors"]) - 1

    for name, mesh in meshes.items():
        p = mesh.positions
        attributes = {
            "POSITION": view(b"".join(struct.pack("<3f", *v) for v in p), 5126, "VEC3", len(p),
                             min=[min(v[i] for v in p) for i in range(3)], max=[max(v[i] for v in p) for i in range(3)]),
            "NORMAL": view(b"".join(struct.pack("<3f", *v) for v in mesh.normals), 5126, "VEC3", len(p)),
            "TEXCOORD_0": view(b"".join(struct.pack("<2f", *v) for v in mesh.uvs), 5126, "VEC2", len(p)),
        }
        assert len(p) < 65536, name
        index = view(struct.pack(f"<{len(mesh.indices)}H", *mesh.indices), 5123, "SCALAR", len(mesh.indices))
        # The game drops a mesh's name for the node's: one node a name, and the _VM copy shares the data.
        for node in (name, name + "_VM"):
            doc["meshes"].append({"name": node, "primitives": [{"attributes": attributes, "indices": index}]})
            doc["nodes"].append({"name": node, "mesh": len(doc["meshes"]) - 1})
            doc["scenes"][0]["nodes"].append(len(doc["nodes"]) - 1)
    while len(blob) % 4:
        blob.append(0)
    doc["buffers"].append({"byteLength": len(blob)})
    text = json.dumps(doc, separators=(",", ":")).encode()
    text += b" " * (-len(text) % 4)
    return (struct.pack("<4sII", b"glTF", 2, 12 + 8 + len(text) + 8 + len(blob)) + struct.pack("<I4s", len(text), b"JSON")
            + text + struct.pack("<I4s", len(blob), b"BIN\0") + bytes(blob))


# ---- commands -------------------------------------------------------------------------------------------------------

def outputs(d):
    return {XML: fill_xml(XML.read_text(encoding="utf-8"), d).encode(), DESIGN: design_xml(d).encode(), GLB: glb_bytes(blockout(d))}


def check(d):
    problems = []

    def expect(ok, text):
        if not ok:
            problems.append(text)

    sets = colliders(d)
    expect(sum(map(len, sets.values())) == 199, "199 colliders")
    keys = [s["key"] for shapes in sets.values() for s in shapes]
    expect(len(set(keys)) == len(keys), "collider keys are unique")
    # From the written XML, not from the numbers above: the inner face's centre is the box centre moved by minus half its
    # local Y, turned about X as the game turns it (y cos - z sin, y sin + z cos).
    text = XML.read_text(encoding="utf-8")
    box = re.compile(r'<Box Key="(\w+?)_(\d+)"><LocationAsmb X="([^"]+)" Y="([^"]+)" Z="([^"]+)" /><Collider2Asmb X="([^"]+)"[^>]*/>'
                     r'<LengthX M="([^"]+)" /><LengthY M="([^"]+)" /><LengthZ M="([^"]+)" />')
    faces = {"Floor": (d["floorRadiusM"], d["floorFacets"], d["floorFacetPhaseDeg"]),
             "Lip": (d["floorRadiusM"] - d["lipHeightM"], d["lipFacets"], 0.0),
             "Spoke": (d["hubRadiusM"], d["spokeCount"], d["spokePhaseDeg"])}
    seen = dict.fromkeys(faces, 0)
    for name, index, x, y, z, turn, lx, ly, lz in box.findall(text):
        radius, count, phase = faces[name]
        seen[name] += 1
        angle = math.radians(phase) + 2 * math.pi * int(index) / count
        fy = float(y) - float(ly) / 2 * math.cos(float(turn))
        fz = float(z) - float(ly) / 2 * math.sin(float(turn))
        expect(abs(math.hypot(fy, fz) - radius) < 1e-4, f"{name}_{index}: inner face at {math.hypot(fy, fz)}, not {radius}")
        off = math.remainder(math.atan2(fz, fy) - angle, 2 * math.pi)
        expect(abs(off) < 1e-6, f"{name}_{index}: inner face {off} rad off its angle")
    for name, (_, count, _) in faces.items():
        expect(seen[name] == count, f"{count} {name} boxes in the XML, found {seen[name]}")
    facet = 2 * d["floorRadiusM"] * math.tan(math.pi / d["floorFacets"])
    expect(facet < FLOOR_BOX_WIDTH, "floor boxes overlap their neighbours")
    mass, axial, transverse = mass_model(d)
    expect(abs(mass - d["massKg"]) <= 500, f"mass {mass} against {d['massKg']}")
    expect(abs(axial - d["ixxPerKg"]) <= 0.05, f"axial inertia {axial} against {d['ixxPerKg']}")
    expect(abs(transverse - d["iyyPerKg"]) <= 0.05, f"transverse inertia {transverse} against {d['iyyPerKg']}")
    expect(d["iyyPerKg"] == d["izzPerKg"], "both transverse moments are one number")
    for path, data in outputs(d).items():
        # The mesh is only looked for: its floats may round differently on another machine.
        have = path.read_bytes().replace(b"\r\n", b"\n") if path.exists() else b""
        expect(have == data if path.suffix == ".xml" else have, f"{path.relative_to(ROOT)} is not what 'write' makes")
    for problem in problems:
        print("FAIL", problem)
    print("ok" if not problems else f"{len(problems)} problems")
    return 1 if problems else 0


def main():
    d = load()
    command = sys.argv[1] if len(sys.argv) == 2 else ""
    if command == "write":
        for path, data in outputs(d).items():
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
            print(path.relative_to(ROOT), len(data))
    elif command == "check":
        return check(d)
    elif command == "mass":
        for name, got, declared in zip(("mass kg", "axial per kg", "transverse per kg"), mass_model(d),
                                       (d["massKg"], d["ixxPerKg"], d["iyyPerKg"])):
            print(f"{name:18} {got:.3f}  declared {declared}")
    elif command == "colliders":
        for sub, shapes in colliders(d).items():
            print("\n".join(collider_xml(sub, shapes)))
    else:
        print(__doc__)
        return 2
    return 0


if __name__ == "__main__":
    sys.exit(main())
