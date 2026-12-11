"""Floaty McFloatface's zero-g indicators, built from code in Blender: geometry, textures, GLBs and previews.

Run headless from the repository root (Blender 4.2 or later; nothing else is read):

    blender --background --factory-startup --python mods/floaty-mcfloatface/art/make_indicators.py [-- --no-preview]

It writes, under mods/floaty-mcfloatface/assets/:

* Meshes/FloatyIndicators.glb: the visible meshes, one per indicator (node name = mesh name);
* Meshes/FloatyIndicators_Collision.glb: low-poly convex hulls for the plushies' ConvexHull colliders (HostOnly);
* Textures/*.png: diffuse (sRGB), normal and ORM (linear; AO, roughness, metal in R, G, B) per material;

and art/previews/*.png (art/wide_dean_preview.py renders Wide Dean alone, for quick rounds). Every shape and pixel comes from this file and a fixed random seed, so a re-run
gives the same assets (Blender's exporter may reorder triangles; compare surfaces, not bytes).

Frame: metres, KSA part axes (exported with +Y up off and identity node transforms). Each mesh is centred on its
bounding box, so the XML's mass and collider shapes sit at the part origin. See ../docs/indicators.md.
"""

import math
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

MOD = Path(__file__).resolve().parents[1]
MESHES, TEXTURES, PREVIEWS = MOD / "assets" / "Meshes", MOD / "assets" / "Textures", MOD / "art" / "previews"
PREFIX = "FloatyMcFloatface_"
RNG_SEED = 20261210

YARN_COLOURS = {"Red": (0.78, 0.09, 0.10), "Yellow": (0.97, 0.76, 0.12), "Blue": (0.13, 0.33, 0.84)}


# ----------------------------------------------------------------------------------------------- geometry helpers

