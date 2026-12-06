"""Minimal standard-library GLB reader shared by the Wing Walker asset checks.

Copied from mods/unscience/tools/check-cooler-assets.py (the two mods no longer share a folder)."""
import json
import math
import struct

COMPONENTS = {5121: ("B", 1), 5123: ("H", 2), 5125: ("I", 4), 5126: ("f", 4)}
WIDTHS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read_glb(path):
    data = path.read_bytes()
    require(len(data) >= 20, "GLB header is truncated")
    magic, version, length = struct.unpack_from("<4sII", data)
    require(magic == b"glTF" and version == 2 and length == len(data), "Expected a complete GLB 2.0 file")
    chunks = []
    offset = 12
    while offset < len(data):
        require(offset + 8 <= len(data), "GLB chunk header is truncated")
        size, kind = struct.unpack_from("<II", data, offset)
        require(size % 4 == 0 and offset + 8 + size <= len(data), "GLB chunk bounds/alignment are invalid")
        chunks.append((kind, data[offset + 8:offset + 8 + size]))
        offset += 8 + size
    require([kind for kind, _ in chunks] == [0x4E4F534A, 0x004E4942], "Expected one embedded JSON/BIN chunk pair")
    document = json.loads(chunks[0][1])
    binary = chunks[1][1]
    require(len(document.get("buffers", [])) == 1 and "uri" not in document["buffers"][0], "Mesh data must be embedded in one buffer")
    require(0 <= len(binary) - document["buffers"][0]["byteLength"] <= 3, "GLB buffer length does not match its payload")
    return document, binary, len(data)


def accessor_values(document, binary, index):
    accessor = document["accessors"][index]
    require("sparse" not in accessor, "Sparse accessors are outside the compact cooler export contract")
    require(accessor["componentType"] in COMPONENTS and accessor["type"] in WIDTHS, "Unsupported accessor representation")
    code, byte_size = COMPONENTS[accessor["componentType"]]
    width = WIDTHS[accessor["type"]]
    view = document["bufferViews"][accessor["bufferView"]]
    require(view.get("buffer", 0) == 0, "Accessor points outside the embedded buffer")
    start = accessor.get("byteOffset", 0)
    stride = view.get("byteStride", byte_size * width)
    count = accessor["count"]
    require(count > 0 and stride >= byte_size * width, "Accessor count or stride is invalid")
    require(start >= 0 and start + (count - 1) * stride + byte_size * width <= view["byteLength"], "Accessor exceeds its buffer view")
    offset = view.get("byteOffset", 0)
    require(offset >= 0 and offset + view["byteLength"] <= len(binary), "Buffer view exceeds the BIN chunk")
    values = [struct.unpack_from("<" + code * width, binary, offset + start + item * stride) for item in range(count)]
    require(all(math.isfinite(component) for value in values for component in value), "Accessor contains non-finite values")
    return values


def identity_node(node):
    expected = {"translation": [0, 0, 0], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1],
                "matrix": [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]}
    return all(len(node.get(key, value)) == len(value)
               and all(abs(actual - wanted) < 1e-7 for actual, wanted in zip(node.get(key, value), value))
               for key, value in expected.items())


