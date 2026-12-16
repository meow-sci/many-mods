"""Writes Meshes/TestHut.glb for the complex-testmod fixture: a hut of eight boxes (floor, three walls, a wall with a door,
roof, sign board), asset frame +X up, +Y east, +Z north as every static object of the launch complex. Plain Python."""
import json, struct, os

BOXES = [  # (x0, x1, y0, y1, z0, z1): up, east, north
    (0.0, 0.2, -4, 4, -4, 4),        # floor
    (0.2, 3.2, -4, -3.8, -4, 4),     # west wall
    (0.2, 3.2, 3.8, 4, -4, 4),       # east wall
    (0.2, 3.2, -4, 4, 3.8, 4),       # north wall
    (0.2, 3.2, -4, -0.6, -4, -3.8),  # south wall, left of the door
    (0.2, 3.2, 0.6, 4, -4, -3.8),    # south wall, right of the door
    (3.2, 3.4, -4.2, 4.2, -4.2, 4.2),# roof
    (1.0, 1.8, 1.0, 2.6, -4.25, -4.0),  # sign board beside the door
]

pos, nrm, uv, idx = [], [], [], []
for x0, x1, y0, y1, z0, z1 in BOXES:
    c = [(x0, y0, z0), (x1, y1, z1)]
    for axis in range(3):
        for side in (0, 1):
            n = [0.0, 0.0, 0.0]; n[axis] = 1.0 if side else -1.0
            a, b = [k for k in range(3) if k != axis]
            base = len(pos)
            for i, j in ((0, 0), (1, 0), (1, 1), (0, 1)):
                p = [0.0, 0.0, 0.0]
                p[axis] = c[side][axis]; p[a] = c[i][a]; p[b] = c[j][b]
                pos.append(p); nrm.append(n); uv.append((i * 0.5, j * 0.5))
            q = [base, base + 1, base + 2, base, base + 2, base + 3]
            p0, p1, p2 = pos[base], pos[base + 1], pos[base + 2]
            u = [p1[k] - p0[k] for k in range(3)]; v = [p2[k] - p0[k] for k in range(3)]
            cross = [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]]
            if sum(cross[k] * n[k] for k in range(3)) < 0:  # counter-clockwise seen from outside
                q = [base, base + 2, base + 1, base, base + 3, base + 2]
            idx += q

def pack(fmt, rows):
    return b''.join(struct.pack(fmt, *r) for r in rows)
blobs = [pack('<3f', pos), pack('<3f', nrm), pack('<2f', uv), struct.pack(f'<{len(idx)}H', *idx)]
views, off, buf = [], 0, b''
for b in blobs:
    views.append({"buffer": 0, "byteOffset": off, "byteLength": len(b)})
    pad = (4 - len(b) % 4) % 4
    buf += b + b'\0' * pad; off += len(b) + pad
mn = [min(p[k] for p in pos) for k in range(3)]; mx = [max(p[k] for p in pos) for k in range(3)]
gltf = {"asset": {"version": "2.0", "generator": "make_hut.py"}, "scene": 0, "scenes": [{"nodes": [0]}],
        "nodes": [{"mesh": 0, "name": "TestHut_Hut"}],
        "meshes": [{"name": "TestHut_Hut", "primitives": [{"attributes": {"POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2}, "indices": 3}]}],
        "accessors": [{"bufferView": 0, "componentType": 5126, "count": len(pos), "type": "VEC3", "min": mn, "max": mx},
                      {"bufferView": 1, "componentType": 5126, "count": len(pos), "type": "VEC3"},
                      {"bufferView": 2, "componentType": 5126, "count": len(pos), "type": "VEC2"},
                      {"bufferView": 3, "componentType": 5123, "count": len(idx), "type": "SCALAR"}],
        "bufferViews": views, "buffers": [{"byteLength": len(buf)}]}
js = json.dumps(gltf, separators=(',', ':')).encode()
js += b' ' * ((4 - len(js) % 4) % 4)
out = struct.pack('<III', 0x46546C67, 2, 12 + 8 + len(js) + 8 + len(buf)) + struct.pack('<II', len(js), 0x4E4F534A) + js + struct.pack('<II', len(buf), 0x004E4942) + buf
here = os.path.dirname(os.path.abspath(__file__))
open(os.path.join(here, 'Meshes', 'TestHut.glb'), 'wb').write(out)
print(len(pos), 'vertices', len(idx) // 3, 'triangles')