class Builder:
    """Collects closed pieces (vertex rings with per-corner UVs) into one bmesh with outward normals."""

    def __init__(self):
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.sharp = []

    def piece(self, rings, uvs, closed_u=False, cap_start=None, cap_end=None, sharp_rings=()):
        """rings[i][j]: point j of section i (closed around j). uvs[i][j]: its UV; rings carry len+1 UVs (seam).

        cap_start / cap_end: (point, uv) of a pole vertex closing that end, or None to leave it open.
        """
        bm = self.bm
        verts = [[bm.verts.new(p) for p in ring] for ring in rings]
        faces = []
        n, m = len(rings), len(rings[0])
        rows = range(n) if closed_u else range(n - 1)
        for i in rows:
            i2 = (i + 1) % n
            for j in range(m):
                j2 = (j + 1) % m
                f = bm.faces.new((verts[i][j], verts[i2][j], verts[i2][j2], verts[i][j2]))
                ua = uvs[i][j], uvs[i2 if i2 else n][j], uvs[i2 if i2 else n][j + 1], uvs[i][j + 1]
                for loop, uv in zip(f.loops, ua):
                    loop[self.uv].uv = uv
                faces.append(f)
        for cap, idx in ((cap_start, 0), (cap_end, n - 1)):
            if cap is None:
                continue
            pole = bm.verts.new(cap[0])
            for j in range(m):
                j2 = (j + 1) % m
                f = bm.faces.new((verts[idx][j], verts[idx][j2], pole))
                for loop, uv in zip(f.loops, (uvs[idx][j], uvs[idx][j + 1], cap[1])):
                    loop[self.uv].uv = uv
                faces.append(f)
        bmesh.ops.recalc_face_normals(bm, faces=faces)
        for r in sharp_rings:
            self.sharp.append({v for v in verts[r]})
        return faces

    def finish(self, name):
        bm = self.bm
        bm.normal_update()
        for ring in self.sharp:
            for e in bm.edges:
                if e.verts[0] in ring and e.verts[1] in ring:
                    e.smooth = False
        lo = Vector((min(v.co[k] for v in bm.verts) for k in range(3)))
        hi = Vector((max(v.co[k] for v in bm.verts) for k in range(3)))
        centre = (lo + hi) / 2
        for v in bm.verts:
            v.co -= centre
        bmesh.ops.triangulate(bm, faces=list(bm.faces))
        mesh = bpy.data.meshes.new(PREFIX + name)
        bm.to_mesh(mesh)
        bm.free()
        for p in mesh.polygons:
            p.use_smooth = True
        obj = bpy.data.objects.new(PREFIX + name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj, centre


def frames(points, closed):
    """Parallel-transport frames (tangent, normal, binormal) along a polyline."""
    pts = [Vector(p) for p in points]
    n = len(pts)
    tangents = []
    for i in range(n):
        a = pts[(i - 1) % n] if (closed or i > 0) else pts[i]
        b = pts[(i + 1) % n] if (closed or i < n - 1) else pts[i]
        tangents.append((b - a).normalized())
    ref = Vector((0, 0, 1)) if abs(tangents[0].z) < 0.9 else Vector((1, 0, 0))
    normal = (ref - tangents[0] * ref.dot(tangents[0])).normalized()
    out = []
    for i in range(n):
        t = tangents[i]
        normal = (normal - t * normal.dot(t)).normalized()
        out.append((t, normal, t.cross(normal)))
    return pts, out


def tube(builder, points, radius, sides, closed, u_range=(0.0, 1.0), v_range=(0.0, 1.0), taper=None):
    pts, fr = frames(points, closed)
    rings, uvs = [], []
    n = len(pts)
    for i, (p, (t, nrm, bin_)) in enumerate(zip(pts, fr)):
        r = radius * (taper(i / (n - 1)) if taper else 1.0)
        rings.append([p + (nrm * math.cos(a) + bin_ * math.sin(a)) * r
                      for a in (2 * math.pi * j / sides for j in range(sides))])
    count = n + 1 if closed else n
    for i in range(count):
        u = u_range[0] + (u_range[1] - u_range[0]) * i / (count - 1)
        uvs.append([(u, v_range[0] + (v_range[1] - v_range[0]) * j / sides) for j in range(sides + 1)])
    if closed:
        return builder.piece(rings, uvs, closed_u=True)
    end_uv = (u_range[1], (v_range[0] + v_range[1]) / 2)
    start_uv = (u_range[0], (v_range[0] + v_range[1]) / 2)
    return builder.piece(rings, uvs, cap_start=(pts[0] - fr[0][0] * radius * 0.6, start_uv),
                         cap_end=(pts[-1] + fr[-1][0] * radius * 0.6, end_uv))


def uv_sphere(builder, centre, radius, lat, lon, u_range, v_range, scale=(1, 1, 1)):
    c = Vector(centre)
    rings, uvs = [], []
    for i in range(1, lat):
        phi = math.pi * i / lat - math.pi / 2
        rings.append([c + Vector((math.cos(phi) * math.cos(a) * scale[0], math.cos(phi) * math.sin(a) * scale[1],
                                  math.sin(phi) * scale[2])) * radius
                      for a in (2 * math.pi * j / lon for j in range(lon))])
    for i in range(1, lat + 1):
        v = v_range[0] + (v_range[1] - v_range[0]) * i / lat
        uvs.append([(u_range[0] + (u_range[1] - u_range[0]) * j / lon, v) for j in range(lon + 1)])
    uvs = uvs[:-1] + [uvs[-1]]
    mid_u = (u_range[0] + u_range[1]) / 2
    return builder.piece(rings, uvs, cap_start=(c - Vector((0, 0, radius * scale[2])), (mid_u, v_range[0])),
                         cap_end=(c + Vector((0, 0, radius * scale[2])), (mid_u, v_range[1])))


def loft(builder, sections, u_range, v_range, cap_start=True, cap_end=True, m=16, us=None):
    """sections: list of (centre, axis_a, axis_b, a, b): an ellipse centre + axis_a*a*cos + axis_b*b*sin.
    us: the u of each section (default: evenly spaced over u_range)."""
    rings, uvs = [], []
    for k, (c, ea, eb, a, b) in enumerate(sections):
        rings.append([c + ea * (a * math.cos(t)) + eb * (b * math.sin(t))
                      for t in (2 * math.pi * j / m for j in range(m))])
        u = us[k] if us else u_range[0] + (u_range[1] - u_range[0]) * k / (len(sections) - 1)
        uvs.append([(u, v_range[0] + (v_range[1] - v_range[0]) * j / m) for j in range(m + 1)])
    mid_v = (v_range[0] + v_range[1]) / 2
    c0, ea0, eb0 = sections[0][0], sections[0][1], sections[0][2]
    c1 = sections[-1][0]
    along = (c1 - c0).normalized()
    return builder.piece(rings, uvs,
                         cap_start=(c0 - along * 0.001, (u_range[0], mid_v)) if cap_start else None,
                         cap_end=(c1 + along * min(sections[-1][3], sections[-1][4]), (u_range[1], mid_v))
                         if cap_end else None)


# --------------------------------------------------------------------------------------------- the indicators

def yarn_ball():
    """A 6.4 cm ball of wool: a fibre-textured core, fourteen thin wraps over it and a loose end."""
    b = Builder()
    core = 0.029
    uv_sphere(b, (0, 0, 0), core, 14, 28, (0.0, 1.0), (0.0, 1.0))
    rng = np.random.default_rng(RNG_SEED)
    golden = math.pi * (3 - math.sqrt(5))
    wraps = 14
    for k in range(wraps):
        z = 1 - (k + 0.5) / wraps
        r = math.sqrt(1 - z * z)
        axis = Vector((math.cos(golden * k) * r, math.sin(golden * k) * r, z))
        axis = (axis + Vector(rng.normal(0, 0.12, 3))).normalized()
        e1 = axis.orthogonal().normalized()
        e2 = axis.cross(e1)
        ring_r = core + 0.0007 + 0.0007 * (k % 3)
        pts = [(e1 * math.cos(t) + e2 * math.sin(t)) * ring_r for t in (2 * math.pi * i / 36 for i in range(36))]
        tube(b, pts, 0.0023, 5, True, u_range=(0.0, 1.0), v_range=(0.0, 1.0))
    # The loose end: lies along the surface for a quarter turn, then lifts off and curls.
    e1, e2 = Vector((1, 0, 0)), Vector((0, 0.6, 0.8))
    pts = []
    for i in range(28):
        t = i / 27
        ang = 1.4 * t
        lift = 0.0016 + 0.013 * max(0.0, (t - 0.45) / 0.55) ** 2
        pts.append((e1 * math.cos(ang) + e2 * math.sin(ang)) * (core + lift))
    tube(b, pts, 0.0024, 6, False, u_range=(0.0, 0.6), v_range=(0.0, 1.0), taper=lambda t: 1 - 0.35 * t ** 3)
    return b.finish("YarnBall")


def kiwi_half():
    """Half a kiwi fruit, plush: a fuzzy brown dome and a pillowy cut face (green flesh, seeds, cream core)."""
    b = Builder()
    r, h, puff = 0.033, 0.036, 0.005
    lon, lat = 36, 10
    # Dome: rim (lat 0) to tip, then a pole. Skin is the left half of the atlas.
    rings, uvs = [], []
    for i in range(lat):
        phi = (math.pi / 2) * i / lat
        rings.append([Vector((math.cos(phi) * math.cos(a) * r, math.cos(phi) * math.sin(a) * r, math.sin(phi) * h))
                      for a in (2 * math.pi * j / lon for j in range(lon))])
    for i in range(lat):
        uvs.append([(0.5 * j / lon, 0.02 + 0.96 * i / lat) for j in range(lon + 1)])
    # Cut face: rings from the rim inward, puffed out below the rim (-Z). Face is the right half of the atlas.
    face_rings, face_uvs = [], []
    steps = 7
    for i in range(steps):
        s = 1 - i / steps
        z = -puff * (1 - s * s)
        face_rings.append([Vector((s * math.cos(a) * r, s * math.sin(a) * r, z))
                           for a in (2 * math.pi * j / lon for j in range(lon))])
        face_uvs.append([(0.75 + 0.24 * s * math.cos(2 * math.pi * j / lon), 0.5 + 0.48 * s * math.sin(2 * math.pi * j / lon))
                         for j in range(lon + 1)])
    # Two pieces welded at the rim afterwards, so each side keeps its own UVs (UVs live on face corners).
    b.piece(list(reversed(face_rings)), list(reversed(face_uvs)),
            cap_start=(Vector((0, 0, -puff)), (0.75, 0.5)), sharp_rings=(len(face_rings) - 1,))
    b.piece(rings, uvs, cap_end=(Vector((0, 0, h)), (0.25, 0.98)), sharp_rings=(0,))
    obj, centre = b.finish("KiwiHalf")
    # Weld the open rims; the rim stays a sharp seam.
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    rim_z = -centre.z
    for e in bm.edges:
        if all(abs(v.co.z - rim_z) < 1e-6 for v in e.verts):
            e.smooth = False
    bm.to_mesh(obj.data)
    bm.free()
    hull = [Vector((math.cos(phi) * math.cos(a) * r, math.cos(phi) * math.sin(a) * r, math.sin(phi) * h)) - centre
            for phi in (0, 0.45, 0.9, 1.3) for a in (2 * math.pi * j / 14 for j in range(14))]
    hull += [Vector((0, 0, h)) - centre, Vector((0, 0, -puff)) - centre]
    hull += [Vector((0.6 * r * math.cos(a), 0.6 * r * math.sin(a), -puff * 0.64)) - centre
             for a in (2 * math.pi * j / 8 for j in range(8))]
    return obj, {"KiwiHalf": hull}, dict(r=r, h=h, puff=puff, centre=centre)


SHARK_L = 0.17
SHARK_TAIL_S = 0.03   # where the tail fins root, and the body ends
# Each fin's u range in the atlas strip v 0.75..1 (256 texels round every fin): sized to its span so a texel covers
# about as much along the fin as round it (equal slices of 0.24 stretched the tail lobes about 2:1 along the span).
SHARK_FIN_U = {"dorsal": (0.0, 0.16), "pectoral+": (0.17, 0.32), "pectoral-": (0.33, 0.48),
               "tail-upper": (0.49, 0.71), "tail-lower": (0.72, 0.88)}
SHARK_PROFILE = [(0.0, 0.0055), (0.05, 0.0062), (0.16, 0.0105), (0.32, 0.0185), (0.5, 0.0255), (0.62, 0.0275),
                 (0.74, 0.0262), (0.84, 0.0215), (0.91, 0.0165), (0.96, 0.0108), (0.99, 0.005), (1.0, 0.0)]


def shark_radius(s):
    xs, ys = zip(*SHARK_PROFILE)
    return float(np.interp(s, xs, ys))


def shark_point(s, theta, inset=0.0):
    """Surface point at length fraction s (0 tail, 1 nose) and angle theta from the belly (0) over the +Y side."""
    r = max(shark_radius(s) - inset, 0.0)
    x = -SHARK_L / 2 + s * SHARK_L
    zc = 0.002 * math.sin(math.pi * s)
    return Vector((x, 0.95 * r * math.sin(theta), zc - 1.12 * r * math.cos(theta)))


def shark():
    """A great white plush: countershaded body, swept fins, a crescent tail, black eyes and a toothy smile."""
    b = Builder()
    around, along = 24, 38
    # The body stops inside the tail fins' root (they meet at s 0.03): run further back, its blunt end poked out
    # between the two lobes.
    s0 = SHARK_TAIL_S
    ss = [s0 + (0.995 - s0) * (1 - math.cos(math.pi * i / (along - 1))) / 2 for i in range(along)]
    rings = [[shark_point(s, 2 * math.pi * j / around) for j in range(around)] for s in ss]
    uvs = [[(s, 0.75 * j / around) for j in range(around + 1)] for s in ss]
    tail_pole = Vector((shark_point(s0, 0).x - 0.0025, 0, 0.002 * math.sin(math.pi * s0)))
    b.piece(rings, uvs, cap_start=(tail_pole, (0.0, 0.375)), cap_end=(shark_point(1.0, 0) + Vector((0.0015, 0, 0)),
                                                                     (1.0, 0.375)))

    def fin(root, span_dir, span, c_root, c_tip, sweep, thick_dir, u_range, rounds=9, sink=0.0):
        """sink: how far (as a fraction of the span) the root section continues into the body. A fin that leans
        back has its root chord tilted nose-up, so without it the front of the root lifts off the body."""
        d = Vector(span_dir).normalized()
        nrm = Vector(thick_dir)
        nrm = (nrm - d * nrm.dot(d)).normalized()
        chord = d.cross(nrm).normalized()
        sections = []
        if sink:
            sections.append((Vector(root) - d * span * sink, chord, nrm, c_root / 2, max(0.34 * c_root, 0.003) / 2))
        for k in range(rounds):
            t = k / (rounds - 1)
            c = c_root + (c_tip - c_root) * t ** 0.8
            c *= math.sqrt(max(1 - (t * 0.94) ** 6, 0.05))
            centre = Vector(root) + d * span * t + Vector((-sweep * t * t, 0, 0))
            sections.append((centre, chord, nrm, c / 2, max(0.34 * c, 0.003) / 2))
        loft(b, sections, u_range, (0.75, 1.0))

    top = shark_point(0.56, math.pi, inset=0.004)
    fin(top, (-0.42, 0, 0.91), 0.042, 0.046, 0.007, 0.014, (0, 1, 0), SHARK_FIN_U["dorsal"], sink=0.4)
    for side, key in ((1, "pectoral+"), (-1, "pectoral-")):
        root = shark_point(0.68, side * 0.36 * math.pi, inset=0.004)
        fin(root, (-0.38, side * 0.82, -0.42), 0.036, 0.03, 0.007, 0.012, (0.25, -side * 0.1, 1.0), SHARK_FIN_U[key])
    tail = shark_point(SHARK_TAIL_S, math.pi / 2, inset=0.0)
    tail = Vector((tail.x + 0.002, 0, shark_point(SHARK_TAIL_S, 0).z + 0.006))
    fin(tail, (-0.72, 0, 0.69), 0.054, 0.03, 0.006, 0.006, (0, 1, 0), SHARK_FIN_U["tail-upper"])
    fin(tail, (-0.62, 0, -0.78), 0.034, 0.026, 0.007, 0.004, (0, 1, 0), SHARK_FIN_U["tail-lower"])
    for side in (1, -1):
        theta = side * 0.62 * math.pi
        p = shark_point(0.875, theta)
        outward = (p - shark_point(0.875, theta, inset=0.001)).normalized()
        uv_sphere(b, p - outward * 0.0015, 0.0042, 8, 12, (0.96, 0.995), (0.76, 0.99))
    obj, centre = b.finish("Shark")

    def lofted(s_values, inset=0.0):
        return [shark_point(s, 2 * math.pi * j / 10, inset) - centre for s in s_values for j in range(10)]

    hulls = {
        "SharkBody": lofted([0.12, 0.3, 0.5, 0.65, 0.8, 0.9, 0.97], inset=0.002)
        + [shark_point(1.0, 0) - centre],
        "SharkDorsal": [top - centre + Vector(p) for p in
                        [(0.02, 0.003, 0), (-0.02, 0.003, 0), (0.02, -0.003, 0), (-0.02, -0.003, 0),
                         (-0.032, 0.002, 0.037), (-0.032, -0.002, 0.037), (-0.024, 0, 0.04)]],
        "SharkTail": [tail - centre + Vector(p) for p in
                      [(0.012, 0.003, 0.0), (0.012, -0.003, 0.0), (0.0, 0.003, -0.006), (0.0, -0.003, 0.006),
                       (-0.038, 0.002, 0.037), (-0.038, -0.002, 0.037), (-0.022, 0.002, -0.026),
                       (-0.022, -0.002, -0.026), (-0.03, 0, 0.0)]],
    }
    return obj, hulls, dict(centre=centre)


HYB_H, HYB_Z0 = 0.088, 0.016
HYB_PROFILE = [(0.0, 0.0), (0.03, 0.016), (0.1, 0.027), (0.25, 0.0335), (0.42, 0.0348), (0.6, 0.0335),
               (0.75, 0.029), (0.87, 0.0215), (0.95, 0.0125), (0.99, 0.005), (1.0, 0.0)]


def hybrid_radius(z):
    xs, ys = zip(*HYB_PROFILE)
    return float(np.interp((z - HYB_Z0) / HYB_H, xs, ys))


def hybrid_surface(direction, origin):
    """Where a ray from inside the egg body leaves it (bisection on the surface of revolution)."""
    d = Vector(direction).normalized()
    lo, hi = 0.0, 0.08
    for _ in range(40):
        mid = (lo + hi) / 2
        p = origin + d * mid
        inside = HYB_Z0 < p.z < HYB_Z0 + HYB_H and math.hypot(p.x, p.y) < hybrid_radius(p.z)
        lo, hi = (mid, hi) if inside else (lo, mid)
    return origin + d * lo


# The kiwi shark: an upright fuzzy kiwi body whose face is a cut kiwi swelling into a shark's muzzle, a purple dorsal
# fin, blue fin arms, and below the belly a shark's tail curling back to a caudal fin (shaped with the owner in Blender,
# 2026-12-10; it had legs and a bolted-on grey snout before). Front is +X, up +Z.
HYB_JOIN = 0.30          # where the egg stops and the tail starts, as a fraction of the egg height from the bottom
HYB_TAIL_LEN = 0.075     # length of the tail's spine below the join (m)
HYB_TAIL_BEND = 105.0    # how far the spine turns towards the back by its tip (degrees; 0 = straight down)
HYB_TAIL_BEND_POW = 1.6  # >1 keeps the top of the tail straight and curls the end
HYB_TAIL_R_TIP = 0.0045  # tail radius at the fin (m)
HYB_TAIL_TAPER = 0.85    # <1 keeps the tail fatter for longer, >1 thins it sooner
HYB_TAIL_FLAT = 0.70     # side-to-side squash at the tip (1 = round, shark tails are narrow)
HYB_TAIL_RINGS = 16

HYB_FIN_UP_SPAN, HYB_FIN_UP_CHORD = 0.036, 0.022     # the upper lobe (sharks' is the bigger one)
HYB_FIN_DOWN_SPAN, HYB_FIN_DOWN_CHORD = 0.024, 0.018  # the lower lobe
HYB_FIN_UP_ANGLE, HYB_FIN_DOWN_ANGLE = 40.0, 45.0     # each lobe's lean back from straight up / down (degrees)
HYB_FIN_SWEEP = 0.010                             # how much each lobe curls back towards its tip (m)
HYB_FIN_THICK = 0.0045                            # fin thickness at the root (m)

# The face: a flatter cut-kiwi face whose lower half swells forward into a shark's muzzle, green all over, with the
# grin painted on the fruit.
HYB_FACE_CUT = 0.75      # how much of the egg's front is sliced flat under the face (0 = round as before, 1 = flat to the rim)
HYB_FACE_PUFF = 0.0018   # how much the face still domes out at its centre (m)
HYB_FACE_RINGS, HYB_FACE_LON = 24, 72
HYB_MUZZLE = 0.030       # how far the muzzle stands out of the face (m)
HYB_MUZZLE_Y = -0.32     # its centre on the face: 0 = the middle, -1 = the bottom rim
HYB_MUZZLE_W, HYB_MUZZLE_H = 0.52, 0.36   # its half-width and half-height on the face (1 = the face's radius)
HYB_MUZZLE_BLUNT = 0.75  # <1 squares the muzzle off, 1 = a round bump
HYB_MUZZLE_DROP = 0.25   # leans the muzzle down (0 = straight out of the face)
HYB_MOUTH_Y = -0.50      # the grin's middle on the face (same units as HYB_MUZZLE_Y)
HYB_MOUTH_SMILE = 0.30   # how far its corners rise
HYB_MOUTH_W = 0.66       # its half-width
HYB_MOUTH_OPEN = 0.10    # its half-height in the middle
HYB_TEETH = 8            # teeth across each jaw 
HYB_EYE_S, HYB_EYE_SPREAD = 0.50, 0.72  # the eyes: distance from the face's centre, angle each side of straight up (rad)
# The dorsal fin: well back on the top, standing up, its root sunk in so neither corner lifts off the body.
HYB_DORSAL_BACK = 0.75   # how far back its root sits on the egg (0 = the very top)
HYB_DORSAL_SCALE = 0.70  # its size against a span of 36 mm and a root chord of 38 mm
HYB_DORSAL_UPRIGHT = 0.55  # how much it stands up towards straight up instead of square to the body (0..1)
HYB_DORSAL_LEAN = 12.0   # then its lean back (degrees)
HYB_DORSAL_SINK = 0.008  # how deep its root sits inside the body (m)
# The kiwi's pale centre and seed ring stay up the face, between the eyes; below them it is plain green down the muzzle.
HYB_CORE_UP = 0.30       # how far up the face the pattern's centre moves (1 = the face's radius); the rim stays put


def kiwi_shark():
    """The kiwi-shark plush (Alex's reference, without the cape; reshaped 2026-12-10). Returns the object, its convex
    hulls (body with the face and the top of the tail, the rest of the tail with the caudal fin, the dorsal fin) and
    its centre."""
    H, Z0 = HYB_H, HYB_Z0
    b = Builder()

    # The face's frame (as in the mod): a disc of the egg around n, tilted 28 degrees up.
    origin = Vector((0, 0, Z0 + 0.5 * H))
    n = Vector((math.cos(math.radians(28)), 0, math.sin(math.radians(28))))
    right = Vector((0, -1, 0))  # +u in the face texture, the viewer's right
    up = n.cross(right).normalized() * -1
    if up.z < 0:
        up = -up
    beta = math.radians(52)

    def face_dir(s, a):
        side = right * math.cos(a) + up * math.sin(a)
        return (n * math.cos(s * beta) + side * math.sin(s * beta)).normalized()

    # The slice: everything in front of a plane square to n is pressed back onto it, with a soft edge.
    front = (hybrid_surface(n, origin) - origin).dot(n)
    rim = sum((hybrid_surface(face_dir(1, 2 * math.pi * k / 24), origin) - origin).dot(n) for k in range(24)) / 24
    cut = front - HYB_FACE_CUT * (front - rim)

    def flatten(p, w=0.004):
        t = (p - origin).dot(n)
        h = min(max(0.5 + 0.5 * (cut - t) / w, 0.0), 1.0)
        soft = cut * (1 - h) + t * h - w * h * (1 - h)
        return p - n * (t - soft)

    def surface(d):
        return flatten(hybrid_surface(d, origin))

    # Body: the egg above HYB_JOIN (as in the mod), then the tail along a spine that bends back. Region u 0..1, v 0..0.5.
    around = 28
    z_join = Z0 + HYB_JOIN * H
    along = 24
    zs = [Z0 + H * (0.004 + 0.992 * (1 - math.cos(math.pi * i / (along - 1))) / 2) for i in range(along)]
    zs = [z_join] + [z for z in zs if z > z_join + 0.002]
    r_join = hybrid_radius(z_join)
    v_join = 0.5 * HYB_JOIN

    # The spine from the join down: tangent T turns from straight down towards -X; E1 is the ring's "front".
    spine = []
    p = Vector((0, 0, z_join))
    steps = HYB_TAIL_RINGS * 12
    ds = HYB_TAIL_LEN / steps
    for k in range(steps + 1):
        s = k / steps
        th = math.radians(HYB_TAIL_BEND) * s ** HYB_TAIL_BEND_POW
        T = Vector((-math.sin(th), 0, -math.cos(th)))
        E1 = Vector((math.cos(th), 0, -math.sin(th)))
        if k % (steps // HYB_TAIL_RINGS) == 0 and k > 0:
            spine.append((s, p.copy(), T, E1))
        p += T * ds
    tail_rings, tail_uvs = [], []
    for s, c, T, E1 in reversed(spine):  # bottom (tip) first, as the egg's rings run bottom to top
        f = ((1 + math.cos(math.pi * s)) / 2) ** HYB_TAIL_TAPER
        r = HYB_TAIL_R_TIP + (r_join - HYB_TAIL_R_TIP) * f
        flat = 1 - (1 - HYB_TAIL_FLAT) * (3 * s * s - 2 * s * s * s)
        tail_rings.append([c + E1 * (-math.cos(a) * r) + Vector((0, -math.sin(a) * r * flat, 0))
                           for a in (2 * math.pi * j / around for j in range(around))])
        tail_uvs.append([(j / around, v_join * (1 - s)) for j in range(around + 1)])
    egg_rings = [[flatten(Vector((-math.cos(a) * hybrid_radius(z), -math.sin(a) * hybrid_radius(z), z)))
                  for a in (2 * math.pi * j / around for j in range(around))] for z in zs]
    egg_uvs = [[(j / around, 0.5 * (z - Z0) / H) for j in range(around + 1)] for z in zs]
    _, tip, T_tip, E1_tip = spine[-1]
    b.piece(tail_rings + egg_rings, tail_uvs + egg_uvs, cap_start=(tip + T_tip * HYB_TAIL_R_TIP * 0.6, (0.5, 0.0)),
            cap_end=(Vector((0, 0, Z0 + H)), (0.5, 0.5)))

    # The face: the sliced egg, a little domed, the lower half swelling into the muzzle. Region u 0..0.5, v 0.5..1.
    down = (-up * HYB_MUZZLE_DROP + n).normalized()

    def muzzle(s, a):
        x, y = s * math.cos(a), s * math.sin(a)
        q = (x / HYB_MUZZLE_W) ** 2 + ((y - HYB_MUZZLE_Y) / HYB_MUZZLE_H) ** 2
        fade = 1 - max(0.0, (s - 0.7) / 0.3) ** 2  # back to the body at the rim
        return HYB_MUZZLE * math.exp(-q ** HYB_MUZZLE_BLUNT) * fade

    def face_point(s, a, extra=0.0):
        d = face_dir(s, a)
        return surface(d) + d * (HYB_FACE_PUFF * (1 - s * s) - 0.0007 + extra) + down * muzzle(s, a)

    face_rings, face_uvs = [], []
    for i in range(1, HYB_FACE_RINGS + 1):
        s = i / HYB_FACE_RINGS
        face_rings.append([face_point(s, 2 * math.pi * j / HYB_FACE_LON) for j in range(HYB_FACE_LON)])
        face_uvs.append([(0.25 + 0.235 * s * math.cos(2 * math.pi * j / HYB_FACE_LON),
                          0.75 + 0.235 * s * math.sin(2 * math.pi * j / HYB_FACE_LON)) for j in range(HYB_FACE_LON + 1)])
    b.piece(face_rings, face_uvs, cap_start=(face_point(0, 0), (0.25, 0.75)))

    # Eyes: dark brown beads high on the face, half sunk into it. Region u 0.96..0.995, v 0.76..0.99.
    for side in (1, -1):
        p = face_point(HYB_EYE_S, math.pi / 2 + side * HYB_EYE_SPREAD) + n * 0.0026
        uv_sphere(b, p, 0.0046, 8, 12, (0.96, 0.995), (0.76, 0.99))

    def fin(root, span_dir, span, c_root, c_tip, sweep, thick_dir, u_range, rounds=9, sweep_dir=(-1, 0, 0),
            thick=None):
        d = Vector(span_dir).normalized()
        nrm = Vector(thick_dir)
        nrm = (nrm - d * nrm.dot(d)).normalized()
        chord = d.cross(nrm).normalized()
        sw = Vector(sweep_dir).normalized()
        out = []
        for k in range(rounds):
            t = k / (rounds - 1)
            c = c_root + (c_tip - c_root) * t ** 0.8
            c *= math.sqrt(max(1 - (t * 0.94) ** 6, 0.05))
            centre = Vector(root) + d * span * t + sw * (sweep * t * t)
            th = max(0.4 * c, 0.0032) if thick is None else max(thick * (1 - 0.6 * t), 0.0024)
            out.append((centre, chord, nrm, c / 2, th / 2))
        loft(b, out, u_range, (0.75, 0.94))
        return out

    top_dir = Vector((-HYB_DORSAL_BACK, 0, 1)).normalized()
    hit = hybrid_surface(top_dir, origin)
    rho = math.hypot(hit.x, hit.y)
    dr = (hybrid_radius(hit.z + 1e-4) - hybrid_radius(hit.z - 1e-4)) / 2e-4
    normal = Vector((hit.x / rho, 0, -dr)).normalized()  # the egg's outward normal in the X-Z plane
    lean = math.radians(HYB_DORSAL_LEAN)
    stand = (normal * (1 - HYB_DORSAL_UPRIGHT) + Vector((0, 0, 1)) * HYB_DORSAL_UPRIGHT).normalized()
    side_back = Vector((0, 1, 0)).cross(stand).normalized()
    if side_back.x > 0:
        side_back = -side_back
    span_dir = stand * math.cos(lean) + side_back * math.sin(lean)
    k = HYB_DORSAL_SCALE
    dorsal = fin(hit - normal * HYB_DORSAL_SINK, span_dir, 0.036 * k + HYB_DORSAL_SINK, 0.038 * k, 0.006 * k, 0.01 * k, (0, 1, 0),
        (0.5, 0.62))
    for side, u0 in ((1, 0.62), (-1, 0.68)):
        root = hybrid_surface(Vector((0.15, side, -0.05)), origin) - Vector((0.15, side, 0)).normalized() * 0.004
        fin(root, (0.25, side * 0.72, -0.65), 0.028, 0.024, 0.015, -0.004, (0.0, 0.0, 1.0), (u0, u0 + 0.06))

    # The caudal fin: two lobes in the tail's bending plane (flat side to side, as a shark's), the dorsal's colours.
    lobe_up = -E1_tip if (-E1_tip).z > E1_tip.z else E1_tip
    root = tip - T_tip * HYB_TAIL_R_TIP
    caudal = []
    for lobe, span, chord_, angle in ((1, HYB_FIN_UP_SPAN, HYB_FIN_UP_CHORD, HYB_FIN_UP_ANGLE),
                                      (-1, HYB_FIN_DOWN_SPAN, HYB_FIN_DOWN_CHORD, HYB_FIN_DOWN_ANGLE)):
        a = math.radians(angle)
        d = lobe_up * (lobe * math.cos(a)) + T_tip * math.sin(a)
        caudal += fin(root, d, span, chord_, 0.006, HYB_FIN_SWEEP, (0, 1, 0), (0.5, 0.62), sweep_dir=T_tip, thick=HYB_FIN_THICK)

    obj, centre = b.finish("KiwiShark")

    def rim_points(sections, every=1):
        return [c + ea * a * math.cos(q) + eb * bb * math.sin(q) for c, ea, eb, a, bb in sections[::every]
                for q in (2 * math.pi * j / 8 for j in range(8))]

    # Hulls: the egg (face and muzzle included) with the tail's top, then the curled rest of the tail with its fin.
    split = len(tail_rings) * 6 // 10  # tail rings run tip first; the last 40 % join the egg
    body_pts = [p for ring in egg_rings[::2] + tail_rings[split:] for p in ring[::3]]
    body_pts += [p for ring in face_rings[::3] for p in ring[::6]] + [Vector((0, 0, Z0 + H))]
    tail_pts = [p for ring in tail_rings[:split + 1] for p in ring[::3]] + rim_points(caudal, 2)
    return obj, {"KiwiSharkBody": [p - centre for p in body_pts],
                 "KiwiSharkTail": [p - centre for p in tail_pts],
                 "KiwiSharkDorsal": [p - centre for p in rim_points(dorsal, 2)]}, dict(centre=centre)


# Teddy: a chubby sitting bear in a white tee. Front is +X, up +Z, designed at TEDDY_DESIGN size then scaled.
TEDDY_SCALE = 0.82
TEDDY_T = 0.55                              # the torso's size: everything on it (tee, print, stars) scales with it
TEDDY_TORSO = [(z * TEDDY_T, r * TEDDY_T) for z, r in
               [(0.0, 0.0), (0.004, 0.022), (0.012, 0.038), (0.024, 0.046), (0.04, 0.0475), (0.056, 0.0455),
                (0.072, 0.041), (0.086, 0.034), (0.096, 0.025), (0.103, 0.013), (0.106, 0.0)]]
TEDDY_TORSO_H = 0.106 * TEDDY_T
TEDDY_HEM, TEDDY_NECK = 0.024 * TEDDY_T, 0.094 * TEDDY_T  # the shirt's hem and neckline heights on the torso
TEDDY_LIP = 0.0016 * TEDDY_T                # the tee's thickness: a step at the hem and at the neckline
TEDDY_SLEEVE = 0.005                        # how far the cap sleeve reaches past where the arm leaves the body
TEDDY_PRINT_Z = 0.063 * TEDDY_T            # centre height of the print, front and back
TEDDY_HEAD_K = 0.8                          # the head's size; the eyes, ears, muzzle and nose keep theirs
TEDDY_HEAD_R = (0.040 * TEDDY_HEAD_K, 0.045 * TEDDY_HEAD_K, 0.038 * TEDDY_HEAD_K)
TEDDY_HEAD_C = Vector((0.0, 0.0, TEDDY_TORSO_H - 0.010 + TEDDY_HEAD_R[2]))  # sunk 10 mm onto the torso


def teddy_radius(z):
    zs, rs = zip(*TEDDY_TORSO)
    return float(np.interp(z, zs, rs))


def ellipsoid(builder, centre, radii, lat, lon, u_range, v_range, basis=None):
    """An ellipsoid with its UV seam at the back (-X of its basis): the front (+X) is the middle of u_range."""
    c = Vector(centre)
    ex, ey, ez = basis or (Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))
    rx, ry, rz = radii

    def at(phi, a):
        return c + ex * (rx * math.cos(phi) * math.cos(a)) + ey * (ry * math.cos(phi) * math.sin(a)) + ez * (rz * math.sin(phi))
    rings, uvs = [], []
    for i in range(1, lat):
        phi = math.pi * i / lat - math.pi / 2
        rings.append([at(phi, -math.pi + 2 * math.pi * j / lon) for j in range(lon)])
    for i in range(1, lat + 1):
        v = v_range[0] + (v_range[1] - v_range[0]) * i / lat
        uvs.append([(u_range[0] + (u_range[1] - u_range[0]) * j / lon, v) for j in range(lon + 1)])
    mid_u = (u_range[0] + u_range[1]) / 2
    return builder.piece(rings, uvs, cap_start=(at(-math.pi / 2, 0), (mid_u, v_range[0])),
                         cap_end=(at(math.pi / 2, 0), (mid_u, v_range[1])))


def ellipsoid_surface(centre, radii, direction):
    d = Vector(direction).normalized()
    return Vector(centre) + d / math.sqrt(sum((d[k] / radii[k]) ** 2 for k in range(3)))


def limb_exit(start, end):
    """How far along start..end a limb leaves the torso."""
    start, end = Vector(start), Vector(end)
    d = (end - start).normalized()
    for k in range(10000):
        p = start + d * (k * 0.0002)
        if not (0 < p.z < TEDDY_TORSO_H and math.hypot(p.x, p.y) < teddy_radius(p.z) + TEDDY_LIP):
            return k * 0.0002
    raise ValueError("limb never leaves the body")


def limb(builder, start, end, neck, ball, u_range, v_range, cuff=None, m=20):
    """A cartoon plush limb from start to end: thinnest where it leaves the body, then one straight, continuous taper
    out to a big round paw or foot of radius `ball` at the end (a cone that meets the ball tangentially, so there is no
    kink). The part inside the body (up to where it leaves it, found from the torso's shape) stays `neck` thick.
    u along the limb is proportional to the distance, so the texture can place a sleeve by fraction.
    cuff=(fraction, extra): a sleeve, `extra` wider than the limb, ending abruptly at that fraction.
    Returns the distance along the limb where it leaves the body."""
    start, end = Vector(start), Vector(end)
    d = (end - start).normalized()
    exit_at = limb_exit(start, end)
    ea = Vector((0, 0, 1))
    if abs(ea.dot(d)) > 0.95:
        ea = Vector((1, 0, 0))
    ea = (ea - d * ea.dot(d)).normalized()
    eb = d.cross(ea)
    length = (end - start).length
    centre = length - ball
    # The cone's tangent point on the ball, in the (along, radius) profile: from P = (exit_at, neck) to the circle.
    wx, wy = exit_at - centre, neck
    dist = math.hypot(wx, wy)
    assert dist > ball, "limb too short for its ball"
    turn = -math.acos(ball / dist)
    tx = centre + ball * (math.cos(turn) * wx - math.sin(turn) * wy) / dist
    ty = ball * (math.sin(turn) * wx + math.cos(turn) * wy) / dist
    if ty < neck:  # the other tangent
        turn = -turn
        tx = centre + ball * (math.cos(turn) * wx - math.sin(turn) * wy) / dist
        ty = ball * (math.sin(turn) * wx + math.cos(turn) * wy) / dist

    def radius(x):
        if x <= exit_at:
            return neck
        if x <= tx:
            return neck + (ty - neck) * (x - exit_at) / (tx - exit_at)
        return math.sqrt(max(ball * ball - (x - centre) ** 2, 0.0))

    ts = [k / 28 for k in range(29)] + [exit_at / length, tx / length]
    ts += [1 - ball / length * (1 - math.cos(math.pi / 2 * k / 10)) for k in range(1, 10)]  # finer over the ball
    if cuff:
        ts += [cuff[0] - 0.004, cuff[0] + 0.004]
    sections, us = [], []
    for t in sorted(set(round(t, 5) for t in ts if 0 <= t <= 1)):
        r = radius(t * length)
        if cuff and t < cuff[0]:
            r += cuff[1]
        sections.append((start + d * length * t, ea, eb, max(r, 0.0008), max(r, 0.0008)))
        us.append(u_range[0] + (u_range[1] - u_range[0]) * t)
    loft(builder, sections, u_range, v_range, cap_end=True, m=m, us=us)
    return exit_at, length


def teddy_bear():
    """A big-headed sitting teddy in a starry space tee: a small round tummy, round head with a light muzzle, tall oval
    bead eyes and a button nose, mismatched ears (one bigger, the two tilted opposite ways), short cartoon arms and
    legs that taper from thin where they join the body out to big round paws and feet (one arm up, waving), a little
    tail."""
    b = Builder()
    # Torso, a surface of revolution; u 0..1 around (seam on the -Y side, front at u 0.25, back at 0.75), v 0..0.5 up.
    # The shirt's hem and neckline are a TEDDY_LIP step: rings either side of each step the radius.
    around = 48
    zs = [TEDDY_TORSO_H * (0.004 + 0.992 * (1 - math.cos(math.pi * i / 29)) / 2) for i in range(30)]
    zs = sorted(set(zs + [TEDDY_HEM - 0.0004, TEDDY_HEM + 0.0004, TEDDY_NECK - 0.0004, TEDDY_NECK + 0.0004]))
    lip = lambda z: TEDDY_LIP if TEDDY_HEM < z < TEDDY_NECK else 0.0
    rings = [[Vector((math.cos(a) * (teddy_radius(z) + lip(z)), math.sin(a) * (teddy_radius(z) + lip(z)), z))
              for a in (-math.pi / 2 + 2 * math.pi * j / around for j in range(around))] for z in zs]
    uvs = [[(j / around, 0.5 * z / TEDDY_TORSO_H) for j in range(around + 1)] for z in zs]
    b.piece(rings, uvs, cap_start=(Vector((0, 0, 0)), (0.5, 0.0)), cap_end=(Vector((0, 0, TEDDY_TORSO_H)), (0.5, 0.5)))
    # Head (u 0..0.5, v 0.5..0.84) and muzzle (u 0.5..0.75, v 0.5..0.75).
    ellipsoid(b, TEDDY_HEAD_C, TEDDY_HEAD_R, 18, 36, (0.0, 0.5), (0.5, 0.84))
    md = Vector((1, 0, -0.42)).normalized()
    muzzle_c = ellipsoid_surface(TEDDY_HEAD_C, TEDDY_HEAD_R, md) - md * 0.007
    muzzle_r = (0.017, 0.022, 0.0155)
    ellipsoid(b, muzzle_c, muzzle_r, 12, 24, (0.5, 0.75), (0.505, 0.745))
    # Nose: a glossy black button on the front top of the muzzle. Eyes: big black beads, taller than wide.
    # (u 0.5..0.7, v 0.87..1)
    nd = Vector((1, 0, 0.75)).normalized()
    nose_c = ellipsoid_surface(muzzle_c, muzzle_r, nd) - nd * 0.0018
    ellipsoid(b, nose_c, (0.0043, 0.0069, 0.0043), 10, 16, (0.6, 0.7), (0.885, 0.995))
    eyes = []
    for side in (1, -1):
        ed = Vector((1, side * 0.56, 0.46)).normalized()  # wide and high enough to clear the muzzle
        e = ellipsoid_surface(TEDDY_HEAD_C, TEDDY_HEAD_R, ed) - ed * 0.0022
        ey = Vector((-ed.y, ed.x, 0)).normalized()
        ellipsoid(b, e, (0.0052, 0.0064, 0.0098), 10, 14, (0.5, 0.6), (0.885, 0.995), basis=(ed, ey, ed.cross(ey)))
        eyes.append(e)
    # Ears (u 0.75..1, v 0.5..0.75): flattened discs, their fronts (+X) darker. Mismatched on purpose: the +Y ear is
    # bigger and flops further out, turned a little forward; the -Y ear is smaller, more upright, turned back.
    ears = []
    for side, size, lean, turn in ((1, 1.22, 34, 16), (-1, 0.86, 14, -14)):
        lean, turn = math.radians(lean), math.radians(turn)
        ez = Vector((0, side * math.sin(lean), math.cos(lean)))
        ey = Vector((0, math.cos(lean), -side * math.sin(lean)))
        ex = Vector((1, 0, 0))
        ex, ey = ex * math.cos(turn) + ey * math.sin(turn), ey * math.cos(turn) - ex * math.sin(turn)
        ed = Vector((-0.1, side * 0.62, 0.78)).normalized()
        c = ellipsoid_surface(TEDDY_HEAD_C, TEDDY_HEAD_R, ed) - ed * 0.002 * size
        r = (0.0075 * size, 0.0165 * size, 0.0155 * size)
        ellipsoid(b, c, r, 12, 24, (0.75, 1.0), (0.5, 0.75), basis=(ex, ey, ez))
        ears.append((c, ey * r[1], ez * r[2]))
    # Arms (u 0..0.12 along the +Y arm, 0.12..0.24 the -Y arm; v 0.84..1 around, so a texel is about as long as it
    # is wide on the paw and the fur stipple isn't stretched): short, thin at the shoulder
    # under a cap sleeve, tapering out to big round paws. The +Y arm waves up and out, clear of the head; the other
    # hangs down and out at the side, clear of the print. Each sleeve ends TEDDY_SLEEVE past where its arm leaves the body; the fractions along
    # each arm go to teddy_textures().
    # Each arm: a direction and how far it reaches past the body to the paw's tip. arm_len scales that reach,
    # arm_wide the thickness, paw and sleeve. A tapered limb can't be shorter than its ball plus the cone's run-in
    # (ball + sqrt(ball^2 - neck^2)); a reach below that is clamped to it plus 2 mm, and reported.
    arm_len, arm_wide = 0.84 * 0.8, 0.7 * 1.5 * 0.8
    paw_r, neck = 0.0145 * arm_wide, 0.0052 * arm_wide
    paws, sleeves = [], []
    for side, d, reach, u_range in ((1, Vector((0.010, 0.052, 0.018)), 0.050, (0.0, 0.12)),
                                    (-1, Vector((0.012, -0.048, -0.018)), 0.047, (0.12, 0.24))):
        s = Vector((0.0, side * 0.012, 0.040)) * (TEDDY_T / 0.5)
        d = d.normalized()
        out = limb_exit(s, s + d)
        least = paw_r + math.sqrt(paw_r ** 2 - neck ** 2) + 0.002
        if reach * arm_len < least:
            print(f"teddy arm {side:+d}: reach {reach * arm_len * 1000:.1f} mm clamped to {least * 1000:.1f} mm")
        e = s + d * (out + max(reach * arm_len, least))
        length = (e - s).length
        sleeve = (out + TEDDY_SLEEVE * arm_wide) / length
        limb(b, s, e, neck, paw_r, u_range, (0.84, 1.0), cuff=(sleeve, 0.0012 * arm_wide))
        sleeves.append(sleeve)
        paws.append(e - (e - s).normalized() * paw_r)
    # Legs: round fur balls under the tummy, splayed a little apart, each sunk a third into the body (no tube, so no
    # seam ring). Each has its own square-ish patch of the atlas (u 0.5..0.75 and 0.75..1, v 0.75..0.87), so the fur
    # stipple is the same size on them as on the head.
    foot_r = 0.0118
    feet = []
    for side, u_range in ((1, (0.5, 0.75)), (-1, (0.75, 1.0))):
        s = Vector((0.0, side * 0.011, 0.006))
        d = Vector((0.0, side * 0.42, -1.0)).normalized()
        c = s + d * (limb_exit(s, s + d) + foot_r * 0.35)
        ellipsoid(b, c, (foot_r,) * 3, 14, 24, u_range, (0.75, 0.87))
        feet.append(c)
    # Tail (u 0.7..0.8, v 0.87..1).
    tz = 0.024 * TEDDY_T
    ellipsoid(b, (-teddy_radius(tz) + 0.003, 0.0, tz), (0.0065, 0.0065, 0.006), 8, 12, (0.7, 0.8), (0.885, 0.995))
    obj, centre = b.finish("TeddyBear")
    obj.data.transform(Matrix.Scale(TEDDY_SCALE, 4))

    def scaled(points):
        return [(Vector(p) - centre) * TEDDY_SCALE for p in points]
    body = [Vector((math.cos(a) * teddy_radius(z), math.sin(a) * teddy_radius(z), z))
            for z in (TEDDY_T * h for h in (0.006, 0.02, 0.04, 0.06, 0.08, 0.098)) for a in (2 * math.pi * j / 12 for j in range(12))]
    body += [Vector((0, 0, 0))]
    body += [f + Vector((dx, dy, dz)) * foot_r for f in feet for dx in (-0.8, 0.85) for dy in (-0.8, 0.8) for dz in (-0.8, 0.8)]
    body += [p + Vector((dx, dy, dz)) * paw_r for p in paws for dx in (-0.8, 0.8) for dy in (-0.8, 0.8) for dz in (-0.8, 0.8)]
    head = [ellipsoid_surface(TEDDY_HEAD_C, TEDDY_HEAD_R, Vector((math.cos(p) * math.cos(a), math.cos(p) * math.sin(a), math.sin(p))))
            for p in (-1.2, -0.6, 0.0, 0.6, 1.2) for a in (2 * math.pi * j / 10 for j in range(10))]
    head += [TEDDY_HEAD_C + Vector((0, 0, TEDDY_HEAD_R[2])), TEDDY_HEAD_C - Vector((0, 0, TEDDY_HEAD_R[2]))]
    head += [muzzle_c + md * muzzle_r[0] + Vector((0, dy, dz)) for dy in (-0.012, 0.012) for dz in (-0.008, 0.008)]
    head += [nose_c + nd * 0.006]
    head += [c + ey * k + ez * j for c, ey, ez in ears for k in (-0.8, 0.8) for j in (0.0, 0.85)]
    return obj, {"TeddyBody": scaled(body), "TeddyHead": scaled(head)}, dict(centre=centre, sleeves=sleeves)


# ------------------------------------------------------------------------------------------------- textures

def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def normal_map(height, strength):
    dv, du = np.gradient(height)
    n = np.dstack((-du * strength, -dv * strength, np.ones_like(height)))
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    return np.dstack((n * 0.5 + 0.5, np.ones_like(height)))


def rgba(rgb):
    return np.dstack((rgb, np.ones(rgb.shape[:2])))


def save_png(name, pixels, linear):
    """pixels[v][u] (row 0 = UV v 0, as Blender stores images), float RGBA in 0..1."""
    old = bpy.data.images.get(name)
    if old:
        bpy.data.images.remove(old)
    height, width, _ = pixels.shape
    img = bpy.data.images.new(name, width=width, height=height, alpha=True)
    img.colorspace_settings.name = "Non-Color" if linear else "sRGB"
    img.pixels.foreach_set(np.clip(pixels, 0, 1).astype(np.float32).ravel())
    img.filepath_raw = str(TEXTURES / (name + ".png"))
    img.file_format = "PNG"
    img.save()
    return img


def plush_nap(shape, seed):
    """Soft fleece for the plushies (0..1): smoothed noise, no regular period. (A regular woven pattern showed as
    moire stripes in game, where a plushie covers a few hundred pixels and the texture is minified.)"""
    rng = np.random.default_rng(seed)
    nap = rng.normal(0, 1, shape)
    for _ in range(3):
        nap = (nap + np.roll(nap, 1, 0) + np.roll(nap, -1, 0) + np.roll(nap, 1, 1) + np.roll(nap, -1, 1)) / 5
    nap /= nap.std() + 1e-9
    return np.clip(0.5 + 0.18 * nap, 0, 1)


def yarn_textures():
    size = 256
    v, u = np.mgrid[0:size, 0:size] / size
    rng = np.random.default_rng(RNG_SEED)
    fibre = rng.normal(0, 1, (size, size))
    fibre = (fibre + np.roll(fibre, 1, 1) + np.roll(fibre, 2, 1) + np.roll(fibre, 1, 0)) / 4
    # Ply twist: tight diagonal ridges (on the core's sphere UVs they wind like wool around the ball).
    ply = np.abs(np.sin(np.pi * (22 * u + 7 * v)))
    height = ply ** 0.6 * 0.85 + 0.15 * fibre
    shade = 0.62 + 0.38 * ply ** 0.7 + 0.06 * fibre
    out = {}
    for colour, rgb in YARN_COLOURS.items():
        out[colour] = save_png(f"FloatyYarnBall_{colour}_Diffuse",
                               rgba(np.clip(np.array(rgb)[None, None, :] * shade[:, :, None], 0, 1)), False)
    out["Normal"] = save_png("FloatyYarnBall_Normal", normal_map(height, 5.0), True)
    orm = np.dstack((0.55 + 0.45 * ply ** 0.5, 0.93 - 0.05 * ply, np.zeros_like(u), np.ones_like(u)))
    out["ORM"] = save_png("FloatyYarnBall_ORM", orm, True)
    return out


def kiwi_face(rho, alpha, rng, cloth, skin):
    """A kiwi's cut face in polar coordinates (rho 1 = the rim): cream core, pale halo, green flesh with radial
    streaks, two rings of black seeds and a thin skin edge. Returns (rgb, seeds, core)."""
    shape = rho.shape
    green, pale = np.array([0.38, 0.60, 0.11]), np.array([0.72, 0.83, 0.42])
    flesh = green[None, None, :] * np.ones(shape + (1,))
    wobble = rng.normal(0, 1, shape) * 0.05
    streak = (0.5 + 0.5 * np.cos(alpha * 64 + 3 * np.sin(alpha * 7) + wobble)) ** 10
    flesh += (pale - green)[None, None, :] * (streak * smoothstep(0.95, 0.2, rho) * 0.55)[:, :, None]
    flesh = flesh * (1 - 0.22 * smoothstep(0.86, 1.0, rho))[:, :, None]
    halo = smoothstep(0.34, 0.16, rho + 0.02 * np.sin(alpha * 9))
    flesh = flesh * (1 - halo[:, :, None]) + np.array([0.72, 0.85, 0.42])[None, None, :] * halo[:, :, None]
    core = smoothstep(0.19, 0.15, rho + 0.015 * np.sin(alpha * 11))
    flesh = flesh * (1 - core[:, :, None]) + np.array([0.86, 0.84, 0.60])[None, None, :] * core[:, :, None]
    seeds = np.zeros(shape)
    for radius, count, offset in ((0.33, 30, 0.0), (0.40, 30, 0.5)):
        for k in range(count):
            a0 = 2 * np.pi * (k + offset + rng.uniform(-0.2, 0.2)) / count
            r0 = radius + rng.uniform(-0.015, 0.015)
            da = np.angle(np.exp(1j * (alpha - a0)))
            d = ((rho - r0) / 0.04) ** 2 + (da * r0 / 0.013) ** 2
            seeds = np.maximum(seeds, smoothstep(1.0, 0.6, d))
    flesh = flesh * (1 - seeds[:, :, None]) + np.array([0.05, 0.04, 0.03])[None, None, :] * seeds[:, :, None]
    rim = smoothstep(0.955, 0.99, rho)
    flesh = flesh * (1 - rim[:, :, None]) + skin * rim[:, :, None]
    flesh *= (0.94 + 0.08 * cloth)[:, :, None]
    return flesh, seeds, core


def kiwi_skin(shape, rng, cloth):
    noise = rng.normal(0, 1, shape)
    fuzz = (noise + np.roll(noise, 3, 0) + np.roll(noise, 1, 1)) / 3
    return np.array([0.40, 0.27, 0.14])[None, None, :] * (0.9 + 0.14 * fuzz[:, :, None] + 0.1 * cloth[:, :, None]), fuzz


def kiwi_textures():
    w, h = 1024, 512
    v, u = np.mgrid[0:h, 0:w] / np.array([h, w])[:, None, None]
    rng = np.random.default_rng(RNG_SEED + 1)
    cloth = plush_nap((h, w), RNG_SEED + 11)
    skin, fuzz = kiwi_skin((h, w), rng, cloth)
    # Face (u > 0.5): polar coordinates about (0.75, 0.5); the disc has radius 0.24 (u) and 0.48 (v).
    du, dv = (u - 0.75) / 0.24, (v - 0.5) / 0.48
    flesh, seeds, core = kiwi_face(np.hypot(du, dv), np.arctan2(dv, du), rng, cloth, skin)
    face = (u >= 0.5)[:, :, None]
    diffuse = np.where(face, flesh, skin)
    height = np.where(u >= 0.5, cloth * 0.4 + seeds * 0.8 - core * 0.2, cloth * 0.3 + 0.3 * fuzz)
    rough = np.where(u >= 0.5, 0.88 - 0.45 * seeds, 0.97)
    return {"Diffuse": save_png("FloatyKiwiHalf_Diffuse", rgba(diffuse), False),
            "Normal": save_png("FloatyKiwiHalf_Normal", normal_map(height, 3.0), True),
            "ORM": save_png("FloatyKiwiHalf_ORM", np.dstack((1 - 0.25 * seeds, rough, np.zeros((h, w)), np.ones((h, w)))),
                            True)}


def shark_textures():
    size = 1024
    v, u = np.mgrid[0:size, 0:size] / size
    rng = np.random.default_rng(RNG_SEED + 2)
    noise = rng.normal(0, 1, (size, size))
    cloth = plush_nap((size, size), RNG_SEED + 12)
    grey = np.array([0.30, 0.34, 0.39])
    white = np.array([0.93, 0.93, 0.91])
    body = v < 0.75
    s = u
    theta = v / 0.75 * 2 * np.pi
    from_belly = np.minimum(theta, 2 * np.pi - theta)  # 0 under the belly, pi on the back
    edge = (0.43 + 0.035 * np.sin(s * 47) + 0.02 * np.sin(s * 131)) * np.pi
    edge = edge * (0.55 + 0.45 * smoothstep(0.02, 0.25, s))
    belly = smoothstep(edge + 0.025 * np.pi, edge - 0.025 * np.pi, from_belly)
    colour = grey[None, None, :] * (1 - belly[:, :, None]) + white[None, None, :] * belly[:, :, None]
    # Snout a little darker on top, as on a great white.
    colour *= (1 - 0.12 * smoothstep(0.85, 1.0, s) * (1 - belly))[:, :, None]
    # Mouth: a dark crescent under the snout with felt teeth along its front edge.
    signed = np.where(theta > np.pi, theta - 2 * np.pi, theta)
    q = np.clip(signed / (0.36 * np.pi), -1.5, 1.5)
    front = 0.9 - 0.05 * q * q
    back = front - 0.03 * np.clip(1 - q * q, 0, 1) ** 0.7
    mouth = (np.abs(q) <= 1) & (s <= front) & (s >= back)
    teeth = np.zeros_like(u, dtype=bool)
    for k in range(-4, 5):
        qk = k / 4.6
        width = 0.075
        local = np.abs(q - qk) / width
        depth = 0.016 * max(1 - qk * qk, 0) ** 0.7
        teeth |= mouth & (local < 1) & (front - s < depth * (1 - local))
    colour = np.where(mouth[:, :, None], np.array([0.30, 0.07, 0.10])[None, None, :], colour)
    colour = np.where(teeth[:, :, None], np.array([0.97, 0.97, 0.95])[None, None, :], colour)
    # Gills: five short arcs on each side.
    gills = np.zeros_like(u)
    for side in (0.5 * np.pi, 1.5 * np.pi):
        for k in range(5):
            sg = 0.70 + 0.018 * k + 0.006 * np.cos((theta - side) * 4)
            gills = np.maximum(gills, smoothstep(0.0028, 0.001, np.abs(s - sg)) * (np.abs(theta - side) < 0.13 * np.pi))
    colour *= (1 - 0.35 * gills)[:, :, None]
    # Fins (v >= 0.75): grey, a lighter edge at the tip; pectoral undersides pale. Eyes: glossy black.
    fv = (v - 0.75) / 0.25
    span = np.zeros_like(u)  # 0 at each fin's root, 1 at its tip
    for lo, hi in SHARK_FIN_U.values():
        span = np.where((u >= lo) & (u < hi), (u - lo) / (hi - lo), span)
    fin_colour = grey[None, None, :] * (0.92 + 0.12 * smoothstep(0.7, 1.0, span))[:, :, None]
    pectoral = np.zeros_like(u, dtype=bool)
    for key in ("pectoral+", "pectoral-"):
        lo, hi = SHARK_FIN_U[key]
        pectoral |= (u >= lo) & (u < hi)
    under = (pectoral & (fv > 0.5))[:, :, None]
    fin_colour = np.where(under, white[None, None, :] * 0.95, fin_colour)
    eyes = (u >= 0.955) & ~body
    fin_colour = np.where(eyes[:, :, None], np.array([0.02, 0.02, 0.025])[None, None, :], fin_colour)
    colour = np.where(body[:, :, None], colour, fin_colour)
    colour *= (0.95 + 0.07 * cloth + 0.02 * noise)[:, :, None]
    height = cloth * 0.4 + 0.5 * teeth - 0.4 * mouth - 0.3 * gills
    rough = np.where(eyes, 0.18, 0.9)
    return {"Diffuse": save_png("FloatyShark_Diffuse", rgba(np.clip(colour, 0, 1)), False),
            "Normal": save_png("FloatyShark_Normal", normal_map(height, 3.0), True),
            "ORM": save_png("FloatyShark_ORM", np.dstack((1 - 0.3 * mouth, rough, np.zeros_like(u), np.ones_like(u))),
                            True)}


def kiwi_shark_textures():
    """Kiwi skin with a white belly; the cut-kiwi face with its centre up between the eyes and the grin painted on the
    green (eight big teeth a jaw, dark red between); purple-to-blue fins, blue arms, dark eyes."""
    sm = smoothstep
    size = 1024
    v, u = np.mgrid[0:size, 0:size] / size
    rng = np.random.default_rng(RNG_SEED + 3)
    cloth = plush_nap((size, size), RNG_SEED + 13)
    skin, fuzz = kiwi_skin((size, size), rng, cloth)
    t = v / 0.5
    belly = sm(1.0, 0.85, ((u - 0.5) / 0.15) ** 2 + ((t - 0.27) / 0.2) ** 2)
    white = np.array([0.94, 0.93, 0.89])
    body = skin * (1 - belly[:, :, None]) + white[None, None, :] * (0.96 + 0.05 * cloth)[:, :, None] * belly[:, :, None]
    # Face: x to the viewer's right, y up, 1 = the rim.
    x, y = (u - 0.25) / 0.235, (v - 0.75) / 0.235
    # The pattern is drawn about a point HYB_CORE_UP up the face, pulled back to the true rim at the edge.
    yw = y - HYB_CORE_UP * np.clip(1 - x * x - y * y, 0, 1)
    face, seeds, core = kiwi_face(np.hypot(x, yw), np.arctan2(yw, x), rng, cloth, skin)
    # The grin: a lens along a smile, teeth hanging from the top edge and rising from the bottom, offset by half a
    # tooth; dark red between them.
    xn = x / HYB_MOUTH_W
    centre = HYB_MOUTH_Y + HYB_MOUTH_SMILE * xn ** 2
    half = HYB_MOUTH_OPEN * np.sqrt(np.clip(1 - xn ** 2, 0, 1)) + 0.012
    mouth = (np.abs(xn) < 1) & (np.abs(y - centre) < half)
    pitch = 2.0 / HYB_TEETH
    phase = np.abs((((x / HYB_MOUTH_W + 1) / pitch) % 1.0) - 0.5) * 2  # 0 at a top tooth's middle, 1 between
    tooth = 0.85 * half
    teeth = mouth & ((((centre + half) - y) < tooth * (1 - phase)) | ((y - (centre - half)) < tooth * phase))
    red, enamel = np.array([0.42, 0.06, 0.09]), np.array([0.98, 0.98, 0.96])
    face = np.where(mouth[:, :, None], red[None, None, :] * (0.95 + 0.07 * cloth)[:, :, None], face)
    face = np.where(teeth[:, :, None], enamel[None, None, :], face)
    # Fins (dorsal and caudal purple to blue, arms blue) and eyes (v >= 0.75, u >= 0.5).
    purple = np.array([0.40, 0.20, 0.70]) * (1 - (u - 0.5) / 0.12)[:, :, None].clip(0, 1) \
        + np.array([0.20, 0.35, 0.85]) * ((u - 0.5) / 0.12)[:, :, None].clip(0, 1)
    limbs = np.where((u < 0.62)[:, :, None], purple, np.array([0.25, 0.52, 0.86])[None, None, :])
    eyes = u >= 0.955
    limbs = np.where(eyes[:, :, None], np.array([0.10, 0.05, 0.03])[None, None, :], limbs)
    limbs *= (0.94 + 0.08 * cloth)[:, :, None]
    lower, left = v < 0.5, u < 0.5
    colour = np.where(lower[:, :, None], body, np.where(left[:, :, None], face, limbs))
    face_here = ~lower & left
    height = cloth * 0.4 + np.where(lower, 0.3 * fuzz * (1 - belly), 0) \
        + np.where(face_here, seeds * 0.8 * ~mouth - core * 0.2 + 0.5 * teeth - 0.4 * (mouth & ~teeth), 0)
    rough = np.where(eyes & ~left & ~lower, 0.15, np.where(lower, 0.95 - 0.05 * belly, 0.88))
    rough = np.where(face_here & teeth, 0.45, rough)
    ao = 1 - 0.35 * (face_here & mouth & ~teeth)
    return {"Diffuse": save_png("FloatyKiwiShark_Diffuse", rgba(np.clip(colour, 0, 1)), False),
            "Normal": save_png("FloatyKiwiShark_Normal", normal_map(height, 3.0), True),
            "ORM": save_png("FloatyKiwiShark_ORM", np.dstack((ao, rough, np.zeros_like(u), np.ones_like(u))), True)}


def star_mesh(name, centre, radius, points=5, inner=0.45, rotation=0.0):
    """A filled star (one n-gon) in the XY plane, for the shirt print."""
    verts = []
    for k in range(points * 2):
        a = rotation + math.pi / 2 + math.pi * k / points
        r = radius if k % 2 == 0 else radius * inner
        verts.append((centre[0] + r * math.cos(a), centre[1] + r * math.sin(a), 0.0))
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], [list(range(len(verts)))])
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


