#!/usr/bin/env python3
"""Generates everything about the drum part that follows from assets/home2-dims.json. Plain Python 3, no packages.

  python tools/gen_drum.py write      colliders, connectors, mass and lights into assets/Home2.xml, and the design file with its docking ports
  python tools/gen_drum.py length M   makes the drum M metres long: rewrites what depends on it in home2-dims.json; then 'write' and art/build.sh
  python tools/gen_drum.py settle     only the mass in home2-dims.json again, after a change of the counterweights
  python tools/gen_drum.py check      asserts the geometry and that the committed files are what 'write' would make (CI)
  python tools/gen_drum.py mass       prints the mass model beside the declared numbers
  python tools/gen_drum.py colliders  prints the collider blocks

Axes (part frame): +X the spin axis, the docking end (end A) at -X, end B at +X, origin the centre of the cylinder. Angle t about +X
from +Y towards +Z. The mesh and the textures come from tools/blender_drum.py and art/textures.py (art/build.sh runs both).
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
SLED = ROOT / "tests" / "game" / "vehicles" / "home2-sled" / "vehicle.xml"

FLOOR_BOX_WIDTH = 10.0      # a facet is 9.774 m wide: neighbours overlap a little (src/Math/DrumDims.cs knows the half)
LIP_BOX_WIDTH = 29.5
COVER_BOX_DEPTH = 1.0       # how far a tube's roof and ramps reach down as colliders
ENDS = (("A", -1), ("B", 1))

# The steel mass model. Both ends are alike.
SHELL_KG_PER_M2 = 1500.0
SPOKES_KG = 14.7e6          # of one end, all four
HUB_KG = 3.0e6
SPINE_KG = 20.0e6
LIP_KG = 6.0e6
CABLE_KG_PER_M = 1000.0
RAMP_BOX_DEPTH = 4.0        # into the hub behind the ramp's face

PORT = 1000    # its part id in both designs; its sub-parts follow on from it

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
    slab_len, hub, spine = d["spokeOuterX"] - d["spokeInnerX"], d["hubRadiusM"], d["spineRadiusM"]
    slab = (d["spokeOuterX"] + d["spokeInnerX"]) / 2
    sets = {"Shell": ring("Floor", d["floorFacets"], d["floorFacetPhaseDeg"], 3, 0.0, r + t / 2, (length, t, FLOOR_BOX_WIDTH))}
    for end, side in ENDS:
        sets["End" + end] = (
            ring("Lip" + end, d["lipFacets"], 0.0, 2, side * (length - d["lipThicknessM"]) / 2, lip_r,
                 (d["lipThicknessM"], d["lipHeightM"], LIP_BOX_WIDTH))
            + ring("Spoke" + end, d["spokeCount"], d["spokePhaseDeg"], 1, side * slab, (r + spoke_from(d, end)) / 2,
                   (slab_len, r - spoke_from(d, end), d["spokeWidthM"]))
            + (docking_hub(d) if end == "A" else [disc("Hub" + end, side * slab, hub, slab_len)])
            + ring("Beam" + end, d["spokeCount"], d["spokePhaseDeg"], 1, side * (length + d["endBeams"]["reachM"]) / 2, d["endBeams"]["radiusM"],
                   (d["endBeams"]["reachM"], d["endBeams"]["sizeM"], d["endBeams"]["sizeM"])))
    sets["Spine"] = [{"key": "Spine", "kind": "Cylinder", "angle": 0.0, "turn": (0, 0, math.pi / 2), "centre": (0.0, 0.0, 0.0),
                      "size": (spine, 2 * d["spokeInnerX"])}] + cables(d)
    sets["Tubes"] = covers(d, d["counterweights"]["cover"], d["counterweights"]["rods"])
    return sets


def disc(key, x, radius, long):
    return {"key": key, "kind": "Cylinder", "angle": 0.0, "turn": (0, 0, math.pi / 2), "centre": (x, 0.0, 0.0), "size": (radius, long)}


def spoke_from(d, end):
    """From the axis to where a spoke's box begins: at the hub's rim, at end A inside the round piece of its deck."""
    return d["hubRadiusM"] if end == "B" else math.floor(math.sqrt(d["elevators"]["deckRadiusM"] ** 2 - (d["spokeWidthM"] / 2) ** 2))


def docking_hub(d):
    """End A's hub is sunk between the spokes, down to where the cabins stop: a disc at that depth, a round deck in the middle at the spokes'
    height, and in each quarter a ramp up to it from the rim."""
    lift, inner, outer = d["elevators"], d["spokeInnerX"], d["spokeOuterX"]
    out = [disc("HubA", -(inner + outer) / 2, lift["deckRadiusM"], outer - inner),
           disc("HubBackA", -(inner + lift["innerX"]) / 2, d["hubRadiusM"], lift["innerX"] - inner)]
    rise, run = outer - lift["innerX"], lift["rampFootM"] - lift["deckRadiusM"]
    tilt = math.atan2(rise, run)
    x = -(outer + lift["innerX"]) / 2 + RAMP_BOX_DEPTH / 2 * math.cos(tilt)
    r = (lift["rampFootM"] + lift["deckRadiusM"]) / 2 - RAMP_BOX_DEPTH / 2 * math.sin(tilt)
    for i in range(d["spokeCount"]):
        a = math.radians(d["spokePhaseDeg"] + 360 * (i + 0.5) / d["spokeCount"])
        out.append({"key": f"LiftRamp{i}", "kind": "Box", "angle": a, "turn": tilted(-tilt, a), "centre": (x, r * math.cos(a), r * math.sin(a)),
                    "size": (RAMP_BOX_DEPTH, math.hypot(rise, run), lift["rampWidthM"])})
    return out


def tilted(about_z, about_x):
    """The game's angles (first about X, then Y, then Z, all fixed) of a turn about Z and then about X."""
    cz, sz, cx, sx = math.cos(about_z), math.sin(about_z), math.cos(about_x), math.sin(about_x)
    # Rows of Rx Rz: (cz, -sz, 0), (cx sz, cx cz, -sx), (sx sz, sx cz, cx).
    return math.atan2(sx * cz, cx), -math.asin(sx * sz), math.atan2(cx * sz, cz)


