"""The stock cabin's visible inner surface, sampled by rays, for gen_colliders.py (standard library only).

The Mk1 interior (CoreIVASpaceA_MeshAtlas.glb) draws padded cloth covers, ribs, window wells and hatches well inside
the pod's outer hull. Colliders fitted to the outer hull leave what floats free to sink 10 to 30 cm into those
covers, so the wall colliders are fitted to what a kitten sees instead: rays from the cabin's axis (and, for the
heat-shield end, along it) find the first stock surface, and each patch of those hits becomes one convex-hull
collider reaching back to the hull (see ../docs/colliders.md).

Frame: the pod's assembly frame (capsule_geometry.py). GLB positions are read as they are stored, which is that frame.
"""

import json
import math
import struct


def load_glb(path):
    data = open(path, "rb").read()
    if data[:4] != b"glTF":
        raise SystemExit(f"{path} is not a GLB file")
    offset, js, binary = 12, None, None
    while offset < len(data):
        length, kind = struct.unpack_from("<II", data, offset)
        chunk = data[offset + 8:offset + 8 + length]
        offset += 8 + length
        if kind == 0x4E4F534A:
            js = json.loads(chunk)
        else:
            binary = chunk
    return js, binary


def mesh_triangles(path, names):
    """The triangles of the named meshes, as ((x, y, z), (x, y, z), (x, y, z))."""
    js, binary = load_glb(path)
    out = []
    for name in names:
        mesh = next((m for m in js["meshes"] if m.get("name") == name), None)
        if mesh is None:
            raise SystemExit(f"mesh {name} not found in {path}")
        for prim in mesh["primitives"]:
            acc = js["accessors"][prim["attributes"]["POSITION"]]
            view = js["bufferViews"][acc["bufferView"]]
            off = view.get("byteOffset", 0) + acc.get("byteOffset", 0)
            stride = view.get("byteStride", 12)
            pts = [struct.unpack_from("<3f", binary, off + i * stride) for i in range(acc["count"])]
            ia = js["accessors"][prim["indices"]]
            iv = js["bufferViews"][ia["bufferView"]]
            fmt = {5121: "B", 5123: "H", 5125: "I"}[ia["componentType"]]
            idx = struct.unpack_from(f"<{ia['count']}{fmt}", binary, iv.get("byteOffset", 0) + ia.get("byteOffset", 0))
            out += [(pts[idx[k]], pts[idx[k + 1]], pts[idx[k + 2]]) for k in range(0, len(idx) - 2, 3)]
    return out


def ray_triangle(o, d, tri):
    """Distance along the ray o + t d to the triangle (either side), or None (Moller-Trumbore)."""
    a, b, c = tri
    e1 = (b[0] - a[0], b[1] - a[1], b[2] - a[2])
    e2 = (c[0] - a[0], c[1] - a[1], c[2] - a[2])
    p = (d[1] * e2[2] - d[2] * e2[1], d[2] * e2[0] - d[0] * e2[2], d[0] * e2[1] - d[1] * e2[0])
    det = e1[0] * p[0] + e1[1] * p[1] + e1[2] * p[2]
    if abs(det) < 1e-12:
        return None
    inv = 1.0 / det
    s = (o[0] - a[0], o[1] - a[1], o[2] - a[2])
    u = (s[0] * p[0] + s[1] * p[1] + s[2] * p[2]) * inv
    if u < 0.0 or u > 1.0:
        return None
    q = (s[1] * e1[2] - s[2] * e1[1], s[2] * e1[0] - s[0] * e1[2], s[0] * e1[1] - s[1] * e1[0])
    v = (d[0] * q[0] + d[1] * q[1] + d[2] * q[2]) * inv
    if v < 0.0 or u + v > 1.0:
        return None
    t = (e2[0] * q[0] + e2[1] * q[1] + e2[2] * q[2]) * inv
    return t if t > 1e-6 else None