# The tee's graffiti print, in the print plane (metres, y up, origin at the print centre).
PRINT_TILT = math.radians(10)        # both lines rise to the right
PRINT_SHEAR = 0.24                   # italic lean
PRINT_OUTLINE = 0.0011 * TEDDY_T             # the dark outline round each white letter
PRINT_SHADOW = (0.0013 * TEDDY_T, -0.0017 * TEDDY_T)   # the hot-pink drop shadow's offset


def shirt_print():
    """Renders the tee's graffiti print and returns ({"fill", "outline"} coverage maps [row][col], row 0 at the
    bottom, width m, height m). Big fat bubble letters, "SPACE!", the line tilted up to the right, letters leaning,
    tucked into each other and every letter on the line's baseline. The print is framed on its own extent, so it
    centres on TEDDY_PRINT_Z. The fill is white, the outline (the same letters fattened by PRINT_OUTLINE) dark, and
    teddy_textures() adds a drop shadow from the outline shifted by PRINT_SHADOW. Blender's built-in font (Inter),
    fattened with the curve's offset; workbench, flat, orthographic, rendered once per layer."""
    scene = bpy.context.scene
    glyphs, made = [], []

    def glyph(ch, size):
        cu = bpy.data.curves.new("print_" + ch, "FONT")
        cu.body = ch
        cu.size = size
        cu.shear = PRINT_SHEAR
        cu.align_x, cu.align_y = "CENTER", "BOTTOM_BASELINE"
        o = bpy.data.objects.new(cu.name, cu)
        scene.collection.objects.link(o)
        glyphs.append((o, size))
        made.append(o)
        return o

    def fatten(extra):
        for o, size in glyphs:
            o.data.offset = size * 0.075 + extra  # bubble letters
        for o, r in stars:
            o.scale = ((r + extra * 1.6) / r,) * 3
        bpy.context.view_layer.update()

    def place(text, size, overlap, origin):
        """Lays a line out along the tilted baseline through `origin`, each letter rotated with the line."""
        objs = [glyph(ch, size) if ch != " " else None for ch in text]
        fatten(0.0)
        widths = [o.dimensions.x if o else size * 0.28 for o in objs]
        total = sum(widths) - overlap * (len(objs) - 1)
        along = Vector((math.cos(PRINT_TILT), math.sin(PRINT_TILT), 0))
        x = -total / 2
        for o, w in zip(objs, widths):
            c = x + w / 2
            x += w - overlap
            if o is not None:
                o.location = Vector((origin[0], origin[1], 0.0)) + along * c
                o.rotation_euler = (0.0, 0.0, PRINT_TILT)
        return objs

    stars = []
    k = TEDDY_T  # designed for a torso of TEDDY_T 1
    place("SPACE!", 0.0235 * k, 0.0026 * k, (0.0, 0.0))
    bpy.context.view_layer.update()

    # Frame the fattest layer (the outline) with room for the shadow.
    fatten(PRINT_OUTLINE)
    lo = [min((o.matrix_world @ Vector(c))[k] for o in made for c in o.bound_box) for k in range(2)]
    hi = [max((o.matrix_world @ Vector(c))[k] for o in made for c in o.bound_box) for k in range(2)]
    margin = 0.003 * k
    width, height = hi[0] - lo[0] + 2 * margin, hi[1] - lo[1] + 2 * margin
    cam = bpy.data.objects.new("print_cam", bpy.data.cameras.new("print_cam"))
    cam.data.type, cam.data.ortho_scale = "ORTHO", width
    cam.location = ((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, 1.0)
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "FLAT"
    scene.display.shading.color_type = "SINGLE"
    scene.display.shading.single_color = (0.0, 0.0, 0.0)
    scene.display.render_aa = "16"
    scene.render.film_transparent = True
    px = round(40000 / k)  # pixels per metre: 0.025 mm at TEDDY_T 1
    scene.render.resolution_x, scene.render.resolution_y = round(width * px), round(height * px)
    scene.render.resolution_percentage = 100
    layers = {}
    for name, extra in (("outline", PRINT_OUTLINE), ("fill", 0.0)):
        fatten(extra)
        path = PREVIEWS / f"_shirt_print_{name}.png"
        scene.render.filepath = str(path)
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(str(path))
        w, h = img.size
        layers[name] = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)[:, :, 3]
        bpy.data.images.remove(img)
    print(f"shirt print: {width * 1000:.1f} x {height * 1000:.1f} mm")
    for o in made + [cam]:
        bpy.data.objects.remove(o, do_unlink=True)
    scene.render.film_transparent = False
    return layers, width, height


