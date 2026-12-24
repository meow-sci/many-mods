#!/usr/bin/env python3
"""Generates everything about the drum part that follows from assets/home2-dims.json. Plain Python 3, no packages.

  python tools/gen_drum.py write      colliders, connectors, mass and lights into assets/Home2.xml, and the design file with its docking ports
  python tools/gen_drum.py length M   makes the drum M metres long: rewrites what depends on it in home2-dims.json; then 'write' and art/build.sh
  python tools/gen_drum.py settle     only the mass in home2-dims.json again, after a change of the counterweights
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
HULLS = GLB.with_name("Home2_Collision.glb")   # HostOnly: the game drops _Col... meshes from an atlas it draws from
DESIGN = ROOT / "tests" / "game" / "vehicles" / "home2-drum" / "vehicle.xml"
SLED = ROOT / "tests" / "game" / "vehicles" / "home2-sled" / "vehicle.xml"

FLOOR_BOX_WIDTH = 10.0      # a facet is 9.774 m wide: neighbours overlap a little (src/Math/DrumDims.cs knows the half)
LIP_BOX_WIDTH = 29.5
SPOKE_BOX_DEPTH = 10.0      # along the axis, centred in the 12 m slab

# The counterweights' columns stand across the drum on two walls, one behind the other at the hub (dims: counterweights.rods).
NECK_RADIUS = 5.0           # joins the columns that cross the axis to the hub and carries the inner port
COVER_BOX_DEPTH = 1.0       # how far a tube's roof and ramps reach down as colliders

# The steel mass model.
COLUMN_KG_PER_M = 9600.0
SHELL_KG_PER_M2 = 1500.0
SPOKES_KG = 14.7e6
HUB_KG = 3.0e6
RING_LENGTH = 8.0           # the open ring sub-part (tools/blender_drum.py): its floor and its lip, the last metres of the open end

# Light through the three window strips: spots in the windows, looking at the axis, one row for every 140 m of the drum. Not lamps on the
# axis, because the light of a point falls with the square of the distance: lamps on the axis burn out whatever flies past them. From the
# wall, everything between the axis and the floor gets about the same: in units of intensity / (2 radius^2), axis 4, land 3 to 5.
LIGHT_SPACING = 140.0
LIGHT_INSET = 3.0           # metres above the floor radius
LIGHT_RANGE = 700.0
LIGHT_INTENSITY = 150000.0  # of a spot when the drum has two rows of them; more rows share the same light at the axis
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
    system = d["counterweights"]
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
        "Tubes": columns(d, system) + covers(d, system["cover"], system["rods"]),
    }


def across(d):
    """The rods along a radius as columns: (name, angle, x, inner end, outer end); one that crosses the axis reaches both walls."""
    width = d["counterweights"]["columnWidthM"]
    for rod in d["counterweights"]["rods"]:
        if rod["along"] != "radius":
            continue
        # The weight stops short of the end by its own half and the end plate.
        inner = -d["floorRadiusM"] if rod["minM"] < 0 else rod["minM"] - end_gap(rod)
        yield rod["id"], math.radians(rod["angleDeg"]), rod["x"], inner, d["floorRadiusM"], width


def end_gap(rod):
    """From a weight's centre to the outside of its column's end: half the weight and half a metre."""
    return round(rod["sizeM"][1] / 2 + 0.5, 1)


def columns(d, system):
    out, foot = [], system["columnFootHeightM"]
    for name, a, x, inner, outer, width in across(d):
        name = name.replace("-", "").capitalize()
        middle = (inner + outer) / 2
        out.append({"key": f"Column{name}", "kind": "Box", "angle": a, "turn": (a, 0, 0),
                    "centre": (x, middle * math.cos(a), middle * math.sin(a)), "size": (width, outer - inner, width)})
        for end, turn in ((outer, a), (inner, a + math.pi)) if inner < 0 else ((outer, a),):
            r = abs(end) - foot / 2
            out.append({"key": f"Foot{name}{'A' if turn == a else 'B'}", "kind": "ConvexHull", "angle": turn, "turn": (turn, 0, 0),
                        "centre": (x, r * math.cos(turn), r * math.sin(turn)), "mesh": "_ColMesh_Home2_Foot"})
    neck = d["portInnerMountX"] - d["spokeSlabMaxX"]
    out.append({"key": "Neck", "kind": "Cylinder", "angle": 0.0, "turn": (0, 0, math.pi / 2),
                "centre": (d["spokeSlabMaxX"] + neck / 2, 0.0, 0.0), "size": (NECK_RADIUS, neck)})
    return out


def covers(d, cover, rods):
    """Each tube along the wall: a flat roof and two ramps, as boxes that reach into the floor."""
    out, r, half, high = [], d["floorRadiusM"], cover["roofHalfWidthM"], cover["roofHeightM"]
    length, x = cover["maxX"] - cover["minX"], (cover["minX"] + cover["maxX"]) / 2
    foot = cover["footHalfWidthM"], foot_height(d, cover["footHalfWidthM"])
    slope = math.atan2(high - foot[1], foot[0] - half)
    for rod in rods:
        if rod["along"] != "axis":
            continue
        a, name = math.radians(rod["angleDeg"]), rod["id"].replace("-", "").capitalize()
        middle = r - high + COVER_BOX_DEPTH / 2
        out.append({"key": f"Roof{name}", "kind": "Box", "angle": a, "turn": (a, 0, 0),
                    "centre": (x, middle * math.cos(a), middle * math.sin(a)), "size": (length, COVER_BOX_DEPTH, 2 * half)})
        for side, letter in ((-1, "A"), (1, "B")):
            turn = a - side * slope
            t, h = side * (half + foot[0]) / 2, (high + foot[1]) / 2
            # The middle of the ramp's face, then half the box's depth straight into the floor.
            y = (r - h) * math.cos(a) - t * math.sin(a) + COVER_BOX_DEPTH / 2 * math.cos(turn)
            z = (r - h) * math.sin(a) + t * math.cos(a) + COVER_BOX_DEPTH / 2 * math.sin(turn)
            out.append({"key": f"Ramp{name}{letter}", "kind": "Box", "angle": a, "turn": (turn, 0, 0), "centre": (x, y, z),
                        "size": (length, COVER_BOX_DEPTH, math.hypot(foot[0] - half, high - foot[1]))})
    return out


def foot_height(d, off):
    """How far the flat-sided floor stands above the middle facet's plane, this far to its side (within the next facet)."""
    size = 2 * math.pi / d["floorFacets"]
    return max(0.0, (off - d["floorRadiusM"] * math.tan(size / 2)) * math.tan(size))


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
        elif s["kind"] == "ConvexHull":
            size = f'<Mesh Ref="{s["mesh"]}" />'
        else:
            size = f'<LengthY M="{num(s["size"][1])}" /><Radius M="{num(s["size"][0])}" />'
        lines.append(f'    <{s["kind"]} Key="{s["key"]}">{place}{size}</{s["kind"]}>')
    return lines + ["  </Colliders>", "</Collider>"]