def cables(d):
    """The end weights hang on these: from the spine to the floor, beside each spoke."""
    out, inner, outer, radius = [], d["spineRadiusM"], d["floorRadiusM"], d["counterweights"]["cableRadiusM"]
    for rod in d["counterweights"]["rods"]:
        if rod["along"] != "radius":
            continue
        a, middle = math.radians(rod["angleDeg"]), (inner + outer) / 2
        # A cylinder lies along its own Y: turned about X that is the radius.
        out.append({"key": f"Cable{rod['id'].replace('-', '').upper()}", "kind": "Cylinder", "angle": a, "turn": (a, 0, 0),
                    "centre": (rod["x"], middle * math.cos(a), middle * math.sin(a)), "size": (radius, outer - inner)})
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

    Thin shell and spine; at each end four spokes (rods), a hub (disc), a lip (ring) and four cables. Four spokes at right angles make both
    transverse moments one number. Both ends are alike; the centre stands beside the middle by what the one fixed port weighs."""
    r, length, hub, spine = d["floorRadiusM"], d["lengthM"], d["hubRadiusM"], d["spineRadiusM"]
    slab_x, slab = (d["spokeOuterX"] + d["spokeInnerX"]) / 2, d["spokeOuterX"] - d["spokeInnerX"]
    lip, lip_x, spine_length = r - d["lipHeightM"], (length - d["lipThicknessM"]) / 2, 2 * d["spokeInnerX"]
    # (mass, x, axial moment, the part of the transverse moment that is not mass x^2)
    shell = 2 * math.pi * r * length * SHELL_KG_PER_M2
    pieces = [(shell, 0.0, shell * r ** 2, shell * (r ** 2 / 2 + length ** 2 / 12)),
              (SPINE_KG, 0.0, SPINE_KG * spine ** 2, SPINE_KG * (spine ** 2 / 2 + spine_length ** 2 / 12))]
    for _, side in ENDS:
        spokes = SPOKES_KG * (r ** 3 - hub ** 3) / (3 * (r - hub))
        pieces += [(HUB_KG, side * slab_x, HUB_KG * hub ** 2 / 2, HUB_KG * (hub ** 2 / 4 + slab ** 2 / 12)),
                   (SPOKES_KG, side * slab_x, spokes, spokes / 2 + SPOKES_KG * slab ** 2 / 12),
                   (LIP_KG, side * lip_x, LIP_KG * (lip ** 2 + r ** 2) / 2, LIP_KG * ((lip ** 2 + r ** 2) / 4 + d["lipThicknessM"] ** 2 / 12))]
    for rod in d["counterweights"]["rods"]:
        if rod["along"] == "radius":
            m = CABLE_KG_PER_M * (r - spine)
            axial = m * (r ** 3 - spine ** 3) / (3 * (r - spine))
            pieces.append((m, rod["x"], axial, axial / 2))
    mass = sum(m for m, _, _, _ in pieces)
    centre = -outside(d) / mass
    axial = sum(a for _, _, a, _ in pieces)
    transverse = sum(t + m * (x - centre) ** 2 for m, x, _, t in pieces)
    return mass, centre, axial / mass, transverse / mass


def outside(d):
    """Mass times x of the fixed port and of the weights at rest."""
    return (d["portKg"] * (d["portMountX"] + d["portMountOffsetM"])
            + sum(rod["massKg"] * (rod["restM"] if rod["along"] == "axis" else rod["x"]) for rod in d["counterweights"]["rods"]))


def settled(d):
    """The dimensions with the mass model's numbers. The centre is worked out from the rounded mass, so all together balance to the millimetre."""
    mass, _, axial, transverse = mass_model(d)
    mass = round(mass, -3)
    return dict(d, massKg=mass, massCentreX=round(-outside(d) / mass, 9), ixxPerKg=round(axial, 1), iyyPerKg=round(transverse, 1), izzPerKg=round(transverse, 1))


