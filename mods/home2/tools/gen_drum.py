#!/usr/bin/env python3
"""Generates everything about the drum part that follows from assets/home2-dims.json. Plain Python 3, no packages.

  python tools/gen_drum.py write      colliders, mass and lights into assets/Home2.xml, and the design file with its docking ports
  python tools/gen_drum.py check      asserts the geometry and that the committed files are what 'write' would make (CI)
  python tools/gen_drum.py mass       prints the mass model beside the declared numbers
  python tools/gen_drum.py colliders  prints the collider blocks

Axes (part frame): +X the spin axis, open end at +X, origin the centre of the cylinder. Angle t about +X from +Y
towards +Z. The mesh and the textures come from tools/blender_drum.py and art/textures.py (art/build.sh runs both).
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
GLB = ROOT / "assets" / "Meshes" / "Home2.glb"
DESIGN = ROOT / "tests" / "game" / "vehicles" / "home2-drum" / "vehicle.xml"

FLOOR_BOX_WIDTH = 10.0      # a facet is 9.774 m wide: neighbours overlap a little (src/Math/DrumDims.cs knows the half)
LIP_BOX_WIDTH = 29.5
SPOKE_BOX_DEPTH = 10.0      # along the axis, centred in the 12 m slab

# The steel mass model (src/Math/Inertia.cs holds the same).
SHELL_KG_PER_M2 = 1500.0
SPOKES_KG = 14.7e6
HUB_KG = 3.0e6
PORT_KG = 261.3             # one stock docking port, read in the game
RING_LENGTH = 8.0           # the open ring sub-part (tools/blender_drum.py): its floor and its lip, x 132 to 140

# Light through the three window strips: spots in the windows, looking at the axis. Six of them, not lamps on the axis, because
# the light of a point falls with the square of the distance: lamps on the axis burn out whatever flies past them. From the wall,
# everything between the axis and the floor gets about the same: in units of intensity / (2 radius^2), axis 4, land 3 to 5.
LIGHT_X = (-70.0, 70.0)
LIGHT_INSET = 3.0           # metres above the floor radius
LIGHT_RANGE = 700.0
LIGHT_INTENSITY = 150000.0
LIGHT_COLOR = (1.0, 0.95, 0.87)
LIGHT_INNER, LIGHT_OUTER = math.radians(65), math.radians(80)

OUTER_PORT, INNER_PORT = 100, 200     # part ids in the design; the ports' sub-parts follow on from them

# The stock port's sub-parts, in the order the game saves them (Content/Core/defaultvehicles/Rocket/vehicle.xml).
PORT_SUBPARTS = (
    ("CorePassageA_Subpart_HatchBWindowFrameA", 1), ("CorePassageA_Subpart_HatchBPlateRearA", 1),
    ("CorePassageA_Subpart_HatchBPlateFrontA", 1), ("CorePassageA_Subpart_HatchBLockingLugA", 3),
    ("CorePassageA_Subpart_HatchBHingeCapA", 1), ("CorePassageA_Subpart_HatchBHandleB", 1),
    ("CorePassageA_Subpart_HatchBHandleA", 2), ("CorePassageA_Subpart_HatchBGlassA", 1),
    ("CoreCouplingA_Subpart_ActuatorMergedA", 6), ("CoreCouplingA_Subpart_ActuatorPlatformA", 6),
    ("CoreCouplingA_Subpart_ActuatorPointA", 3), ("CoreCouplingA_Subpart_AlignmentSocketA", 2), ("CoreCouplingA_Subpart_BaseA", 1),
    ("CoreCouplingA_Subpart_BumperBaseA", 3), ("CoreCouplingA_Subpart_BumperBaseRubberA", 3),
    ("CoreCouplingA_Subpart_BumperFootA", 3), ("CoreCouplingA_Subpart_ClawFingerA", 3), ("CoreCouplingA_Subpart_ClawMiddleA", 3),
    ("CoreCouplingA_Subpart_GuidePetalA", 3), ("CoreCouplingA_Subpart_GuideRingA", 1), ("CoreCouplingA_Subpart_InteriorTunnelA", 1),
    ("CoreCouplingA_Subpart_LatchA", 18), ("CoreCouplingA_Subpart_LatchHousingA", 6),
)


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
    """Thin shell; spokes (rods) and hub (disc) in the slab at one end; at the other the open ring, as heavy as it must be to
    put the centre of mass at mid length. Each end mass sits at its real centre and is as long as it really is."""
    r, length, hub = d["floorRadiusM"], d["lengthM"], d["hubRadiusM"]
    slab_x, slab = (d["spokeSlabMinX"] + d["spokeSlabMaxX"]) / 2, d["spokeSlabMaxX"] - d["spokeSlabMinX"]
    ring_x = (length - RING_LENGTH) / 2
    shell = 2 * math.pi * r * length * SHELL_KG_PER_M2
    end = SPOKES_KG + HUB_KG
    ring = end * -slab_x / ring_x
    lip = r - d["lipHeightM"]
    spokes_axial = SPOKES_KG * (r ** 3 - hub ** 3) / (3 * (r - hub))
    hub_axial = HUB_KG * hub ** 2 / 2
    ring_axial = ring * (lip ** 2 + r ** 2) / 2
    mass = shell + ring + end
    axial = shell * r ** 2 + spokes_axial + hub_axial + ring_axial
    transverse = (shell * (r ** 2 / 2 + length ** 2 / 12) + (spokes_axial + hub_axial + ring_axial) / 2
                  + end * (slab_x ** 2 + slab ** 2 / 12) + ring * (ring_x ** 2 + RING_LENGTH ** 2 / 12))
    return mass, axial / mass, transverse / mass


def mass_xml(d):
    # The same text for both transverse moments: the game's solver for a turning body needs them equal. The two ports hang at the
    # hub end, so the drum's own mass sits a tenth of a millimetre the other way.
    shift = -PORT_KG * sum(x + side * d["portMountOffsetM"] for x, side in ((d["portOuterMountX"], -1), (d["portInnerMountX"], 1))) / d["massKg"]
    return ["<CustomMass>", f'  <LocationAsmb X="{num(shift, 9)}" Y="0" Z="0" />', f'  <Mass Kg="{num(d["massKg"])}" />',
            f'  <MassSpecificInertia Ixx="{num(d["ixxPerKg"])}" Iyy="{num(d["iyyPerKg"])}" Izz="{num(d["izzPerKg"])}" />',
            "</CustomMass>"]


# ---- light ----------------------------------------------------------------------------------------------------------

def light_xml(d):
    """Spots in the middle of the window strips, which lie between spokes 1 and 2, 3 and 4, 5 and 6 (tools/blender_drum.py)."""
    lines, r = [], d["floorRadiusM"] - LIGHT_INSET
    step = 2 * math.pi / d["spokeCount"]
    color = " ".join(f'{k}="{num(v)}"' for k, v in zip("RGB", LIGHT_COLOR))
    for strip in range(3):
        a = math.radians(d["spokePhaseDeg"]) + step * (2 * strip + 1.5)
        for i, x in enumerate(LIGHT_X):
            # A spot shines along its own +X. The game turns about X, then Y, then Z: a about Y and -90 degrees about Z point it
            # at (0, -cos a, -sin a), the axis.
            lines += [f'<Light Key="Window{strip}{i}">', "  <Type>Spot</Type>",
                      f'  <Transform><Position X="{num(x)}" Y="{num(r * math.cos(a))}" Z="{num(r * math.sin(a))}" />'
                      f'<Rotation X="0" Y="{num(a)}" Z="{num(-math.pi / 2)}" /></Transform>',
                      f'  <Range Value="{num(LIGHT_RANGE)}" />', f'  <Intensity Value="{num(LIGHT_INTENSITY)}" />', f"  <Color {color} />",
                      f'  <InnerAngle Value="{num(LIGHT_INNER, 4)}" />', f'  <OuterAngle Value="{num(LIGHT_OUTER, 4)}" />', "</Light>"]
    return lines


# ---- files ----------------------------------------------------------------------------------------------------------

def fill_xml(text, d):
    """Replaces what stands between <!-- gen:NAME --> and <!-- /gen:NAME -->."""
    blocks = {sub: collider_xml(sub, shapes) for sub, shapes in colliders(d).items()}
    blocks["Mass"] = mass_xml(d)
    blocks["Lights"] = light_xml(d)
    for name, lines in blocks.items():
        pattern = re.compile(rf"([ \t]*)<!-- gen:{name} -->.*?<!-- /gen:{name} -->", re.S)
        if len(pattern.findall(text)) != 1:
            raise SystemExit(f"{XML.name}: expected one <!-- gen:{name} --> block")

        def put(match, lines=lines, name=name):
            pad = match.group(1)
            return "\n".join([f"{pad}<!-- gen:{name} -->", *(pad + line for line in lines), f"{pad}<!-- /gen:{name} -->"])

        text = pattern.sub(put, text)
    return text


def port_xml(d, first_id, x, facing):
    """A stock docking port on a hub pad. Its mount (connector index 1) lies portMountOffsetM behind its origin."""
    lines = [f'    <PartRef InstanceOf="{d["portPartId"]}" LocalInstanceId="{first_id}" Stage="0">', "      <Transform>",
             f'        <Position X="{num(x + facing * d["portMountOffsetM"])}" Y="0" Z="0" />',
             f'        <Rotation X="0" Y="0" Z="{"0" if facing > 0 else "3.141593"}" />', '        <Scale X="1" Y="1" Z="1" />',
             "      </Transform>", '      <PartConnectorRef Index="1" ConnectedLocalInstanceId="1" />']
    names = [name for name, count in PORT_SUBPARTS for _ in range(count)]
    lines += [f'      <SubPartRef InstanceOf="{name}" LocalInstanceId="{first_id + i}" Stage="0" />' for i, name in enumerate(names, 1)]
    return "\n".join(lines + ["    </PartRef>"])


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
    <PartConnectorRef Index="0" ConnectedLocalInstanceId="{OUTER_PORT}" />
    <PartConnectorRef Index="1" ConnectedLocalInstanceId="{INNER_PORT}" />
{subs}
{port_xml(d, OUTER_PORT, d['portOuterMountX'], -1)}
{port_xml(d, INNER_PORT, d['portInnerMountX'], 1)}
  </RootPartRef>
</VehicleSaveData>
"""


