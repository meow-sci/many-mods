#!/usr/bin/env python3
"""Holds the rover parts to their contract.

docs/rovers/parts.md is the contract. This compares it with the four files that carry its numbers:

  art/dims.json                        sizes, pivots, connectors and hulls the models are built to
  assets/OutOfOptionsRovers.xml             the parts as the game loads them, with their physics numbers (OutOfOptions* elements)
  assets/Content/rover-parts.json the same physics numbers, written from the XML for the lab and the physics tests
  assets/Meshes/*.glb                  the meshes and hulls (names only: triangle counts and texture sizes are art's)

It checks that the same parts exist everywhere with the same names, sub-parts in the same order at the same pivots,
the same connectors in the same order, places, facings and flags, the same masses, and that every mesh, hull, material
and texture the XML names exists. Left-hand rocker-bogies are the right-hand ones mirrored (Y negated).

Usage: python3 mods/ooo-rovers/tools/check-parts.py [--root mods/ooo-rovers] [--write-json]
--write-json writes rover-parts.json from the XML first (the XML is the one source; the JSON only feeds the lab and the
physics tests until they read the XML).
Prints one line per part and ends with CHECK PASSED or CHECK FAILED; the exit code is the number of problems (at most 1).
Standard library only, so it runs in CI as it is.
"""

import argparse
import json
import math
import re
import struct
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

PREFIX = "OutOfOptions_Rover_"
EPS = 1e-4

FAMILY_SECTION = {
    "wheel": "Wheels",
    "core": "Cores",
    "battery": "Batteries",
    "motor": "Hub motors",
    "corner": "Corner suspensions (springs and dampers, steerable)",
    "rocker": "Rocker-bogies (no springs; a left and a right one on the same craft share a differential)",
    "chassis": "Chassis",
    "body": "Truck frames",
    "lamp": "Lamps",
    "mast": "Extras",
    "seat": "Seats",
}

# Connectors the XML adds to those the models are drawn with (parts.md, "Rules"): the same place and facing as the
# named connector, so that the part can go both on nodes and on surfaces.
EXTRA_CONNECTORS = {"wheel": ("Surface", "Hub"), "motor": ("Surface", "Inner"), "corner": ("Node", "Mount"),
                    "rocker": ("Node", "Mount"), "core": ("Node", "Mount"), "battery": ("Node", "Mount"),
                    "lamp": ("Node", "Mount"), "mast": ("Node", "Bottom"), "seat": ("Node", "Mount")}

# Connectors that sit on surfaces (Flags ToSurface); every other connector joins nodes.
SURFACE_CONNECTORS = {"wheel": {"Surface"}, "motor": {"Surface"}, "corner": {"Mount"}, "rocker": {"Mount"},
                      "core": {"Mount"}, "battery": {"Mount"}, "chassis": set(), "body": set(),
                      "lamp": {"Mount"}, "mast": {"Bottom"},
                      "seat": {"Mount"}}

JSON_SECTION = {"wheel": "wheels", "motor": "motors", "core": "cores", "battery": "batteries", "chassis": "chassis",
                "body": "chassis", "corner": "suspensions", "rocker": "suspensions"}

# Every field of rover-parts.json, per kind: a missing or an unknown one is a problem.
JSON_FIELDS = {
    "wheel": "radius width crownDrop mass spinInertia radialStiffness stopTravel stopStiffness grousers grouserHeight "
             "rockGrip rollingResistance centreY",
    "motor": "stallTorque peakPower noLoadSpeed efficiency brakeTorque copperLoss mass diameter length speedChange",
    "core": "mass battery draw size",
    "battery": "mass energy size",
    "chassis": "mass size",
    "body": "mass size",
    "corner": "kind mass hub pivot pivotAxis travelUp travelDown wheelRateMin wheelRateMax dampingBump dampingRebound "
              "steerMax steerRate hubConnector steerPivot steerAxis massMoving massCentreMoving tieOuter",
    "rocker": "kind size side pivot pivotAxis bogiePivot hubFront hubMiddle hubRear steerPivotFront steerPivotRear "
              "steerAxis rockerLimit bogieLimit steerMax steerRate massRocker massBogie massBase massCentreRocker "
              "massCentreBogie centreOfMassBehindPivot wheelbase",
}
JSON_FIELDS = {k: v.split() for k, v in JSON_FIELDS.items()}

# Inertia written to five decimals per kg: allowed relative difference.
REL_INERTIA = 1e-3

# How far a mass may lie outside the meshes' bounds (m).
BOUNDS_SLACK = 0.005

AXES = {"+X": (1, 0, 0), "-X": (-1, 0, 0), "+Y": (0, 1, 0), "-Y": (0, -1, 0), "+Z": (0, 0, 1), "-Z": (0, 0, -1)}


class Checker:
    def __init__(self):
        self.problems = []

    def fail(self, part, message):
        self.problems.append(f"{part}: {message}")

    def same(self, part, what, got, want, eps=EPS):
        if isinstance(want, (list, tuple)) and any(isinstance(w, str) for w in want):
            if list(got) != list(want):
                self.fail(part, f"{what} are {list(got)}, want {list(want)}")
        elif isinstance(want, (list, tuple)):
            if len(got) != len(want) or any(abs(float(g) - float(w)) > eps for g, w in zip(got, want)):
                self.fail(part, f"{what} is {fmt(got)}, want {fmt(want)}")
        elif isinstance(want, str) or isinstance(got, str):
            if got != want:
                self.fail(part, f"{what} is {got!r}, want {want!r}")
        elif got is None or abs(float(got) - float(want)) > eps * max(1.0, abs(float(want))):
            self.fail(part, f"{what} is {fmt(got)}, want {fmt(want)}")


def fmt(v):
    if isinstance(v, (list, tuple)):
        return "(" + ", ".join(fmt(x) for x in v) + ")"
    if isinstance(v, float):
        return f"{v:g}"
    return str(v)


# ---------------------------------------------------------------- parts.md