# ---- mass -----------------------------------------------------------------------------------------------------------

def mass_model(d):
    """The drum without its counterweights: (mass, x of its centre, axial and transverse moment per kg about that centre).

    Thin shell; at one end spokes (rods), hub (disc) and the columns across; at the other the columns there and the open ring, as
    heavy as it must be to put the centre of mass at mid length with the weights at rest and both ports on. The columns stand in
    pairs at right angles, so both transverse moments are one number."""
    r, length, hub = d["floorRadiusM"], d["lengthM"], d["hubRadiusM"]
    slab_x, slab = (d["spokeSlabMinX"] + d["spokeSlabMaxX"]) / 2, d["spokeSlabMaxX"] - d["spokeSlabMinX"]
    lip = r - d["lipHeightM"]
    # (mass, x, axial moment, the part of the transverse moment that is not mass x^2)
    shell = 2 * math.pi * r * length * SHELL_KG_PER_M2
    pieces = [(shell, 0.0, shell * r ** 2, shell * (r ** 2 / 2 + length ** 2 / 12)),
              (HUB_KG, slab_x, HUB_KG * hub ** 2 / 2, HUB_KG * (hub ** 2 / 4 + slab ** 2 / 12))]
    spokes = SPOKES_KG * (r ** 3 - hub ** 3) / (3 * (r - hub))
    pieces.append((SPOKES_KG, slab_x, spokes, spokes / 2 + SPOKES_KG * slab ** 2 / 12))
    for _, _, x, inner, outer, width in across(d):
        m = COLUMN_KG_PER_M * (outer - inner)
        axial = m * (outer ** 3 - inner ** 3) / (3 * (outer - inner))
        pieces.append((m, x, axial, axial / 2 + m * width ** 2 / 12))
    outside = ports_first(d) + sum(rod["massKg"] * (rod["restM"] if rod["along"] == "axis" else rod["x"]) for rod in d["counterweights"]["rods"])
    ring_x = (length - RING_LENGTH) / 2
    ring = -(outside + sum(m * x for m, x, _, _ in pieces)) / ring_x
    pieces.append((ring, ring_x, ring * (lip ** 2 + r ** 2) / 2, ring * ((lip ** 2 + r ** 2) / 4 + RING_LENGTH ** 2 / 12)))
    mass = sum(m for m, _, _, _ in pieces)
    centre = sum(m * x for m, x, _, _ in pieces) / mass
    axial = sum(a for _, _, a, _ in pieces)
    transverse = sum(t + m * (x - centre) ** 2 for m, x, _, t in pieces)
    return mass, centre, axial / mass, transverse / mass


