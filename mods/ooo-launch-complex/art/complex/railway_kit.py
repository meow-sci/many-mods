"""Railway module helpers: the two module atlases (Platform, Railway), their trim cells, face tagging with named surfaces,
instanced UVs, and the UV layout of everything that is not on a cell. Used by m_railway.py (inside Blender) and by
railway_bake.py (cells and surfaces).

Every face of an atlas piece gets, in bmesh face int layers:
  surf  index into SURFACES[atlas]: what it is made of (paint, rubber, glass lamp ...), baked by railway_bake.py
  rcell index into CELLS[atlas] (-1: none): a trim cell drawn in 2D by railway_bake.py (deck plates, webs, rail strip)
  grp   instance group (-1: unique); copy: 0 the master, 1.. copies with the master's UVs (same build calls, same faces)
  cell  1 for every face (materials.MAPPED): the face brings its own UVs, kit.finish keeps them

Faces without a cell are cut into charts (neighbouring faces within CHART_ANGLE of the chart's first face), projected
flat and packed at one texel density into the atlas's AUTO region; copies of an instance group take their master's UVs.
UVs are written to the active layer and to RW_UV; install() wraps kit.finish so they survive it whatever kit does.

Site frame (x east, y north, z up), metres. Atlas pixel rects are (x, y, w, h) from the image's top left."""
import contextlib
import math
import os

import kit
import layout as lay
import materials

ATLAS = 2048
RW_UV = 'RwUV'

# -- surfaces (railway_bake.py has their looks) ------------------------------------------------------------------------------------
SURFACES = {
    'Platform': ['Paint', 'PaintDark', 'DarkSteel', 'Oily', 'Scorch', 'Machined', 'Yellow', 'Galv', 'Rubber', 'Cabinet',
                 'Lamp', 'Red', 'Hazard', 'Skip'],
    'Railway': ['Navy', 'Cream', 'Yellow', 'Black', 'Oily', 'Machined', 'Rubber', 'Lamp', 'SignalRed', 'SignalGreen',
                'SignalAmber', 'Concrete', 'Galv', 'Rust', 'Interior', 'Seat', 'Panel', 'Hazard', 'Skip', 'Grey', 'Wood'],
}
SURF = {a: {n: i for i, n in enumerate(v)} for a, v in SURFACES.items()}
PREVIEW = {   # flat preview colours (sRGB) until the bake exists
    'Paint': '#b7ab92', 'PaintDark': '#7f776a', 'DarkSteel': '#3b3d3f', 'Oily': '#2a2826', 'Scorch': '#2d2a27',
    'Machined': '#b0b2b4', 'Yellow': '#e1b11e', 'Galv': '#9ea3a4', 'Rubber': '#1c1c1d', 'Cabinet': '#c9cbc6',
    'Lamp': '#f2edd8', 'Red': '#a8231f', 'Hazard': '#d8a81c', 'Skip': '#ff00ff', 'Navy': '#1f2f4a', 'Cream': '#ddd2b5',
    'Black': '#232425', 'SignalRed': '#c8201c', 'SignalGreen': '#22b04a', 'SignalAmber': '#e89a1c', 'Concrete': '#a29d94',
    'Rust': '#6b4a35', 'Interior': '#8c968a', 'Seat': '#4a3a2c', 'Panel': '#2c3034', 'Grey': '#8a8d90', 'Wood': '#7a5a3c',
}