def sections(text):
    """Section title -> (prose, [table rows as dicts]), for '#' and '##' headings."""
    out = {}
    title, lines = None, []
    for line in text.splitlines() + ["# end"]:
        m = re.match(r"^#{1,2} (.+)$", line)
        if m:
            if title is not None:
                out[title] = lines
            title, lines = m.group(1).strip(), []
        else:
            lines.append(line)
    parsed = {}
    for title, lines in out.items():
        prose = [l for l in lines if not l.startswith("|")]
        tables, current = [], []
        for l in lines + [""]:
            if l.startswith("|"):
                current.append([c.strip() for c in l.strip().strip("|").split("|")])
            elif current:
                tables.append(current)
                current = []
        rows = []
        for t in tables:
            head = t[0]
            for r in t[2:]:
                rows.append(dict(zip(head, r)))
        parsed[title] = ("\n".join(prose), rows)
    return parsed


def num(cell):
    """The first number of a cell: '60 000 (then ...)' -> 60000, '0.262 (0.232 ...)' -> 0.262."""
    m = re.search(r"-?\d[\d ]*(?:\.\d+)?", cell)
    if not m:
        raise ValueError(f"no number in {cell!r}")
    return float(m.group(0).replace(" ", ""))


def nums(cell):
    return [float(x.replace(" ", "")) for x in re.findall(r"-?\d+(?:\.\d+)?(?: \d{3}(?!\.))*", cell)]


def names_in(cell):
    return re.findall(r"`([A-Za-z0-9]+)`", cell)


def page_parts(text):
    """Part name -> (family, row, prose of its section, mirrored)."""
    secs = sections(text)
    parts = {}
    for family, title in FAMILY_SECTION.items():
        if title not in secs:
            raise SystemExit(f"parts.md has no section '{title}'")
        prose, rows = secs[title]
        if family in ("corner", "rocker"):
            prose = secs["Suspensions"][0] + "\n" + prose  # what both kinds share is said above them
        for row in rows:
            if "Shown as" not in row:
                continue  # a table of derived numbers, not the catalogue
            for name in names_in(row["Name"]):
                parts[name] = (family, row, prose, name.endswith("Left"))
    return parts, secs


# ---------------------------------------------------------------- XML

def floats(el, keys="XYZ"):
    return [float(el.get(k, 0)) for k in keys]


def facing(rotation, v=(1.0, 0.0, 0.0)):
    """Connector facing: the connector's +X (or v) turned by XYZ radians (R = Rz Ry Rx, X applied first)."""
    x, y, z = rotation
    cx, sx, cy, sy, cz, sz = math.cos(x), math.sin(x), math.cos(y), math.sin(y), math.cos(z), math.sin(z)
    v = (v[0], cx * v[1] - sx * v[2], sx * v[1] + cx * v[2])
    v = (cy * v[0] + sy * v[2], v[1], -sy * v[0] + cy * v[2])
    v = (cz * v[0] - sz * v[1], sz * v[0] + cz * v[1], v[2])
    return [round(c, 3) + 0.0 for c in v]


def read_xml(path):
    root = ET.parse(path).getroot()
    parts, subparts, atlases, textures, materials = {}, {}, {}, {}, {}
    for el in root:
        if el.tag == "Part":
            parts[el.get("Id")] = el
        elif el.tag == "SubPart":
            subparts[el.get("Id")] = el
        elif el.tag == "MeshAtlas":
            atlases[el.get("Id")] = el
        elif el.tag == "Texture":
            textures[el.get("Id")] = el.get("Path")
        elif el.tag == "PbrMaterial":
            materials[el.get("Id")] = {m.tag: m.get("Ref") for m in el}
    return root, parts, subparts, atlases, textures, materials


# ---------------------------------------------------------------- GLB

def glb_bounds(path):
    """Mesh name -> (min, max) of its positions, from the accessors' min and max."""
    gltf = glb_json(path)
    out = {}
    for m in gltf.get("meshes", []):
        lo, hi = [math.inf] * 3, [-math.inf] * 3
        for prim in m.get("primitives", []):
            acc = gltf["accessors"][prim["attributes"]["POSITION"]]
            if "min" not in acc or "max" not in acc:
                continue
            lo = [min(a, b) for a, b in zip(lo, acc["min"])]
            hi = [max(a, b) for a, b in zip(hi, acc["max"])]
        out[m.get("name")] = (lo, hi)
    return out


def glb_json(path):
    data = path.read_bytes()
    magic, _version, _length = struct.unpack_from("<4sII", data, 0)
    if magic != b"glTF":
        raise ValueError(f"{path.name} is not a GLB")
    chunk_length, chunk_type = struct.unpack_from("<II", data, 12)
    if chunk_type != 0x4E4F534A:
        raise ValueError(f"{path.name}: first chunk is not JSON")
    return json.loads(data[20:20 + chunk_length])


def glb_meshes(path):
    data = path.read_bytes()
    magic, _version, _length = struct.unpack_from("<4sII", data, 0)
    if magic != b"glTF":
        raise ValueError(f"{path.name} is not a GLB")
    chunk_length, chunk_type = struct.unpack_from("<II", data, 12)
    if chunk_type != 0x4E4F534A:
        raise ValueError(f"{path.name}: first chunk is not JSON")
    gltf = json.loads(data[20:20 + chunk_length])
    return [m.get("name") for m in gltf.get("meshes", [])]



# ---------------------------------------------------------------- XML physics elements (docs/rovers/making-parts.md)

ELEMENT_SECTION = {"OutOfOptionsWheel": ("wheels", None), "OutOfOptionsMotor": ("motors", None), "OutOfOptionsCore": ("cores", None),
                   "OutOfOptionsBattery": ("batteries", None), "OutOfOptionsChassis": ("chassis", None),
                   "OutOfOptionsCorner": ("suspensions", "corner"), "OutOfOptionsRockerBogie": ("suspensions", "rockerBogie")}
JSON_ABOUT = ("Written by tools/check-parts.py --write-json from the OutOfOptions* elements of assets/OutOfOptionsRovers.xml, which are the "
              "one source; only the lab and the physics tests read this file. SI units, angles in radians, positions in part axes.")


def xml_number(text):
    v = float(text)
    return int(v) if v == int(v) and "." not in text and "e" not in text.lower() else v