def ports_first(d):
    """Mass times x of the two ports."""
    return d["portKg"] * sum(x + side * d["portMountOffsetM"] for x, side in ((d["portOuterMountX"], -1), (d["portInnerMountX"], 1)))


def settled(d):
    """The dimensions with the mass model's numbers. The centre is worked out from the rounded mass, so all together balance to the millimetre."""
    mass, _, axial, transverse = mass_model(d)
    mass = round(mass, -3)
    outside = ports_first(d) + sum(rod["massKg"] * (rod["restM"] if rod["along"] == "axis" else rod["x"]) for rod in d["counterweights"]["rods"])
    return dict(d, massKg=mass, massCentreX=round(-outside / mass, 9), ixxPerKg=round(axial, 1), iyyPerKg=round(transverse, 1), izzPerKg=round(transverse, 1))


def moving(d):
    """The sub-parts that slide: (sub-part, key, rod). A lamp goes with each weight (src/Game/Counterweights.cs finds both by their keys)."""
    for kind in ("Weight", "Lamp"):
        for rod in d["counterweights"]["rods"]:
            yield kind + ("Wall" if rod["along"] == "axis" else "End"), f"{kind}-{rod['id']}", rod


def moving_xml(d):
    lines = []
    for sub, key, rod in moving(d):
        x, y, z = weight_at(rod, rod["restM"])
        lines.append(f'<SubPart Key="{key}" Ref="Home2_Subpart_{sub}"><Transform><Position X="{num(x)}" Y="{num(y)}" Z="{num(z)}" />'
                     f'<Rotation X="{num(math.radians(rod["angleDeg"]), 9)}" Y="0" Z="0" /></Transform></SubPart>')
    return lines


def mass_xml(d):
    """The drum itself, then each counterweight at rest: what the game shows before the mod's code moves them."""
    # The same text for both transverse moments: the game's solver for a turning body needs them equal.
    lines = ["<CustomMass>", f'  <LocationAsmb X="{num(d["massCentreX"], 9)}" Y="0" Z="0" />', f'  <Mass Kg="{num(d["massKg"])}" />',
             f'  <MassSpecificInertia Ixx="{num(d["ixxPerKg"])}" Iyy="{num(d["iyyPerKg"])}" Izz="{num(d["izzPerKg"])}" />', "</CustomMass>"]
    for rod in d["counterweights"]["rods"]:
        x, y, z = weight_at(rod, rod["restM"])
        own = own_inertia(rod)
        lines += [f'<CustomMass><LocationAsmb X="{num(x)}" Y="{num(y)}" Z="{num(z)}" /><Mass Kg="{num(rod["massKg"])}" />'
                  f'<MassSpecificInertia Ixx="{num(own, 3)}" Iyy="{num(own, 3)}" Izz="{num(own, 3)}" /></CustomMass>']
    return lines