def moving(d):
    """The sub-parts that slide: (sub-part, key, rod). A lamp goes with each weight on a cable, the row of lamps on a tube shows where the one in it is (src/Game/Counterweights.cs finds both by their keys)."""
    for kind in ("Weight", "Lamp"):
        for rod in d["counterweights"]["rods"]:
            if kind == "Lamp" and rod["along"] == "axis":
                continue
            yield kind + ("Wall" if rod["along"] == "axis" else "End"), f"{kind}-{rod['id']}", rod


def shown(d):
    """The sub-parts that the code only shows somewhere, all of one kind alike: (sub-part, key). src/Game/Fittings.cs finds them by their keys."""
    lights, strip = d["spotlights"], d["sunStrip"]
    heads = 2 * (round((lights["lastM"] - lights["firstM"]) / lights["spacingM"]) + 1)
    yield "Turntable", "Turntable"
    for kind, count in (("Cabin", 2 * d["spokeCount"]), ("Ladder", 3 * 2 * d["spokeCount"]), ("Head", heads), ("Strip", strip["slices"]),
                        ("RoadLight", d["litRoadLights"]), ("TubeLight", 5 * sum(rod["along"] == "axis" for rod in d["counterweights"]["rods"]))):
        for i in range(count):
            yield kind + (str(i + 1) if kind == "Cabin" else ""), f"{kind}-{i}"
    # Half of the lights in the roads, all of one slice round the drum in one: each slice is a mesh of its own.
    for i in range(d["safetySlices"]):
        yield f"SafetyLights{i:02d}", f"Safety-{i}"


def hub_ladder(d):
    """The shape of a fixed ladder at end A's hub, in its own axes (X across it, Y up it out of the end, the spoke's side at Z = 0, its foot
    on the sunk deck at Y = 0): from the deck up the spoke's side, over its edge like a grab hoop and in over the spoke's outer face.
    rail: the middle line of a rail as (y, z); grabs: (y, z, normal (y, z)) in climbing order, a rung at each; feet: the y of the stand-offs.
    The spoke's collider is a box with its edge at (rise, 0); everything here is outside it. tools/blender_drum.py builds the mesh from this."""
    rise = d["spokeOuterX"] - d["elevators"]["innerX"]
    off, bend, over, step = 0.15, 0.25, 1.55, 0.3
    top = rise + off                                    # the rails run this high over the spoke's face
    turn_y, turn_z = top - bend, off - bend             # the middle of the bend
    arc = [(turn_y + bend * math.sin(math.radians(a)), turn_z + bend * math.cos(math.radians(a))) for a in (30, 45, 60)]
    grabs = [(0.4 + step * i, off, (0.0, 1.0)) for i in range(int((turn_y - 0.1 - 0.4) / step + 1e-9) + 1)]
    grabs.append((round(arc[1][0], 3), round(arc[1][1], 3), (0.707, 0.707)))
    grabs += [(top, -0.2 - step * i, (1.0, 0.0)) for i in range(4)]
    assert len(grabs) <= 60 and all((y >= rise and z < 0) or z > 0 for y, z, _ in grabs) and grabs[-1][1] > -over
    return {"half": 0.225, "off": off, "rail": [(0.0, off), (turn_y, off), arc[0], arc[2], (top, turn_z), (top, -over), (rise, -over)],
            "grabs": grabs, "feet": [0.25, rise / 3, 2 * rise / 3]}