def physics_from_xml(parts):
    """The rover-parts.json shape, from each part's OutOfOptions* element: attributes and X/Y/Z children, mass from the part."""
    out = {"schema": 1, "about": JSON_ABOUT, "wheels": {}, "motors": {}, "suspensions": {}, "cores": {}, "batteries": {},
           "chassis": {}}
    for pid, part in parts.items():
        comps = part.find("Components")
        for el in (comps if comps is not None else []):
            if el.tag not in ELEMENT_SECTION:
                continue
            section, kind = ELEMENT_SECTION[el.tag]
            entry = {"kind": kind} if kind else {}
            mass = sum(float(m.find("Mass").get("Kg")) for m in part.iter("CustomMass"))
            if kind != "rockerBogie":
                entry["mass"] = mass
            for k, v in el.attrib.items():
                key = k[0].lower() + k[1:]
                try:
                    entry[key] = xml_number(v)
                except ValueError:
                    entry[key] = v
            for child in el:
                entry[child.tag[0].lower() + child.tag[1:]] = [xml_number(child.get(a, "0")) for a in "XYZ"]
            out[section][pid] = entry
    return out


def write_json(path, physics):
    lines = ["{", f'  "schema": {physics["schema"]},', f'  "about": {json.dumps(physics["about"])},']
    sections_ = [s for s in physics if isinstance(physics[s], dict)]
    for si, s in enumerate(sections_):
        lines.append(f'  "{s}": {{')
        items = list(physics[s].items())
        for i, (pid, e) in enumerate(items):
            lines.append(f'    "{pid}": {json.dumps(e)}' + ("," if i < len(items) - 1 else ""))
        lines.append("  }" + ("," if si < len(sections_) - 1 else ""))
    lines.append("}")
    path.write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")


def normalised(physics):
    def n(v):
        if isinstance(v, bool) or isinstance(v, str):
            return v
        if isinstance(v, (int, float)):
            return round(float(v), 9)
        if isinstance(v, list):
            return [n(x) for x in v]
        if isinstance(v, dict):
            return {k: n(x) for k, x in v.items()}
        return v
    return {k: n(v) for k, v in physics.items() if k != "about"}


# ---------------------------------------------------------------- checks

def mirror(v, mirrored):
    return [v[0], -v[1], v[2]] if mirrored else list(v)


