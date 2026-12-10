"""Floaty McFloatface's zero-g indicators, built from code in Blender: geometry, textures, GLBs and previews.

Run headless from the repository root (Blender 4.2 or later; nothing else is read):

    blender --background --factory-startup --python mods/floaty-mcfloatface/art/make_indicators.py [-- --no-preview]

It writes, under mods/floaty-mcfloatface/assets/:

* Meshes/FloatyIndicators.glb: the visible meshes, one per indicator (node name = mesh name);
* Meshes/FloatyIndicators_Collision.glb: low-poly convex hulls for the plushies' ConvexHull colliders (HostOnly);
* Textures/*.png: diffuse (sRGB), normal and ORM (linear; AO, roughness, metal in R, G, B) per material;

and art/previews/indicators.png. Every shape and pixel comes from this file and a fixed random seed, so a re-run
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
from mathutils import Vector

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


def loft(builder, sections, u_range, v_range, cap_start=True, cap_end=True, m=16):
    """sections: list of (centre, axis_a, axis_b, a, b): an ellipse centre + axis_a*a*cos + axis_b*b*sin."""
    rings, uvs = [], []
    for k, (c, ea, eb, a, b) in enumerate(sections):
        rings.append([c + ea * (a * math.cos(t)) + eb * (b * math.sin(t))
                      for t in (2 * math.pi * j / m for j in range(m))])
        u = u_range[0] + (u_range[1] - u_range[0]) * k / (len(sections) - 1)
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
    ss = [0.004 + 0.991 * (1 - math.cos(math.pi * i / (along - 1))) / 2 for i in range(along)]
    rings = [[shark_point(s, 2 * math.pi * j / around) for j in range(around)] for s in ss]
    uvs = [[(s, 0.75 * j / around) for j in range(around + 1)] for s in ss]
    tail_pole = Vector((-SHARK_L / 2 - 0.001, 0, shark_point(0, 0).z + 0.0055 * 1.12))
    b.piece(rings, uvs, cap_start=(tail_pole, (0.0, 0.375)), cap_end=(shark_point(1.0, 0) + Vector((0.0015, 0, 0)),
                                                                     (1.0, 0.375)))

    def fin(root, span_dir, span, c_root, c_tip, sweep, thick_dir, u_range, rounds=9):
        d = Vector(span_dir).normalized()
        nrm = Vector(thick_dir)
        nrm = (nrm - d * nrm.dot(d)).normalized()
        chord = d.cross(nrm).normalized()
        sections = []
        for k in range(rounds):
            t = k / (rounds - 1)
            c = c_root + (c_tip - c_root) * t ** 0.8
            c *= math.sqrt(max(1 - (t * 0.94) ** 6, 0.05))
            centre = Vector(root) + d * span * t + Vector((-sweep * t * t, 0, 0))
            sections.append((centre, chord, nrm, c / 2, max(0.34 * c, 0.003) / 2))
        loft(b, sections, u_range, (0.75, 1.0))

    top = shark_point(0.56, math.pi, inset=0.004)
    fin(top, (-0.42, 0, 0.91), 0.042, 0.046, 0.007, 0.014, (0, 1, 0), (0.0, 0.24))
    for side, u0 in ((1, 0.25), (-1, 0.5)):
        root = shark_point(0.68, side * 0.36 * math.pi, inset=0.004)
        fin(root, (-0.38, side * 0.82, -0.42), 0.036, 0.03, 0.007, 0.012, (0.25, -side * 0.1, 1.0), (u0, u0 + 0.24))
    tail = shark_point(0.03, math.pi / 2, inset=0.0)
    tail = Vector((tail.x + 0.002, 0, shark_point(0.03, 0).z + 0.006))
    fin(tail, (-0.72, 0, 0.69), 0.054, 0.03, 0.006, 0.006, (0, 1, 0), (0.75, 0.86))
    fin(tail, (-0.62, 0, -0.78), 0.034, 0.026, 0.007, 0.004, (0, 1, 0), (0.86, 0.95))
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


def kiwi_shark():
    """The kiwi-shark plush: an upright fuzzy kiwi body whose face is a cut kiwi, a shark snout with a big toothy
    grin, a purple dorsal fin, blue fin arms and stubby legs (Alex's reference, without the cape)."""
    b = Builder()
    # Body: around 28, along 24. Front is +X, at u 0.5; region u 0..1, v 0..0.5.
    around, along = 28, 24
    zs = [HYB_Z0 + HYB_H * (0.004 + 0.992 * (1 - math.cos(math.pi * i / (along - 1))) / 2) for i in range(along)]
    rings = [[Vector((-math.cos(a) * hybrid_radius(z), -math.sin(a) * hybrid_radius(z), z))
              for a in (2 * math.pi * j / around for j in range(around))] for z in zs]
    uvs = [[(j / around, 0.5 * (z - HYB_Z0) / HYB_H) for j in range(around + 1)] for z in zs]
    b.piece(rings, uvs, cap_start=(Vector((0, 0, HYB_Z0)), (0.5, 0.0)), cap_end=(Vector((0, 0, HYB_Z0 + HYB_H)), (0.5, 0.5)))

    # Face: a cap of the body around a direction tilted up, puffed out like a cushion. Region u 0..0.5, v 0.5..1.
    origin = Vector((0, 0, HYB_Z0 + 0.5 * HYB_H))
    n = Vector((math.cos(math.radians(28)), 0, math.sin(math.radians(28))))
    right = Vector((0, -1, 0))  # the plush's left in the texture's +u: seen from the front, +u is to the viewer's right
    up = n.cross(right).normalized() * -1
    if up.z < 0:
        up = -up
    beta = math.radians(52)

    def face_dir(s, a):
        side = right * math.cos(a) + up * math.sin(a)
        return (n * math.cos(s * beta) + side * math.sin(s * beta)).normalized()

    def face_point(s, a, extra=0.0):
        d = face_dir(s, a)
        return hybrid_surface(d, origin) + d * (0.0042 * (1 - s * s) - 0.0007 + extra)

    lon, steps = 36, 9
    face_rings, face_uvs = [], []
    for i in range(1, steps + 1):
        s = i / steps
        face_rings.append([face_point(s, 2 * math.pi * j / lon) for j in range(lon)])
        face_uvs.append([(0.25 + 0.235 * s * math.cos(2 * math.pi * j / lon), 0.75 + 0.235 * s * math.sin(2 * math.pi * j / lon))
                         for j in range(lon + 1)])
    b.piece(face_rings, face_uvs, cap_start=(face_point(0, 0), (0.25, 0.75)))

    # Snout: from the lower face forward and a little down. Region u 0.5..1 (base to tip), v 0.5..0.75 (around).
    base_dir = face_dir(0.36, -math.pi / 2)
    base = hybrid_surface(base_dir, origin) - base_dir * 0.010
    ax = Vector((1, 0, -0.18)).normalized()
    sup = Vector((0, 1, 0)).cross(ax).normalized()
    if sup.z < 0:
        sup = -sup
    sections = []
    length = 0.044
    for k in range(17):
        t = k / 16
        round_tip = math.sqrt(max(1 - max(0.0, (t - 0.62) / 0.38) ** 2, 0.0)) if t < 1 else 0.0
        a = 0.0185 * (1 - 0.28 * t) * max(round_tip, 0.08)
        bb = 0.0135 * (1 - 0.22 * t) * max(round_tip, 0.08)
        c = base + ax * length * t + sup * (0.003 * t * t)
        sections.append((c, Vector((0, 1, 0)), sup, a, bb))
    loft(b, sections, (0.5, 1.0), (0.5, 0.75), m=24)

    # Eyes: dark brown beads high on the face, either side of the snout. Region u 0.96..0.995, v 0.76..0.99.
    for side in (1, -1):
        d = face_dir(0.48, math.pi / 2 + side * 0.72)
        p = hybrid_surface(d, origin) + d * 0.0034
        uv_sphere(b, p, 0.0046, 8, 12, (0.96, 0.995), (0.76, 0.99))

    def fin(root, span_dir, span, c_root, c_tip, sweep, thick_dir, u_range, rounds=9):
        d = Vector(span_dir).normalized()
        nrm = Vector(thick_dir)
        nrm = (nrm - d * nrm.dot(d)).normalized()
        chord = d.cross(nrm).normalized()
        out = []
        for k in range(rounds):
            t = k / (rounds - 1)
            c = c_root + (c_tip - c_root) * t ** 0.8
            c *= math.sqrt(max(1 - (t * 0.94) ** 6, 0.05))
            centre = Vector(root) + d * span * t + Vector((-sweep * t * t, 0, 0))
            out.append((centre, chord, nrm, c / 2, max(0.4 * c, 0.0032) / 2))
        loft(b, out, u_range, (0.75, 0.94))
        return [s[0] for s in out]

    top = hybrid_surface(Vector((-0.45, 0, 1)), origin) - Vector((-0.45, 0, 1)).normalized() * 0.005
    dorsal = fin(top, (-0.5, 0, 0.87), 0.036, 0.038, 0.006, 0.01, (0, 1, 0), (0.5, 0.62))
    for side, u0 in ((1, 0.62), (-1, 0.68)):
        root = hybrid_surface(Vector((0.15, side, -0.05)), origin) - Vector((0.15, side, 0)).normalized() * 0.004
        fin(root, (0.25, side * 0.72, -0.65), 0.028, 0.024, 0.015, -0.004, (0.0, 0.0, 1.0), (u0, u0 + 0.06))
    # Legs and feet. Region u 0.74..0.86 (legs), 0.86..0.95 (feet).
    feet = []
    for side in (1, -1):
        hip = Vector((0.003, side * 0.0135, HYB_Z0 + 0.007))
        knee = Vector((0.005, side * 0.0145, 0.0085))
        legs = [(hip + (knee - hip) * t, Vector((1, 0, 0)), Vector((0, 1, 0)), 0.0098 - 0.0008 * t, 0.0098 - 0.0008 * t)
                for t in (k / 4 for k in range(5))]
        loft(b, legs, (0.74, 0.86), (0.75, 0.94), cap_start=False)
        foot = Vector((0.0095, side * 0.0155, 0.0052))
        uv_sphere(b, foot, 0.0098, 10, 16, (0.86, 0.95), (0.75, 0.94), scale=(1.45, 1.05, 0.62))
        feet.append(foot)
    obj, centre = b.finish("KiwiShark")

    body_pts = [Vector((math.cos(a) * hybrid_radius(z), math.sin(a) * hybrid_radius(z), z)) - centre
                for z in (HYB_Z0 + HYB_H * t for t in (0.05, 0.25, 0.45, 0.65, 0.85, 0.97))
                for a in (2 * math.pi * j / 10 for j in range(10))]
    body_pts += [Vector((0, 0, HYB_Z0 + HYB_H)) - centre]
    body_pts += [f + Vector((dx, dy, dz)) - centre for f in feet for dx in (-0.012, 0.013) for dy in (-0.009, 0.009)
                 for dz in (-0.004,)]
    snout_pts = []
    for c, ea, eb, a, bb in sections[::2]:
        snout_pts += [c + ea * a * math.cos(t) + eb * bb * math.sin(t) - centre for t in (2 * math.pi * j / 8 for j in range(8))]
    return obj, {"KiwiSharkBody": body_pts, "KiwiSharkSnout": snout_pts,
                 "KiwiSharkDorsal": [p - centre + Vector((0, dy, 0)) for p in dorsal for dy in (-0.003, 0.003)]}, \
        dict(centre=centre)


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
    fin_colour = grey[None, None, :] * (0.92 + 0.12 * smoothstep(0.7, 1.0, (u % 0.25) / 0.24))[:, :, None]
    under = ((u >= 0.25) & (u < 0.75) & (fv > 0.5))[:, :, None]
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
    size = 1024
    v, u = np.mgrid[0:size, 0:size] / size
    rng = np.random.default_rng(RNG_SEED + 3)
    cloth = plush_nap((size, size), RNG_SEED + 13)
    skin, fuzz = kiwi_skin((size, size), rng, cloth)
    # Body (v < 0.5): kiwi skin, a white belly on the front (u 0.5) below the face.
    t = v / 0.5
    belly = smoothstep(1.0, 0.85, ((u - 0.5) / 0.15) ** 2 + ((t - 0.27) / 0.2) ** 2)
    white = np.array([0.94, 0.93, 0.89])
    body = skin * (1 - belly[:, :, None]) + white[None, None, :] * (0.96 + 0.05 * cloth)[:, :, None] * belly[:, :, None]
    # Face (u < 0.5, v >= 0.5): a cut kiwi about (0.25, 0.75), radius 0.235.
    du, dv = (u - 0.25) / 0.235, (v - 0.75) / 0.235
    face, seeds, core = kiwi_face(np.hypot(du, dv), np.arctan2(dv, du), rng, cloth, skin)
    # Snout (u 0.5..1, v 0.5..0.75): grey on top, white below, a wide grin of white teeth on both sides.
    ts = (u - 0.5) / 0.5
    phi = (v - 0.5) / 0.25 * 2 * np.pi
    height_s = np.sin(phi)  # +1 on top, -1 underneath
    grey = np.array([0.55, 0.59, 0.64])
    snout = np.where((height_s > -0.05 + 0.25 * smoothstep(0.75, 1.0, ts))[:, :, None], grey[None, None, :],
                     white[None, None, :])
    centre_line = -0.36 + 0.10 * ts
    half = 0.30 * (1 - 0.55 * ts) * smoothstep(1.0, 0.86, ts) + 0.02
    dist = np.abs(height_s - centre_line)
    mouth = (dist < half) & (ts > 0.02) & (ts < 0.97)
    # Teeth: triangles from the top and bottom edges of the grin, pointing into it.
    tooth_pitch = 0.055
    phase = np.abs(((ts / tooth_pitch) % 1.0) - 0.5) * 2  # 0 at a tooth's middle, 1 between teeth
    top_edge = centre_line + half
    bottom_edge = centre_line - half
    tooth_len = 0.85 * half
    teeth = mouth & (((top_edge - height_s) < tooth_len * (1 - phase)) | ((height_s - bottom_edge) < tooth_len * phase))
    snout = np.where(mouth[:, :, None], np.array([0.42, 0.06, 0.09])[None, None, :], snout)
    snout = np.where(teeth[:, :, None], np.array([0.98, 0.98, 0.96])[None, None, :], snout)
    # A soft grey-white blend, nostrils near the tip.
    nostril = smoothstep(0.0016, 0.0004, ((ts - 0.9) ** 2 / 4 + (np.abs(height_s) - 0.0) ** 2 * 0.0004)
                         * (np.abs(np.cos(phi)) > 0.6))
    snout *= (1 - 0.4 * nostril)[:, :, None]
    snout *= (0.95 + 0.07 * cloth)[:, :, None]
    # Fins and limbs (v >= 0.75): dorsal purple to blue, arms blue, legs and feet blue-green; eyes dark brown.
    fu = u
    purple = np.array([0.40, 0.20, 0.70]) * (1 - (fu - 0.5) / 0.12)[:, :, None].clip(0, 1) \
        + np.array([0.20, 0.35, 0.85]) * ((fu - 0.5) / 0.12)[:, :, None].clip(0, 1)
    limbs = np.where((fu < 0.62)[:, :, None], purple, np.array([0.25, 0.52, 0.86])[None, None, :])
    limbs = np.where((fu >= 0.74)[:, :, None], np.array([0.33, 0.62, 0.66])[None, None, :], limbs)
    eyes = fu >= 0.955
    limbs = np.where(eyes[:, :, None], np.array([0.10, 0.05, 0.03])[None, None, :], limbs)
    limbs *= (0.94 + 0.08 * cloth)[:, :, None]
    lower = v < 0.5
    left = u < 0.5
    snout_band = (v >= 0.5) & (v < 0.75)
    colour = np.where(lower[:, :, None], body,
                      np.where(left[:, :, None], face, np.where(snout_band[:, :, None], snout, limbs)))
    height = cloth * 0.4 + np.where(lower, 0.3 * fuzz * (1 - belly), 0) \
        + np.where(~lower & left, seeds * 0.8 - core * 0.2, 0) + np.where(~left & snout_band, 0.5 * teeth - 0.4 * mouth, 0)
    rough = np.where(eyes & ~left & ~snout_band & ~lower, 0.15, np.where(lower, 0.95 - 0.05 * belly, 0.88))
    ao = 1 - 0.35 * (mouth & ~teeth & ~left & snout_band & ~lower)
    return {"Diffuse": save_png("FloatyKiwiShark_Diffuse", rgba(np.clip(colour, 0, 1)), False),
            "Normal": save_png("FloatyKiwiShark_Normal", normal_map(height, 3.0), True),
            "ORM": save_png("FloatyKiwiShark_ORM", np.dstack((ao, rough, np.zeros_like(u), np.ones_like(u))), True)}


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

    yarn, _ = yarn_ball()
    kiwi, kiwi_hulls, _ = kiwi_half()
    shark_obj, shark_hulls, _ = shark()
    hybrid, hybrid_hulls, _ = kiwi_shark()
    visible = [yarn, kiwi, shark_obj, hybrid]
    glb_export(visible, MESHES / "FloatyIndicators.glb")
    hulls = [hull_object(n, p) for n, p in {**kiwi_hulls, **shark_hulls, **hybrid_hulls}.items()]
    glb_export(hulls, MESHES / "FloatyIndicators_Collision.glb")

    yarn_maps, kiwi_maps = yarn_textures(), kiwi_textures()
    shark_maps, hybrid_maps = shark_textures(), kiwi_shark_textures()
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
    shoot("shark", [(shark_obj, mat("shark", shark_maps), (0, 0, 0), (0.0, r(-8), r(-140)))], camo, 0.5)
    hyb = mat("kiwishark", hybrid_maps)
    shoot("kiwi-shark", [(hybrid, hyb, (0, 0, 0), (0.0, 0.0, r(-60)))], camo, 0.38, view=(0.0, -1.0, 0.25))
    shoot("kiwi-shark-side", [(hybrid, hyb, (0, 0, 0), (0.0, 0.0, r(-140)))], camo, 0.38, view=(0.0, -1.0, 0.25))


main()