def hub_ladders(d):
    """Where the hub's ladders stand, one on each side of each of end A's spokes, the side of falling angle first: (key, foot, angles).
    The foot is on the sunk deck against the spoke's side, ladderRadiusM along the spoke; the ladder's Y is out of the end (-X), its Z
    away from the spoke's side. The angles are the game's: about X, then Y, then Z, all fixed."""
    lift, half = d["elevators"], d["spokeWidthM"] / 2
    for k in range(d["spokeCount"]):
        a = math.radians(d["spokePhaseDeg"] + 360 * k / d["spokeCount"])
        c, s = math.cos(a), math.sin(a)
        for i, side in enumerate((-1, 1)):
            foot = (-lift["innerX"], lift["ladderRadiusM"] * c - side * half * s, lift["ladderRadiusM"] * s + side * half * c)
            # Columns: the ladder's X is the spoke's line (times side), its Y -X, its Z across the spoke (times side).
            m = ((0, -1, 0), (side * c, 0, -side * s), (side * s, 0, side * c))
            yield f"HubLadder-{2 * k + i}", foot, (math.atan2(m[2][1], m[2][2]), -math.asin(m[2][0]), math.atan2(m[1][0], m[0][0]))


def hub_ladder_xml(d):
    lines = ['<SubPart Id="Home2_Subpart_HubLadder">', "  <Components>", '    <PartModel Key="Home2_Subpart_HubLadder_Model">',
             '      <Mesh Ref="Home2_HubLadder" />', '      <Material Ref="Home2_Structure" />', "    </PartModel>", "  </Components>", "  <Grabs>"]
    for i, (y, z, (ny, nz)) in enumerate(hub_ladder(d)["grabs"], 1):
        lines.append(f'    <Grab Key="rung{i}"><Position X="0" Y="{num(y)}" Z="{num(z)}" /><Normal X="0" Y="{num(ny)}" Z="{num(nz)}" /></Grab>')
    return lines + ["  </Grabs>", "</SubPart>"]


def moving_xml(d):
    lines = []
    for sub, key, rod in moving(d):
        x, y, z = weight_at(rod, rod["restM"])
        lines.append(f'<SubPart Key="{key}" Ref="Home2_Subpart_{sub}"><Transform><Position X="{num(x)}" Y="{num(y)}" Z="{num(z)}" />'
                     f'<Rotation X="{num(math.radians(rod["angleDeg"]), 9)}" Y="0" Z="0" /></Transform></SubPart>')
    lines += [f'<SubPart Key="{key}" Ref="Home2_Subpart_{sub}"><Transform><Position X="0" Y="0" Z="0" /></Transform></SubPart>' for sub, key in shown(d)]
    # The hub's ladders do not move: the code leaves them alone.
    return lines + [f'<SubPart Key="{key}" Ref="Home2_Subpart_HubLadder"><Transform><Position X="{num(x)}" Y="{num(y)}" Z="{num(z)}" />'
                    f'<Rotation X="{num(a, 9)}" Y="{num(b, 9)}" Z="{num(c, 9)}" /></Transform></SubPart>' for key, (x, y, z), (a, b, c) in hub_ladders(d)]


def safety_xml(mesh, sub):
    return [f'<SubPart Id="{sub}">', "  <Components>", f'    <PartModel Key="{sub}_Model">', f'      <Mesh Ref="{mesh}" />',
            '      <Material Ref="Home2_RoadLight" />', "    </PartModel>", "  </Components>", "</SubPart>"]


def cabin_xml(mesh, sub):
    return [f'<SubPart Id="{sub}">', "  <Components>", f'    <PartModel Key="{sub}_Model">', f'      <Mesh Ref="{mesh}" />',
            '      <Material Ref="Home2_Structure" />', "      <RayTracing>Enabled</RayTracing>", "    </PartModel>", "  </Components>", "</SubPart>"]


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


# ---- files ----------------------------------------------------------------------------------------------------------

