"""Helpers of module pad: the cells of the pad's own atlas (`Pad`, 8 x 8 cells of 256 px) and of its decal atlas
(`PadDecals`), face tagging that lays a piece's faces into a cell, and steel kit (railings, ladders, lattice towers,
trusses, catenaries, raised letters).

Plain Python at import (pad_textures.py reads the cell tables without Blender); the geometry helpers need bpy."""
import contextlib
import math
import random

GRID = 8                       # Pad atlas: GRID x GRID cells, row 0 at the top of the image

# name: (first cell, cells, metres one cell spans, fit) - fit lays each face over a whole cell (plates, lenses)
SURF = {
    'Plate':      (0, 24, 1.3, True),      # deflector plates: 24 variants, rust, heat tint, soot, bare
    'WhitePaint': (24, 2, 3.0, False),
    'GreyPaint':  (26, 1, 2.0, False),
    'Galvanised': (27, 1, 2.0, False),
    'YellowPaint': (28, 1, 2.0, False),
    'OrangePaint': (29, 1, 2.0, False),
    'RedPaint':   (30, 1, 2.0, False),
    'Rubber':     (31, 1, 1.0, False),
    'Frost':      (32, 2, 6.0, False),     # insulated tank shells: white with frost and drip stains
    'RustSteel':  (34, 1, 2.0, False),
    'Stainless':  (35, 1, 1.5, False),
    'DarkSteel':  (36, 1, 1.5, False),
    'Chequer':    (37, 1, 1.2, False),     # trench and cable covers
    'SignWhite':  (38, 1, 2.0, True),
    'SignBlue':   (39, 1, 2.0, True),
    'Lamp':       (40, 1, .5, True),       # warm lens, glows after dusk
    'RedLamp':    (41, 1, .3, True),       # aircraft warning lens, glows after dusk
    'Glass':      (42, 1, .6, True),       # camera windows: dark, reflective
    'Hazard':     (43, 1, 1.0, False),     # yellow and black
    'Louvre':     (44, 1, 1.0, True),
    'Windsock':   (45, 1, 1.0, True),      # orange and white bands along u
    'Soot':       (46, 1, 2.0, False),     # blackened steel (nozzles, deflector cheeks)
    'Concrete':   (47, 1, 3.0, False),     # painted concrete of small things in this atlas
    'BlueSteel':  (48, 1, 2.0, False),     # the lift and the pump house doors
    'Cable':      (49, 1, 1.0, False),
}

# PadDecals: rectangles in pixels of a 2048 image (x, y from the top-left, w, h). Everything outside them is clear.
DECAL_SIZE = 2048
DECALS = {
    'ScorchFan':  (0, 0, 1024, 1024),      # fans out from the middle of the bottom edge (v = 0) toward the top
    'SootWall':   (1024, 0, 1024, 512),    # dark at the left (u = 0), streaky, gone by the right edge
    'SootFloor':  (1024, 512, 1024, 512),
    'Stain0':     (0, 1024, 512, 512),     # water and grime blotch
    'Stain1':     (512, 1024, 512, 512),   # rust drips running down (v = 1 at the top)
    'Patch':      (1024, 1024, 512, 512),  # repaired slab, lighter, crisp edge
    'Oil':        (1536, 1024, 512, 512),
    'Ring':       (0, 1536, 512, 512),     # yellow painted ring
    'Digit1':     (512, 1536, 256, 256),
    'Digit2':     (768, 1536, 256, 256),
    'Digit3':     (512, 1792, 256, 256),
    'Digit4':     (768, 1792, 256, 256),
    'HazardLine': (1024, 1536, 1024, 128),  # yellow and black stripes along u
    'WhiteLine':  (1024, 1664, 1024, 64),
    'YellowLine': (1024, 1728, 1024, 64),
    'Tyres':      (1024, 1792, 1024, 128),  # two worn tracks along u
    'LC1':        (1024, 1920, 768, 128),   # painted 'LC-1'
    'Spall':      (1792, 1920, 256, 128),   # broken and blackened bricks
    'Clear':      (2016, 2016, 32, 32),     # fully clear: the sides of every decal
}

RNG = random.Random(1961)


def cell_uv(index):
    """(u0, v0, u1, v1) of a Pad cell; v up as Blender and glTF exporters expect (image row 0 at the top)."""
    c, r = index % GRID, index // GRID
    return c / GRID, 1 - (r + 1) / GRID, (c + 1) / GRID, 1 - r / GRID