def check(root_dir, write=False):
    c = Checker()
    page_text = (root_dir / "docs/rovers/parts.md").read_text(encoding="utf-8")
    page, _ = page_parts(page_text)
    dims_all = json.loads((root_dir / "art/dims.json").read_text(encoding="utf-8"))
    dims = dims_all["parts"]
    sets = dims_all.get("sets", {})
    root, xparts, xsubs, atlases, textures, materials = read_xml(root_dir / "assets/OutOfOptionsRovers.xml")
    tag = ET.parse(root_dir.parent / "ooo-rovers-core/assets/OutOfOptionsEditor.xml").getroot().find("EditorTagDef[@Id='Rovers']")
    if tag is None or tag.get("FaceSnapTargetWhitelist") != "true":
        c.fail("EditorTagDef", "Rovers parts must permit surface attachment")
    physics = physics_from_xml(xparts)
    json_path = root_dir / "assets/Content/rover-parts.json"
    if write:
        write_json(json_path, physics)
    written = json.loads(json_path.read_text(encoding="utf-8"))
    if normalised(written) != normalised(physics):
        c.fail("rover-parts.json", "differs from the OutOfOptions* elements of the XML: run check-parts.py --write-json")
    meshes_dir = root_dir / "assets/Meshes"
    modular_meshes, modular_hulls = set(), set()

    # The same parts everywhere.
    want_ids = {PREFIX + n for n in page}
    for what, have in (("assets/OutOfOptionsRovers.xml", set(xparts)), ("art/dims.json", {PREFIX + n for n in dims})):
        for missing in sorted(want_ids - have):
            c.fail(missing, f"in parts.md, not in {what}")
        for extra in sorted(have - want_ids):
            c.fail(extra, f"in {what}, not in parts.md")
    json_ids = {k for s in set(JSON_SECTION.values()) for k in physics.get(s, {})}
    want_json = {PREFIX + n for n, (f, *_rest) in page.items() if f in JSON_SECTION}
    for missing in sorted(want_json - json_ids):
        c.fail(missing, "not in rover-parts.json")
    for extra in sorted(json_ids - want_json):
        c.fail(extra, "in rover-parts.json, not in parts.md")
    if physics.get("schema") != 1:
        c.fail("rover-parts.json", f"schema is {physics.get('schema')!r}, want 1")

    for name, (family, row, prose, mirrored) in page.items():
        pid = PREFIX + name
        before = len(c.problems)
        part = xparts.get(pid)
        d = dims.get(name)
        if part is None or d is None:
            continue
        if "mirrorOf" in d:
            d = dims[d["mirrorOf"]]
        j = physics.get(JSON_SECTION.get(family, ""), {}).get(pid)

        # Name shown in the editor, category.
        shown = row["Shown as"] + ((" (Left)" if mirrored else " (Right)") if family == "rocker" else "")
        c.same(pid, "DisplayName", part.get("DisplayName"), shown)
        tags = [t.get("Ref") for t in part.iter("EditorTag")]
        if "Rovers" not in tags:
            c.fail(pid, f"editor tags {tags}, want Rovers among them")

        # Sub-parts: order and names on the page, in dims.json and in the XML; pivots.
        xs = part.find("SubParts")
        visual = [s for s in xs if s.get("Ref", "").startswith(PREFIX + "Visual_")] if xs is not None else []
        if visual and not d.get("modular"):
            c.fail(pid, "cosmetic shared subparts are only supported by modular static assemblies")
        xsub = [(s.get("Key"), s.get("Ref"), floats(s.find("Transform/Position"))) for s in xs if s not in visual] if xs is not None else []
        dsub = d["subparts"]
        if family == "seat":                  # the door has no model: only the place kittens leave and board
            dsub = dsub + [{"name": "Door", "pivot": d["door"]}]
        c.same(pid, "sub-parts", [k for k, _, _ in xsub], [s["name"] for s in dsub])
        page_names = names_in(prose) + names_in(row.get("Notes", "")) + names_in(row.get("Inner", ""))
        order = [n for n in page_names if n in {s["name"] for s in dsub}]
        first = list(dict.fromkeys(order))
        c.same(pid, "sub-parts named on parts.md", first, [s["name"] for s in dsub])
        for (key, ref, pos), s in zip(xsub, dsub):
            c.same(pid, f"sub-part {key} Ref", ref, f"{pid}_{key}")
            c.same(pid, f"sub-part {key} pivot", pos, mirror(s["pivot"], mirrored))

        # Connectors: order, place, facing, flags.
        want_conn = [(k, v["at"], v["faces"]) for k, v in d["connectors"].items()]
        if family in EXTRA_CONNECTORS:
            extra, like = EXTRA_CONNECTORS[family]
            at, faces = d["connectors"][like]["at"], d["connectors"][like]["faces"]
            want_conn.append((extra, at, faces))
        xc = part.find("Connectors")
        got_conn = list(xc) if xc is not None else []
        c.same(pid, "connectors", [x.get("Key") for x in got_conn], [k for k, _, _ in want_conn])
        for x, (key, at, faces) in zip(got_conn, want_conn):
            t = x.find("Transform")
            c.same(pid, f"connector {key} position", floats(t.find("Position")), mirror(at, mirrored))
            rot = t.find("Rotation")
            got_face = facing(floats(rot)) if rot is not None else [1.0, 0.0, 0.0]
            c.same(pid, f"connector {key} facing", got_face, mirror(AXES[faces], mirrored), eps=1e-3)
            flags = (x.findtext("Flags") or "").split()
            surface = key in SURFACE_CONNECTORS[family]
            if surface != ("ToSurface" in flags):
                c.fail(pid, f"connector {key} flags {flags}, want {'ToSurface' if surface else 'none'}")
            spec = d["connectors"].get(key, {})
            if ("Edge" in flags) != (spec.get("flags") == "Edge"):
                c.fail(pid, f"connector {key} flags {flags}, dims.json says {spec.get('flags', 'none')}")
            if "Edge" in flags:            # the edge runs along the connector's Y: it has to lie level, or no panel fits
                c.same(pid, f"connector {key} edge height", facing(floats(rot), (0.0, 1.0, 0.0))[0], 0.0, eps=1e-3)
            if "scale" in spec:            # an edge's scale is its length: only edges of the same length join
                c.same(pid, f"connector {key} scale", floats(t.find("Scale")), [spec["scale"]] * 3)
            if f"`{key}`" not in prose + row.get("Notes", ""):
                c.fail(pid, f"connector {key} is not named on parts.md")

        # Mass.
        mass = sum(float(m.find("Mass").get("Kg")) for m in part.iter("CustomMass"))
        page_mass = sum(nums(row["Mass (rocker + bogie + base)"])) if family == "rocker" else num(row["Mass"])
        c.same(pid, "mass in the XML", mass, page_mass)

        # Meshes, picking meshes, hulls, materials, textures.
        atlas_id = PREFIX + "Modular" if d.get("modular") else pid
        atlas = atlases.get(f"{atlas_id}_Atlas")
        col_atlas = atlases.get(f"{atlas_id}_CollisionAtlas")
        glb, col_glb = meshes_dir / f"{atlas_id}.glb", meshes_dir / f"{atlas_id}_Collision.glb"
        if atlas is None or col_atlas is None:
            c.fail(pid, "MeshAtlas or CollisionAtlas missing")
        else:
            c.same(pid, "mesh file", atlas.get("Path"), f"Meshes/{atlas_id}.glb")
            c.same(pid, "hull file", col_atlas.get("Path"), f"Meshes/{atlas_id}_Collision.glb")
        have_meshes = set(glb_meshes(glb)) if glb.exists() else None
        have_hulls = set(glb_meshes(col_glb)) if col_glb.exists() else None
        if have_meshes is None:
            c.fail(pid, f"{glb.relative_to(root_dir).as_posix()} missing")
        if have_hulls is None:
            c.fail(pid, f"{col_glb.relative_to(root_dir).as_posix()} missing")
        named_meshes, named_hulls = set(), set()
        want_material = f"{PREFIX}{d['set']}"
        for key, ref, _ in xsub:
            sp = xsubs.get(ref)
            if sp is None:
                c.fail(pid, f"SubPart {ref} missing")
                continue
            if family == "seat" and key == "Door":
                door = sp.find("Components/EVADoor")
                if door is None or door.get("SeatId") != "CrewSeat" or list(sp.iter("PartModel")):
                    c.fail(pid, "sub-part Door: want only an EVADoor for CrewSeat")
                continue
            models = list(sp.iter("PartModel"))
            if len(models) != 1:
                c.fail(pid, f"sub-part {key} has {len(models)} models, want 1 (the icon keeps only the last)")
            for m in models:
                c.same(pid, f"sub-part {key} mesh", m.find("Mesh").get("Ref"), f"{pid}_{key}")
                c.same(pid, f"sub-part {key} material", m.find("Material").get("Ref"), want_material)
                named_meshes.add(m.find("Mesh").get("Ref"))
            view = sp.find("Components/MeshView/Mesh")
            c.same(pid, f"sub-part {key} picking mesh", view.get("Ref") if view is not None else None, f"{pid}_{key}_VM")
            if view is not None:
                named_meshes.add(view.get("Ref"))
            hulls = [h.find("Mesh").get("Ref") for h in sp.iter("ConvexHull")]
            want_n = sum(1 for h in d.get("hulls", []) if h["on"] == key)
            c.same(pid, f"sub-part {key} hulls", len(hulls), want_n)
            named_hulls.update(hulls)
        for ref in visual:
            template = xsubs.get(ref.get("Ref"))
            components = template.find("Components") if template is not None else None
            if components is None or len(components) != 1 or components[0].tag != "PartModel":
                c.fail(pid, f"{ref.get('Key')}: shared detail must be render-only")
                continue
            model = components[0]
            mesh = model.find("Mesh").get("Ref")
            material = model.find("Material").get("Ref")
            expected = ref.get("Ref")
            if expected in {PREFIX + "Visual_CoreLidTinyMarked", PREFIX + "Visual_CoreLidMediumMarked"}:
                # Both etched variants use the unmarked lid's geometry and its tangent-space normal.
                c.same(pid, f"detail {ref.get('Key')} finish", material, expected.replace("Visual_", ""))
                c.same(pid, f"detail {ref.get('Key')} normal", materials.get(material, {}).get("Normal"),
                       PREFIX + "CoreLid_Normal")
                expected = PREFIX + "Visual_CoreLid"
            c.same(pid, f"detail {ref.get('Key')} mesh", mesh, expected)
            if material not in materials:
                c.fail(pid, f"detail {ref.get('Key')} material {material} missing")
            scale = ref.find("Transform/Scale")
            if scale is not None and not all(math.isfinite(v) and v > 0 for v in floats(scale)):
                c.fail(pid, f"detail {ref.get('Key')} has invalid scale")
            named_meshes.add(mesh)
        if d.get("modular"):
            modular_meshes.update(named_meshes)
            modular_hulls.update(named_hulls)
        if have_meshes is not None:
            for m in sorted(named_meshes - have_meshes):
                c.fail(pid, f"mesh {m} is not in {glb.name}")
            for m in sorted(have_meshes - named_meshes) if not d.get("modular") else ():
                c.fail(pid, f"{glb.name} holds {m}, which no sub-part uses")
        if have_hulls is not None:
            for m in sorted(named_hulls - have_hulls):
                c.fail(pid, f"hull {m} is not in {col_glb.name}")
            for m in sorted(have_hulls - named_hulls) if not d.get("modular") else ():
                c.fail(pid, f"{col_glb.name} holds {m}, which no sub-part uses")
        if want_material not in materials:
            c.fail(pid, f"material {want_material} missing")
        kinds = ["Diffuse", "Normal", "ORM"]
        if sets.get(d["set"], {}).get("emissive"):
            kinds.append("Emissive")
        if want_material in materials:
            for kind in kinds:
                tag = "AoRoughMetal" if kind == "ORM" else kind
                if materials[want_material].get(tag) != f"{want_material}_{kind}":
                    c.fail(pid, f"material {want_material} does not name {want_material}_{kind} as {tag}")
        for kind in kinds:
            tex = f"{want_material}_{kind}"
            path = textures.get(tex)
            if path is None:
                c.fail(pid, f"texture {tex} missing from the XML")
            elif not (root_dir / "assets" / path).exists():
                c.fail(pid, f"texture file assets/{path} missing")

        # rover-parts.json fields: none missing, none unknown.
        complete = True
        if family in JSON_SECTION and j is not None:
            kind = family
            missing = [k for k in JSON_FIELDS[kind] if k not in j]
            unknown = [k for k in j if k not in JSON_FIELDS[kind]]
            if missing:
                c.fail(pid, f"rover-parts.json lacks {', '.join(missing)}")
                complete = False
            if unknown:
                c.fail(pid, f"rover-parts.json has unknown fields {', '.join(unknown)}")

        # Family numbers and masses: page against dims.json, the XML and rover-parts.json.
        if complete:
            try:
                check_family(c, pid, family, row, d, j, part, mirrored, page_text)
                check_masses(c, pid, name, family, row, d, j, part, mirrored, page_text, xparts,
                             part_bounds(xsub, name, glb) if glb.exists() else None)
            except (KeyError, IndexError, ValueError, TypeError, AttributeError) as e:
                c.fail(pid, f"cannot check its numbers: {type(e).__name__} {e}")

        print(("ok      " if len(c.problems) == before else "PROBLEM ") + pid)
    if modular_meshes:
        for suffix, references in (("", modular_meshes), ("_Collision", modular_hulls)):
            path = meshes_dir / f"{PREFIX}Modular{suffix}.glb"
            if path.exists():
                c.same("modular atlas", path.name, sorted(glb_meshes(path)), sorted(references))
    return c


