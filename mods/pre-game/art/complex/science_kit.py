"""Helpers of module science: building in the Science Center's frame (u east, the bubble's axis; v north; z up) or in any
local frame turned about z, and pieces whose faces default to a named surface of the Builds atlas (bake.py) or a cell of a
shared atlas (materials.py).

    with piece(M, 'Probe', 'Builds', default='WhitePaint', interior=True) as t:     # t: a kit Mesh in site metres
        with local(t, u, v, z, yaw) as q:                                            # q: x forward, y left, z up
            with q.surface('FoilGold'):
                q.box(...)
"""
import contextlib
import math

import layout as lay

S = lay.BUBBLES['science'].frame
F0 = lay.FLOOR


def matrix(u=0.0, v=0.0, z=0.0, yaw=0.0):
    """Science frame point (u, v, z) and a turn of yaw degrees about z (from the frame's u) to site metres."""
    from mathutils import Matrix
    x, y = S.site(u, v)
    return Matrix.Translation((x, y, z)) @ Matrix.Rotation(S.a + math.radians(yaw), 4, 'Z')


def site(u, v, z=None):
    return S.site(u, v, z)


def to_site(p, u=0.0, v=0.0, z=0.0, yaw=0.0):
    a = math.radians(yaw)
    lu, lv = u + p[0] * math.cos(a) - p[1] * math.sin(a), v + p[0] * math.sin(a) + p[1] * math.cos(a)
    return S.site(lu, lv, z + p[2])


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
    """`with local(s, u, v, z, yaw) as t:` build in a local frame (x forward, y left, z up) placed at science point (u, v, z)
    and turned yaw degrees; s keeps the faces (surfaces, cells and UVs)."""
    import kit
    t = kit.Mesh()
    for k in s.bm.faces.layers.int.keys():
        t.bm.faces.layers.int.new(k)
    if s.bm.loops.layers.uv.active is not None:
        t.bm.loops.layers.uv.new('UVMap')
    yield t
    copy_into(s, t, matrix(u, v, z, yaw))


@contextlib.contextmanager
def piece(M, name, material, default=None, remap=None, **kw):
    """A piece built in science frame coordinates (u, v, z). On Builds, faces without a surface get `default`; on a shared
    atlas faces without a cell get `cell=` or the atlas default. `remap` swaps surfaces afterwards ({'WhitePaint':
    'UsedWhitePaint'}): the same builders make worn test kit or barely handled flight hardware."""
    import materials
    import bake
    with M.piece(name, material, **kw) as s:
        if material in materials.CELLS:
            materials.ensure_layers(s.bm)
        if default:
            s.bm.faces.layers.int.get('surface') or s.bm.faces.layers.int.new('surface')
        with local(s) as t:
            yield t
        if default:
            lay_ = s.bm.faces.layers.int['surface']
            idx = bake.library.NAMES.index(default) + 1
            for f in s.bm.faces:
                if f[lay_] == 0:
                    f[lay_] = idx
        if remap:
            lay_ = s.bm.faces.layers.int['surface']
            names = bake.library.NAMES
            swap = {names.index(a) + 1: names.index(b) + 1 for a, b in remap.items()}
            for f in s.bm.faces:
                f[lay_] = swap.get(f[lay_], f[lay_])


@contextlib.contextmanager
def nothing():
    yield


# -- small shapes, in whatever frame the mesh is in ----------------------------------------------------------------------------
def frame_rail(t, pts, h=.75, post=1.2, w=.04, mid=True):
    """Hand rail at h over a polyline of (x, y, z): top bar, middle bar, posts."""
    for segment, (a, b) in enumerate(zip(pts, pts[1:])):
        t.beam((a[0], a[1], a[2] + h), (b[0], b[1], b[2] + h), w, w, up=(0, 0, 1))
        if mid:
            t.beam((a[0], a[1], a[2] + h * .5), (b[0], b[1], b[2] + h * .5), w * .7, w * .7, up=(0, 0, 1))
        n = max(1, round(math.dist(a[:2], b[:2]) / post))
        for i in range(1 if segment else 0, n + 1):       # adjacent runs share a post at their joint
            q = lay.lerp(a, b, i / n)
            t.box((q[0] - w / 2, q[1] - w / 2, q[2]), (q[0] + w / 2, q[1] + w / 2, q[2] + h))


def tube(t, pts, r, n=6):
    t.tube_path(pts, r, n)


def caster(t, x, y, z=0.0, r=.05):
    """A swivel caster under a frame corner at (x, y) whose frame bottom is z + 2r."""
    t.box((x - r, y - r * .8, z + r * 1.6), (x + r, y + r * .8, z + r * 2))
    t.cylinder((x, y - r * .45, z + r), (x, y + r * .45, z + r), r, 8)


def bolts_ring(t, c, axis, radius, count, head=.012, h=.01):
    t.bolt_ring(c, axis, radius, count, head, h, n=6)


def wedge_hull(t, pts):
    t.hull(pts)


def harness(t, a, b, sag=.12, r=.012, n=5, wiggle=0.0, rng=None):
    """A cable or harness from a to b hanging in a shallow curve."""
    pts = []
    for i in range(n + 1):
        f = i / n
        p = lay.lerp(a, b, f)
        dz = -4 * sag * f * (1 - f)
        j = (rng.uniform(-wiggle, wiggle) if rng and 0 < i < n else 0.0)
        pts.append((p[0] + j, p[1] - j, p[2] + dz))
    t.tube_path(pts, r, 5)


@contextlib.contextmanager
def at(s, u=0.0, v=0.0, z=0.0, yaw=0.0):
    """Like local(), for a mesh that is itself in science frame coordinates (the mesh piece() yields): build in a local
    frame placed at (u, v, z) of the science frame, turned yaw degrees."""
    import kit
    from mathutils import Matrix
    t = kit.Mesh()
    for k in s.bm.faces.layers.int.keys():
        t.bm.faces.layers.int.new(k)
    if s.bm.loops.layers.uv.active is not None:
        t.bm.loops.layers.uv.new('UVMap')
    yield t
    copy_into(s, t, Matrix.Translation((u, v, z)) @ Matrix.Rotation(math.radians(yaw), 4, 'Z'))


def lp(u, v, yaw, x, y):
    """Science frame (u, v) of local point (x, y) of a thing placed at (u, v) turned yaw degrees."""
    a = math.radians(yaw)
    return u + x * math.cos(a) - y * math.sin(a), v + x * math.sin(a) + y * math.cos(a)