def own_inertia(rod):
    """Per kg about its own centre, the same about every axis: next to its distance from the axis the shape of a weight is nothing."""
    return sum(s * s for s in rod["sizeM"]) / 18


def weight_at(rod, place):
    """As WeightRod.At in src/Math/Counterweights.cs."""
    a = math.radians(rod["angleDeg"])
    r = rod["radiusM"] if rod["along"] == "axis" else place
    return (place if rod["along"] == "axis" else rod["x"], r * math.cos(a), r * math.sin(a))


# ---- light ----------------------------------------------------------------------------------------------------------

def at_axis(places, r):
    """Light that rows of spots at radius r give the middle of the axis, by the square of the distance."""
    return sum(1 / (r * r + x * x) for x in places)


def light_xml(d):
    """Spots in the middle of the window strips, which lie between spokes 1 and 2, 3 and 4, 5 and 6 (tools/blender_drum.py)."""
    lines, r = [], d["floorRadiusM"] - LIGHT_INSET
    step = 2 * math.pi / d["spokeCount"]
    rows = round(d["lengthM"] / LIGHT_SPACING)
    places = [(i + 0.5) * d["lengthM"] / rows - d["lengthM"] / 2 for i in range(rows)]
    intensity = LIGHT_INTENSITY * at_axis((-LIGHT_SPACING / 2, LIGHT_SPACING / 2), r) / at_axis(places, r)
    color = " ".join(f'{k}="{num(v)}"' for k, v in zip("RGB", LIGHT_COLOR))
    for strip in range(3):
        a = math.radians(d["spokePhaseDeg"]) + step * (2 * strip + 1.5)
        for i, x in enumerate(places):
            # A spot shines along its own +X. The game turns about X, then Y, then Z: a about Y and -90 degrees about Z point it
            # at (0, -cos a, -sin a), the axis.
            lines += [f'<Light Key="Window{strip}{i}">', "  <Type>Spot</Type>",
                      f'  <Transform><Position X="{num(x)}" Y="{num(r * math.cos(a))}" Z="{num(r * math.sin(a))}" />'
                      f'<Rotation X="0" Y="{num(a)}" Z="{num(-math.pi / 2)}" /></Transform>',
                      f'  <Range Value="{num(LIGHT_RANGE)}" />', f'  <Intensity Value="{num(round(intensity, -2))}" />', f"  <Color {color} />",
                      f'  <InnerAngle Value="{num(LIGHT_INNER, 4)}" />', f'  <OuterAngle Value="{num(LIGHT_OUTER, 4)}" />', "</Light>"]
    return lines


# ---- files ----------------------------------------------------------------------------------------------------------

def fill_xml(text, d):
    """Replaces what stands between <!-- gen:NAME --> and <!-- /gen:NAME -->."""
    blocks = {sub: collider_xml(sub, shapes) for sub, shapes in colliders(d).items()}
    blocks["Mass"] = mass_xml(d)
    blocks["Connectors"] = [
        "<!-- Index 0, facing out along -X. -->",
        f'<Connector Key="HubOuter"><Transform><Position X="{num(d["portOuterMountX"])}" Y="0" Z="0" /><Rotation X="0" Y="0" Z="3.1416" /></Transform></Connector>',
        "<!-- Index 1, facing in along +X. -->",
        f'<Connector Key="HubInner"><Transform><Position X="{num(d["portInnerMountX"])}" Y="0" Z="0" /></Transform></Connector>']
    blocks["Connectors"] += [sled_connector(d, p) for p in d["sleds"]["places"] if p["connector"] != "HubOuter"]
    blocks["Lights"] = light_xml(d)
    blocks["Moving"] = moving_xml(d)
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