def starfield(shape, rows, mx_per_px, my_per_px, count, seed, wrap_u=True, scale=1.0):
    """Stars for the tee's space print, as (rgb glow, coverage) over a texel grid: tiny dots of slightly different
    tints and brightness, and a few four-point twinkles with long thin rays and a soft halo. mx_per_px(row) and
    my_per_px give the texel size in metres (u across, v up), so stars stay round on the stretched atlas; rows
    limits where they go; scale sizes every star. Drawn into windows around each star, wrapping round the torso's
    seam."""
    h, w = shape
    rng = np.random.default_rng(seed)
    glow = np.zeros((h, w, 3))
    tints = np.array([[1.0, 1.0, 1.0], [0.75, 0.85, 1.0], [1.0, 0.92, 0.7], [0.9, 0.8, 1.0]])
    for k in range(count):
        twinkle = k < count // 9
        r0 = rows[rng.integers(len(rows))]
        c0 = rng.integers(w)
        sx, sy = mx_per_px(r0), my_per_px
        if twinkle:
            core, ray, halo = (scale * rng.uniform(0.0005, 0.0008), scale * rng.uniform(0.0035, 0.0065),
                               scale * rng.uniform(0.0016, 0.0024))
            reach = max(ray, 3 * halo)
        else:
            core = scale * rng.uniform(0.00022, 0.00055)
            reach = 3 * core
        wx, wy = int(reach / sx) + 2, int(reach / sy) + 2
        rr = np.arange(r0 - wy, r0 + wy + 1)
        rr = rr[(rr >= 0) & (rr < h)]
        cc = np.arange(c0 - wx, c0 + wx + 1)
        if not wrap_u:
            cc = cc[(cc >= 0) & (cc < w)]
        dx = (cc - c0)[None, :] * sx
        dy = (rr - r0)[:, None] * sy
        d2 = dx * dx + dy * dy
        tint = tints[rng.integers(len(tints))] * rng.uniform(0.55, 1.0)
        a = np.exp(-d2 / (2 * core * core))
        if twinkle:
            thin = core * 0.35
            rays = np.maximum(np.exp(-dy * dy / (2 * thin * thin)) * np.exp(-np.abs(dx) / (ray * 0.35)),
                              np.exp(-dx * dx / (2 * thin * thin)) * np.exp(-np.abs(dy) / (ray * 0.35)))
            a = np.maximum(a, rays) + 0.35 * np.exp(-d2 / (2 * halo * halo))
            tint = np.array([0.95, 0.97, 1.0])
        block = glow[np.ix_(rr, cc % w)]
        glow[np.ix_(rr, cc % w)] = block + a[:, :, None] * tint[None, None, :]
    cover = np.clip(glow.max(axis=2), 0, 1)
    return np.clip(glow, 0, 1.2), cover


