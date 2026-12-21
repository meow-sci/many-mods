"""Helpers of module vab: building in the VAB's frame (u toward the opening, v to its left, z up) or in any local frame
turned about z, pieces whose faces default to a named surface (bake.py), and the floor decals of the VabDecals atlas.

The DECALS table is plain Python (vab_textures.py reads it without Blender); the geometry helpers need bpy."""
import contextlib
import math

import layout as lay

V = lay.VAB

# VabDecals (2048 px): rectangles x, y (from the top left), w, h. Strips run along u; their height is the line's width.
DECAL_SIZE = 2048
DECALS = {
    'YellowLine': (0, 0, 1024, 64),
    'WhiteLine':  (0, 64, 1024, 64),
    'RedLine':    (0, 128, 1024, 64),
    'Joint':      (0, 192, 1024, 32),       # saw cut, sealant, dark
    'HazardLine': (0, 224, 1024, 128),      # yellow and black bands
    'Tyres':      (0, 352, 1024, 160),      # two worn dark tracks along u
    'Chevrons':   (0, 512, 1024, 256),      # yellow chevrons pointing to +u
    'HighBay':    (0, 768, 1024, 192),      # HIGH BAY 1, white stencil
    'KeepClear':  (0, 960, 1024, 192),      # KEEP CLEAR - PLATFORM PATH, yellow
    'KeepOut':    (1024, 0, 512, 512),      # hatched square with a border, yellow and black
    'Stain0':     (1536, 0, 512, 512),      # grime blotch
    'Oil':        (1024, 512, 512, 512),    # dark glossy oil
    'Stain1':     (1536, 512, 512, 512),    # water marks, rings
    'Drain':      (1024, 1024, 256, 256),   # square floor drain grate in its frame
    'PitCover':   (1280, 1024, 256, 256),   # chequer plate cover with lift holes
    'Bay1':       (1536, 1024, 256, 256),   # numerals in a ring
    'Bay2':       (1792, 1024, 256, 256),
    'Bay3':       (1536, 1280, 256, 256),
    'Bay4':       (1792, 1280, 256, 256),
    'Arrow':      (1024, 1280, 256, 256),   # white walkway arrow pointing to +u
    'Scuffs':     (1280, 1280, 256, 256),   # light scuffs and footprints of dust
    'Deck24':     (0, 1152, 512, 128),      # deck level plates: white on clear, readable from below
    'Deck44':     (512, 1152, 512, 128),
    'Deck64':     (0, 1280, 512, 128),
    'Deck84':     (512, 1280, 512, 128),
    'Walkway':    (0, 1408, 1024, 128),     # green walkway band with white edges and integrated arrow
    'Mat':        (1024, 1536, 512, 512),   # dark rubber mat with a ribbed face
    'Crack':      (0, 1536, 1024, 128),     # a filled crack, dark sealant wandering along u
    'Walkwear':   (0, 1664, 1024, 256),     # worn, polished walking line: lighter, smoother band
    'ColumnGrime': (0, 1920, 128, 128),     # dirt and boot scuffs round a column's foot
    'Clear':      (2016, 2016, 32, 32),
}


def decal_uv(name):
    x, y, w, h = DECALS[name]
    S = DECAL_SIZE
    return x / S, 1 - (y + h) / S, (x + w) / S, 1 - y / S


# -- frames ------------------------------------------------------------------------------------------------------------------
def matrix(u=0.0, v=0.0, z=0.0, yaw=0.0):
    """VAB frame point (u, v, z) and a turn of yaw degrees about z to site metres."""
    from mathutils import Matrix
    x, y = V.site(u, v)
    return Matrix.Translation((x, y, z)) @ Matrix.Rotation(V.a + math.radians(yaw), 4, 'Z')


def to_site(p, u=0.0, v=0.0, z=0.0, yaw=0.0):
    a = math.radians(yaw)
    lu, lv = u + p[0] * math.cos(a) - p[1] * math.sin(a), v + p[0] * math.sin(a) + p[1] * math.cos(a)
    return V.site(lu, lv, z + p[2])


def copy_into(dst, src, mat):
    """Move src's faces (with their int layers and UVs) into dst through mat; frees src."""
    import bmesh
    sb, db = src.bm, dst.bm
    bmesh.ops.transform(sb, matrix=mat, verts=sb.verts[:])
    ints = [(sb.faces.layers.int[k], db.faces.layers.int.get(k) or db.faces.layers.int.new(k)) for k in sb.faces.layers.int.keys()]
    su = sb.loops.layers.uv.active
    du = (db.loops.layers.uv.active or db.loops.layers.uv.new('UVMap')) if su else None
    vmap = {vv: db.verts.new(vv.co) for vv in sb.verts}
    for f in sb.faces:
        nf = db.faces.new([vmap[vv] for vv in f.verts])
        nf.smooth = f.smooth
        for a, b in ints:
            nf[b] = f[a]
        if su:
            for la, lb in zip(f.loops, nf.loops):
                lb[du].uv = la[su].uv
    sb.free()