class RadialCaster:
    """Rays from a point on the pod's axis, (x, 0, 0), outwards at an angle in the YZ plane (0 = +Y, 90 = +Z).

    Triangles are binned by the X slab they cross and the angles they cover as seen from the axis, which is exact
    for these rays: a ray at x can only hit a triangle spanning x, at an angle inside the triangle's angular span.
    """

    def __init__(self, triangles, dx=0.02, sectors=360):
        self.dx, self.sectors = dx, sectors
        self.bins = {}
        for tri in triangles:
            xs = [p[0] for p in tri]
            i0, i1 = math.floor(min(xs) / dx), math.floor(max(xs) / dx)
            angles = [math.atan2(p[2], p[1]) for p in tri]
            radii = [math.hypot(p[1], p[2]) for p in tri]
            if min(radii) < 0.02:
                sec = range(sectors)
            else:
                ref = angles[0]
                rel = [((a - ref + math.pi) % (2 * math.pi)) - math.pi for a in angles]
                lo, hi = ref + min(rel), ref + max(rel)
                if hi - lo > math.pi * 0.9:  # wraps round the axis
                    sec = range(sectors)
                else:
                    s0 = math.floor(lo / (2 * math.pi) * sectors)
                    s1 = math.floor(hi / (2 * math.pi) * sectors)
                    sec = [s % sectors for s in range(s0, s1 + 1)]
            for i in range(i0, i1 + 1):
                for s in sec:
                    self.bins.setdefault((i, s), []).append(tri)

    def cast(self, x, theta):
        """Distance from the axis to the first surface at (x, theta radians), or None."""
        d = (0.0, math.cos(theta), math.sin(theta))
        o = (x, 0.0, 0.0)
        s = math.floor((theta % (2 * math.pi)) / (2 * math.pi) * self.sectors) % self.sectors
        best = None
        for tri in self.bins.get((math.floor(x / self.dx), s), ()):
            t = ray_triangle(o, d, tri)
            if t is not None and (best is None or t < best):
                best = t
        return best


class AxialCaster:
    """Rays along -X from a plane x = x0, at (y, z): binned by the triangles' YZ bounding boxes."""

    def __init__(self, triangles, cell=0.02):
        self.cell = cell
        self.bins = {}
        for tri in triangles:
            ys, zs = [p[1] for p in tri], [p[2] for p in tri]
            for i in range(math.floor(min(ys) / cell), math.floor(max(ys) / cell) + 1):
                for j in range(math.floor(min(zs) / cell), math.floor(max(zs) / cell) + 1):
                    self.bins.setdefault((i, j), []).append(tri)

    def cast(self, x0, y, z, direction=-1.0):
        o, d = (x0, y, z), (direction, 0.0, 0.0)
        best = None
        for tri in self.bins.get((math.floor(y / self.cell), math.floor(z / self.cell)), ()):
            t = ray_triangle(o, d, tri)
            if t is not None and (best is None or t < best):
                best = t
        return best


def write_glb(path, meshes):
    """A GLB with one mesh per (name, points, triangles), positions as given (float32), no materials."""
    binary = bytearray()
    js = {"asset": {"version": "2.0", "generator": "floaty-mcfloatface tools/gen_colliders.py"},
          "scene": 0, "scenes": [{"nodes": list(range(len(meshes)))}], "nodes": [], "meshes": [],
          "accessors": [], "bufferViews": []}
    for name, points, triangles in meshes:
        pos_off = len(binary)
        for p in points:
            binary += struct.pack("<3f", *p)
        idx_off = len(binary)
        for t in triangles:
            binary += struct.pack("<3I", *t)
        while len(binary) % 4:
            binary += b"\0"
        lo = [min(p[i] for p in points) for i in range(3)]
        hi = [max(p[i] for p in points) for i in range(3)]
        # float32 round trip, so min and max match the stored values exactly
        lo = [struct.unpack("<f", struct.pack("<f", v))[0] for v in lo]
        hi = [struct.unpack("<f", struct.pack("<f", v))[0] for v in hi]
        a = len(js["accessors"])
        js["bufferViews"] += [{"buffer": 0, "byteOffset": pos_off, "byteLength": 12 * len(points), "target": 34962},
                              {"buffer": 0, "byteOffset": idx_off, "byteLength": 12 * len(triangles), "target": 34963}]
        js["accessors"] += [{"bufferView": a, "componentType": 5126, "count": len(points), "type": "VEC3",
                             "min": lo, "max": hi},
                            {"bufferView": a + 1, "componentType": 5125, "count": 3 * len(triangles), "type": "SCALAR"}]
        js["meshes"].append({"name": name, "primitives": [{"attributes": {"POSITION": a}, "indices": a + 1}]})
        js["nodes"].append({"name": name, "mesh": len(js["meshes"]) - 1})
    js["buffers"] = [{"byteLength": len(binary)}]
    text = json.dumps(js, separators=(",", ":")).encode()
    while len(text) % 4:
        text += b" "
    out = struct.pack("<III", 0x46546C67, 2, 12 + 8 + len(text) + 8 + len(binary))
    out += struct.pack("<II", len(text), 0x4E4F534A) + text + struct.pack("<II", len(binary), 0x004E4942) + bytes(binary)
    with open(path, "wb") as f:
        f.write(out)