def component(part, tag, key):
    for el in part.iter(tag):
        if el.get("Key") == key:
            return el
    return None


def check_family(c, pid, family, row, d, j, part, mirrored, page_text):
    if j is None and family in JSON_SECTION:
        return
    if family == "wheel":
        dia, width, centre = num(row["Diameter"]), num(row["Width"]), num(row["Centre Y"])
        count, height = nums(row["Grousers (number x height)"])[:2]
        c.same(pid, "dims diameter", d["diameter"], dia)
        c.same(pid, "dims width", d["width"], width)
        c.same(pid, "dims centreY", d["centreY"], centre)
        c.same(pid, "dims grousers", d["grousers"], [count, height])
        c.same(pid, "Wheel pivot Y", d["subparts"][0]["pivot"][1], centre)
        c.same(pid, "json radius", j["radius"], dia / 2)
        c.same(pid, "json width", j["width"], width)
        c.same(pid, "json centreY", j["centreY"], centre)
        c.same(pid, "json mass", j["mass"], num(row["Mass"]))
        stiff = nums(row["Radial stiffness (N/m)"])
        c.same(pid, "json radialStiffness", j["radialStiffness"], stiff[0])
        if len(stiff) >= 3:
            c.same(pid, "json stopStiffness", j["stopStiffness"], stiff[1])
            c.same(pid, "json stopTravel", j["stopTravel"], stiff[2])
        else:
            c.same(pid, "json stopTravel", j["stopTravel"], 0)
        c.same(pid, "json grousers", j["grousers"], count)
        c.same(pid, "json grouserHeight", j["grouserHeight"], height)
        c.same(pid, "json rockGrip", j["rockGrip"], num(row["Rock grip"]))
        c.same(pid, "json spinInertia (0.7 m R²)", j["spinInertia"], 0.7 * j["mass"] * j["radius"] ** 2, eps=1e-3)
        derived = derived_wheel_row(page_text, pid[len(PREFIX):])
        if derived is None:
            c.fail(pid, "no row in parts.md's derived wheel numbers")
        else:
            c.same(pid, "json spinInertia", j["spinInertia"], num(derived["Spin inertia (kg m²)"]))
            c.same(pid, "json crownDrop", j["crownDrop"], num(derived["Crown drop"]))
            c.same(pid, "json rollingResistance", j["rollingResistance"], num(derived["Rolling resistance"]))
    elif family == "motor":
        for key, col in (("diameter", "Diameter"), ("length", "Length"), ("mass", "Mass"),
                         ("stallTorque", "Stall torque (Nm)"), ("peakPower", "Peak power (W)"),
                         ("noLoadSpeed", "No-load speed (rad/s)"), ("efficiency", "Efficiency"),
                         ("brakeTorque", "Brake (Nm)"), ("copperLoss", "Loss (W/Nm2)")):
            c.same(pid, f"json {key}", j[key], num(row[col]))
        c.same(pid, "dims diameter", d["diameter"], num(row["Diameter"]))
        c.same(pid, "dims length", d["length"], num(row["Length"]))
        c.same(pid, "Outer connector Y", d["connectors"]["Outer"]["at"][1], num(row["Length"]))
        drive = component(part, "PowerConsumer", "Drive")
        c.same(pid, "Drive Consumed W", float(drive.find("Consumed").get("W")) if drive is not None else None,
               num(row["Peak power (W)"]))
    elif family in ("core", "battery"):
        size = nums(row["Size X x Y x Z"])[:3]
        c.same(pid, "dims size", d["size"], size)
        c.same(pid, "json size", j["size"], size)
        c.same(pid, "json mass", j["mass"], num(row["Mass"]))
        c.same(pid, "Top connector X", d["connectors"]["Top"]["at"][0], size[0])
        if family == "core":
            joules, watts = num(row["Battery"]) * 1e6, num(row["Draw"])
            c.same(pid, "json battery", j["battery"], joules)
            c.same(pid, "json draw", j["draw"], watts)
            battery, draw = component(part, "Battery", "KeepAwake"), component(part, "PowerConsumer", "Housekeeping")
            if component(part, "Control", None) is None and not list(part.iter("Control")):
                c.fail(pid, "no Control")
        else:
            joules = num(row["Energy"]) * 1e6
            c.same(pid, "json energy", j["energy"], joules)
            battery, draw = component(part, "Battery", "Cells"), None
        c.same(pid, "Battery J", float(battery.find("MaximumCapacity").get("J")) if battery is not None else None, joules)
        if family == "core":
            c.same(pid, "Housekeeping W", float(draw.find("Consumed").get("W")) if draw is not None else None, watts)
    elif family == "chassis":
        size = nums(row["Size X x Y x Z"])[:3]
        c.same(pid, "dims size", d["size"], size)
        c.same(pid, "json size", j["size"], size)
        c.same(pid, "json mass", j["mass"], num(row["Mass"]))
        c.same(pid, "Top connector X", d["connectors"]["Top"]["at"][0], size[0] / 2)
        c.same(pid, "Front connector Z", d["connectors"]["Front"]["at"][2], size[2] / 2)
        if part.get("FaceSnapMode") != "PhysicsCollider":
            c.fail(pid, f"FaceSnapMode {part.get('FaceSnapMode')!r}, want PhysicsCollider")
        if "FaceSnapTarget" not in [t.get("Ref") for t in part.iter("EditorTag")]:
            c.fail(pid, "not a FaceSnapTarget")
    elif family == "body":
        size = nums(row["Size X x Y x Z"])[:3]
        c.same(pid, "dims size", d["size"], size)
        c.same(pid, "json size", j["size"], size)
        c.same(pid, "json mass", j["mass"], num(row["Mass"]))
        c.same(pid, "Bottom connector faces", d["connectors"]["Bottom"]["faces"], "-X")
        if part.get("FaceSnapMode") != "PhysicsCollider":
            c.fail(pid, f"FaceSnapMode {part.get('FaceSnapMode')!r}, want PhysicsCollider")
        if "FaceSnapTarget" not in [t.get("Ref") for t in part.iter("EditorTag")]:
            c.fail(pid, "not a FaceSnapTarget")
        for end, sign in (("Front", 1), ("Rear", -1)):
            whole = d["connectors"][f"{end}Edge"]
            c.same(pid, f"{end}Edge length", whole["scale"], num(row["Lip"]))
            for side, y in (("Left", -0.25), ("Right", 0.25)):
                half = d["connectors"][f"{end}Edge{side}"]
                c.same(pid, f"{end}Edge{side}", half["at"] + [half["scale"]], [whole["at"][0], y, whole["at"][2], 0.5])
            c.same(pid, f"{end}Edge at the frame's end", whole["at"][2], sign * size[2] / 2)
        for side in ("Left", "Right"):
            whole = d["connectors"][f"{side}Edge"]
            long, (x, y, _) = num(row["Side lip"]), whole["at"]
            c.same(pid, f"{side}Edge", whole["at"] + [whole["scale"]], [x, y, 0, long])
            parts = [("Front", long / 4, long / 2), ("Rear", -long / 4, long / 2)]
            parts += [(str(i + 1), long * (3 - 2 * i) / 8, long / 4) for i in range(4)]
            for name, z, scale in parts:
                edge = d["connectors"][f"{side}Edge{name}"]
                c.same(pid, f"{side}Edge{name}", edge["at"] + [edge["scale"]], [x, y, z, scale])
    elif family == "lamp":
        draw = component(part, "PowerConsumer", "LED")
        c.same(pid, "LED Consumed W", float(draw.find("Consumed").get("W")) if draw is not None else None, num(row["Power (W)"]))
        if draw is None or draw.get("LightSwitch") != "true":
            c.fail(pid, "its power must follow the light switch")
        if component(part, "KeyframeAnimationModule", "Aim") is None:
            c.fail(pid, "no Aim")
    elif family == "seat":
        comps = part.find("Components")
        tags = [el.tag for el in comps] if comps is not None else []
        for tag in ("OutOfOptionsSeat", "IVASeat", "Habitat", "Control"):
            if tag not in tags:
                c.fail(pid, f"no {tag}")
        seat = component(part, "IVASeat", "CrewSeat")
        if seat is None:
            c.fail(pid, "no IVASeat CrewSeat")
        else:
            c.same(pid, "seat position (Wing Walker's)", floats(seat.find("Position")), [0.01404, 0.00495, -0.44326])
    elif family == "mast":
        c.same(pid, "dims height", d["height"], num(row["Size"]))
    elif family == "corner":
        hub, pivot = nums(row["Hub at rest (X, Y)"]), nums(row["Pivot (X, Y)"])
        up, down = nums(row["Travel up / down"])
        rate = nums(row["Wheel rate range (N/m)"])
        bump, rebound = nums(row["Damping ratio bump / rebound"])
        steer, steer_rate = nums(row["Steering"])[:2]
        c.same(pid, "dims hub", d["hub"][:2], hub)
        c.same(pid, "dims pivot", d["pivot"][:2], pivot)
        c.same(pid, "dims travel", d["travel"], [up, down])
        c.same(pid, "dims steering", d["steerDeg"], steer)
        c.same(pid, "Hub connector", d["connectors"]["Hub"]["at"][:2], hub)
        c.same(pid, "json kind", j["kind"], "corner")
        c.same(pid, "json hub", j["hub"], hub + [0])
        c.same(pid, "json pivot", j["pivot"], pivot + [0])
        c.same(pid, "json pivotAxis", j["pivotAxis"], [0, 0, 1])
        c.same(pid, "json travelUp", j["travelUp"], up)
        c.same(pid, "json travelDown", j["travelDown"], down)
        c.same(pid, "json wheelRateMin", j["wheelRateMin"], rate[0])
        c.same(pid, "json wheelRateMax", j["wheelRateMax"], rate[1])
        c.same(pid, "json dampingBump", j["dampingBump"], bump)
        c.same(pid, "json dampingRebound", j["dampingRebound"], rebound)
        c.same(pid, "json steerMax", j["steerMax"], math.radians(steer))
        c.same(pid, "json steerRate", j["steerRate"], math.radians(steer_rate))
        c.same(pid, "json mass", j["mass"], num(row["Mass"]))
        c.same(pid, "json hubConnector", j["hubConnector"], "Hub")
        c.same(pid, "json steerPivot (the Upright pivot)", j["steerPivot"],
               [s["pivot"] for s in d["subparts"] if s["name"] == "Upright"][0])
        c.same(pid, "json steerAxis", j["steerAxis"], [1, 0, 0])
    elif family == "rocker":
        py = num(row["Pivot Y"])
        front, bogie = nums(row["Front (X, Z)"]), nums(row["Bogie pivot (X, Z)"])
        middle, rear = nums(row["Middle (X, Z)"]), nums(row["Rear (X, Z)"])
        hub_y, middle_y = nums(row["Hub face Y"])
        lim_rocker, lim_bogie = nums(row["Limits rocker / bogie"])
        m_rocker, m_bogie, m_base = nums(row["Mass (rocker + bogie + base)"])
        for key, want in (("pivotY", py), ("hubY", hub_y), ("middleHubY", middle_y), ("front", front),
                          ("bogie", bogie), ("middle", middle), ("rear", rear), ("limitsDeg", [lim_rocker, lim_bogie])):
            c.same(pid, f"dims {key}", d[key], want)
        sub = {s["name"]: s["pivot"] for s in d["subparts"]}
        c.same(pid, "Rocker pivot Y", sub["Rocker"][1], py)
        c.same(pid, "Bogie pivot (X, Z)", [sub["Bogie"][0], sub["Bogie"][2]], bogie)
        c.same(pid, "SteerFront Z", sub["SteerFront"][2], front[1])
        c.same(pid, "SteerRear Z", sub["SteerRear"][2], rear[1])
        hubs = {"HubFront": [front[0], hub_y, front[1]], "HubMiddle": [middle[0], middle_y, middle[1]],
                "HubRear": [rear[0], hub_y, rear[1]]}
        for key, want in hubs.items():
            c.same(pid, f"{key} connector", d["connectors"][key]["at"], want)
        c.same(pid, "json kind", j["kind"], "rockerBogie")
        c.same(pid, "json side", j["side"], "left" if mirrored else "right")
        c.same(pid, "json pivot", j["pivot"], mirror([0, py, 0], mirrored))
        c.same(pid, "json pivotAxis", j["pivotAxis"], [0, 1, 0])
        c.same(pid, "json bogiePivot", j["bogiePivot"], mirror(sub["Bogie"], mirrored))
        for key, want in hubs.items():
            c.same(pid, f"json {key[0].lower() + key[1:]}", j[key[0].lower() + key[1:]], mirror(want, mirrored))
        c.same(pid, "json steerPivotFront", j["steerPivotFront"], mirror(sub["SteerFront"], mirrored))
        c.same(pid, "json steerPivotRear", j["steerPivotRear"], mirror(sub["SteerRear"], mirrored))
        prose = sections(page_text)[FAMILY_SECTION["rocker"]][0]
        steer = re.search(r"up to (\d+(?:\.\d+)?) degrees in", prose)
        rate = re.search(r"(\d+(?:\.\d+)?) degrees/s", prose)
        size = j["size"]
        com = re.search(r"([\d.]+) m for M, ([\d.]+) m for S", prose)
        if not (steer and rate and com):
            c.fail(pid, "parts.md no longer says the rocker-bogies' steering angle, rate or best centre of mass")
        else:
            c.same(pid, "json steerMax", j["steerMax"], math.radians(float(steer.group(1))))
            c.same(pid, "json steerRate", j["steerRate"], math.radians(float(rate.group(1))))
            c.same(pid, "json centreOfMassBehindPivot", j["centreOfMassBehindPivot"],
                   float(com.group(1) if size == "M" else com.group(2)))
        c.same(pid, "json steerAxis", j["steerAxis"], [1, 0, 0])
        c.same(pid, "json rockerLimit", j["rockerLimit"], math.radians(lim_rocker))
        c.same(pid, "json bogieLimit", j["bogieLimit"], math.radians(lim_bogie))
        c.same(pid, "json massRocker", j["massRocker"], m_rocker)
        c.same(pid, "json massBogie", j["massBogie"], m_bogie)
        c.same(pid, "json massBase", j["massBase"], m_base)
        c.same(pid, "json wheelbase", j["wheelbase"], front[1] - rear[1], eps=0.01)
        c.same(pid, "json size", j["size"], "S" if "BogieS" in pid else "M")