def sled_connector(d, place):
    """Where a sled locks into the end, facing out: turned as the hub's, then round the axis."""
    turn = math.radians(place["angleDeg"])
    return (f'<Connector Key="{place["connector"]}"><Transform><Position X="{num(-d["lengthM"] / 2)}" Y="{num(place["radiusM"] * math.cos(turn))}" '
            f'Z="{num(place["radiusM"] * math.sin(turn))}" /><Rotation X="{num(turn, 9)}" Y="0" Z="3.141592654" /></Transform></Connector>')


def sled_design_xml(d):
    """The sled with a stock docking port on top."""
    return f"""<?xml version="1.0" encoding="utf-8"?>
<VehicleSaveData Id="{d['sleds']['designId']}" ActiveSequence="0">
  <RootPartRef InstanceOf="{d['sleds']['partId']}" LocalInstanceId="1" Stage="0">
    <Transform>
      <Position X="0" Y="0" Z="0" />
      <Rotation X="0" Y="0" Z="0" />
      <Scale X="1" Y="1" Z="1" />
    </Transform>
    <PartConnectorRef Index="1" ConnectedLocalInstanceId="{OUTER_PORT}" />
    <SubPartRef InstanceOf="Home2_Subpart_Sled" LocalInstanceId="2" Stage="0" />
{port_xml(d, OUTER_PORT, 0.3, 1)}
  </RootPartRef>
</VehicleSaveData>
"""


def design_xml(d):
    subs = "\n".join(f'    <SubPartRef InstanceOf="Home2_Subpart_{s}" LocalInstanceId="{i}" Stage="0" />'
                     for i, s in enumerate(["Shell", "SpokeEnd", "OpenRing", "Tubes"] + [name for name, _, _ in moving(d)], 2))
    return f"""<?xml version="1.0" encoding="utf-8"?>
<VehicleSaveData Id="{d['designId']}" ActiveSequence="0">
  <RootPartRef InstanceOf="{d['partId']}" LocalInstanceId="1" Stage="0">
    <Transform>
      <Position X="0" Y="0" Z="0" />
      <Rotation X="0" Y="0" Z="0" />
      <Scale X="1" Y="1" Z="1" />
    </Transform>
    <PartConnectorRef Index="1" ConnectedLocalInstanceId="{INNER_PORT}" />
{subs}
{port_xml(d, INNER_PORT, d['portInnerMountX'], 1)}
  </RootPartRef>
</VehicleSaveData>
"""


# ---- mesh -----------------------------------------------------------------------------------------------------------

MESHES = ("Home2_Shell", "Home2_Floor", "Home2_SpokeEnd", "Home2_OpenRing", "Home2_Tubes", "Home2_WeightEnd", "Home2_WeightWall",
          "Home2_LampEnd", "Home2_LampWall", "Home2_Shell_VM", "Home2_SpokeEnd_VM", "Home2_OpenRing_VM", "Home2_Tubes_VM", "_ColMesh_Home2_Foot")


def mesh_bounds(glb):
    """{mesh: (lowest corner, highest corner)} from the GLB's header."""
    data = glb.read_bytes()
    doc = json.loads(data[20:20 + struct.unpack_from("<I", data, 12)[0]])
    boxes = (doc["accessors"][m["primitives"][0]["attributes"]["POSITION"]] for m in doc["meshes"])
    return {m["name"]: (box["min"], box["max"]) for m, box in zip(doc["meshes"], boxes)}


# ---- length ---------------------------------------------------------------------------------------------------------

def with_length(d, length):
    """The dimensions of a drum of another length: the same two ends, further apart, and the rods along the wall longer."""
    grow = (length - d["lengthM"]) / 2
    system = d["counterweights"]
    rods = [dict(rod, minM=rod["minM"] - grow, maxM=rod["maxM"] + grow) if rod["along"] == "axis"
            else dict(rod, x=rod["x"] + math.copysign(grow, rod["x"])) for rod in system["rods"]]
    cover = dict(system["cover"], minX=system["cover"]["minX"] - grow, maxX=system["cover"]["maxX"] + grow)
    d = dict(d, lengthM=length, spokeSlabMinX=d["spokeSlabMinX"] - grow, spokeSlabMaxX=d["spokeSlabMaxX"] - grow,
             portOuterMountX=d["portOuterMountX"] - grow, portInnerMountX=d["portInnerMountX"] - grow,
             counterweights=dict(system, cover=cover, rods=rods))
    d = settled(d)
    corner = math.hypot(d["floorRadiusM"] + d["shellThicknessM"], FLOOR_BOX_WIDTH / 2)
    return dict(d, boundingRadiusM=round(math.hypot(length / 2, corner) + 0.5, 1))