def fill_xml(text, d):
    """Replaces what stands between <!-- gen:NAME --> and <!-- /gen:NAME -->."""
    blocks = {sub: collider_xml(sub, shapes) for sub, shapes in colliders(d).items()}
    blocks["Mass"] = mass_xml(d)
    blocks["Connectors"] = [
        "<!-- Index 0: the fixed port of end B, facing out along +X. -->",
        f'<Connector Key="PortB"><Transform><Position X="{num(d["portMountX"])}" Y="0" Z="0" /></Transform></Connector>',
        "<!-- Where the docking sleds lock into end A, facing out along -X. On the turntable one for each spoke. -->"]
    for place in d["sleds"]["places"]:
        spokes = [d["spokePhaseDeg"] + 360 * i / d["spokeCount"] for i in range(d["spokeCount"])] if place["radiusM"] == 0 else [None]
        blocks["Connectors"] += [sled_connector(d, place, angle) for angle in spokes]
    blocks["Moving"] = moving_xml(d)
    blocks["Cabins"] = [line for i in range(1, 2 * d["spokeCount"] + 1) for line in cabin_xml(f"Home2_Cabin{i}", f"Home2_Subpart_Cabin{i}")]
    blocks["HubLadder"] = hub_ladder_xml(d)
    blocks["Safety"] = [line for i in range(d["safetySlices"]) for line in safety_xml(f"Home2_SafetyLights{i:02d}", f"Home2_Subpart_SafetyLights{i:02d}")]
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


def sled_connector(d, place, hub_angle=None):
    """Where a sled locks into the end: turned to face out and round the axis (the game turns about X first, so the other way). SledPlace.ConnectorAt in src/Math/SledTrack.cs has the names."""
    angle = place["angleDeg"] if hub_angle is None else hub_angle
    turn, key = math.radians(angle), place["connector"] + ("" if hub_angle is None else str(round(angle)))
    return (f'<Connector Key="{key}"><Transform><Position X="{num(-d["spokeOuterX"])}" Y="{num(place["radiusM"] * math.cos(turn))}" '
            f'Z="{num(place["radiusM"] * math.sin(turn))}" /><Rotation X="{num(-turn, 9)}" Y="0" Z="3.141592654" /></Transform></Connector>')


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
    <PartConnectorRef Index="1" ConnectedLocalInstanceId="{PORT}" />
    <SubPartRef InstanceOf="Home2_Subpart_Sled" LocalInstanceId="2" Stage="0" />
{port_xml(d, PORT, 0.3, 1)}
  </RootPartRef>
</VehicleSaveData>
"""


def design_xml(d):
    subs = "\n".join(f'    <SubPartRef InstanceOf="Home2_Subpart_{s}" LocalInstanceId="{i}" Stage="0" />'
                     for i, s in enumerate(["Shell", "EndA", "EndB", "Spine", "Tubes", "EndLamps"] + [name for name, _, _ in moving(d)] + [name for name, _ in shown(d)]
                                       + ["HubLadder" for _ in hub_ladders(d)], 2))
    return f"""<?xml version="1.0" encoding="utf-8"?>
<VehicleSaveData Id="{d['designId']}" ActiveSequence="0">
  <RootPartRef InstanceOf="{d['partId']}" LocalInstanceId="1" Stage="0">
    <Transform>
      <Position X="0" Y="0" Z="0" />
      <Rotation X="0" Y="0" Z="0" />
      <Scale X="1" Y="1" Z="1" />
    </Transform>
    <PartConnectorRef Index="0" ConnectedLocalInstanceId="{PORT}" />
{subs}
{port_xml(d, PORT, d['portMountX'], 1)}
  </RootPartRef>