def part_bounds(xsub, name, glb):
    """(min, max) over every sub-part's mesh placed at its pivot, or None."""
    meshes = glb_bounds(glb)
    lo, hi = [math.inf] * 3, [-math.inf] * 3
    for key, _ref, pivot in xsub:
        b = meshes.get(f"{PREFIX}{name}_{key}")
        if b is None or math.inf in b[0]:
            continue
        lo = [min(a, p + v) for a, p, v in zip(lo, pivot, b[0])]
        hi = [max(a, p + v) for a, p, v in zip(hi, pivot, b[1])]
    return None if math.inf in lo else (lo, hi)


def xml_masses(part):
    """[(kg, location, (Ixx, Iyy, Izz) per kg)] in the XML's order."""
    out = []
    for m in part.iter("CustomMass"):
        i = m.find("MassSpecificInertia")
        out.append((float(m.find("Mass").get("Kg")), floats(m.find("LocationAsmb")),
                    [float(i.get(k, 0)) for k in ("Ixx", "Iyy", "Izz")] if i is not None else [0, 0, 0]))
    return out


def corner_centres(d, kg):
    """Fixed and moving mass centres by parts.md's rule ("Corner suspensions"), from dims.json's joint points."""
    q, hub = d["points"], d["hub"]

    def at(a, b, s=0.5):
        return [a[i] + (b[i] - a[i]) * s for i in range(3)]

    upper = at(q["upperHinge"], q["upperBall"])
    lower = at(q["lowerHinge"], q["lowerBall"])
    upright = [(q["upperBall"][i] + q["lowerBall"][i] + hub[i]) / 3 for i in range(3)]
    moving = [(kg["UpperArm"] / 2, upper), (kg["LowerArm"] / 2, lower), (kg["Upright"], upright),
              (kg["SpringLower"], at(q["springBottom"], q["springTop"], 0.25))]
    fixed = [(kg["Base"], at(d["base"]["min"], d["base"]["max"])), (kg["UpperArm"] / 2, upper),
             (kg["LowerArm"] / 2, lower), (kg["SpringUpper"], at(q["springTop"], q["springBottom"], 0.25)),
             (kg["Coil"], at(q["springTop"], q["springBottom"])), (kg["TieRod"], at(q["tieInner"], q["tieOuter"]))]

    def centre(group):
        total = sum(m for m, _ in group)
        return [sum(m * x[i] for m, x in group) / total for i in range(3)]

    return centre(fixed), centre(moving)