# -- trim cells: (x, y, w, h) px; metres along u and v of the picture (what one cell spans) -------------------------------------
CELLS = {
    'Platform': {
        'Deck0': (0, 0, 512, 512), 'Deck1': (512, 0, 512, 512), 'Deck2': (1024, 0, 512, 512), 'Deck3': (1536, 0, 512, 512),
        'Web0': (0, 512, 512, 512), 'Web1': (512, 512, 512, 512), 'WebText': (1024, 512, 512, 512), 'Under': (1536, 512, 512, 512),
        'Hazard': (0, 1024, 512, 64), 'Rim': (512, 1024, 512, 64), 'Edge': (1024, 1024, 256, 64), 'Gap': (1280, 1024, 64, 64),
        'WebWarn': (1344, 1024, 704, 64),
    },
    'Railway': {
        'Rail': (0, 0, 2048, 256), 'Band': (0, 256, 1024, 512),
        'Trough': (1024, 256, 1024, 128), 'Drain': (1024, 384, 1024, 64), 'Flange': (1024, 448, 1024, 64),
        'Paint': (1024, 512, 1024, 32), 'Dark': (1024, 544, 64, 64), 'HoodL': (1088, 544, 960, 112),
        'CabNum1': (1024, 656, 256, 112), 'CabNum2': (1280, 656, 256, 112), 'Emblem': (1536, 656, 128, 112),
        'Fish': (1664, 656, 384, 112),
    },
}
CELL_ID = {a: {n: i for i, n in enumerate(c)} for a, c in CELLS.items()}
AUTO = {'Platform': (0, 1088, 2048, 960), 'Railway': (0, 768, 2048, 1280)}
INSET = 3
SEG = 6.0                                  # metres of rail, band, trough... one strip cell spans along u

# Rail profile (lateral, height) about the rail's centre on its foot, closed, counter-clockwise seen along the rail:
# a 60 kg flat-bottom rail: foot 140 mm, web 17 mm, head 72 mm, 172 mm tall.
RAIL_H = .172
RAIL_PROFILE = [(-.070, 0.0), (.070, 0.0), (.070, .010), (.030, .022), (.0090, .036), (.0090, .118), (.0330, .129),
                (.0360, .141), (.0360, .157), (.0290, .1695), (0.0, .172), (-.0290, .1695), (-.0360, .157), (-.0360, .141),
                (-.0330, .129), (-.0090, .118), (-.0090, .036), (-.030, .022), (-.070, .010)]


def perimeter(profile, closed=True):
    cum = [0.0]
    pts = profile + ([profile[0]] if closed else [])
    for a, b in zip(pts, pts[1:]):
        cum.append(cum[-1] + math.dist(a, b))
    return cum


def rect_uv(atlas, name, inset=INSET):
    x, y, w, h = CELLS[atlas][name] if isinstance(name, str) else name
    e = inset
    return ((x + e) / ATLAS, 1 - (y + h - e) / ATLAS, (x + w - e) / ATLAS, 1 - (y + e) / ATLAS)