class Field:
    """A grid of surface samples: point[i][j] where ray (i, j) first meets the stock surface, the ray's outward
    direction, the back point the collider reaches to behind it, and whether a floating thing can see it.
    `wrap` joins the last column to the first (rays all round the axis)."""

    def __init__(self, point, direction, back, visible, wrap):
        self.point, self.direction, self.back, self.visible, self.wrap = point, direction, back, visible, wrap
        self.ni, self.nj = len(point), len(point[0])

    def at(self, grid, i, j):
        return grid[i][j % self.nj] if self.wrap else grid[i][j]

    def valid(self, i, j):
        return 0 <= i < self.ni and (self.wrap or 0 <= j < self.nj) and self.at(self.point, i, j) is not None

    def gaps(self, i0, i1, j0, j1):
        """How far a collider over points i0..i1 x j0..j1 hovers in front of each visible sample: the most the
        midpoint of any pair of samples symmetric about it stands proud of it along its ray (a convex hull
        bridges dips; it cannot dip into them)."""
        out = []
        for i in range(i0, i1 + 1):
            for j in range(j0, j1 + 1):
                if not self.at(self.visible, i, j):
                    continue
                p, d = self.at(self.point, i, j), self.at(self.direction, i, j)
                best = 0.0
                for di in range(0, min(i - i0, i1 - i) + 1):
                    span = min(j - j0, j1 - j)
                    for dj in range(-span, span + 1):
                        if di == 0 and dj <= 0:
                            continue
                        a, b = self.at(self.point, i + di, j + dj), self.at(self.point, i - di, j - dj)
                        g = sum((p[k] - (a[k] + b[k]) / 2) * d[k] for k in range(3))
                        best = max(best, g)
                out.append(best)
        return out


def cover(field, max_gap, p90_gap, max_cells):
    """Rectangles of cells covering every cell with a visible corner, grown greedily while the convex hull over
    them hovers at most max_gap over any visible sample (and p90_gap over nine in ten). They may overlap."""
    def fits(i0, i1, j0, j1):
        if i0 < 0 or i1 >= field.ni or i1 - i0 > max_cells[0] or j1 - j0 > max_cells[1]:
            return False
        if not field.wrap and (j0 < 0 or j1 >= field.nj):
            return False
        if field.wrap and j1 - j0 >= field.nj:
            return False
        if any(not field.valid(i, j) for i in range(i0, i1 + 1) for j in range(j0, j1 + 1)):
            return False
        g = sorted(field.gaps(i0, i1, j0, j1))
        return not g or (g[-1] <= max_gap and g[int(0.9 * (len(g) - 1))] <= p90_gap)

    cells = []
    jn = field.nj if field.wrap else field.nj - 1
    for i in range(field.ni - 1):
        for j in range(jn):
            corners = [(i, j), (i + 1, j), (i, j + 1), (i + 1, j + 1)]
            if all(field.valid(a, b) for a, b in corners) and any(field.at(field.visible, a, b) for a, b in corners):
                cells.append((i, j))
    covered, rects = set(), []
    for i, j in cells:
        if (i, j) in covered:
            continue
        r = [i, i + 1, j, j + 1]
        grown = True
        while grown:
            grown = False
            for k, step in ((3, 1), (1, 1), (2, -1), (0, -1)):
                c = list(r)
                c[k] += step
                if fits(*c):
                    r, grown = c, True
        rects.append(tuple(r))
        for a in range(r[0], r[1]):
            for b in range(r[2], r[3]):
                covered.add((a, b % field.nj if field.wrap else b))
    return rects


def wedge(field, rect):
    """The points and closed triangles of a rectangle's collider: every surface sample, and the back points of the
    rectangle's edge (inside ones would only round the piece's back off, which nothing reaches)."""
    i0, i1, j0, j1 = rect
    ni, nj = i1 - i0 + 1, j1 - j0 + 1
    inner = [field.at(field.point, i, j) for i in range(i0, i1 + 1) for j in range(j0, j1 + 1)]
    idx = lambda a, b: a * nj + b
    ring = [idx(a, 0) for a in range(ni)] + [idx(ni - 1, b) for b in range(1, nj)] + \
           [idx(a, nj - 1) for a in range(ni - 2, -1, -1)] + [idx(0, b) for b in range(nj - 2, 0, -1)]
    n = len(inner)
    outer = [field.at(field.back, i0 + k // nj, j0 + k % nj) for k in ring]
    tris = []
    for a in range(ni - 1):
        for b in range(nj - 1):
            q = (idx(a, b), idx(a + 1, b), idx(a + 1, b + 1), idx(a, b + 1))
            tris += [(q[0], q[1], q[2]), (q[0], q[2], q[3])]
    m = len(ring)
    for k in range(m):
        u, v = ring[k], ring[(k + 1) % m]
        tris += [(u, n + k, n + (k + 1) % m), (u, n + (k + 1) % m, v)]
    for k in range(1, m - 1):
        tris.append((n, n + k + 1, n + k))
    return inner + outer, tris