def corner_pieces_row(page_text, name):
    for _title, (_prose, rows) in sections(page_text).items():
        for row in rows:
            if "Moving" in row and "Upright" in row and names_in(row["Name"]) == [name]:
                return row
    return None


def check_masses(c, pid, name, family, row, d, j, part, mirrored, page_text, xparts, bounds):
    masses = xml_masses(part)
    for n, (kg, loc, inertia) in enumerate(masses):
        if kg <= 0 or any(v <= 0 for v in inertia):
            c.fail(pid, f"mass {n}: {kg} kg with inertia {fmt(inertia)}; both must be above zero")
        if bounds is not None:
            lo, hi = bounds
            if any(v < a - BOUNDS_SLACK or v > b + BOUNDS_SLACK for v, a, b in zip(loc, lo, hi)):
                c.fail(pid, f"mass {n} at {fmt(loc)} lies outside the part, {fmt(lo)} to {fmt(hi)}")
    kgs = [m[0] for m in masses]
    if family == "wheel":
        c.same(pid, "masses", len(masses), 1)
        c.same(pid, "wheel mass place", masses[0][1], [0, j["centreY"], 0])
        spin = masses[0][2][1] * masses[0][0]
        if abs(spin - j["spinInertia"]) > REL_INERTIA * abs(j["spinInertia"]):
            c.fail(pid, f"wheel Iyy x mass (spin inertia) is {spin:g}, want {j['spinInertia']:g} (within 0.1 %)")
    elif family == "motor":
        c.same(pid, "masses", len(masses), 1)
        c.same(pid, "motor mass place", masses[0][1], [0, j["length"] / 2, 0])
    elif family == "rocker":
        base, rocker, bogie = nums(row["Mass (rocker + bogie + base)"])[2], *nums(row["Mass (rocker + bogie + base)"])[:2]
        c.same(pid, "masses (base, rocker, bogie)", kgs, [base, rocker, bogie])
        if len(masses) == 3:
            c.same(pid, "rocker mass place", masses[1][1], j["massCentreRocker"])
            c.same(pid, "bogie mass place", masses[2][1], j["massCentreBogie"])
        partner = xparts.get(pid.replace("Left", "Right") if mirrored else pid.replace("Right", "Left"))
        if partner is not None:
            other = xml_masses(partner)
            if len(other) != len(masses) or any(
                    abs(a[0] - b[0]) > EPS or any(abs(x - y) > EPS for x, y in zip(a[1], mirror(b[1], True)))
                    or any(abs(x - y) > EPS for x, y in zip(a[2], b[2])) for a, b in zip(masses, other)):
                c.fail(pid, "masses are not the other hand's mirrored")
    elif family == "corner":
        pieces = corner_pieces_row(page_text, name)
        if pieces is None:
            c.fail(pid, "no row in parts.md's corner pieces table")
            return
        kg = {k: num(v) for k, v in pieces.items() if k != "Name"}
        moving = (kg["UpperArm"] + kg["LowerArm"]) / 2 + kg["Upright"] + kg["SpringLower"]
        total = sum(v for k, v in kg.items() if k != "Moving")
        c.same(pid, "pieces add up to the mass", total, num(row["Mass"]))
        c.same(pid, "Moving column (arms half, upright and lower damper whole)", kg["Moving"], moving)
        c.same(pid, "masses (fixed, moving)", kgs, [total - moving, moving])
        c.same(pid, "json massMoving", j["massMoving"], moving)
        fixed_c, moving_c = corner_centres(d, kg)
        c.same(pid, "json massCentreMoving (parts.md rule)", j["massCentreMoving"], moving_c)
        if len(masses) == 2:
            c.same(pid, "fixed mass place (parts.md rule)", masses[0][1], fixed_c)
            c.same(pid, "moving mass place", masses[1][1], j["massCentreMoving"])
    else:
        c.same(pid, "masses", len(masses), 1)


def derived_wheel_row(page_text, name):
    for _title, (_prose, rows) in sections(page_text).items():
        for row in rows:
            if "Spin inertia (kg m²)" in row and names_in(row["Name"]) == [name]:
                return row
    return None


def main():
    here = Path(__file__).resolve().parent.parent
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", type=Path, default=here, help="the mod's folder (default: mods/ooo-rovers)")
    ap.add_argument("--write-json", action="store_true", help="write rover-parts.json from the XML first")
    args = ap.parse_args()
    c = check(args.root.resolve(), args.write_json)
    for p in c.problems:
        print("  " + p)
    if c.problems:
        print(f"CHECK FAILED {len(c.problems)} problems")
        return 1
    print("CHECK PASSED")
    return 0


if __name__ == "__main__":
    sys.exit(main())