def teddy_textures(print_art, sleeves):
    """The teddy's atlas: fleece fur, a deep-space tee (navy to violet, stars and twinkles all round, the graffiti
    print front and back), brown pads, stitched mouth."""
    layers, pw, ph = print_art
    size = 1024
    v, u = np.mgrid[0:size, 0:size] / size
    rng = np.random.default_rng(RNG_SEED + 4)
    cloth = plush_nap((size, size), RNG_SEED + 14)
    # Fur: the kiwi shark's fuzzy stipple (kiwi_skin's noise): a fine, grainy fleece rather than a smooth nap.
    fuzz = rng.normal(0, 1, (size, size))
    fuzz = (fuzz + np.roll(fuzz, 3, 0) + np.roll(fuzz, 1, 1)) / 3
    fur = np.array([0.50, 0.355, 0.215])   # light caramel
    pad = np.array([0.31, 0.19, 0.10])     # the ear fronts: the darker brown the body used to be
    tan = np.array([0.68, 0.53, 0.36])     # the muzzle, a step lighter than the fur
    white = np.array([0.96, 0.96, 0.94])
    outline = np.array([0.02, 0.015, 0.05])
    pink = np.array([1.0, 0.18, 0.62])
    navy = np.array([0.006, 0.013, 0.115])
    violet = np.array([0.085, 0.02, 0.16])
    colour = fur[None, None, :] * (0.9 + 0.14 * fuzz + 0.1 * cloth)[:, :, None]
    height = cloth * 0.3 + 0.3 * fuzz
    rough = np.full(u.shape, 0.96)
    ao = np.ones(u.shape)

    def paint(mask, rgb, h=None, r=None, a=None):
        nonlocal colour, height, rough, ao
        m = mask[:, :, None]
        colour = colour * (1 - m) + np.asarray(rgb) * m
        if h is not None:
            height = height * (1 - mask) + h * mask
        if r is not None:
            rough = rough * (1 - mask) + r * mask
        if a is not None:
            ao = ao * (1 - mask) + a * mask

    cotton = 0.5 + 0.5 * cloth

    def space_cloth(uu, vv):
        """Navy jersey with soft violet nebula clouds: smooth periodic waves round the body, so no seam shows."""
        neb = (np.sin(2 * np.pi * (2 * uu + 0.13) + 9 * vv) * np.sin(2 * np.pi * (3 * uu + 0.61) - 14 * vv + 1.3)
               + 0.6 * np.sin(2 * np.pi * (5 * uu + 0.37) + 23 * vv + 0.4))
        neb = smoothstep(0.1, 1.2, neb)
        base = navy[None, None, :] * (1 - neb[:, :, None]) + violet[None, None, :] * neb[:, :, None]
        return base * (0.9 + 0.2 * cotton)[:, :, None]

    # Torso (v < 0.5): the tee between hem and neckline.
    torso = v < 0.5
    z = v / 0.5 * TEDDY_TORSO_H
    shirt = torso & (z > TEDDY_HEM) & (z < TEDDY_NECK)
    rows = np.flatnonzero(shirt.any(axis=1))
    shirt_rgb = space_cloth(u, v)
    # Stars all round the tee, sized in metres on the body (a texel is wider round the body than it is tall).
    texel_h = TEDDY_TORSO_H / 0.5 / size
    glow, star_cov = starfield((size, size), rows,
                               lambda r: 2 * np.pi * float(np.interp((r / size) / 0.5 * TEDDY_TORSO_H, *zip(*TEDDY_TORSO))) / size,
                               texel_h, 230, RNG_SEED + 21, scale=TEDDY_T)
    # The print, front and back, supersampled 3x3 into each texel. By angle at the print centre's radius, not arc
    # length at each height: the torso narrows toward the neck, and arc length there would fan the letters out.
    ss = 3
    cov = {name: np.zeros(u.shape) for name in ("fill", "outline", "shadow")}
    ch, cw = layers["fill"].shape
    r_print = float(np.interp(TEDDY_PRINT_Z, *zip(*TEDDY_TORSO)))
    for dy in range(ss):
        for dx in range(ss):
            uu = (np.arange(size) + (dx + 0.5) / ss) / size
            vv = (rows + (dy + 0.5) / ss) / size
            U, V = np.meshgrid(uu, vv)
            zz = V / 0.5 * TEDDY_TORSO_H
            a = -np.pi / 2 + 2 * np.pi * U
            for facing in (0.0, np.pi):
                sx = np.angle(np.exp(1j * (a - facing))) * r_print
                for name, layer, (ox, oy) in (("fill", "fill", (0, 0)), ("outline", "outline", (0, 0)),
                                              ("shadow", "outline", PRINT_SHADOW)):
                    mx = ((sx - ox) / pw + 0.5) * cw
                    my = ((zz - TEDDY_PRINT_Z - oy) / ph + 0.5) * ch
                    ok = (mx >= 0) & (mx < cw) & (my >= 0) & (my < ch)
                    sample = np.zeros(U.shape)
                    sample[ok] = layers[layer][my[ok].astype(int), mx[ok].astype(int)]
                    cov[name][rows, :] += sample / (ss * ss)
    for name in cov:
        cov[name] = np.clip(cov[name], 0, 1) * shirt
    # Seams and stitching: side seams at u 0 and 0.5; a turned hem at the bottom and the same at the neckline, each
    # a fold at the edge and a dashed stitch line in from it.
    side_seam = smoothstep(0.004, 0.0, np.minimum(np.abs(u - 0.5), np.minimum(u, 1 - u))) * shirt
    dashes = (u * 200) % 1 < 0.62
    k = TEDDY_T
    hem_stitch = ((np.abs(z - (TEDDY_HEM + 0.0042 * k)) < 0.0006 * k) | (np.abs(z - (TEDDY_NECK - 0.0042 * k)) < 0.0006 * k)) \
        & dashes & shirt
    hem_fold = (smoothstep(0.0016 * k, 0.0, z - TEDDY_HEM) + smoothstep(0.0016 * k, 0.0, TEDDY_NECK - z)) * shirt
    # Soft folds: a few wide, shallow wrinkles across the tummy and under the arms.
    folds = (np.sin(z / k * 900 + 3 * np.sin(u * 2 * np.pi * 2)) * smoothstep(0.06 * k, 0.03 * k, z)
             + 0.7 * np.sin(u * 2 * np.pi * 9 + z / k * 300) * smoothstep(0.07 * k, 0.09 * k, z)) * 0.5
    shirt_h = 0.12 * cotton + 0.10 * folds - 0.3 * side_seam - 0.35 * hem_stitch - 0.25 * hem_fold
    stitch = np.array([0.30, 0.32, 0.48])
    shirt_c = shirt_rgb * (1 - 0.15 * side_seam - 0.10 * hem_fold + 0.06 * folds)[:, :, None]
    shirt_c = shirt_c * (1 - hem_stitch[:, :, None]) + stitch * hem_stitch[:, :, None]
    shirt_c = shirt_c + glow   # the stars, on top of the cloth
    paint(shirt.astype(float), shirt_c, shirt_h, 0.86, 1.0)
    # The print: hot-pink shadow, dark outline, white fill, a slightly glossy raised ink.
    ink_h = shirt_h + 0.30
    paint(cov["shadow"] * (1 - cov["outline"]), pink[None, None, :] * (0.9 + 0.1 * cotton)[:, :, None], ink_h, 0.6)
    paint(cov["outline"], outline, ink_h + 0.05, 0.6)
    paint(cov["fill"], white[None, None, :] * (0.95 + 0.05 * cotton)[:, :, None], ink_h + 0.12, 0.55)

    # Muzzle (u 0.5..0.75, v 0.5..0.75): lighter tan, a stitched mouth below the nose.
    muzzle = (u >= 0.5) & (u < 0.75) & (v >= 0.5) & (v < 0.75)
    ma = -np.pi + 2 * np.pi * (u - 0.5) / 0.25
    mp = -np.pi / 2 + np.pi * (v - 0.5) / 0.25
    paint(muzzle.astype(float), tan[None, None, :] * (0.92 + 0.12 * fuzz + 0.1 * cloth)[:, :, None], None, 0.95)
    thread = 0.045
    drop = (np.abs(ma) < thread) & (mp < 0.30) & (mp > -0.12)
    smile = np.zeros(u.shape, dtype=bool)
    for side in (1, -1):
        d = np.hypot(ma - side * 0.27, (mp + 0.12) * 1.15)
        smile |= (np.abs(d - 0.27) < thread) & (mp < -0.12)
    mouth = (drop | smile) & muzzle
    paint(mouth.astype(float), np.array([0.09, 0.05, 0.03]), -0.4, 0.8, 0.75)
    # Ears (u 0.75..1, v 0.5..0.75): the front (+X) disc a darker brown.
    ear = (u >= 0.75) & (v >= 0.5) & (v < 0.75)
    ea = -np.pi + 2 * np.pi * (u - 0.75) / 0.25
    ep = -np.pi / 2 + np.pi * (v - 0.5) / 0.25
    inner = smoothstep(1.0, 0.85, np.hypot(ea / 1.05, ep / 0.95)) * ear
    paint(inner, pad[None, None, :] * (0.9 + 0.14 * fuzz + 0.1 * cloth)[:, :, None], None, None, 0.85)
    # Arms (u 0..0.12 the +Y arm, 0.12..0.24 the -Y arm, along; v 0.84..1 around): a short space-print cap sleeve
    # with a hem.
    arm = (u < 0.24) & (v >= 0.84)
    t = np.where(u < 0.12, u, u - 0.12) / 0.12
    end = np.where(u < 0.12, sleeves[0], sleeves[1])
    sleeve = arm & (t < end)
    sleeve_stitch = sleeve & (np.abs(t - (end - 0.05)) < 0.012) & ((((v - 0.84) / 0.16) * 60) % 1 < 0.62)
    sleeve_c = space_cloth(u * 3.0, v * 4.0)
    sleeve_c = sleeve_c * (1 - sleeve_stitch[:, :, None]) + stitch * sleeve_stitch[:, :, None]
    paint(sleeve.astype(float), sleeve_c, 0.12 * cotton - 0.35 * sleeve_stitch, 0.86)
    # Paws and feet are plain fur, like the rest of the body.
    # Eyes and nose (u 0.5..0.7, v 0.87..1): glossy black.
    beads = (u >= 0.5) & (u < 0.7) & (v >= 0.87)
    paint(beads.astype(float), np.array([0.015, 0.015, 0.018]), 0.0, 0.12, 1.0)
    return {"Diffuse": save_png("FloatyTeddyBear_Diffuse", rgba(np.clip(colour, 0, 1)), False),
            "Normal": save_png("FloatyTeddyBear_Normal", normal_map(height, 3.0), True),
            "ORM": save_png("FloatyTeddyBear_ORM", np.dstack((ao, rough, np.zeros_like(u), np.ones_like(u))), True)}