# -- tagging -----------------------------------------------------------------------------------------------------------------------
class Tag:
    """Tags faces added to a kit piece shape: `with T(surf, cell=None, inst=None):` (surf a name of SURFACES[atlas]).
    Box faces can be put on cells with box(); strips with strip()."""

    def __init__(self, shape, atlas):
        self.s, self.bm, self.atlas = shape, shape.bm, atlas
        bm = self.bm
        if not bm.loops.layers.uv:
            bm.loops.layers.uv.new('UVMap')
        self.uv = bm.loops.layers.uv.active
        self.rw = bm.loops.layers.uv.get(RW_UV) or bm.loops.layers.uv.new(RW_UV)
        L_ = bm.faces.layers.int
        self.l_surf = L_.get('surf') or L_.new('surf')
        self.l_rcell = L_.get('rcell') or L_.new('rcell')
        self.l_grp = L_.get('grp') or L_.new('grp')
        self.l_copy = L_.get('copy') or L_.new('copy')
        self.l_mark = L_.get(materials.MAPPED) or L_.new(materials.MAPPED)
        self.l_ord = L_.get('ord') or L_.new('ord')
        self.surf_now, self.grp_now, self.copy_now = 'Skip', -1, 0

    @contextlib.contextmanager
    def __call__(self, surf, inst=None):
        old = (self.surf_now, self.grp_now, self.copy_now)
        if inst is not None:
            g = GROUPS.setdefault((self.atlas, inst), len(GROUPS))
            k = COPIES.get((id(self.bm), g), 0)
            COPIES[id(self.bm), g] = k + 1
            self.grp_now, self.copy_now = g, k
        self.surf_now = surf
        n0 = len(self.bm.faces)
        yield self.s
        self.bm.faces.ensure_lookup_table()
        for i in range(n0, len(self.bm.faces)):
            f = self.bm.faces[i]
            if f[self.l_mark]:
                continue                       # tagged on its own (a cell face)
            f[self.l_surf] = SURF[self.atlas][surf]
            f[self.l_grp], f[self.l_copy] = self.grp_now, self.copy_now
            f[self.l_rcell] = -1
            f[self.l_mark] = 1
        self.surf_now, self.grp_now, self.copy_now = old

    def instance(self, inst, frames, build):
        """Build once with build(frames[0]) and copy the result to the other frames (Local), as copies of one instance
        group: identical faces, so the copies share the master's UVs exactly. Inner groups are folded into this one."""
        import bmesh
        from mathutils import Matrix
        bm = self.bm
        g = GROUPS.setdefault((self.atlas, inst), len(GROUPS))
        k0 = COPIES.get((id(bm), g), 0)
        n0 = len(bm.faces)
        build(frames[0])
        bm.faces.ensure_lookup_table()
        fs = [bm.faces[i] for i in range(n0, len(bm.faces))]
        for i, f in enumerate(fs):
            if not f[self.l_mark]:
                f[self.l_mark], f[self.l_surf], f[self.l_rcell] = 1, SURF[self.atlas][self.surf_now], -1
            f[self.l_grp], f[self.l_copy], f[self.l_ord] = g, k0, i
        verts = list({v for f in fs for v in f.verts})
        edges = list({e for f in fs for e in f.edges})

        def mat(F):
            return Matrix.Translation(F.o) @ Matrix.Rotation(F.a, 4, 'Z')
        m0 = mat(frames[0]).inverted()
        for k, Fk in enumerate(frames[1:], 1):
            ret = bmesh.ops.duplicate(bm, geom=verts + edges + fs)
            nv = [e for e in ret['geom'] if isinstance(e, bmesh.types.BMVert)]
            bmesh.ops.transform(bm, matrix=mat(Fk) @ m0, verts=nv)
            for e in ret['geom']:
                if isinstance(e, bmesh.types.BMFace):
                    e[self.l_copy] = k0 + k
        COPIES[id(bm), g] = k0 + len(frames)
        bm.faces.ensure_lookup_table()

    @contextlib.contextmanager
    def group(self, inst):
        """Only the instance group (surfaces given inside by nested calls)."""
        g = GROUPS.setdefault((self.atlas, inst), len(GROUPS))
        k = COPIES.get((id(self.bm), g), 0)
        COPIES[id(self.bm), g] = k + 1
        old = (self.grp_now, self.copy_now)
        self.grp_now, self.copy_now = g, k
        yield
        self.grp_now, self.copy_now = old

    def _face(self, verts, surf=None, cell=None, uvs=None):
        f = self.bm.faces.new(verts)
        f[self.l_surf] = SURF[self.atlas][surf or self.surf_now]
        f[self.l_grp], f[self.l_copy] = self.grp_now, self.copy_now
        f[self.l_mark] = 1
        f[self.l_rcell] = CELL_ID[self.atlas][cell] if cell else -1
        if uvs is not None:
            for lp, x in zip(f.loops, uvs):
                lp[self.uv].uv = x
                lp[self.rw].uv = x
        return f

    def set_cell(self, f, cell, uvs):
        f[self.l_rcell] = CELL_ID[self.atlas][cell]
        for lp, x in zip(f.loops, uvs):
            lp[self.uv].uv = x
            lp[self.rw].uv = x

    def box(self, c, ex, ey, ez, surf=None, cells=None, rot=None, frac=None, surfs=None):
        """Box from centre and three half-axis vectors (site metres). cells: {'+x': name, '-x':, '+y':, '-y':, '+z':, '-z':}
        along the box's own axes; those faces are stretched over their cell (fit, readable from outside; rot: {key: 90k}
        turns the picture; frac: {key: (u0, v0, u1, v1)} uses a part of the cell)."""
        cells, rot, frac, surfs = cells or {}, rot or {}, frac or {}, surfs or {}
        c, ex, ey, ez = (tuple(map(float, q)) for q in (c, ex, ey, ez))
        if lay.dot(lay.cross(ex, ey), ez) < 0:
            ez = lay.mul(ez, -1)
            sw = {'+z': '-z', '-z': '+z'}
            cells, rot, frac, surfs = ({sw.get(k, k): v for k, v in d.items()} for d in (cells, rot, frac, surfs))
        P = {}
        for i in (-1, 1):
            for j in (-1, 1):
                for k in (-1, 1):
                    P[i, j, k] = self.s.vert(lay.add(lay.add(lay.add(c, lay.mul(ex, i)), lay.mul(ey, j)), lay.mul(ez, k)))
        faces = {   # outward winding (counter-clockwise from outside)
            '+x': [(1, -1, -1), (1, 1, -1), (1, 1, 1), (1, -1, 1)], '-x': [(-1, -1, -1), (-1, -1, 1), (-1, 1, 1), (-1, 1, -1)],
            '+y': [(-1, 1, -1), (-1, 1, 1), (1, 1, 1), (1, 1, -1)], '-y': [(-1, -1, -1), (1, -1, -1), (1, -1, 1), (-1, -1, 1)],
            '+z': [(-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)], '-z': [(-1, -1, -1), (-1, 1, -1), (1, 1, -1), (1, -1, -1)],
        }
        out = {}
        for key, idx in faces.items():
            vs = [P[t] for t in idx]
            uvs = None
            if key in cells:
                pts = [tuple(v.co) for v in vs]
                uvs = fit_uv(self.atlas, cells[key], pts, rot.get(key, 0), frac.get(key))
            out[key] = self._face(vs, surfs.get(key, surf), cells.get(key), uvs)
        return out

    def lbox(self, F, lo, hi, surf=None, cells=None, rot=None, frac=None, surfs=None):
        """Box from (u, v, z) corners in a frame F (layout.Frame or Local); cell keys along u (x), v (y), z."""
        c = F.site((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2)
        eu, ev = F.vec((hi[0] - lo[0]) / 2, 0), F.vec(0, (hi[1] - lo[1]) / 2)
        return self.box(c, (*eu, 0), (*ev, 0), (0, 0, (hi[2] - lo[2]) / 2), surf, cells, rot, frac, surfs)

    def strip(self, rings, profile_cells, closed=True, caps=True, u_runs=None):
        """A swept solid with every face on a cell. rings: list of point loops (same length); profile_cells: one entry per
        profile edge (k to k+1): (cell, v0, v1) as fractions of the cell across, or None for an auto face. u_runs: one
        (u0, u1) per segment as fractions of the cell along (default 0..1 each). Caps (n-gons) go on the first edge's cell
        corner or auto."""
        vs = [[self.s.vert(p) for p in ring] for ring in rings]
        n = len(rings[0])
        edges = n if closed else n - 1
        for i in range(len(rings) - 1):
            ua, ub = u_runs[i] if u_runs else (0.0, 1.0)
            for k in range(edges):
                j = (k + 1) % n
                quad = [vs[i][k], vs[i + 1][k], vs[i + 1][j], vs[i][j]]
                pc = profile_cells[k]
                if pc is None:
                    self._face(quad)
                    continue
                cell, v0, v1 = pc
                x0, y0, x1, y1 = rect_uv(self.atlas, cell)
                U = lambda t: x0 + (x1 - x0) * t
                V = lambda t: y0 + (y1 - y0) * t
                self._face(quad, cell=cell, uvs=[(U(ua), V(v0)), (U(ub), V(v0)), (U(ub), V(v1)), (U(ua), V(v1))])
        if caps:
            self._face(list(reversed(vs[0])))
            self._face(vs[-1])
        return vs


GROUPS = {}
COPIES = {}


def fit_uv(atlas, cell, pts, rot=0, frac=None):
    """Stretch one planar face over a cell, readable from outside (u right, v up; north up on flat faces)."""
    x0, y0, x1, y1 = rect_uv(atlas, cell)
    if frac:
        w, h = x1 - x0, y1 - y0
        x0, y0, x1, y1 = x0 + frac[0] * w, y0 + frac[1] * h, x0 + frac[2] * w, y0 + frac[3] * h
    n = materials._normal(pts)
    bu, bv = materials.face_basis(n)
    q = [(lay.dot(p, bu), lay.dot(p, bv)) for p in pts]
    a0, a1 = min(x[0] for x in q), max(x[0] for x in q)
    b0, b1 = min(x[1] for x in q), max(x[1] for x in q)
    out = []
    for a, b in q:
        s, t = materials._rot(((a - a0) / max(a1 - a0, 1e-9), (b - b0) / max(b1 - b0, 1e-9)), rot)
        out.append((x0 + s * (x1 - x0), y0 + t * (y1 - y0)))
    return out


class Local:
    """A frame of origin o (x, y, z), axes u (heading deg), v left, z up; site() takes (u, v, dz) relative to o."""

    def __init__(self, o, heading_deg):
        self.o, self.a = o, math.radians(heading_deg)
        self.c, self.s_ = math.cos(self.a), math.sin(self.a)

    def site(self, u, v, z=0.0):
        return (self.o[0] + u * self.c - v * self.s_, self.o[1] + u * self.s_ + v * self.c, self.o[2] + z)

    def vec(self, u, v):
        return (u * self.c - v * self.s_, u * self.s_ + v * self.c)

    def v3(self, u, v, z=0.0):
        return (*self.vec(u, v), z)

    def sub(self, du, dv, dz=0.0, turn=0.0):
        return Local(self.site(du, dv, dz), math.degrees(self.a) + turn)


# -- UV layout of the rest -----------------------------------------------------------------------------------------------------------
CHART_ANGLE = 44.0
PAD = 2                                    # px between charts
SMALL = .15                                # charts no longer than this (m) share one swatch per surface
THIN = .03                                 # and charts narrower than this (the sides of thin pipes, rails, cables)
SWATCH = 24                                # px; a row of swatches at the bottom of the auto region


def _charts(bm, faces):
    from mathutils import Vector
    cos_lim = math.cos(math.radians(CHART_ANGLE))
    todo = set(faces)
    out = []
    order = sorted(faces, key=lambda f: f.index)
    for f0 in order:
        if f0 not in todo:
            continue
        n0 = f0.normal.copy()
        if n0.length < 1e-9:
            n0 = Vector((0, 0, 1))
        chart, stack = [f0], [f0]
        todo.discard(f0)
        while stack:
            g = stack.pop()
            for e in g.edges:
                for h in e.link_faces:
                    if h in todo and h.normal.dot(n0) > cos_lim:
                        todo.discard(h)
                        chart.append(h)
                        stack.append(h)
        bu, bv = materials.face_basis(tuple(n0))
        bu, bv = Vector(bu), Vector(bv)
        pts = {lp: (lp.vert.co.dot(bu), lp.vert.co.dot(bv)) for g in chart for lp in g.loops}
        pts = _min_box(pts, chart, bu, bv)
        xs, ys = [p[0] for p in pts.values()], [p[1] for p in pts.values()]
        out.append(dict(loops=pts, x0=min(xs), y0=min(ys), w=max(xs) - min(xs), h=max(ys) - min(ys)))
    return out


def _min_box(pts, chart, bu, bv):
    """Turn a chart's 2D points so their bounding box is the smallest (tried along the chart's edge directions)."""
    vals = list(pts.values())
    angs = {0.0}
    for g in chart[:40]:
        for e in g.edges:
            d = e.verts[1].co - e.verts[0].co
            a, b = d.dot(bu), d.dot(bv)
            if a * a + b * b > 1e-8:
                angs.add(round(math.atan2(b, a) % (math.pi / 2), 4))
    best = None
    for an in angs:
        c, s = math.cos(an), math.sin(an)
        xs = [p[0] * c + p[1] * s for p in vals]
        ys = [-p[0] * s + p[1] * c for p in vals]
        area = (max(xs) - min(xs)) * (max(ys) - min(ys))
        if best is None or area < best[0] - 1e-9:
            best = (area, c, s)
    _, c, s = best
    out = {k: (p[0] * c + p[1] * s, -p[0] * s + p[1] * c) for k, p in pts.items()}
    xs, ys = [p[0] for p in out.values()], [p[1] for p in out.values()]
    if max(ys) - min(ys) > max(xs) - min(xs):                  # lying down: shelves pack better
        out = {k: (p[1], -p[0]) for k, p in out.items()}
    return out


def _pack(charts, W, H):
    """Shelf packing at the highest density (px per metre) that fits W x H px. Sets each chart's px origin and density."""
    def try_pack(d):
        x = y = shelf = 0
        place = []
        for c in charts:
            w, h = math.ceil(c['w'] * d) + PAD, math.ceil(c['h'] * d) + PAD
            if w > W:
                return None
            if x + w > W:
                x, y, shelf = 0, y + shelf, 0
            if y + h > H:
                return None
            place.append((x, y))
            x += w
            shelf = max(shelf, h)
        return place
    charts.sort(key=lambda c: (-c['h'], -c['w']))
    lo, hi = 1.0, 4000.0
    best = None
    for _ in range(30):
        mid = (lo + hi) / 2
        p = try_pack(mid)
        if p:
            lo, best = mid, (mid, p)
        else:
            hi = mid
    d, place = best
    for c, (x, y) in zip(charts, place):
        c['px'], c['py'] = x, y
    return d


def layout_uvs(module, atlases=('Platform', 'Railway')):
    """Lay out the UVs of every face not on a cell, per atlas over all pieces and props of the module; copy masters' UVs
    to their copies. Prints the texel density reached."""
    report = {}
    for atlas in atlases:
        shapes = [p['mesh'] for p in list(module.pieces.values()) + list(module.props.values()) if p['material'] == atlas]
        charts = []
        for s in shapes:
            _untagged(s.bm)
            _demote_odd_copies(s.bm)
        for s in shapes:
            bm = s.bm
            l_rcell, l_copy = bm.faces.layers.int.get('rcell'), bm.faces.layers.int.get('copy')
            if l_rcell is None:
                continue
            bm.faces.ensure_lookup_table()
            bm.normal_update()
            auto = [f for f in bm.faces if f[l_rcell] < 0 and f[l_copy] == 0]
            cs = _charts(bm, auto)
            for c in cs:
                c['owner'] = s
            charts += cs
        if not charts:
            continue
        X, Y, W, H = AUTO[atlas]
        small = [c for c in charts if max(c['w'], c['h']) < SMALL or min(c['w'], c['h']) < THIN]
        charts = [c for c in charts if not (max(c['w'], c['h']) < SMALL or min(c['w'], c['h']) < THIN)]
        for c in small:
            s = c['owner']
            si = s.bm.faces.layers.int['surf']
            k = next(iter(c['loops'])).face[si]
            uvl, rwl = s.bm.loops.layers.uv['UVMap'], s.bm.loops.layers.uv[RW_UV]
            sx, sy = X + INSET + k * SWATCH + 4, Y + H - INSET - SWATCH + 4
            sc = (SWATCH - 8) / max(c['w'], c['h'], 1e-6)
            for lp, (a, b) in c['loops'].items():
                uv = ((sx + (a - c['x0']) * sc) / ATLAS, 1 - (sy + (c['h'] - (b - c['y0'])) * sc) / ATLAS)
                lp[uvl].uv = uv
                lp[rwl].uv = uv
        H -= SWATCH + INSET
        if os.environ.get('RW_UVDEBUG'):
            tot = sum(c['w'] * c['h'] for c in charts)
            by = {}
            for c in charts:
                f = next(iter(c['loops'])).face
                k = (c['owner'].name if hasattr(c['owner'], 'name') else '?', SURFACES[atlas][f[c['owner'].bm.faces.layers.int['surf']]])
                by[k] = by.get(k, 0) + c['w'] * c['h']
            print('UVDEBUG', atlas, 'area', round(tot, 1), 'longest', round(max(max(c['w'], c['h']) for c in charts), 1))
            for k, v in sorted(by.items(), key=lambda kv: -kv[1])[:15]:
                print('UVDEBUG  ', k, round(v, 1))
            for c in sorted(charts, key=lambda c: -c['w'] * c['h'])[:12]:
                f = next(iter(c['loops'])).face
                print('UVDEBUG    chart', SURFACES[atlas][f[c['owner'].bm.faces.layers.int['surf']]], round(c['w'], 2), round(c['h'], 2),
                      len({lp.face for lp in c['loops']}), tuple(round(x, 1) for x in f.calc_center_median()), tuple(round(x, 2) for x in f.normal))
        d = _pack(charts, W - 2 * INSET, H - 2 * INSET)
        report[atlas] = (round(d), len(charts), len(small))
        for c in charts:
            s = c['owner']
            uvl, rwl = s.bm.loops.layers.uv['UVMap'], s.bm.loops.layers.uv[RW_UV]
            for lp, (a, b) in c['loops'].items():
                px = X + INSET + c['px'] + PAD / 2 + (a - c['x0']) * d
                py = Y + INSET + c['py'] + PAD / 2 + (c['h'] - (b - c['y0'])) * d
                uv = (px / ATLAS, 1 - py / ATLAS)
                lp[uvl].uv = uv
                lp[rwl].uv = uv
        # copies
        for s in shapes:
            bm = s.bm
            uvl, rwl = bm.loops.layers.uv['UVMap'], bm.loops.layers.uv[RW_UV]
            for g, copies in _groups(bm).items():
                master = copies.get(0, [])
                for k, fs in copies.items():
                    if k == 0:
                        continue
                    for fa, fb in zip(master, fs):
                        for la, lb in zip(fa.loops, fb.loops):
                            lb[uvl].uv = la[uvl].uv
                            lb[rwl].uv = la[uvl].uv
    print('UVLAYOUT', module.name, {a: f'{d} px/m, {n} charts, {m} small' for a, (d, n, m) in report.items()}, flush=True)
    return report


def _groups(bm):
    l_grp, l_copy = bm.faces.layers.int.get('grp'), bm.faces.layers.int.get('copy')
    groups = {}
    if l_grp is None:
        return groups
    bm.faces.ensure_lookup_table()
    for f in bm.faces:
        if f[l_grp] >= 0:
            groups.setdefault(f[l_grp], {}).setdefault(f[l_copy], []).append(f)
    l_ord = bm.faces.layers.int.get('ord')
    if l_ord is not None:
        for copies in groups.values():
            for fs in copies.values():
                fs.sort(key=lambda f: f[l_ord])
    return groups


def _untagged(bm):
    """Faces made outside any Tag block: auto UVs, the atlas's first surface."""
    L_ = bm.faces.layers.int
    mark = L_.get(materials.MAPPED)
    if mark is None:
        return
    for f in bm.faces:
        if not f[mark]:
            f[mark], f[L_['rcell']], f[L_['grp']], f[L_['copy']], f[L_['surf']] = 1, -1, -1, 0, 0


def _demote_odd_copies(bm):
    """Copies whose faces do not match their master's (a hull came out differently) get UVs of their own."""
    l_grp, l_copy = bm.faces.layers.int.get('grp'), bm.faces.layers.int.get('copy')
    odd = 0
    for g, copies in _groups(bm).items():
        master = copies.get(0)
        for k, fs in copies.items():
            if k == 0:
                continue
            if not master or len(fs) != len(master) or any(len(a.verts) != len(b.verts) for a, b in zip(master, fs)):
                for f in fs:
                    f[l_grp], f[l_copy] = -1, 0
                odd += 1
    if odd:
        print('UVLAYOUT', odd, 'copies differ from their masters: unwrapped on their own', flush=True)


def install(module):
    """Make kit keep the module's UVs (and show the baked maps in the .blend once they exist)."""
    orig_finish = kit.finish

    def finish(bm, material, smooth, *rest):
        orig_finish(bm, material, smooth, *rest)
        rw = bm.loops.layers.uv.get(RW_UV)
        if rw is None:
            return
        uv = bm.loops.layers.uv.active if bm.loops.layers.uv.active.name != RW_UV else bm.loops.layers.uv['UVMap']
        for f in bm.faces:
            for lp in f.loops:
                lp[uv].uv = lp[rw].uv
        bm.loops.layers.uv.remove(rw)
    kit.finish = finish

    orig_material = kit.blender_material

    def blender_material(name):
        m = orig_material(name)
        if name in CELLS and not m.get('rw_textured'):
            texture_material(m, name)
        return m
    kit.blender_material = blender_material


def texture_material(m, atlas):
    """Wire the atlas maps into a Blender material when they are larger than placeholders (for previews)."""
    import bpy
    path = lay.TEXTURES / f'{materials.tex_name(atlas, "Diffuse")}.png'
    if not path.exists():
        return
    img = bpy.data.images.load(str(path), check_existing=True)
    if img.size[0] <= materials.PLACEHOLDER:
        return
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    t = nt.nodes.new('ShaderNodeTexImage')
    t.image = img
    nt.links.new(t.outputs['Color'], b.inputs['Base Color'])
    orm = bpy.data.images.load(str(lay.TEXTURES / f'{materials.tex_name(atlas, "ORM")}.png'), check_existing=True)
    orm.colorspace_settings.name = 'Non-Color'
    to = nt.nodes.new('ShaderNodeTexImage')
    to.image = orm
    sep = nt.nodes.new('ShaderNodeSeparateColor')
    nt.links.new(to.outputs['Color'], sep.inputs[0])
    nt.links.new(sep.outputs[1], b.inputs['Roughness'])
    nt.links.new(sep.outputs[2], b.inputs['Metallic'])
    mul = nt.nodes.new('ShaderNodeMix')
    mul.data_type = 'RGBA'
    mul.blend_type = 'MULTIPLY'
    mul.inputs[0].default_value = 1.0
    nt.links.new(t.outputs['Color'], mul.inputs[6])
    nt.links.new(sep.outputs[0], mul.inputs[7])
    nt.links.new(mul.outputs[2], b.inputs['Base Color'])
    nimg = bpy.data.images.load(str(lay.TEXTURES / f'{materials.tex_name(atlas, "Normal")}.png'), check_existing=True)
    nimg.colorspace_settings.name = 'Non-Color'
    tn = nt.nodes.new('ShaderNodeTexImage')
    tn.image = nimg
    nm = nt.nodes.new('ShaderNodeNormalMap')
    nt.links.new(tn.outputs['Color'], nm.inputs['Color'])
    nt.links.new(nm.outputs['Normal'], b.inputs['Normal'])
    ep = lay.TEXTURES / f'{materials.tex_name(atlas, "Emissive")}.png'
    if ep.exists():
        eimg = bpy.data.images.load(str(ep), check_existing=True)
        te = nt.nodes.new('ShaderNodeTexImage')
        te.image = eimg
        nt.links.new(te.outputs['Color'], b.inputs['Emission Color'])
        b.inputs['Emission Strength'].default_value = 4.0
    m['rw_textured'] = True