def decal_uv(name):
    x, y, w, h = DECALS[name]
    S = DECAL_SIZE
    return x / S, 1 - (y + h) / S, (x + w) / S, 1 - y / S


# -- face tagging -------------------------------------------------------------------------------------------------------------
def _layers(bm):
    return bm.loops.layers.uv.verify(), (bm.faces.layers.int.get('pad_surf') or bm.faces.layers.int.new('pad_surf'))


def _face_frame(f):
    from mathutils import Vector
    f.normal_update()
    n = f.normal
    best, t = -1, None
    for e in f.edges:
        d = e.verts[1].co - e.verts[0].co
        if d.length > best:
            best, t = d.length, d.normalized()
    if t is None or n.length < 1e-9:
        return Vector((1, 0, 0)), Vector((0, 1, 0))
    t = (t - n * t.dot(n)).normalized()
    return t, n.cross(t).normalized()


def map_face(f, uvl, rect, metres, fit, along=None):
    """Lay one face into rect (u0, v0, u1, v1): `fit` stretches it over the whole rect; otherwise `metres` of it span the
    rect, smaller faces sit at a random place inside it. `along` (a vector) sets the face's u direction."""
    t, b = _face_frame(f)
    if along is not None:
        from mathutils import Vector
        a = Vector(along)
        f.normal_update()
        a = a - f.normal * a.dot(f.normal)
        if a.length > 1e-6:
            t = a.normalized()
            b = f.normal.cross(t).normalized()
    pts = [(lp.vert.co.dot(t), lp.vert.co.dot(b)) for lp in f.loops]
    a0, a1 = min(p[0] for p in pts), max(p[0] for p in pts)
    b0, b1 = min(p[1] for p in pts), max(p[1] for p in pts)
    w, h = max(a1 - a0, 1e-4), max(b1 - b0, 1e-4)
    u0, v0, u1, v1 = rect
    pad = .004 * (u1 - u0) * GRID
    u0, v0, u1, v1 = u0 + pad / GRID, v0 + pad / GRID, u1 - pad / GRID, v1 - pad / GRID
    if fit:
        su, sv, ou, ov = 1 / w, 1 / h, 0.0, 0.0
    else:
        su, sv = 1 / max(metres, w), 1 / max(metres, h)
        ou, ov = RNG.uniform(0, 1 - w * su), RNG.uniform(0, 1 - h * sv)
    for lp, (a, bb) in zip(f.loops, pts):
        lp[uvl].uv = (u0 + (ou + (a - a0) * su) * (u1 - u0), v0 + (ov + (bb - b0) * sv) * (v1 - v0))


@contextlib.contextmanager
def surf(s, name, variant=None, along=None):
    """Faces made inside the block (and not already tagged by an inner block) go into the cells of surface `name`; a
    surface of several cells takes a random one per face, or `variant`."""
    bm = s.bm
    n0 = len(bm.faces)
    yield s
    uvl, tag = _layers(bm)
    bm.faces.ensure_lookup_table()
    first, count, metres, fit = SURF[name]
    for i in range(n0, len(bm.faces)):
        f = bm.faces[i]
        if f[tag]:
            continue
        k = first + (variant % count if variant is not None else RNG.randrange(count))
        map_face(f, uvl, cell_uv(k), metres, fit, along)
        f[tag] = k + 1