def dims_text(d):
    """JSON with one line for each rod and place."""
    rods = d["counterweights"]["rods"]
    places = d["sleds"]["places"]
    text = json.dumps(dict(d, counterweights=dict(d["counterweights"], rods=["@%d" % i for i in range(len(rods))]),
                           sleds=dict(d["sleds"], places=["#%d" % i for i in range(len(places))])), indent=2)
    for mark, rows in (("@", rods), ("#", places)):
        for i, row in enumerate(rows):
            text = text.replace('"%s%d"' % (mark, i), json.dumps(row))
    return text + "\n"


# ---- commands -------------------------------------------------------------------------------------------------------

def outputs(d):
    return {XML: fill_xml(XML.read_text(encoding="utf-8"), d).encode(), DESIGN: design_xml(d).encode(), SLED: sled_design_xml(d).encode()}


def check(d):
    problems = []

    def expect(ok, text):
        if not ok:
            problems.append(text)

    sets = colliders(d)
    rods = d["counterweights"]["rods"]
    crossing = sum(rod["along"] == "radius" and rod["minM"] < 0 for rod in rods)
    ends, walls = sum(rod["along"] == "radius" for rod in rods), sum(rod["along"] == "axis" for rod in rods)
    # A column and a foot for each end at the wall; a roof and two ramps for each tube along it.
    expect(sum(map(len, sets.values())) == 199 + 1 + 2 * ends + crossing + 3 * walls, "number of colliders")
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
    mass, centre, axial, transverse = mass_model(d)
    expect(abs(centre - d["massCentreX"]) < 1e-3, f"centre of mass at {centre}, not {d['massCentreX']}")
    expect(abs(mass - d["massKg"]) <= 500, f"mass {mass} against {d['massKg']}")
    expect(abs(axial - d["ixxPerKg"]) <= 0.05, f"axial inertia {axial} against {d['ixxPerKg']}")
    expect(abs(transverse - d["iyyPerKg"]) <= 0.05, f"transverse inertia {transverse} against {d['iyyPerKg']}")
    expect(d["iyyPerKg"] == d["izzPerKg"], "both transverse moments are one number")
    bounds, hulls = mesh_bounds(GLB), mesh_bounds(HULLS)
    expect(set(bounds) == {m for m in MESHES if not m.startswith("_Col")}, f"meshes in {GLB.name}: {sorted(bounds)}")
    expect(set(hulls) == {m for m in MESHES if m.startswith("_Col")}, f"meshes in {HULLS.name}: {sorted(hulls)}")
    half, outer = d["lengthM"] / 2, d["floorRadiusM"] + d["shellThicknessM"]
    for name, (low, high) in bounds.items():
        if name.startswith(("Home2_Weight", "Home2_Lamp", "Home2_Tubes")):
            continue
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
    if len(sys.argv) == 3 and sys.argv[1] == "length":
        DIMS.write_bytes(dims_text(with_length(d, float(sys.argv[2]))).encode())
        return 0
    if sys.argv[1:] == ["settle"]:
        DIMS.write_bytes(dims_text(settled(d)).encode())
        return 0
    command = sys.argv[1] if len(sys.argv) == 2 else ""
    if command == "write":
        for path, data in outputs(d).items():
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(data)
            print(path.relative_to(ROOT), len(data))
    elif command == "check":
        return check(d)
    elif command == "mass":
        for name, got, declared in zip(("mass kg", "centre x", "axial per kg", "transverse per kg"), mass_model(d),
                                       (d["massKg"], d["massCentreX"], d["ixxPerKg"], d["iyyPerKg"])):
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