</VehicleSaveData>
"""


# ---- mesh -----------------------------------------------------------------------------------------------------------

MESHES = ("Home2_Shell", "Home2_Floor", "Home2_Farm", "Home2_EndA", "Home2_EndB", "Home2_Spine", "Home2_Tubes",
          "Home2_Turntable", *(f"Home2_Cabin{i}" for i in range(1, 9)), "Home2_Ladder", "Home2_HubLadder", "Home2_Head", "Home2_Strip", "Home2_Sled", "Home2_RoadLightLit", "Home2_TubeLightLit",
          "Home2_WeightEnd", "Home2_WeightWall", "Home2_LampEnd", "Home2_EndLamps", *(f"Home2_SafetyLights{i:02d}" for i in range(24)),
          "Home2_Shell_VM", "Home2_EndA_VM", "Home2_EndB_VM", "Home2_Spine_VM", "Home2_Tubes_VM")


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
    def longer(row, key="spacingM"):
        """A row along the axis reaches as much further as whole lights fit; the cross roads stay where they are."""
        more = math.floor(grow / row[key]) * row[key] if grow > 0 else -math.ceil(-grow / row[key]) * row[key]
        return dict(row, firstM=row["firstM"] - more, lastM=row["lastM"] + more) if "firstM" in row else row
    lights = dict(d["roadLights"], rows=[longer(row) for row in d["roadLights"]["rows"]])
    d = dict(d, lengthM=length, spokeOuterX=d["spokeOuterX"] + grow, spokeInnerX=d["spokeInnerX"] + grow, portMountX=d["portMountX"] + grow,
             elevators=dict(d["elevators"], innerX=d["elevators"]["innerX"] + grow),
             counterweights=dict(system, cover=cover, rods=rods), roadLights=lights, tubeLights=longer(d["tubeLights"]))
    d = settled(d)
    corner = math.hypot(d["floorRadiusM"] + d["shellThicknessM"], FLOOR_BOX_WIDTH / 2)
    return dict(d, boundingRadiusM=round(math.hypot(length / 2 + d["endBeams"]["reachM"], corner) + 0.5, 1))


def dims_text(d):
    """JSON with one line for each rod, each of the sleds' places and each group of rows of road lights."""
    rods, places, rows = d["counterweights"]["rods"], d["sleds"]["places"], d["roadLights"]["rows"]
    short = rods + places + rows + [d["tubeLights"]["sizeM"]]
    marks = iter("@%d" % i for i in range(len(short)))
    text = json.dumps(dict(d, counterweights=dict(d["counterweights"], rods=[next(marks) for _ in rods]),
                           sleds=dict(d["sleds"], places=[next(marks) for _ in places]),
                           roadLights=dict(d["roadLights"], rows=[next(marks) for _ in rows]),
                           tubeLights=dict(d["tubeLights"], sizeM=next(marks))), indent=2)
    for i, item in reversed(list(enumerate(short))):
        text = text.replace('"@%d"' % i, json.dumps(item))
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
    ends, walls = sum(rod["along"] == "radius" for rod in rods), sum(rod["along"] == "axis" for rod in rods)
    # Floor; at each end lip, spokes, a beam over each of them and the hub (at end A in two discs, with ramps); the spine and its cables; a roof and two ramps for each tube along the wall.
    expect(sum(map(len, sets.values())) == d["floorFacets"] + 2 * (d["lipFacets"] + 2 * d["spokeCount"] + 1) + 1 + d["spokeCount"] + 1 + ends + 3 * walls, "number of colliders")
    keys = [s["key"] for shapes in sets.values() for s in shapes]
    expect(len(set(keys)) == len(keys), "collider keys are unique")
    # From the written XML, not from the numbers above: the inner face's centre is the box centre moved by minus half its
    # local Y, turned about X as the game turns it (y cos - z sin, y sin + z cos).
    text = XML.read_text(encoding="utf-8")
    box = re.compile(r'<Box Key="(\w+?)_(\d+)"><LocationAsmb X="([^"]+)" Y="([^"]+)" Z="([^"]+)" /><Collider2Asmb X="([^"]+)"[^>]*/>'
                     r'<LengthX M="([^"]+)" /><LengthY M="([^"]+)" /><LengthZ M="([^"]+)" />')
    faces = {"Floor": (d["floorRadiusM"], d["floorFacets"], d["floorFacetPhaseDeg"]),
             **{"Lip" + end: (d["floorRadiusM"] - d["lipHeightM"], d["lipFacets"], 0.0) for end, _ in ENDS},
             **{"Spoke" + end: (spoke_from(d, end), d["spokeCount"], d["spokePhaseDeg"]) for end, _ in ENDS},
             **{"Beam" + end: (d["endBeams"]["radiusM"] - d["endBeams"]["sizeM"] / 2, d["spokeCount"], d["spokePhaseDeg"]) for end, _ in ENDS}}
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
    bounds = mesh_bounds(GLB)
    expect(set(bounds) == set(MESHES), f"meshes in {GLB.name}: {sorted(bounds)}")
    # The farmland ends where the roads do: at the apron of deck plates, the next 10 m after the last road light.
    last = max(row["lastM"] + row["spacingM"] / 2 for row in d["roadLights"]["rows"] if row["along"] == "axis")
    apron = 10 * math.ceil(last / 10)
    half, outer = d["lengthM"] / 2, d["floorRadiusM"] + d["shellThicknessM"]
    for name, (low, high) in bounds.items():
        # Along the axis to the centimetre; across it a polygon's corners may fall short of the round radius.
        span = {"Home2_Shell": (-half + 4, half - 4), "Home2_Floor": (-half, half), "Home2_Farm": (-apron, apron), "Home2_Shell_VM": (-half, half)}.get(name)
        if span is None:
            continue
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