def decal_quad(s, name, centre, along, length, width, normal=(0, 0, 1), lift=.02, thick=.004, flip_u=False,
               flip_v=False):
    """A decal of `length` along `along` and `width` across, `lift` off the surface it lies on (normal), as a closed
    slab `thick` deep. Its top carries the decal's rectangle, u along, v across (to the left of along, seen from the
    normal); its other faces the clear corner."""
    from mathutils import Vector
    n = Vector(normal).normalized()
    a = Vector(along)
    a = (a - n * a.dot(n)).normalized()
    b = n.cross(a)
    c = Vector(centre) + n * (lift - thick / 2)
    corners = [c - a * length / 2 - b * width / 2, c + a * length / 2 - b * width / 2,
               c + a * length / 2 + b * width / 2, c - a * length / 2 + b * width / 2]
    bm = s.bm
    n0 = len(bm.faces)
    s.rings([[p - n * thick / 2 for p in corners], [p + n * thick / 2 for p in corners]])
    uvl, tag = _layers(bm)
    bm.faces.ensure_lookup_table()
    new = [bm.faces[i] for i in range(n0, len(bm.faces))]
    cl = decal_uv('Clear')
    cc = ((cl[0] + cl[2]) / 2, (cl[1] + cl[3]) / 2)
    r = decal_uv(name)
    us = (r[2], r[0]) if flip_u else (r[0], r[2])
    vs = (r[3], r[1]) if flip_v else (r[1], r[3])
    for f in new:
        f[tag] = 1
        for lp in f.loops:
            lp[uvl].uv = cc
    for lp, (i, j) in zip(new[-1].loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        lp[uvl].uv = (us[i], vs[j])


def scorch_fan(s, origin, exhaust, length, width, lift=.02):
    """Place a horizontal scorch decal with its narrow root at origin and V increasing downstream."""
    from mathutils import Vector
    direction = Vector(exhaust).normalized()
    centre = Vector(origin) + direction * (length / 2)
    across = (direction.y, -direction.x, 0)
    decal_quad(s, 'ScorchFan', centre, across, width, length, lift=lift)


# -- steel kit -----------------------------------------------------------------------------------------------------------------
def lerp(a, b, t):
    return tuple(x + (y - x) * t for x, y in zip(a, b))


def dist(a, b):
    return math.dist(a, b)


def railing(s, pts, h=1.1, post=2.4, w=.05, mid=True, posts_at_ends=True):
    """Hand rail along site points (on the walking surface): top rail, knee rail, posts."""
    posts = set()
    for a, b in zip(pts, pts[1:]):
        L = dist(a[:2], b[:2])
        if L < .05:
            continue
        top0, top1 = (a[0], a[1], a[2] + h), (b[0], b[1], b[2] + h)
        s.beam(top0, top1, w * 1.1, w * 1.1, up=(0, 0, 1))
        if mid:
            s.beam((a[0], a[1], a[2] + h * .5), (b[0], b[1], b[2] + h * .5), w * .8, w * .8, up=(0, 0, 1))
        n = max(1, round(L / post))
        for i in range(n + 1):
            if not posts_at_ends and i in (0, n):
                continue
            q = lerp(a, b, i / n)
            key = tuple(round(v, 5) for v in q)
            if key in posts:          # adjoining runs and the closing corner share one post
                continue
            posts.add(key)
            s.box((q[0] - w / 2, q[1] - w / 2, q[2]), (q[0] + w / 2, q[1] + w / 2, q[2] + h))


def ladder(s, p0, p1, out, width=.5, rung=.32, cage=False):
    """Vertical ladder from p0 (bottom, on the wall face) to p1, standing `out` (unit plan vector) off the wall."""
    from mathutils import Vector
    o = Vector((out[0], out[1], 0)).normalized()
    side = Vector((-o.y, o.x, 0))
    a, b = Vector(p0) + o * .18, Vector(p1) + o * .18
    for sg in (-1, 1):
        s.box(tuple(a + side * sg * width / 2 - Vector((.03, .03, 0))), tuple(b + side * sg * width / 2 + Vector((.03, .03, 1.0))))
    n = int((b.z - a.z) / rung)
    for i in range(1, n + 1):
        z = a.z + i * rung
        c = Vector((a.x, a.y, z))
        s.beam(tuple(c - side * width / 2), tuple(c + side * width / 2), .035, .035, up=(0, 0, 1))
    for sg in (-1, 1):                                   # stand-offs to the wall
        for z in (a.z + .4, (a.z + b.z) / 2, b.z - .3):
            c = Vector((a.x, a.y, z)) + side * sg * width / 2
            s.beam(tuple(c - o * .18), tuple(c), .05, .05, up=(0, 0, 1))
    if cage:
        for z in [a.z + 2.4 + k * 1.2 for k in range(int((b.z - a.z - 2.4) / 1.2) + 1)]:
            pts = [Vector((a.x, a.y, z)) + side * sg * (width / 2 + .1) + o * d for sg, d in ((-1, 0), (-1, .7), (1, .7), (1, 0))]
            for p, q in zip(pts, pts[1:]):
                s.beam(tuple(p), tuple(q), .04, .04, up=(0, 0, 1))


def lattice(s, corners_at, levels, leg=.4, girt=.22, brace=.16, x_brace=True, skip_girt=()):
    """A square lattice tower: corners_at(z) -> 4 plan corners (counter-clockwise); levels: z of the girts, bottom to
    top. Legs between levels, girts on all four faces, one or two diagonals per panel."""
    for k, (z0, z1) in enumerate(zip(levels, levels[1:])):
        c0, c1 = corners_at(z0), corners_at(z1)
        for i in range(4):
            s.beam((*c0[i], z0), (*c1[i], z1), leg, leg, up=(c0[i][0], c0[i][1], 0))
        for i in range(4):
            j = (i + 1) % 4
            if x_brace:
                s.beam((*c0[i], z0), (*c1[j], z1), brace, brace, up=(0, 0, 1))
                s.beam((*c0[j], z0), (*c1[i], z1), brace, brace, up=(0, 0, 1))
            elif k % 2 == 0:
                s.beam((*c0[i], z0), (*c1[j], z1), brace, brace, up=(0, 0, 1))
            else:
                s.beam((*c0[j], z0), (*c1[i], z1), brace, brace, up=(0, 0, 1))
    for k, z in enumerate(levels):
        if k in skip_girt:
            continue
        c = corners_at(z)
        for i in range(4):
            j = (i + 1) % 4
            s.beam((*c[i], z), (*c[j], z), girt, girt, up=(0, 0, 1))


def truss(s, p0, p1, width, height, panels, chord=.18, web=.1, up=(0, 0, 1)):
    """A box truss from p0 to p1 (centre of its bottom), four chords and diagonals in both sides and the top."""
    from mathutils import Vector
    a, b = Vector(p0), Vector(p1)
    d = (b - a).normalized()
    side = d.cross(Vector(up)).normalized()
    upv = side.cross(d).normalized()
    chords = [side * sg * width / 2 + upv * hh for sg in (-1, 1) for hh in (0, height)]
    for c in chords:
        s.beam(tuple(a + c), tuple(b + c), chord, chord, up=tuple(upv))
    for i in range(panels):
        t0, t1 = i / panels, (i + 1) / panels
        q0, q1 = a.lerp(b, t0), a.lerp(b, t1)
        for sg in (-1, 1):
            lo0, hi1 = q0 + side * sg * width / 2, q1 + side * sg * width / 2 + upv * height
            lo1, hi0 = q1 + side * sg * width / 2, q0 + side * sg * width / 2 + upv * height
            s.beam(tuple(lo0 if i % 2 == 0 else hi0), tuple(hi1 if i % 2 == 0 else lo1), web, web, up=tuple(side))
            s.beam(tuple(lo1), tuple(hi1), web, web, up=tuple(side))
        s.beam(tuple(q1 + upv * height - side * width / 2), tuple(q1 + upv * height + side * width / 2), web, web, up=tuple(d))


def catenary(p0, p1, sag, n=14):
    """Points of a hanging wire from p0 to p1 sagging `sag` metres at its middle (a parabola is close enough)."""
    return [(p0[0] + (p1[0] - p0[0]) * t, p0[1] + (p1[1] - p0[1]) * t,
             p0[2] + (p1[2] - p0[2]) * t - 4 * sag * t * (1 - t)) for t in (i / n for i in range(n + 1))]


def letters(s, body, origin, u, v, height, depth, resolution=2):
    """Raised letters of Blender's built-in font standing `depth` out of the face spanned by u (the line) and v (up),
    centred on origin (bottom middle). Site frame, no axis swap. Returns the width."""
    import bmesh
    import bpy
    from mathutils import Matrix, Vector
    cu = bpy.data.curves.new('_text', 'FONT')
    cu.body = body
    cu.size = height / .7
    cu.extrude = depth / 2
    cu.fill_mode = 'BOTH'
    cu.resolution_u = resolution
    cu.align_x = 'CENTER'
    ob = bpy.data.objects.new('_text', cu)
    bpy.context.scene.collection.objects.link(ob)
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    tmp = bmesh.new()
    tmp.from_mesh(me)
    bmesh.ops.remove_doubles(tmp, verts=tmp.verts[:], dist=1e-6)
    lo = min(v_.co.x for v_ in tmp.verts)
    hi = max(v_.co.x for v_ in tmp.verts)
    u, v = Vector(u).normalized(), Vector(v).normalized()
    n = u.cross(v)
    m = Matrix.Identity(4)
    for i, axis in enumerate((u, v, n)):
        m[0][i], m[1][i], m[2][i] = axis.x, axis.y, axis.z
    c = Vector(origin) + n * depth / 2
    m[0][3], m[1][3], m[2][3] = c.x, c.y, c.z
    bmesh.ops.transform(tmp, matrix=m, verts=tmp.verts[:])
    s.merge(tmp)
    bpy.data.objects.remove(ob)
    bpy.data.curves.remove(cu)
    bpy.data.meshes.remove(me)
    return hi - lo