# ------------------------------------------------------------------------------------------------------ Wide Dean
# An astronaut plushie: a teddy-sized body in a white plush EVA suit (belt, gloves, boots, collar, a little backpack)
# under an ultra-wide off-white fur helmet with a chunky brim round a face opening, the owner's face photo
# (art/source/wide_dean_face.png) printed on a panel set back in it, stretched to the opening. Shaped over render
# rounds with the owner (art/wide_dean_preview.py renders just this one, in about 10 s).

DEAN_PHOTO = Path(__file__).resolve().parent / "source" / "wide_dean_face.png"
DEAN_SCALE = TEDDY_SCALE            # everything below is before this, like the teddy
DEAN_TORSO_H = TEDDY_TORSO_H        # the teddy's torso (limb() fits arms and legs to it)
DEAN_HEAD_R = (0.030, 0.138, 0.0363)    # the head's half depth, half width, half height
DEAN_HEAD_SINK = 0.008                 # how far the head sits down onto the torso
DEAN_HEAD_C = Vector((0.0, 0.0, DEAN_TORSO_H - DEAN_HEAD_SINK + DEAN_HEAD_R[2]))
DEAN_FACE_W, DEAN_FACE_H = 0.74, 0.72       # the helmet's face opening: its half extent, as fractions of DEAN_HEAD_R
DEAN_FACE_SQUARE = 3.0                 # the opening's outline: 2 an ellipse, higher squarer
DEAN_FACE_INSET = 0.0055               # how far the face's rim sits back inside the opening (under the brim)
DEAN_FACE_BULGE = 0.0120               # how far the face's middle bulges forward of its rim (a spheroid cap): the
                                       # sun and the cabin light reach a rounded face better than a flat recessed one
DEAN_BRIM_R = 0.0060                   # the plush brim round the opening: its tube radius
DEAN_BRIM_SINK = 0.60                  # how far the brim's centre line sits below the helmet surface (fraction of
                                       # DEAN_BRIM_R): it stands 0.4 R proud, low enough to shade the face little
DEAN_BRIM_TOP_PULL = 0.18              # how much further back over the head the brim runs along the top of the
                                       # opening (radians of the head's angle from the front, fading to none at the
                                       # sides), so it does not shade the eyes; there the face meets the helmet flush
DEAN_FACE_CROP = (268, 350, 860, 1025) # the face in the photo: x0, y0, x1, y1, pixels from the top left
DEAN_FACE_FIT = (0.86, 0.74)           # the crop fills this much of the opening (the brim covers its rim)
DEAN_FACE_SHIFT = 0.34                 # moves the photo right (fraction of the opening's half width): the nose to the middle
DEAN_FACE_LIFT = 1.2                   # brightens the photo (its studio light is dim)
DEAN_FACE_EVEN, DEAN_FACE_EVEN_R = 0.55, 120  # how much of the light's fall-off across the face to take out, and over what radius
DEAN_ARM_WIDE, DEAN_ARM_REACH = 0.8, 0.032  # arm thickness and how far the glove's tip reaches past the body
DEAN_BOOT_R = (0.0145, 0.0105, 0.0095)
DEAN_PACK_R = (0.0085, 0.0170, 0.0170) # the backpack's half depth, width, height
DEAN_PACK_Z = 0.030

DEAN_FUR = np.array([0.86, 0.84, 0.78])      # off-white plush
DEAN_SUIT = np.array([0.93, 0.93, 0.91])     # the EVA suit's white
DEAN_GREY = np.array([0.55, 0.57, 0.60])     # gloves, boots, collar, pack details
DEAN_DARK = np.array([0.10, 0.10, 0.11])     # belt, cuffs, soles


def superellipsoid(builder, centre, radii, power, lat, lon, u_range, v_range, basis):
    """A rounded box (power < 1 is boxier), UV like make_indicators.ellipsoid: the +basis[0] face mid u_range."""
    c = Vector(centre)
    ex, ey, ez = basis
    sp = lambda x: math.copysign(abs(x) ** power, x)

    def at(phi, a):
        return c + ex * (radii[0] * sp(math.cos(phi)) * sp(math.cos(a))) + \
            ey * (radii[1] * sp(math.cos(phi)) * sp(math.sin(a))) + ez * (radii[2] * sp(math.sin(phi)))
    rings, uvs = [], []
    for i in range(1, lat):
        phi = math.pi * i / lat - math.pi / 2
        rings.append([at(phi, -math.pi + 2 * math.pi * j / lon) for j in range(lon)])
    for i in range(1, lat + 1):
        v = v_range[0] + (v_range[1] - v_range[0]) * i / lat
        uvs.append([(u_range[0] + (u_range[1] - u_range[0]) * j / lon, v) for j in range(lon + 1)])
    mid_u = (u_range[0] + u_range[1]) / 2
    return builder.piece(rings, uvs, cap_start=(at(-math.pi / 2, 0), (mid_u, v_range[0])),
                         cap_end=(at(math.pi / 2, 0), (mid_u, v_range[1])))


