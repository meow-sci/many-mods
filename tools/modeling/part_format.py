"""Standard-library helpers for the Blender/KSA part authoring pipeline."""

import json
import math
from pathlib import Path
import re
import struct
import xml.etree.ElementTree as ET


def require(condition, message):
    if not condition:
        raise ValueError(message)


def identifier(value, label):
    require(isinstance(value, str) and re.fullmatch(r"[A-Za-z_][A-Za-z0-9_.-]*", value),
            f"{label}: invalid ID {value!r}")
    return value


def relative_path(value, label):
    require(isinstance(value, str) and value and "\\" not in value and ":" not in value,
            f"{label}: expected a relative path using '/'")
    path = Path(value)
    require(not path.anchor and ".." not in path.parts and path.parts,
            f"{label}: expected a relative path within its directory")
    return path


def source_assets(path):
    """Expand optional explicit native XML fragments and keep the author's metadata."""
    source_paths = {path.resolve()}
    parser = ET.XMLParser(target=ET.TreeBuilder(insert_comments=True))
    root = ET.parse(path, parser=parser).getroot()
    require(root.tag == "Assets", f"{path}: expected <Assets>")
    for index, node in reversed(list(enumerate(root))):
        if node.tag != "Include":
            continue
        fragment_path = (path.parent / relative_path(node.get("Path"), "Include Path")).resolve()
        source_paths.add(fragment_path)
        fragment = ET.parse(fragment_path).getroot()
        require(fragment.tag == "Assets" and not fragment.attrib and not fragment.findall("Include"),
                f"{fragment_path}: expected native <Assets> fragment")
        require(all(not {"Model", "Preview", "Assembly"}.intersection(item.attrib) for item in fragment),
                f"{fragment_path}: included fragments must use native KSA XML")
        root.remove(node)
        for child in reversed(list(fragment)):
            root.insert(index, child)
    return root, source_paths


def validate_output_paths(output, names, source_paths):
    """Reject output aliases and protect every editable input before writing any asset."""
    output = output.resolve()
    targets = set()
    for name in names:
        target = (output / relative_path(name, "Generated asset")).resolve()
        require(target.is_relative_to(output), f"Generated asset escapes output directory: {name}")
        require(target not in source_paths, f"Generated asset would overwrite editable source: {target}")
        require(target not in targets, f"Generated assets resolve to the same path: {target}")
        targets.add(target)


def numbers(values):
    require(all(math.isfinite(v) for v in values), f"Non-finite transform: {values}")
    return {key: format(0 if abs(v) < 1e-9 else v, ".8g") for key, v in zip("XYZ", values)}


def placement(key, template, transform):
    position, rotation, scale = transform
    node = ET.Element("SubPart", Key=key, Ref=template)
    dest = ET.SubElement(node, "Transform")
    ET.SubElement(dest, "Position", numbers(position))
    if any(abs(v) >= 1e-7 for v in rotation):
        ET.SubElement(dest, "Rotation", numbers(rotation))
    if any(abs(v - 1) >= 1e-7 for v in scale):
        ET.SubElement(dest, "Scale", numbers(scale))
    return node


def structure(node):
    """Canonical component for checking reused keys independently of XML formatting."""
    return (node.tag, tuple(sorted(node.attrib.items())), (node.text or "").strip(),
            tuple(sorted((structure(child) for child in node if isinstance(child.tag, str)))))


def validate_ids(root):
    ids = set()
    typed_ids = set()
    models = {}
    for asset in root:
        if not isinstance(asset.tag, str):
            continue
        if asset.get("Id") is not None:
            name = identifier(asset.get("Id"), asset.tag)
            # KSA resolves IDs through typed asset references. A Part and a
            # PbrMaterial can legitimately have the same name.
            typed = (asset.tag, name)
            require(typed not in typed_ids, f"Duplicate {asset.tag} asset ID {name}")
            typed_ids.add(typed)
            ids.add(name)
        for component in asset.findall("Components/PartModel"):
            name = identifier(component.get("Key"), "PartModel Key")
            signature = structure(component)
            require(name not in models or models[name] == signature,
                    f"PartModel Key {name} has conflicting definitions (KSA caches models by key)")
            models[name] = signature
    return ids


class Glb:
    """An uncompressed, deterministic GLB with one primitive per named mesh."""

    def __init__(self):
        self.doc = {
            "asset": {"version": "2.0", "generator": "many-mods part modeling"},
            "scene": 0, "scenes": [{"nodes": []}], "nodes": [],
            "accessors": [], "bufferViews": [], "buffers": [],
        }
        self.payload = bytearray()

    def accessor(self, values, width, integer=False, bounds=False, target=None):
        require(values and all(len(row) == width for row in values), "Empty or invalid GLB accessor")
        flat = [value for row in values for value in row]
        require(all(math.isfinite(v) for v in flat), "Non-finite GLB attribute")
        packed = struct.pack(f"<{len(flat)}{'I' if integer else 'f'}", *flat)
        view_index = len(self.doc["bufferViews"])
        view = {"buffer": 0, "byteOffset": len(self.payload), "byteLength": len(packed)}
        if target is not None:
            view["target"] = target
        self.doc["bufferViews"].append(view)
        self.payload.extend(packed)
        accessor = {"bufferView": view_index, "componentType": 5125 if integer else 5126,
                    "count": len(values), "type": ("SCALAR", "VEC2", "VEC3", "VEC4")[width - 1]}
        if bounds:
            cols = list(zip(*values))
            accessor.update(min=[min(col) for col in cols], max=[max(col) for col in cols])
        index = len(self.doc["accessors"])
        self.doc["accessors"].append(accessor)
        return index

    def mesh(self, name, vertices, indices):
        require(len(indices) % 3 == 0 and indices, f"{name}: missing triangles")
        primitive = {
            "attributes": {
                "POSITION": self.accessor([v[:3] for v in vertices], 3, bounds=True, target=34962),
                "NORMAL": self.accessor([v[3:6] for v in vertices], 3, target=34962),
                "TEXCOORD_0": self.accessor([v[6:] for v in vertices], 2, target=34962),
            },
            "indices": self.accessor([(i,) for i in indices], 1, integer=True, target=34963),
            "mode": 4,
        }
        meshes = self.doc.setdefault("meshes", [])
        index = len(meshes)
        meshes.append({"name": name, "primitives": [primitive]})
        self.doc["scenes"][0]["nodes"].append(len(self.doc["nodes"]))
        self.doc["nodes"].append({"name": name, "mesh": index})

    def bytes(self):
        self.doc["buffers"] = [{"byteLength": len(self.payload)}]
        data = json.dumps(self.doc, separators=(",", ":"), allow_nan=False).encode("utf-8")
        data += b" " * (-len(data) % 4)
        chunks = struct.pack("<I4s", len(data), b"JSON") + data
        chunks += struct.pack("<I4s", len(self.payload), b"BIN\0") + self.payload
        return struct.pack("<4sII", b"glTF", 2, 12 + len(chunks)) + chunks


def mesh_names(path):
    with path.open("rb") as stream:
        header = stream.read(20)
        require(len(header) == 20, f"{path}: truncated GLB")
        magic, version, size, json_size, chunk = struct.unpack("<4sIII4s", header)
        require(magic == b"glTF" and version == 2 and chunk == b"JSON" and
                size == path.stat().st_size, f"{path}: invalid GLB")
        return [mesh["name"] for mesh in json.loads(stream.read(json_size)).get("meshes", [])]