# ---- mesh -----------------------------------------------------------------------------------------------------------

MESHES = ("Home2_Shell", "Home2_Floor", "Home2_SpokeEnd", "Home2_OpenRing", "Home2_Shell_VM", "Home2_SpokeEnd_VM", "Home2_OpenRing_VM")


def mesh_bounds():
    """{mesh: (lowest corner, highest corner)} from the GLB's header."""
    data = GLB.read_bytes()
    doc = json.loads(data[20:20 + struct.unpack_from("<I", data, 12)[0]])
    boxes = (doc["accessors"][m["primitives"][0]["attributes"]["POSITION"]] for m in doc["meshes"])
    return {m["name"]: (box["min"], box["max"]) for m, box in zip(doc["meshes"], boxes)}


# ---- commands -------------------------------------------------------------------------------------------------------

def outputs(d):
    return {XML: fill_xml(XML.read_text(encoding="utf-8"), d).encode(), DESIGN: design_xml(d).encode()}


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
    bounds = mesh_bounds()
    expect(set(bounds) == set(MESHES), f"meshes in {GLB.name}: {sorted(bounds)}")
    half, outer = d["lengthM"] / 2, d["floorRadiusM"] + d["shellThicknessM"]
    for name, (low, high) in bounds.items():
        # Along the axis to the centimetre; across it a polygon's corners may fall short of the round radius.
        span = {"Home2_Shell": (-half + 4, half - 4), "Home2_Floor": (-half, half - RING_LENGTH), "Home2_Shell_VM": (-half, half),
                "Home2_OpenRing": (half - RING_LENGTH, half), "Home2_OpenRing_VM": (half - 4, half)}.get(name, (-half, d["spokeSlabMaxX"]))
        if name == "Home2_SpokeEnd":
            span = (-half, max(d["spokeSlabMaxX"], -half + 4))
        expect(abs(low[0] - span[0]) < 0.01 and abs(high[0] - span[1]) < 0.01, f"{name}: x {low[0]} to {high[0]}, not {span}")
        expect(max(map(abs, low[1:] + high[1:])) <= outer + 0.1, f"{name} reaches past radius {outer}")
    for path in re.findall(r'Path="([^"]+)"', text):
        expect((XML.parent / path).exists(), f"{path} is missing")
    for path, data in outputs(d).items():
        have = path.read_bytes().replace(b"\r\n", b"\n") if path.exists() else b""
        expect(have == data, f"{path.relative_to(ROOT)} is not what 'write' makes")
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