def dean_opening(psi):
    """The face opening's outline at angle psi round the +X axis: (Y, Z) on the unit sphere (times DEAN_HEAD_R)."""
    c, s = math.cos(psi), math.sin(psi)
    e = 2 / DEAN_FACE_SQUARE
    return DEAN_FACE_W * math.copysign(abs(c) ** e, c), DEAN_FACE_H * math.copysign(abs(s) ** e, s)


def dean_top(psi):
    """How much of the opening's top edge this is: 1 at the top, fading to 0 at the sides and below."""
    return max(0.0, math.sin(psi)) ** 2


def dean_brim_theta(t0, psi):
    """The brim's angle from the front at psi, given the opening's t0: pulled back along the top."""
    return t0 + DEAN_BRIM_TOP_PULL * dean_top(psi)


def dean_head_point(theta, psi, inset=0.0):
    """The point at angle theta from the head's +X (front) axis and psi round it, toward the opening's outline."""
    y, z = dean_opening(psi)
    n = math.hypot(y, z)
    return DEAN_HEAD_C + Vector((DEAN_HEAD_R[0] * math.cos(theta) - inset, DEAN_HEAD_R[1] * math.sin(theta) * y / n,
                            DEAN_HEAD_R[2] * math.sin(theta) * z / n))


def dean_helmet(b):
    """The fur helmet with a face-shaped opening at the front, the face set back in it, and a chunky plush brim
    round the opening. UV: the shell u 0..1 round, v 0.5..0.75 from the opening back; the face panel v 0.75..1,
    mapped flat (u across, v up); the brim u 0.5..1 along, v 0.3..0.5 round."""
    around, rows, face_rows = 160, 28, 14
    psis = [2 * math.pi * j / around for j in range(around)]
    th0 = [math.asin(min(math.hypot(*dean_opening(p)), 0.999)) for p in psis]
    rings = [[dean_head_point(t0 + (math.pi - t0) * (1 - math.cos(math.pi * i / rows)) / 2 * (i < rows) +
                         (math.pi - t0) * (i == rows), p) for t0, p in zip(th0, psis)] for i in range(rows)]
    uvs = [[(j / around, 0.5 + 0.25 * i / rows) for j in range(around + 1)] for i in range(rows)]
    b.piece(rings, uvs, cap_end=(DEAN_HEAD_C - Vector((DEAN_HEAD_R[0], 0, 0)), (0.5, 0.75)))
    # The face panel: rings shrinking from just past the opening (hidden under the brim) to the middle, bulging
    # forward towards the middle.
    reach = 1.04
    rings, uvs = [], []
    # Along the top the brim is pulled back, so the face's rim there comes up flush with the helmet and stops at the
    # opening (dean_top fades it to the sides).
    for k in range(face_rows, 0, -1):
        ring, uv, fs = [], [], []
        for p in psis:
            top = dean_top(p)
            f = (reach - (reach - 1) * top) * k / face_rows
            fs.append(f)
            y, z = dean_opening(p)
            y, z = y * f, z * f
            x = math.sqrt(max(1 - y * y - z * z, 0.0))
            bulge = DEAN_FACE_BULGE * math.sqrt(max(1 - f * f, 0.0))
            # Only the outer part of the face rises to meet the helmet (else its middle would tilt).
            rise = top * min(max((f - 0.55) / 0.45, 0.0), 1.0) ** 2
            ring.append(DEAN_HEAD_C + Vector((DEAN_HEAD_R[0] * x - DEAN_FACE_INSET * (1 - rise) + bulge,
                                              DEAN_HEAD_R[1] * y, DEAN_HEAD_R[2] * z)))
        rings.append(ring)
        for j in range(around + 1):
            y, z = dean_opening(psis[j % around])
            f = fs[j % around]
            uv.append((0.5 + 0.5 * y * f / (DEAN_FACE_W * reach), 0.875 + 0.125 * z * f / (DEAN_FACE_H * reach)))
        uvs.append(uv)
    centre = DEAN_HEAD_C + Vector((DEAN_HEAD_R[0] - DEAN_FACE_INSET + DEAN_FACE_BULGE, 0, 0))
    b.piece(rings, uvs, cap_end=(centre, (0.5, 0.875)))
    # The brim: a fat tube along the opening, its centre DEAN_BRIM_SINK of its radius into the helmet.
    path = []
    for t0, p in zip(th0, psis):
        q = dean_head_point(dean_brim_theta(t0, p), p)
        normal = Vector(((q - DEAN_HEAD_C)[k] / DEAN_HEAD_R[k] ** 2 for k in range(3))).normalized()
        path.append(q - normal * DEAN_BRIM_R * DEAN_BRIM_SINK)
    tube(b, path, DEAN_BRIM_R, 16, True, (0.5, 1.0), (0.3, 0.5))


# Atlas (2048 square): v 0.5..1 the head; v < 0.25 torso (u < 0.5), arms (0.5..0.75), boots (0.75..1);
# v 0.25..0.5 backpack (u < 0.25), its discs (0.25..0.375, v < 0.375), the collar (u 0.5..1, v < 0.3).
def wide_dean():
    b = Builder()
    around = 48
    zs = [DEAN_TORSO_H * (0.004 + 0.992 * (1 - math.cos(math.pi * i / 29)) / 2) for i in range(30)]
    rings = [[Vector((math.cos(a) * teddy_radius(z), math.sin(a) * teddy_radius(z), z))
              for a in (-math.pi / 2 + 2 * math.pi * j / around for j in range(around))] for z in zs]
    uvs = [[(0.5 * j / around, 0.25 * z / DEAN_TORSO_H) for j in range(around + 1)] for z in zs]
    b.piece(rings, uvs, cap_start=(Vector((0, 0, 0)), (0.25, 0.0)), cap_end=(Vector((0, 0, DEAN_TORSO_H)), (0.25, 0.25)))
    dean_helmet(b)
    # The suit's collar ring where the head sits on the body.
    cz = DEAN_TORSO_H - DEAN_HEAD_SINK + 0.001
    cr = teddy_radius(cz) + 0.0005
    tube(b, [(cr * math.cos(a), cr * math.sin(a), cz) for a in (2 * math.pi * k / 40 for k in range(40))],
            0.0034, 12, True, (0.5, 1.0), (0.25, 0.3))
    # Arms: hanging down and out under the head, tapering from the shoulder to round gloves.
    paw_r, neck = 0.0145 * DEAN_ARM_WIDE, 0.0052 * DEAN_ARM_WIDE
    gloves, paws, boots = [], [], []
    for side, u_range in ((1, (0.5, 0.625)), (-1, (0.625, 0.75))):
        s = Vector((0.0, side * 0.012, 0.040)) * (TEDDY_T / 0.5)
        d = Vector((0.012, side * 0.05, -0.024)).normalized()
        out = limb_exit(s, s + d)
        least = paw_r + math.sqrt(paw_r ** 2 - neck ** 2) + 0.002
        e = s + d * (out + max(DEAN_ARM_REACH, least))
        _, length = limb(b, s, e, neck, paw_r, u_range, (0.0, 0.25))
        gloves.append((length - 1.25 * paw_r) / length)
        paws.append(e - (e - s).normalized() * paw_r)
    # Boots: round, a little long, sunk a third into the body.
    for side, u_range in ((1, (0.75, 0.875)), (-1, (0.875, 1.0))):
        s = Vector((0.0, side * 0.011, 0.006))
        d = Vector((0.0, side * 0.42, -1.0)).normalized()
        c = s + d * (limb_exit(s, s + d) + DEAN_BOOT_R[2] * 0.35) + Vector((0.004, 0, 0))
        ellipsoid(b, c, DEAN_BOOT_R, 14, 28, u_range, (0.0, 0.25))
        boots.append(c)
    # The backpack, on the back, its UV front (mid u) the face that looks backwards; two round valves on top.
    px = -teddy_radius(DEAN_PACK_Z) - DEAN_PACK_R[0] * 0.55
    back = (Vector((-1, 0, 0)), Vector((0, -1, 0)), Vector((0, 0, 1)))
    superellipsoid(b, (px, 0.0, DEAN_PACK_Z), DEAN_PACK_R, 0.45, 20, 40, (0.0, 0.25), (0.25, 0.5), back)
    for side, u_range in ((1, (0.25, 0.3125)), (-1, (0.3125, 0.375))):
        c = Vector((px - DEAN_PACK_R[0] * 0.95, side * DEAN_PACK_R[1] * 0.55, DEAN_PACK_Z + DEAN_PACK_R[2] * 0.55))
        ellipsoid(b, c, (0.0025, 0.0052, 0.0052), 10, 20, u_range, (0.25, 0.375), basis=back)
    obj, centre = b.finish("WideDean")
    obj.data.transform(Matrix.Scale(DEAN_SCALE, 4))

    def scaled(points):
        return [(Vector(p) - centre) * DEAN_SCALE for p in points]
    # Colliders: the body with arms, boots and pack; the helmet with its brim.
    body = [Vector((math.cos(a) * teddy_radius(z), math.sin(a) * teddy_radius(z), z))
            for z in (DEAN_TORSO_H * h for h in (0.02, 0.2, 0.4, 0.6, 0.8)) for a in (2 * math.pi * j / 12 for j in range(12))]
    body += [Vector((0, 0, 0))]
    body += [c + Vector((dx * DEAN_BOOT_R[0], dy * DEAN_BOOT_R[1], dz * DEAN_BOOT_R[2]))
             for c in boots for dx in (-0.8, 0.85) for dy in (-0.8, 0.8) for dz in (-0.8, 0.8)]
    body += [p + Vector((dx, dy, dz)) * paw_r for p in paws for dx in (-0.8, 0.8) for dy in (-0.8, 0.8) for dz in (-0.8, 0.8)]
    body += [Vector((px + dx * DEAN_PACK_R[0], dy * DEAN_PACK_R[1], DEAN_PACK_Z + dz * DEAN_PACK_R[2]))
             for dx in (-0.9, 0.9) for dy in (-0.85, 0.85) for dz in (-0.85, 0.85)]
    head = [dean_head_point(t, 2 * math.pi * j / 16) for t in (0.0, 0.7, 1.25, math.pi / 2, 1.9, 2.45, math.pi)
            for j in range(16)]
    for j in range(16):
        psi = 2 * math.pi * j / 16
        q = dean_head_point(dean_brim_theta(math.asin(min(math.hypot(*dean_opening(psi)), 0.999)), psi), psi)
        normal = Vector(((q - DEAN_HEAD_C)[k] / DEAN_HEAD_R[k] ** 2 for k in range(3))).normalized()
        head.append(q + normal * DEAN_BRIM_R * (1 - DEAN_BRIM_SINK))
    head.append(DEAN_HEAD_C + Vector((DEAN_HEAD_R[0] - DEAN_FACE_INSET + DEAN_FACE_BULGE, 0, 0)))
    return obj, {"WideDeanBody": scaled(body), "WideDeanHead": scaled(head)}, dict(gloves=gloves)


def dean_photo():
    img = bpy.data.images.load(str(DEAN_PHOTO))
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)[::-1, :, :3]  # row 0 = top
    bpy.data.images.remove(img)
    # The photo's dark backdrop shows left of the jaw: per row, carry the cheek's edge colour (smoothed down the
    # rows, so it doesn't streak) out over it. (The shadowed right cheek is dark too, so only the left side.)
    lum = px @ np.array([0.3, 0.59, 0.11], dtype=np.float32)
    h = px.shape[0]
    first = np.array([np.argmax(lum[r] > 0.24) if (lum[r] > 0.24).any() else 0 for r in range(h)])
    first = np.array([first[max(r - 12, 0):r + 13].max() for r in range(h)]) + 4
    edge = np.array([px[r, first[r]:first[r] + 10].mean(axis=0) for r in range(h)])
    edge = np.array([edge[max(r - 8, 0):r + 9].mean(axis=0) for r in range(h)])
    for r in range(h):
        px[r, :first[r]] = edge[r]
    # Even out the studio light (one side of the face is in shadow): divide by a heavily blurred brightness.
    lum = px @ np.array([0.3, 0.59, 0.11], dtype=np.float32)
    blur = lum
    for axis in (0, 1, 0, 1):
        c = np.cumsum(np.pad(blur, [(DEAN_FACE_EVEN_R + 1, DEAN_FACE_EVEN_R)] * 1 + [(0, 0)] if axis == 0 else
                             [(0, 0), (DEAN_FACE_EVEN_R + 1, DEAN_FACE_EVEN_R)], mode="edge"), axis=axis)
        blur = ((c[2 * DEAN_FACE_EVEN_R + 1:] - c[:-2 * DEAN_FACE_EVEN_R - 1]) if axis == 0 else
                (c[:, 2 * DEAN_FACE_EVEN_R + 1:] - c[:, :-2 * DEAN_FACE_EVEN_R - 1])) / (2 * DEAN_FACE_EVEN_R + 1)
    x0, y0, x1, y1 = DEAN_FACE_CROP
    target = np.median(blur[y0:y1, x0:x1])
    gain = (target / np.maximum(blur, 0.02)) ** DEAN_FACE_EVEN
    return np.clip(px * gain[:, :, None], 0, 1)


def sample_image(img, x, y):
    """Bilinear lookup, x and y in pixels (y from the top)."""
    h, w, _ = img.shape
    x = np.clip(x, 0, w - 1.001)
    y = np.clip(y, 0, h - 1.001)
    x0, y0 = np.floor(x).astype(int), np.floor(y).astype(int)
    fx, fy = (x - x0)[..., None], (y - y0)[..., None]
    return (img[y0, x0] * (1 - fx) * (1 - fy) + img[y0, x0 + 1] * fx * (1 - fy)
            + img[y0 + 1, x0] * (1 - fx) * fy + img[y0 + 1, x0 + 1] * fx * fy)