@contextlib.contextmanager
def local(s, u=0.0, v=0.0, z=0.0, yaw=0.0):
    """`with local(s, u, v, z, yaw) as t:` build in a local frame (x forward, y left, z up) placed at VAB point (u, v, z)
    and turned yaw degrees from the VAB's axis; s keeps the faces. local(s) alone builds in VAB frame coordinates."""
    import kit
    t = kit.Mesh()
    for k in s.bm.faces.layers.int.keys():
        t.bm.faces.layers.int.new(k)
    if s.bm.loops.layers.uv.active is not None:
        t.bm.loops.layers.uv.new('UVMap')
    t.vab_local = True
    yield t
    if getattr(s, 'vab_local', False):                  # nested: (u, v, z) and yaw are in the outer local frame
        from mathutils import Matrix
        mat = Matrix.Translation((u, v, z)) @ Matrix.Rotation(math.radians(yaw), 4, 'Z')
    else:
        mat = matrix(u, v, z, yaw)
    copy_into(s, t, mat)


def _library():
    import bake
    return bake.library


@contextlib.contextmanager
def piece(M, name, material, default=None, uv=False, **kw):
    """A piece built in VAB frame coordinates. On a module atlas, faces without a surface get `default`; on a shared atlas
    the cell layers exist from the start; uv=True gives a UV layer (decals)."""
    import materials
    with M.piece(name, material, **kw) as s:
        if material in materials.CELLS or uv:
            materials.ensure_layers(s.bm)
        if default:
            s.bm.faces.layers.int.get('surface') or s.bm.faces.layers.int.new('surface')
        with local(s) as t:
            yield t
        if default:
            lay_ = s.bm.faces.layers.int['surface']
            idx = _library().NAMES.index(default) + 1
            for f in s.bm.faces:
                if f[lay_] == 0:
                    f[lay_] = idx


# -- decals --------------------------------------------------------------------------------------------------------------------
def decal(t, name, centre, along, length, width, normal=(0, 0, 1), lift=.012, thick=.004, chop=12.0, flip_v=False):
    """A decal on a surface, in the coordinates t works in: `length` along `along`, `width` across (to the left of along seen
    from the normal), `lift` off the surface, as a closed slab `thick` deep. Long ones are cut into pieces of at most `chop`
    metres, each carrying the whole picture (lines and tracks repeat along u)."""
    from mathutils import Vector
    n = Vector(normal).normalized()
    a = Vector(along)
    a = (a - n * a.dot(n)).normalized()
    b = n.cross(a)
    k = max(1, math.ceil(length / chop - 1e-6))
    seg = length / k
    cl = decal_uv('Clear')
    cc = ((cl[0] + cl[2]) / 2, (cl[1] + cl[3]) / 2)
    r = decal_uv(name)
    vs = (r[3], r[1]) if flip_v else (r[1], r[3])
    bm = t.bm
    uvl = bm.loops.layers.uv.verify()
    for i in range(k):
        c = Vector(centre) + a * (-length / 2 + seg * (i + .5)) + n * (lift - thick / 2)
        corners = [c - a * seg / 2 - b * width / 2, c + a * seg / 2 - b * width / 2,
                   c + a * seg / 2 + b * width / 2, c - a * seg / 2 + b * width / 2]
        n0 = len(bm.faces)
        t.rings([[p - n * thick / 2 for p in corners], [p + n * thick / 2 for p in corners]])
        bm.faces.ensure_lookup_table()
        new = [bm.faces[j] for j in range(n0, len(bm.faces))]
        for f in new:
            for lp in f.loops:
                lp[uvl].uv = cc
        for lp, (ii, jj) in zip(new[-1].loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
            lp[uvl].uv = ((r[0], r[2])[ii], vs[jj])


# -- steel kit (in t's coordinates) --------------------------------------------------------------------------------------------
def railing(t, pts, h=1.0, post=1.6, w=.045, mid=True, toe=True, posts=True):
    """Hand rail along points (x, y, z on the walking surface): top rail, knee rail, toe board, posts."""
    for a, b in zip(pts, pts[1:]):
        L = math.dist(a, b)
        if L < 1e-3:
            continue
        for z, ww, hh in ((h, w, w), (h * .5, w * .7, w * .7)) if mid else ((h, w, w),):
            t.beam((a[0], a[1], a[2] + z), (b[0], b[1], b[2] + z), ww, hh, up=(0, 0, 1))
        if toe:
            t.beam((a[0], a[1], a[2] + .05), (b[0], b[1], b[2] + .05), .01, .1, up=(0, 0, 1))
        if posts:
            n = max(1, round(L / post))
            for i in range(n):
                q = lay.lerp(a, b, i / n)
                t.box((q[0] - w / 2, q[1] - w / 2, q[2]), (q[0] + w / 2, q[1] + w / 2, q[2] + h))
    q = pts[-1]
    if posts:
        t.box((q[0] - w / 2, q[1] - w / 2, q[2]), (q[0] + w / 2, q[1] + w / 2, q[2] + h))


def arc_pts(r, a0, a1, z, n, c=(0.0, 0.0)):
    return [(c[0] + r * math.cos(a0 + (a1 - a0) * i / n), c[1] + r * math.sin(a0 + (a1 - a0) * i / n), z) for i in range(n + 1)]