def wide_dean_textures(info):
    size = 2048
    v, u = (np.mgrid[0:size, 0:size] + 0.5) / size
    rng = np.random.default_rng(RNG_SEED + 40)
    cloth = plush_nap((size, size), RNG_SEED + 41)
    fuzz = rng.normal(0, 1, (size, size))
    fuzz = (fuzz + np.roll(fuzz, 3, 0) + np.roll(fuzz, 1, 1)) / 3
    shade = (0.92 + 0.08 * fuzz + 0.06 * cloth)[:, :, None]
    colour = DEAN_SUIT[None, None, :] * shade
    height = 0.3 * cloth + 0.2 * fuzz
    rough = np.full(u.shape, 0.92)
    ao = np.ones(u.shape)

    def paint(mask, rgb, h=None, r=None, a=None):
        nonlocal colour, height, rough, ao
        m = mask[:, :, None]
        rgb = np.asarray(rgb)
        if rgb.ndim == 1:
            rgb = rgb[None, None, :] * shade
        colour = colour * (1 - m) + rgb * m
        if h is not None:
            height = height * (1 - mask) + h * mask
        if r is not None:
            rough = rough * (1 - mask) + r * mask
        if a is not None:
            ao = ao * (1 - mask) + a * mask

    # Helmet shell and brim: off-white fur with a longer stipple (the brim's along its length: its texels are
    # about 10x finer round the tube than along it, so its noise is smoothed round only).
    shell = (v >= 0.5) & (v < 0.75)
    paint(shell.astype(float), DEAN_FUR, 0.3 * cloth + 0.45 * fuzz, 0.97)
    brim = (u >= 0.5) & (v >= 0.3) & (v < 0.5)
    bf = rng.normal(0, 1, (size, size))
    for _ in range(3):
        bf = (bf + np.roll(bf, 1, 0) + np.roll(bf, -1, 0) + np.roll(bf, 2, 0) + np.roll(bf, -2, 0)) / 5
    bf /= bf.std()
    paint(brim.astype(float), DEAN_FUR[None, None, :] * (0.95 + 0.04 * bf)[:, :, None], 0.12 * bf, 0.97)
    # The face: the photo printed flat across the panel, a soft shade just inside the brim.
    face = v >= 0.75
    fy = (u - 0.5) / 0.5 * 1.04
    fz = (v - 0.875) / 0.125 * 1.04
    x0, y0, x1, y1 = DEAN_FACE_CROP
    # Past the crop: smear its edge, except above it, where the photo goes on (forehead and hair, which show now the
    # brim is pulled back along the top).
    px, pz = np.clip((fy - DEAN_FACE_SHIFT) / DEAN_FACE_FIT[0], -1.8, 1), np.clip(fz / DEAN_FACE_FIT[1], -1, 1.6)
    pic = sample_image(dean_photo(), x0 + (px * 0.5 + 0.5) * (x1 - x0), y0 + (0.5 - pz * 0.5) * (y1 - y0))
    pic = np.clip(pic * DEAN_FACE_LIFT, 0, 1) * (0.95 + 0.05 * fuzz + 0.03 * cloth)[:, :, None]
    edge = (np.abs(fy / 1.0) ** DEAN_FACE_SQUARE + np.abs(fz / 1.0) ** DEAN_FACE_SQUARE) ** (1 / DEAN_FACE_SQUARE)
    top = np.clip(fz, 0, 1) ** 2  # no shade along the top, where no brim overhangs
    paint(face.astype(float), pic, 0.25 * cloth + 0.12 * fuzz, 0.9, (1 - 0.35 * smoothstep(0.86, 1.0, edge) * (1 - top)))
    # Torso: plain suit white with a dark belt and seams down the sides.
    torso = (u < 0.5) & (v < 0.25)
    ta = -np.pi / 2 + 2 * np.pi * u / 0.5
    ta = (ta + np.pi) % (2 * np.pi) - np.pi
    tz = v / 0.25 * DEAN_TORSO_H
    belt = torso & (tz > 0.20 * DEAN_TORSO_H) & (tz < 0.30 * DEAN_TORSO_H)
    paint(belt.astype(float), DEAN_DARK, 0.1 * cloth, 0.8, 0.9)
    seam = torso & ((np.abs(np.abs(ta) - np.pi / 2) < 0.03) & ~belt)
    paint(seam.astype(float) * 0.6, DEAN_SUIT * 0.7, 0.05, None, 0.85)
    # Arms: gloves with a dark cuff.
    arm = (u >= 0.5) & (u < 0.75) & (v < 0.25)
    t = np.where(u < 0.625, u - 0.5, u - 0.625) / 0.125
    g = np.where(u < 0.625, info["gloves"][0], info["gloves"][1])
    paint((arm & (t >= g)).astype(float), DEAN_GREY, None, 0.88)
    paint((arm & (t >= g - 0.06) & (t < g)).astype(float), DEAN_DARK, 0.2, 0.8)
    # Boots: grey with a dark sole.
    boot = (u >= 0.75) & (v < 0.25)
    bphi = -np.pi / 2 + np.pi * v / 0.25
    paint(boot.astype(float), DEAN_GREY, None, 0.88)
    paint((boot & (bphi < -0.75)).astype(float), DEAN_DARK, 0.1, 0.8)
    # Backpack: white, grey sides, a dark port low on its back.
    pack = (u < 0.25) & (v >= 0.25) & (v < 0.5)
    pa = -np.pi + 2 * np.pi * u / 0.25
    pphi = -np.pi / 2 + np.pi * (v - 0.25) / 0.25
    sp = lambda x: np.sign(x) * np.abs(x) ** 0.45
    pX, pY, pZ = sp(np.cos(pphi)) * sp(np.cos(pa)), sp(np.cos(pphi)) * sp(np.sin(pa)), sp(np.sin(pphi))
    paint((pack & (pX < 0.6) & (np.abs(pY) > 0.7)).astype(float), DEAN_GREY, None, 0.88)
    paint((pack & (pX > 0.6) & (np.abs(pY) < 0.2) & (pZ > -0.62) & (pZ < -0.3)).astype(float), DEAN_DARK, 0.1, 0.7)
    stripe = pack & (pX > 0.6) & (np.abs(pZ - 0.05) < 0.06)
    paint(stripe.astype(float), DEAN_GREY, None, 0.88)
    # The pack's valves and the collar: grey.
    paint(((u >= 0.25) & (u < 0.375) & (v >= 0.25) & (v < 0.375)).astype(float), DEAN_GREY, 0.4, 0.8)
    paint(((u >= 0.5) & (v >= 0.25) & (v < 0.3)).astype(float), DEAN_GREY, 0.4, 0.85)
    return {"Diffuse": save_png("FloatyWideDean_Diffuse", rgba(np.clip(colour, 0, 1)), False),
            # The normal map at half size (the fur is fine either way; 2048 made a 12 MB file): the same slopes.
            "Normal": save_png("FloatyWideDean_Normal",
                               normal_map(height.reshape(size // 2, 2, size // 2, 2).mean(axis=(1, 3)), 1.5), True),
            "ORM": save_png("FloatyWideDean_ORM", np.dstack((ao, rough, np.zeros_like(u), np.ones_like(u))), True)}


def wide_dean_previews(obj, material_, camo):
    """Wide Dean's six views, and art/previews/wide-dean.png, a sheet of them."""
    r = math.radians
    shots = [("wide-dean-front", -90, 0.50, (0.0, -1.0, 0.1)), ("wide-dean-34", -55, 0.50, (0.0, -1.0, 0.25)),
             ("wide-dean-side", 0, 0.42, (0.0, -1.0, 0.15)), ("wide-dean-back", 110, 0.50, (0.0, -1.0, 0.25)),
             ("wide-dean-low", -70, 0.42, (0.0, -1.0, -0.6)), ("wide-dean-face", -90, 0.30, (0.0, -1.0, 0.05))]
    scene = bpy.context.scene
    size = scene.render.resolution_x, scene.render.resolution_y
    scene.render.resolution_x, scene.render.resolution_y = 960, 640
    for name, turn, dist, view in shots:
        shoot(name, [(obj, material_, (0, 0, 0), (0.0, 0.0, r(turn)))], camo, dist, view=view)
    scene.render.resolution_x, scene.render.resolution_y = size
    tiles = []
    for name, *_ in shots:
        img = bpy.data.images.load(str(PREVIEWS / (name + ".png")))
        w, h = img.size
        tiles.append(np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4))
        bpy.data.images.remove(img)
    h, w, _ = tiles[0].shape
    out = np.ones((2 * h, 3 * w, 4), dtype=np.float32)
    for k, t in enumerate(tiles):
        row, col = 1 - k // 3, k % 3   # Blender's row 0 is the bottom
        out[row * h:(row + 1) * h, col * w:(col + 1) * w] = t
    img = bpy.data.images.new("wide-dean-sheet", width=3 * w, height=2 * h, alpha=True)
    img.pixels.foreach_set(out.ravel())
    img.filepath_raw = str(PREVIEWS / "wide-dean.png")
    img.file_format = "PNG"
    img.save()


# ---------------------------------------------------------------------------------------------- export, preview

def glb_export(objects, path):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.export_scene.gltf(filepath=str(path), export_format="GLB", use_selection=True, export_yup=False,
                              export_animations=False, export_skins=False, export_morph=False,
                              export_tangents=True, export_materials="NONE", export_apply=True)


def hull_object(name, points):
    bm = bmesh.new()
    verts = [bm.verts.new(p) for p in points]
    result = bmesh.ops.convex_hull(bm, input=verts)
    loose = {g for g in result["geom_interior"] + result["geom_unused"] if isinstance(g, bmesh.types.BMVert)}
    bmesh.ops.delete(bm, geom=list(loose), context="VERTS")
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    mesh = bpy.data.meshes.new("_ColMesh_" + PREFIX + name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(mesh.name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def material(name, maps):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    shader = nodes["Principled BSDF"]
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = maps[0]
    links.new(tex.outputs["Color"], shader.inputs["Base Color"])
    nmap = nodes.new("ShaderNodeNormalMap")
    ntex = nodes.new("ShaderNodeTexImage")
    ntex.image = maps[1]
    links.new(ntex.outputs["Color"], nmap.inputs["Color"])
    links.new(nmap.outputs["Normal"], shader.inputs["Normal"])
    otex = nodes.new("ShaderNodeTexImage")
    otex.image = maps[2]
    sep = nodes.new("ShaderNodeSeparateColor")
    links.new(otex.outputs["Color"], sep.inputs["Color"])
    links.new(sep.outputs["Green"], shader.inputs["Roughness"])
    links.new(sep.outputs["Blue"], shader.inputs["Metallic"])
    mat.use_backface_culling = True
    return mat


def studio():
    scene = bpy.context.scene
    world = bpy.data.worlds.new("studio")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.36, 0.39, 0.44, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.35
    scene.world = world
    for name, loc, power in (("key", (0.3, -0.4, 0.5), 9), ("fill", (-0.45, -0.2, 0.15), 3.5),
                             ("rim", (0.0, 0.5, 0.35), 6)):
        light = bpy.data.lights.new(name, "AREA")
        light.energy, light.size = power, 0.35
        o = bpy.data.objects.new(name, light)
        o.location = loc
        o.rotation_euler = (-Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(o)
    cam = bpy.data.cameras.new("cam")
    cam.lens = 60
    camo = bpy.data.objects.new("cam", cam)
    scene.collection.objects.link(camo)
    scene.camera = camo
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    scene.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "CYCLES"
    scene.render.resolution_x, scene.render.resolution_y = 900, 700
    scene.render.image_settings.file_format = "PNG"
    scene.view_settings.view_transform = "Standard"
    return camo


def shoot(name, items, camo, distance, view=(0.0, -1.0, 0.45)):
    """items: (object, material, location, rotation); the camera looks at the origin from `view` at `distance`."""
    scene = bpy.context.scene
    copies = []
    for obj, mat, loc, rot in items:
        copy = bpy.data.objects.new(obj.name + "_preview", obj.data.copy())
        copy.data.materials.append(mat)
        copy.location, copy.rotation_euler = loc, rot
        scene.collection.objects.link(copy)
        copies.append(copy)
    camo.location = Vector(view).normalized() * distance
    camo.rotation_euler = (-camo.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = str(PREVIEWS / (name + ".png"))
    bpy.ops.render.render(write_still=True)
    for c in copies:
        bpy.data.objects.remove(c, do_unlink=True)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for d in (MESHES, TEXTURES, PREVIEWS):
        d.mkdir(parents=True, exist_ok=True)
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    print_art = shirt_print()  # rendered first, in the empty scene

    yarn, _ = yarn_ball()
    kiwi, kiwi_hulls, _ = kiwi_half()
    shark_obj, shark_hulls, _ = shark()
    hybrid, hybrid_hulls, _ = kiwi_shark()
    teddy, teddy_hulls, teddy_info = teddy_bear()
    dean, dean_hulls, dean_info = wide_dean()
    visible = [yarn, kiwi, shark_obj, hybrid, teddy, dean]
    glb_export(visible, MESHES / "FloatyIndicators.glb")
    hulls = [hull_object(n, p) for n, p in {**kiwi_hulls, **shark_hulls, **hybrid_hulls, **teddy_hulls, **dean_hulls}.items()]
    glb_export(hulls, MESHES / "FloatyIndicators_Collision.glb")

    yarn_maps, kiwi_maps = yarn_textures(), kiwi_textures()
    shark_maps, hybrid_maps = shark_textures(), kiwi_shark_textures()
    teddy_maps = teddy_textures(print_art, teddy_info["sleeves"])
    dean_maps = wide_dean_textures(dean_info)
    for o in visible + hulls:
        lo = [min(v.co[k] for v in o.data.vertices) for k in range(3)]
        hi = [max(v.co[k] for v in o.data.vertices) for k in range(3)]
        print(f"{o.name}: {len(o.data.polygons)} triangles, size "
              + " x ".join(f"{(b - a) * 100:.1f}" for a, b in zip(lo, hi)) + " cm")
    if "--no-preview" in argv:
        return
    for o in visible + hulls:
        o.hide_render = True

    def mat(name, maps, diffuse="Diffuse"):
        return material(name, (maps[diffuse], maps["Normal"], maps["ORM"]))

    camo = studio()
    r = math.radians
    shoot("yarn", [(yarn, mat("yarn_Red", yarn_maps, "Red"), (-0.045, 0.0, -0.01), (0.3, 0.2, 0.0)),
                   (yarn, mat("yarn_Yellow", yarn_maps, "Yellow"), (0.04, 0.03, 0.0), (1.2, 0.0, 2.0)),
                   (yarn, mat("yarn_Blue", yarn_maps, "Blue"), (0.0, 0.06, 0.045), (2.0, 0.5, 1.0))], camo, 0.36)
    kiwi_m = mat("kiwi", kiwi_maps)
    shoot("kiwi", [(kiwi, kiwi_m, (-0.035, 0.0, 0.0), (r(-114), 0.0, r(15))),
                   (kiwi, kiwi_m, (0.04, 0.02, 0.0), (r(-30), 0.0, r(20)))], camo, 0.3)
    shark_mat = mat("shark", shark_maps)
    shoot("shark", [(shark_obj, shark_mat, (0, 0, 0), (0.0, r(-8), r(-140)))], camo, 0.5)
    shoot("shark-side", [(shark_obj, shark_mat, (0, 0, 0), (0.0, 0.0, r(180)))], camo, 0.4, view=(0.0, -1.0, 0.12))
    hyb = mat("kiwishark", hybrid_maps)
    shoot("kiwi-shark", [(hybrid, hyb, (0, 0, 0), (0.0, 0.0, r(-60)))], camo, 0.38, view=(0.0, -1.0, 0.25))
    shoot("kiwi-shark-side", [(hybrid, hyb, (0, 0, 0), (0.0, 0.0, r(-140)))], camo, 0.38, view=(0.0, -1.0, 0.25))
    ted = mat("teddy", teddy_maps)
    shoot("teddy", [(teddy, ted, (0, 0, 0), (0.0, 0.0, r(-70)))], camo, 0.42, view=(0.0, -1.0, 0.22))
    shoot("teddy-front", [(teddy, ted, (0, 0, 0), (0.0, 0.0, r(-90)))], camo, 0.42, view=(0.0, -1.0, 0.1))
    shoot("teddy-low", [(teddy, ted, (0, 0, 0), (0.0, 0.0, r(-60)))], camo, 0.30, view=(0.0, -1.0, -0.45))
    shoot("teddy-back", [(teddy, ted, (0, 0, 0), (0.0, 0.0, r(110)))], camo, 0.42, view=(0.0, -1.0, 0.22))
    wide_dean_previews(dean, mat("widedean", dean_maps), camo)


if __name__ == "__main__":  # importable by the art workspaces (eva_plush.py)
    main()
