"""Body of the Mars Baja truck (BodyMarsBaja): build, check, bake, keep and render. Blender only, nothing is exported.

    blender --background --factory-startup --python-exit-code 1 --python baja_body_mars.py -- --stage model check bake keep render
            --work <folder with copies of the wheel, seat, core and Library .blend files> --ref <folder of kitten_part.blend,
            core_panels.blend> [--output <folder>] [--views front34 side] [--source out|kept] [--samples 40] [--size 4096]

Truck frame, as in baja_truck_body.py: X = height above the ground at ride height, Y outboard, Z forward, metres. The object's
origin is at the height of the corners' pads (padHeight), so a part's own X is h minus padHeight.

Structure: two box longerons run from lip to lip. Over each axle a machined plate per side takes the corner, with a tower
for the shock. Between the axles sill, hoop and posts widen to 2 m round the crew, and struts with bonded end fittings bring
that width back into the towers and the longerons. The floor runs on level behind the seats to the tail; between the front
towers, under an open frame in the shape of a hood, lies a lower tray. Both stay free for the player's parts; the core and
the batteries stand on the floor as parts of their own."""
import argparse
import json
import math
import random
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import geo  # noqa: E402
import spec  # noqa: E402
import baja_truck_detail as dt  # noqa: E402
from baja_truck_detail import bar, panel, turned, weld_ring  # noqa: E402
from baja_truck_kit import SLOT, X, Y, Z, load, paint  # noqa: E402
from geo import V  # noqa: E402

NAME = 'BodyMarsBaja'
TAU = math.tau
P = V
# Slot of the shared flat table -> this set's surface (surfaces_baja_body_mars.py), and its share of the texel density.
SURF = {'Ti': ('Titanium', 1.), 'Alu': ('Aluminium', 1.), 'Gold': ('GoldAnodise', 1.), 'White': ('White', 1.), 'Panel': ('Composite', .85),
        'Kapton': ('Foil', .35), 'Black': ('Black', 1.), 'Bolt': ('Bolt', 1.),
        'Rubber': ('Rubber', .8), 'Visor': ('Display', 1.), 'Skid': ('Belly', .45), 'TiWeld': ('Weld', 1.)}
R, DECK, SILL, LIP = .0254, .905, .885, .697
LIP_Z, SIDE, TRAY = 2.70, 1.00, .765
SEAT = (DECK, .46, -.10)
CORE, BATTERIES = (DECK, 0, -.74), ((DECK, .40, -.74), (DECK, -.40, -.74))      # separate parts, in one row behind the seats
OUTRIGGERS = (-.70, -.22, .26, .74)
CORNER, EDGE = .289, ((.86, -.79), (.289, -1.475))              # half width of the decks in the axle bays; the rear deck's slanting edge
FRONT = ((.74, .815), (.289, 1.475), (.289, 2.427))


class Body(dt.Solid):
    """Solid whose tubes and bolts lay their own UV islands (metres); everything else is unfolded by unwrap()."""
    def __init__(self, pivot):
        super().__init__(pivot)
        bm = self.bm
        bm.loops.layers.uv.new('UVMap')
        bm.loops.layers.float_vector.new('meta')
        bm.faces.layers.int.new('isl')
        lay = bm.loops.layers                                  # adding a layer moves the others: fetch them all again
        self.loc, self.meta, self.uv = lay.float_vector['loc'], lay.float_vector['meta'], lay.uv['UVMap']
        self.soft, self.bury, self.isl = (bm.faces.layers.int[n] for n in ('soft', 'bury', 'isl'))
        self.count = 0

    def tag(self):
        self.count += 1
        return self.count

    def pipe(self, path, r, n=12, caps=(0, 0), r1=None, surf='Ti', hot=False):
        full = [Vector(path[0])]
        for q in path[1:]:
            q, a = Vector(q), full[-1]
            k = max(1, math.ceil((q - a).length / 1.15))
            full += [a.lerp(q, i / k) for i in range(1, k + 1)]
        L = sum((b - a).length for a, b in zip(full, full[1:]))
        n0 = len(self.bm.faces)
        with paint(self, surf):
            dt.pipe(self, full, r, n, caps, r1)
        ids = {}
        for f in list(self.bm.faces)[n0:]:
            if len(f.verts) > 4:
                continue
            lc = [lp[self.loc] for lp in f.loops]
            k = int(min(q[0] for q in lc) / 1.15 + 1e-3)
            f[self.isl] = ids.setdefault(k, None) or ids.__setitem__(k, self.tag()) or ids[k]
            for lp, q in zip(f.loops, lc):
                lp[self.uv].uv = (q[0], q[1] * TAU * r)
                lp[self.meta] = (0, L, 1. if hot else 0.)

    def bolt(self, p, axis, r=.007, small=False, surf='Bolt', phase=0.):
        """The one hex head (baja_truck_detail.hexhead), unfolded like a paper cup pressed flat."""
        n0 = len(self.bm.faces)
        dt.hexhead(self, p, axis, r, surf=surf, small=small, phase=phase)
        faces = list(self.bm.faces)[n0:]
        k, h = self.tag(), r * 1.058
        d = geo.P(Vector(axis).normalized())
        c = geo.P(Vector(p) - self.pivot)
        u = geo.P(geo.basis(Vector(axis))[0])
        w = d.cross(u)
        for f in faces:
            f[self.isl] = k
            for lp in f.loops:
                q = lp.vert.co - c
                a, b, z = q.dot(u), q.dot(w), q.dot(d)
                rad = math.hypot(a, b)
                flat = r * .875 + ((h - z) * 1.05 if z < h - 1e-5 else 0)
                lp[self.uv].uv = (a / rad * flat, b / rad * flat)




    def seen(self, bm, rays=40):
        """Share of the sky each face can see past the rest of the body; faces that see none of it are deleted."""
        from mathutils.bvhtree import BVHTree
        lay = bm.faces.layers.float.new('seen')
        bm.normal_update()
        tree = BVHTree.FromBMesh(bm, epsilon=0.)
        rng = random.Random(9)
        dirs = []
        for i in range(rays * 2):                              # even spread over the sphere
            z = 1 - (2 * i + 1) / (rays * 2)
            a, q = i * 2.399963, math.sqrt(1 - z * z)
            dirs.append(Vector((q * math.cos(a), q * math.sin(a), z)))
        out, gone = {}, []
        for f in bm.faces:
            vs = [v.co for v in f.verts]
            c, n = f.calc_center_median(), f.normal
            pts = [c] + [c.lerp(v, .85) for v in vs]
            for _ in range(min(24, int(f.calc_area() / .012))):
                w = [rng.random() ** 2 for _ in vs]
                k = sum(w)
                pts.append(sum((v * q / k for v, q in zip(vs, w)), Vector()))
            free = 0
            for q in pts:
                o = q + n * 4e-4
                free += sum(1 for d in dirs if d.dot(n) > .05 and tree.ray_cast(o, d)[0] is None)
            out[f] = free / len(pts) / rays
            if not free:
                gone.append(f)
        n = sum(len(f.verts) - 2 for f in gone)
        for f, v in out.items():
            f[lay] = v
        bmesh.ops.delete(bm, geom=gone, context='FACES')
        print(f'HIDDEN {n} triangles that nothing outside can see were left out', flush=True)

    # -- finishing ----------------------------------------------------------------------------------------------------
    def unwrap(self, bm):
        """Planar islands for every face without its own, grown over neighbours that turn less than 40 degrees."""
        uv, isl, meta = bm.loops.layers.uv['UVMap'], bm.faces.layers.int['isl'], bm.loops.layers.float_vector['meta']
        bm.faces.ensure_lookup_table()
        bm.normal_update()
        rng = random.Random(4)
        seen = set()
        for f in bm.faces:                                     # a random number per closed piece
            if f.index in seen:
                continue
            todo, val = [f], rng.random()
            seen.add(f.index)
            while todo:
                g = todo.pop()
                for lp in g.loops:
                    m = lp[meta]
                    lp[meta] = (val, m[1], m[2])
                for e in g.edges:
                    for q in e.link_faces:
                        if q.index not in seen:
                            seen.add(q.index)
                            todo.append(q)
        groups = {}
        for f in bm.faces:
            if f[isl]:
                groups.setdefault(f[isl], []).append(f)
        n = self.count + 1
        for f in sorted(bm.faces, key=lambda q: -q.calc_area()):
            if f[isl]:
                continue
            f[isl], todo, grp, nrm = n, [f], [f], f.normal.copy()
            while todo:
                g = todo.pop()
                for e in g.edges:
                    for q in e.link_faces:
                        if not q[isl] and q.material_index == f.material_index and q.normal.dot(nrm) > .77:
                            q[isl] = n
                            grp.append(q)
                            todo.append(q)
            edge = max(f.edges, key=lambda e: e.calc_length())
            u = (edge.verts[1].co - edge.verts[0].co)
            u = (u - nrm * u.dot(nrm)).normalized()
            w = nrm.cross(u)
            for q in grp:
                for lp in q.loops:
                    lp[uv].uv = (lp.vert.co.dot(u), lp.vert.co.dot(w))
            groups[n] = grp
            n += 1
        dens = {SLOT[k]: v[1] for k, v in SURF.items()}
        lay = bm.faces.layers.float.get('seen')
        for i, grp in enumerate(groups.values()):              # apart from each other, or the packer takes neighbours for one
            d = dens[grp[0].material_index]
            if lay:                                            # tucked away or looking at the ground: fewer texels
                v = max(f[lay] for f in grp)
                d *= .45 if v < .04 else .7 if v < .12 else 1.
                if sum(f.normal.z * f.calc_area() for f in grp) < -.75 * sum(f.calc_area() for f in grp):
                    d *= .6
            lo = [min(lp[uv].uv[k] for f in grp for lp in f.loops) for k in (0, 1)]
            for f in grp:
                for lp in f.loops:
                    lp[uv].uv = ((lp[uv].uv[0] - lo[0]) * d + i % 40 * 8., (lp[uv].uv[1] - lo[1]) * d + i // 40 * 8.)
        bm.faces.layers.int.remove(isl)
        if lay:
            bm.faces.layers.float.remove(bm.faces.layers.float['seen'])
        return len(groups)


def flip(q):
    return V(q[0], -q[1], q[2])


def both(f):
    """f(side, m): m mirrors a point (h, y, z) given for the right side."""
    for g in (1, -1):
        f(g, lambda h, y, z, g=g: V(h, g * y, z))


def rounded(pts, k=.10, per=4):
    return dt.round_path(pts, k, per)


def strut(s, a, b, r=.019, o=(.030, .030), n=None, sleeve=.070, bolts=False, side=None):
    """Titanium tube between two nodes; sleeve > 0 gives it machined end fittings that start inside the node."""
    a, b, n = Vector(a), Vector(b), n or (12 if r > .02 else 8)
    d = (b - a).normalized()
    s.pipe([a + d * (o[0] + sleeve * .7), b - d * (o[1] + sleeve * .7)], r, n)
    for p, e, off in ((a, d, o[0]), (b, -d, o[1])) if sleeve else ():
        turned(s, [(0, off, 'Alu'), (r + .0055, off), (r + .0055, off + sleeve * .75), (r - .001, off + sleeve, '-'), (0, off + sleeve)], p, e, n)
        if bolts:
            u = geo.basis(d, side or V(1, 0, 0))[0]
            for g in (-1, 1):
                s.bolt(p + e * (off + sleeve * .40) + u * g * (r + .0048), u * g, .0070, small=True)


def node(s, c, axis, r=.036, half=.042, n=10, cap=True):
    """Machined node: a chamfered barrel with a bolt through it, where tubes meet."""
    c, d = Vector(c), Vector(axis).normalized()
    turned(s, [(r - .007, -half, 'Alu'), (r, -half + .007), (r, half - .007), (r - .007, half)], c, d, n)
    if cap:
        for g in (-1, 1):
            s.bolt(c + d * g * (half - .0005), d * g, .013, small=True)


def chamfered(s, lo, hi, c=.004, surf=None):
    """Box; small ones keep sharp edges, which the baked normals round."""
    n0 = len(s.bm.faces)
    if c < .005:
        s.box(lo, hi)
    else:
        s.rbox(Vector(lo), Vector(hi), c, 1)
    if surf:
        for f in list(s.bm.faces)[n0:]:
            f.material_index = SLOT[surf]


def handle(s, pts, r=.0125, k=.05):
    """Gold anodised grab handle on two round feet."""
    s.pipe(rounded(pts, k, 3), r, 8, surf='Gold')
    for a, b in ((pts[0], pts[1]), (pts[-1], pts[-2])):
        a, b = Vector(a), Vector(b)
        turned(s, [(.020, -.006, 'Alu'), (.020, .006), (.014, .013)], a, b - a, 8)


PLATES = 4                                                     # rows of the picture the pockets are milled from
TOWER = [(-.350, .655), (.350, .655), (.350, 1.120), (.262, 1.235), (.245, 1.245), (.088, 1.440), (-.088, 1.440), (-.245, 1.245), (-.350, 1.225)]
TOWER_HOLES = [(0, .800, .078), (0, 1.045, .066), (0, 1.300, .044)]
RIGGER = [(-.295, .660), (-.295, .880), (.290, .880), (.290, .845), (-.180, .660)]                    # across from y .65
END = [(-.345, .668), (.345, .668), (.345, DECK - .024), (-.345, DECK - .024)]


def milled(s, n0, row, f):
    """Marks the faces since n0 as machined plate: loc = place in the picture of the pockets; f gives (across, up) of a point."""
    for q in list(s.bm.faces)[n0:]:
        for lp in q.loops:
            c = lp.vert.co
            a, b = f(V(c.z, c.x, c.y) + s.pivot)
            lp[s.loc] = (a + .5, (row + b) / PLATES, 1.)


def pocket_image():
    """Pockets of the machined plates, a triangular grid of ribs with lands round edges and holes: depth in red, distance to the
    wall in green. 1 px is 1 mm."""
    N = 1000
    a, b = np.meshgrid((np.arange(N) + .5) / N - .5, (np.arange(N) + .5) / N)
    img = np.zeros((N * PLATES, N, 4), np.float32)
    img[..., 3] = 1
    lip = [(-.350, .040), (.350, .040), (.480, .345), (-.480, .345)]
    solid = [(y, .16, .012, .30) for y in (-.2, 0, .2)]
    for row, (out, holes, pitch, land, bars) in enumerate((([(x, h - .6) for x, h in TOWER], TOWER_HOLES, .118, .020, ()),
                                                           ([(x, h - .6) for x, h in RIGGER], (), .100, .016, ()),
                                                           (lip, (), .100, .014, solid),
                                                           ([(x, h - .6) for x, h in END], (), .115, .018, ()))):
        d = np.full(a.shape, 9.)
        for (x0, y0), (x1, y1) in zip(out, out[1:] + out[:1]):
            L = math.hypot(x1 - x0, y1 - y0)
            d = np.minimum(d, ((x1 - x0) * (b - y0) - (y1 - y0) * (a - x0)) / L - land)
        for x, h, q, *_ in holes:
            d = np.minimum(d, np.hypot(a - x, b - h + .6) - q - .014)
        for x, y, w, L in bars:
            d = np.minimum(d, np.maximum(abs(a - x) - w, abs(b - y) - L))
        cell = np.zeros(a.shape, int)
        for k in range(3):
            c = (a * math.sin(k * math.pi / 3) + (b - .45) * math.cos(k * math.pi / 3)) / (pitch * .866)
            cell = cell * 64 + np.floor(c).astype(int) + 32
            d = np.minimum(d, abs(c - np.round(c)) * pitch * .866 - .0055)
        u, inv = np.unique(cell, return_inverse=True)          # slivers stay solid
        big = np.zeros(len(u))
        np.maximum.at(big, inv.ravel(), d.ravel())
        d = np.where(big[inv].reshape(d.shape) > .0165, d, 0)
        q = np.clip(d / .004, 0, 1)
        img[row * N:(row + 1) * N, :, 0] = q * q * (3 - 2 * q)
        img[row * N:(row + 1) * N, :, 1] = np.clip(d / .03, 0, 1)
    old = bpy.data.images.get('MarsBajaPockets')
    if old:
        bpy.data.images.remove(old)
    im = bpy.data.images.new('MarsBajaPockets', N, N * PLATES, float_buffer=False, is_data=True)
    im.pixels.foreach_set(img.ravel())
    im.pack()


# -- the truck --------------------------------------------------------------------------------------------------------
def axle_bay(s, e, ax):
    """One end of the frame: corner plates and shock towers, open portals, chords, panel lip, bumper. No tube crosses the bay:
    the tray or deck between the chords is its shear panel, and the big braces take the towers' side load to the cabin."""
    z0 = e * ax
    e_top = 1.030 if e > 0 else 1.150                          # the front chords drop with the nose
    floor = TRAY if e > 0 else DECK
    zz = lambda d: z0 + e * d                                  # d counts away from the cabin
    for g in (1, -1):
        # Tower plate the corner bolts to (its face at Y 0.36) with posts behind it that lean together at the shock.
        n0 = len(s.bm.faces)
        panel(s, [(g * e * a, b) for a, b in TOWER], P(0, g * .3525, z0), Z * g, X, .015, [(g * e * a, *q) for a, *q in TOWER_HOLES], n=16, surf='Alu')
        milled(s, n0, 0, lambda q: ((q.z - z0) * e, q.x - .6))
        for k in (-1, 1):
            with paint(s, 'Ti'):
                bar(s, (P(.735, g * .324, z0 + k * .20), Y * .0215, Z * .026), (P(1.245, g * .324, z0 + k * .20), Y * .0215, Z * .024),
                    (P(1.435, g * .324, z0 + k * .058), Y * .0215, Z * .022))
            for h in (.700, .930, 1.095):
                s.bolt(P(h, g * .3600, z0 + k * .337), Y * g, .0085, small=True)
        chamfered(s, P(1.345, min(g * .290, g * .346), z0 - .080), P(1.437, max(g * .290, g * .346), z0 + .080), .006, 'Alu')
        with paint(s, 'Ti'):                                   # upper chord, and the post at its end
            bar(s, (P(1.195, g * .324, zz(-.50)), Y * .021, X * .030), (P(1.195, g * .324, zz(.255)), Y * .021, X * .030), (P(e_top, g * .312, zz(.42)), Y * .021, X * .030), edge=.005)
            bar(s, (P(.735, g * .322, zz(.405)), Y * .017, Z * .017), (P(e_top + .010, g * .313, zz(.405)), Y * .017, Z * .017))
        if e < 0:
            strut(s, P(1.395, g * .318, zz(.050)), P(e_top + .010, g * .314, zz(.408)), .0170, (.0, .0), 10, sleeve=0)
        strut(s, P(.745, g * .318, zz(.225)), P(e_top - .030, g * .316, zz(.400)), .0130, (.0, .0), sleeve=0)
        strut(s, P(1.165, g * .318, zz(-.225)), P(.745, g * .318, zz(-.47)), .0130, (.0, .0), sleeve=0)
        panel(s, [(g * .291, .735), (g * .345, .735), (g * .345, 1.186), (g * .333, 1.226), (g * .291, 1.226)], P(0, 0, zz(-.49)), Y, X, .014, surf='Alu')
    # Webs under the floor, where the bay begins and ends.
    for d in (-.49, .42):
        n0 = len(s.bm.faces)
        panel(s, [(y, min(h, floor - .020)) for y, h in END], P(0, 0, zz(d)), Y, X, .014, surf='Alu')
        if e < 0:
            milled(s, n0, 3, lambda q: (q.y, q.x - .6))
    # Longeron ends run into the lip, a 1 m edge the game's panels carry on from (0.050 thick, 7 mm chamfer).
    lip(s, e)
    for g in (1, -1):                                          # bumper tube, kept behind the lip's edge
        y = lambda v: g * v
        s.pipe(rounded([P(.955, y(.318), zz(.41)), P(.925, y(.405), zz(.560)), P(.845, y(.420), zz(.652)), P(.845, 0, zz(.652))], .09, 4), .019, 10)
        node(s, P(.955, y(.322), zz(.435)), Z, .029, .018, cap=False)
        with paint(s, 'Ti'):                                   # flat stay from the lip's rib up to the tube
            bar(s, (P(.700, y(.235), zz(.612)), Z * .030, Y * .005), (P(.836, y(.235), zz(.650)), Z * .015, Y * .005))


def lip(s, e):
    H, z1 = LIP, e * LIP_Z
    t, c = .025, .007
    prof = [(-.076, -t), (-c, -t), (0, -t + c), (0, t - c), (-c, t), (-.076, t)]
    loops = []
    for y, k in ((-.5, c), (-.5 + c, 0.), (.5 - c, 0.), (.5, c)):
        loops.append([P(H + (max(-t + k, min(t - k, h))), y, z1 + e * (min(d, -k) if d > -.05 else d)) for d, h in prof])
    with paint(s, 'Alu'):
        s.rings(loops)
        # Web and ribs behind the edge bar, back to the end bulkhead.
        n0 = len(s.bm.faces)
        panel(s, [(-.350, z1 - e * .425), (.350, z1 - e * .425), (.490, z1 - e * .07), (-.490, z1 - e * .07)], P(H - .002, 0, 0), Y, Z, .008, surf='Alu')
        milled(s, n0, 2, lambda q: (q.y, .425 - (z1 - q.z) * e))
        for y in (-.200, 0., .200):
            zb, zf = z1 - e * .286, z1 - e * .072
            panel(s, [(zb, H - .024), (zf, H - .022), (zf, H + .022), (zb + e * .05, H + .059), (zb, H + .065)], P(0, y, 0), Z, X, .010, surf='Alu')
        for g in (-1, 1):                                      # side ribs run on from the longerons out to the lip's ends
            a, b = P(H, g * .358, z1 - e * .425), P(H, g * .484, z1 - e * .072)
            bar(s, (a, Y * .006, X * .040), (a.lerp(b, .45), Y * .006, X * .030), (b, Y * .006, X * .0235))
            a, b = P(H, g * .300, z1 - e * .285), P(H, g * .395, z1 - e * .072)
            bar(s, (a, Y * .005, X * .034), (b, Y * .005, X * .0225))
    for g in (-1, 1):
        for y in (.25, .11):
            s.bolt(P(H + .030, g * y, z1 - e * .273 + e * .0), Z * e, .0085)


def longerons(s):
    for g in (1, -1):
        with paint(s, 'Ti'):
            bar(s, *[(P(h, g * .325, z), Y * w, X * t) for h, z, w, t in ((LIP, -2.635, .034, .021), (LIP, -2.42, .034, .045), (LIP, -1.2, .034, .045),
                                                                       (LIP, 0, .034, .045), (LIP, 1.2, .034, .045), (LIP, 2.42, .034, .045), (LIP, 2.635, .034, .021))], edge=.006)


def cabin(s):
    """Outriggers, main hoop, posts, roof rails and the struts back to towers and longerons."""
    hoop = [P(SILL, .955, -.72), P(1.52, .972, -.745), P(2.140, .800, -.72)]
    s.pipe(rounded(hoop[:3] + [flip(hoop[2])] + [flip(q) for q in hoop[1::-1]], .16, 5), R, 14, hot=True)
    cowl, top = (1.285, .968, .800), (2.130, .750, .360)
    s.pipe([P(1.46, -.965, -.742), P(1.46, .965, -.742)], .019, 10, hot=True)       # harness bar
    s.pipe([P(*top), flip(P(*top))], R, 14, hot=True)

    def side(g, m):
        s.pipe(rounded([m(SILL, .955, .800), m(*cowl), m(*top)], .12, 4), R, 14, hot=True)
        s.pipe([m(*top), m(2.140, .796, -.72)], R, 14, hot=True)
        node(s, m(2.130, .752, .358), Y, .035, .036)
        node(s, m(2.143, .798, -.722), Y, .036, .036)
        node(s, m(SILL, .955, .800), Y, .040, .036, cap=False)      # no bolt: the lip's face stays flat
        node(s, m(SILL, .955, -.720), Y, .040, .036, cap=False)
        node(s, m(*cowl), Y, .037, .040)
        node(s, m(1.500, .972, -.744), Y, .037, .040)
        # Fastback braces: hoop top to rear towers.
        strut(s, m(2.143, .798, -.722), m(1.262, .312, -1.750), R, (.030, .025), 14, .085, True)
        strut(s, m(1.500, .972, -.744), m(1.200, .318, -1.535), .021, (.032, 0.), 10)
        strut(s, m(SILL, .950, -.720), m(1.165, .318, -1.525), .017, (.034, 0.))
        strut(s, m(SILL, .950, -.720), m(.705, .327, -1.450), .021, (.034, 0.), 10)
        # Front: cowl node to towers, sill to chord and longeron.
        strut(s, m(*cowl), m(1.254, .312, 1.750), R, (.032, .025), 14, .085, True)
        strut(s, m(SILL, .950, .800), m(1.175, .318, 1.525), .019, (.034, 0.))
        strut(s, m(SILL, .950, .800), m(.705, .327, 1.450), .021, (.034, 0.), 10)
        for e in (-1, 1):                                      # sockets of the big braces on the upper chords, short of the corner's frame
            chamfered(s, P(1.216, min(g * .296, g * .345), min(e * 1.655, e * 1.752)), P(1.292, max(g * .296, g * .345), max(e * 1.655, e * 1.752)), .006, 'Alu')
        for z in OUTRIGGERS:                                   # pressed webs from the longeron to the sill, pocketed in the picture
            n0 = len(s.bm.faces)
            panel(s, [(g * (a + .65), b) for a, b in RIGGER], P(0, 0, z), Y, X, .010, surf='Alu')
            milled(s, n0, 1, lambda q: (abs(q.y) - .65, q.x - .6))
    both(side)


def decks(s):
    """The floor, level from the pedals to the tail; the tray between the front towers; the belly pan. Gold film underneath."""
    def plate(half, top, t, surf):
        n0 = len(s.bm.faces)
        panel(s, list(half) + [(-y, z) for y, z in half[::-1]], P(top - t / 2, 0, 0), Y, Z, t, surf=surf)
        for f in list(s.bm.faces)[n0:]:
            vs = [lp.vert.co for lp in f.loops]                # Blender axes: z is up
            if max(v.z for v in vs) - min(v.z for v in vs) < 1e-4:
                if vs[0].z + s.pivot.x < top - t / 2:
                    f.material_index = SLOT['Kapton']
                elif surf == 'White':
                    for lp in f.loops:
                        lp[s.loc] = (0, 0, 1)                  # the painter's grid of threaded inserts
    seam = -.405
    plate([(.935, .800), (.935, seam)], DECK, .024, 'Panel')
    plate([(.935, seam - .003), (.935, -.760), *EDGE, (CORNER, -2.427)], DECK, .024, 'White')
    plate(FRONT, TRAY, .020, 'White')
    with paint(s, 'Alu'):                                      # closing wall down to the tray, web under the slanting part of the deck
        s.box(P(TRAY - .020, -.74, .802), P(DECK - .012, .74, .812))
        panel(s, [(-.345, .735), (.345, .735), (.560, DECK - .024), (-.560, DECK - .024)], P(0, 0, -1.10), Y, X, .010)
    with paint(s, 'Rubber'):                                   # grip mats where boots land, at the way in
        both(lambda g, m: [s.box(P(DECK - .001, min(g * .62, g * .90), z0), P(DECK + .004, max(g * .62, g * .90), z1)) for z0, z1 in ((.28, .50), (.52, .74))])
    with paint(s, 'Skid'):                                     # belly pan with upturned ends
        n0 = len(s.bm.faces)
        bar(s, *[(P(h, 0, z), Y * .300, X * .003) for h, z in ((.6575, -1.94), (.643, -1.42), (.643, 1.42), (.6575, 1.94))])
    both(lambda g, m: [s.bolt(m(.6402, .280, z), -X, .008, small=True) for z in (-1.38, 0, 1.38)])


def hood(s, lamps):
    """Open frame in the outline of a hood: a bow between the cowl nodes, a tube per side over the tower to the nose, the lamps' beam."""
    s.pipe(rounded([P(1.285, -.940, .800), P(1.375, -.700, .850), P(1.375, .700, .850), P(1.285, .940, .800)], .14, 4), .021, 10, hot=True)
    handle(s, [P(1.392, -.30, .846), P(1.432, -.30, .838), P(1.432, .30, .838), P(1.392, .30, .846)], .0115, .035)
    for g in (1, -1):
        node(s, P(1.375, g * .560, .850), Y, .030, .034, cap=False)
        s.pipe(rounded([P(1.375, g * .560, .860), P(1.392, g * .325, 1.50), P(1.392, g * .318, 1.930)], .16, 4), .021, 10, hot=True)
        s.pipe(rounded([P(1.392, g * .318, 2.070), P(1.375, g * .316, 2.300), P(1.040, g * .312, 2.420)], .16, 6), .021, 10, hot=True)
        strut(s, P(1.384, g * .440, 1.190), P(1.190, g * .325, 1.500), .0130, (0., 0.), sleeve=0)
        node(s, P(1.036, g * .312, 2.418), Y, .032, .030)
        with paint(s, 'Ti'):
            bar(s, (P(.900, g * .300, 2.410), Y * .010, X * .040), (P(.905, g * .297, 2.540), Y * .008, X * .024))
        y = g * .172
        chamfered(s, P(.927, y - .040, 2.518), P(.937, y + .040, 2.598), .002, 'Alu')
        lamps.append({'size': 'Large', 'at': [.937, y, 2.558], 'tiltDeg': 0})
    with paint(s, 'Ti'):
        bar(s, (P(.905, -.305, 2.558), Z * .024, X * .024), (P(.905, .305, 2.558), Z * .024, X * .024), edge=.005)


def lamp_bar(s, lamps):
    """Ahead of the front roof tube and lower than it, with four flat tabs."""
    y = lambda t: .750 + (.968 - .750) * t
    t = .165
    hb, zb = 2.130 + (1.285 - 2.130) * t, .360 + (.800 - .360) * t
    s.pipe(rounded([P(hb, -y(t), zb), P(hb - .010, -.700, zb + .085), P(hb - .010, .700, zb + .085), P(hb, y(t), zb)], .05, 3), .0155, 10, hot=True)
    for yy in (-.590, -.215, .215, .590):
        c = P(hb - .010, yy, zb + .085)
        chamfered(s, c + V(.014, -.040, -.040), c + V(.024, .040, .040), .002, 'Alu')
        with paint(s, 'Alu'):
            for d in (-.018, .018):
                bar(s, (c + V(.016, d, 0), Z * .030, Y * .003), (c + V(-.016, d, 0), Z * .012, Y * .003))
        lamps.append({'size': 'Small', 'at': [round(c.x + .024, 4), yy, round(c.z, 4)], 'tiltDeg': -6})
    for g in (-1, 1):
        s.pipe([P(hb - .010, 0, zb + .085), P(2.130, g * .12, .360)], .0095, 6)


def side_lip(s):
    """The sill of each side: a box beam 2.00 long, level with the deck, whose outer edge copies the edge of the game's flat
    panels. Its ends run on past the cabin's posts, held by a short brace each."""
    H, t, c = DECK - .025, .025, .007
    prof = [(SIDE - .0645, -t), (SIDE - c, -t), (SIDE, -t + c), (SIDE, t - c), (SIDE - c, t), (SIDE - .0645, t)]

    def side(g, m):
        loops = [[m(H + max(-t + k, min(t - k, h)), y - (k if y > SIDE - .01 else 0.), z) for y, h in prof]
                 for z, k in ((-1., c), (-1. + c, 0.), (1. - c, 0.), (1., c))]
        with paint(s, 'Alu'):
            s.rings(loops if g > 0 else loops[::-1])
        for z in (-.60, -.20, .20, .60):                       # clamp bolts for a panel's bracket
            s.bolt(m(DECK, .966, z), X, .0085)
        s.pipe([m(H, .950, -.965), m(.820, .728, -.985)], .0125, 8)
        s.pipe([m(H, .950, .965), m(.834, .778, .980)], .0125, 8)
    both(side)


def handles(s):
    """Gold grab handles on both sides of the way in."""
    def side(g, m):
        handle(s, [m(1.255, .996, .785), m(1.255, 1.045, .755), m(.985, 1.045, .755), m(.985, .985, .785)])
        handle(s, [m(1.085, .990, -.730), m(1.085, 1.040, -.705), m(1.420, 1.045, -.715), m(1.420, 1.000, -.740)])
        handle(s, [m(1.500, .945, .650), m(1.490, .965, .590), m(1.760, .895, .445), m(1.770, .870, .505)])
    both(side)


def cockpit(s):
    """A low pedestal between the seats with the shared hand controller and one slim display; foot bars."""
    chamfered(s, P(DECK - .001, -.080, -.16), P(DECK + .125, .080, .20), .010, 'Black')
    chamfered(s, P(DECK + .1245, -.070, -.15), P(DECK + .131, .070, .19), .003, 'Alu')
    for y in (-.056, .056):
        for z in (-.135, .175):
            s.bolt(P(DECK + .1305, y, z), X, .0065, small=True)
    base = P(DECK + .131, 0, .060)                             # T-shaped hand controller in reach of both, on a rubber boot
    turned(s, [(.042, 0, 'Rubber'), (.038, .014), (.026, .030), (.014, .050)], base, V(1, 0, .06), 12)
    s.pipe([base + V(.04, 0, .002), base + V(.140, 0, .010)], .0085, 8, surf='Alu')
    s.pipe([base + V(.142, -.060, .010), base + V(.142, .060, .010)], .0150, 10, surf='Rubber', caps=(1, 1))
    # Display on a stalk, low enough to look over.
    c, up, n = P(1.190, 0, .330), V(1, 0, .45).normalized(), V(.45, 0, -1).normalized()
    s.pipe(rounded([P(DECK + .070, 0, .19), P(DECK + .075, 0, .335), c - n * .012], .07, 4), .015, 8, surf='Alu')
    with paint(s, 'Black'):
        bar(s, (c - n * .016, Y * .150, up * .078), (c + n * .010, Y * .160, up * .088), edge=.008)
    with paint(s, 'Visor'):
        n0 = len(s.bm.faces)
        s.obox(c + n * .0095, Y * .146, up * .074, n * .0025)
        for f in list(s.bm.faces)[n0:]:
            for lp in f.loops:
                q = lp.vert.co - geo.P(c - s.pivot)
                lp[s.loc] = (q.dot(geo.P(Y)) / .292 + .5, q.dot(geo.P(up)) / .148 + .5, 1.)
    for g in (-1, 1):                                          # foot bars at the front of the seats
        y = lambda v: g * v
        s.pipe(rounded([P(DECK, y(.235), .275), P(1.010, y(.235), .262), P(1.010, y(.685), .262), P(DECK, y(.685), .275)], .035, 3), .0125, 8, surf='Alu')
        s.pipe([P(1.010, y(.31), .262), P(1.010, y(.61), .262)], .0185, 10, surf='Rubber', caps=(1, 1))


DECKS = [
    {'name': 'RearDeck', 'h': DECK, 'outline': [[.645, -1.05], [.289, -1.475], [.289, -2.42], [-.289, -2.42], [-.289, -1.475], [-.645, -1.05]],
     'rectangle': {'width': .578, 'length': 1.37, 'z': [-1.05, -2.42]}, 'clearAbove': 'open to the sky'},
    {'name': 'FrontTray', 'h': TRAY, 'outline': [[.74, .82], [.289, 1.475], [.289, 2.42], [-.289, 2.42], [-.289, 1.475], [-.74, .82]],
     'rectangle': {'width': .578, 'length': 1.54, 'z': [.88, 2.42]}, 'clearAbove': 'open to the sky; 0.63 m below the tops of the hood tubes'},
]


def build(truck):
    """The body as one Body shape in the truck's frame; its pivot is on the ground's vertical at pad height. Fills truck['out']."""
    s = Body(V(truck['padHeight'], 0, 0))
    ax = truck['wheelbase'] / 2
    lamps = []
    steps = [(longerons, ())] + [(axle_bay, (e, ax)) for e in (1, -1)]
    steps += [(cabin, ()), (decks, ()), (hood, (lamps,)), (lamp_bar, (lamps,)), (side_lip, ()), (handles, ()), (cockpit, ())]
    n, spent = 0, []
    for f, q in steps:
        f(s, *q)
        m = sum(len(v.verts) - 2 for v in s.bm.faces if not v[s.bury])
        spent.append(f'{f.__name__} {m - n}')
        n = m
    print('SPENT', ', '.join(spent), flush=True)
    truck['out'] = {
        'note': 'Mars Baja truck body (baja_body_mars.py). Points are [h, y, z]: h metres above the ground at ride height, y outboard, z forward '
                'from the middle of the wheelbase; the part\'s own X is h minus padHeight.',
        'padHeight': truck['padHeight'],
        'panelEdge': [{'name': n, 'centre': [LIP, 0, e * LIP_Z], 'faces': [0, 0, e], 'length': 1.0, 'thickness': .050, 'chamfer': .007}
                      for n, e in (('Front', 1), ('Rear', -1))]
        + [{'name': n, 'centre': [DECK - .025, g * SIDE, 0], 'faces': [0, g, 0], 'length': 2.0, 'thickness': .050, 'chamfer': .007}
           for n, g in (('Left', -1), ('Right', 1))],
        'lamps': [{'size': q['size'], 'position': [round(float(v), 4) for v in q['at']], 'normal': [1, 0, 0], 'beam': [0, 0, 1], 'tiltDeg': q['tiltDeg']} for q in sorted(lamps, key=lambda q: tuple(q['at'][:2]))],
        'seats': {'h': SEAT[0], 'y': SEAT[1], 'z': SEAT[2]}, 'core': list(CORE), 'batteries': [list(b) for b in BATTERIES], 'decks': DECKS,
    }
    return s




# -- stages -----------------------------------------------------------------------------------------------------------
def truck_data():
    t = load('MarsBajaTruck')
    t['seats'], t['core'] = dict(zip('hyz', SEAT)), list(CORE)
    return t


def to_mesh_object(s, coll, thorough=True):
    """Finished shape as an object with the set's own slots, metric UVs packed into one atlas."""
    heads = s.heads
    bm = s.finish(37)
    if thorough:
        s.seen(bm)
    n = s.unwrap(bm)
    ob = geo.to_object(spec.mesh_name(NAME, 'Body'), bm, s.pivot, coll)
    me = ob.data
    used = sorted(set(p.material_index for p in me.polygons))
    names = {SLOT[k]: v[0] for k, v in SURF.items()}
    flat = {SLOT[k]: k for k in SURF}
    from baja_truck_kit import FLAT
    remap = {}
    for i in used:
        remap[i] = len(me.materials)
        c, r, m = FLAT[flat[i]]
        me.materials.append(geo.material(f'{NAME}_{names[i]}', PREVIEW.get(flat[i], c), r, m))
    me.polygons.foreach_set('material_index', [remap[p.material_index] for p in me.polygons])
    print(f'BUILT {NAME}: {sum(len(p.vertices) - 2 for p in me.polygons)} tris, {n} islands, {heads} hex heads', flush=True)
    by = {}
    for p in me.polygons:
        q = by.setdefault(me.materials[p.material_index].name.split('_')[1], [0, 0.])
        q[0] += len(p.vertices) - 2
        q[1] += p.area
    print('BUILT by surface (tris, m2): ' + ', '.join(f'{k} {a} {b:.2f}' for k, (a, b) in sorted(by.items(), key=lambda q: -q[1][0])), flush=True)
    return ob


PREVIEW = {'Kapton': (.42, .23, .05), 'Panel': (.10, .105, .11), 'White': (.36, .355, .34), 'Alu': (.33, .335, .34),
           'Ti': (.24, .225, .205), 'Gold': (.40, .24, .05)}


def pack(ob, size=4096, pad=5., border=6.):
    """Every island on shelves by height, smaller ones over them, at the largest common scale that fits; islands already lie along their long side."""
    me = ob.data
    nl = len(me.loops)
    uv = np.empty(nl * 2)
    lay = me.uv_layers.active.data
    lay.foreach_get('uv', uv)
    uv = uv.reshape(-1, 2)
    cell = (np.floor(uv[:, 0] / 8 + 1e-3) + 40 * np.floor(uv[:, 1] / 8 + 1e-3)).astype(int)     # unwrap() gave each its own 8 m cell
    ids, inv = np.unique(cell, return_inverse=True)
    lo, hi = np.full((len(ids), 2), 1e9), np.full((len(ids), 2), -1e9)
    np.minimum.at(lo, inv, uv)
    np.maximum.at(hi, inv, uv)
    wh = hi - lo
    turn = wh[:, 1] > wh[:, 0]
    W, H = wh.max(1), wh.min(1)
    order = np.lexsort((-W, -H))
    pad, border = pad / size, border / size

    def place(scale):
        spots, free, y = np.zeros((len(ids), 2)), [], border   # free: (height, y, x0, x1), room left beside and over earlier islands
        for i in order:
            w, h = W[i] * scale + pad, H[i] * scale + pad
            if w > 1 - 2 * border:
                return None
            fit = [q for q in free if q[0] >= h and q[3] - q[2] >= w]
            if fit:
                r = min(fit)
                free.remove(r)
            else:
                r = (h, y, border, 1 - border)
                y += h
                if y > 1 - border:
                    return None
            spots[i] = r[2], r[1]
            for q in ((r[0], r[1], r[2] + w, r[3]), (r[0] - h, r[1] + h, r[2], r[2] + w)):
                if q[0] > pad * 1.5 and q[3] - q[2] > pad * 2:
                    free.append(q)
        return spots
    a, b, best = .001, 1., None
    for _ in range(20):
        m = (a + b) / 2
        got = place(m)
        if got is None:
            b = m
        else:
            a, best = m, got
    q = (uv - lo[inv]) * a
    q[turn[inv]] = q[turn[inv]][:, ::-1]
    # A quarter turn, not a mirror image: tangent space must keep its hand.
    k = turn[inv]
    q[k, 1] = (H[inv] * a)[k] - q[k, 1]
    q += best[inv] + pad / 2
    lay.foreach_set('uv', q.ravel())
    print(f'PACKED {len(ids)} islands, longest {W.max():.2f}, {uv_area(ob):.0%} full, {a * size / 100:.1f} px/cm at density 1 and {size}', flush=True)


def uv_area(ob):
    me = ob.data
    me.calc_loop_triangles()
    uv = np.empty(len(me.loops) * 2)
    me.uv_layers.active.data.foreach_get('uv', uv)
    ix = np.empty(len(me.loop_triangles) * 3, int)
    me.loop_triangles.foreach_get('loops', ix)
    t = uv.reshape(-1, 2)[ix].reshape(-1, 3, 2)
    a, b = t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]
    return float(np.abs(a[:, 0] * b[:, 1] - a[:, 1] * b[:, 0]).sum() / 2)





def model(a):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    t = truck_data()
    s = build(t)
    ob = to_mesh_object(s, geo.collection(NAME), a.pack)
    if a.pack:
        pack(ob, a.size or 4096)
    pocket_image()
    for im in bpy.data.images:
        im.use_fake_user = True
    t['out']['triangles'] = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    (HERE / 'baja_body_mars.json').write_text(json.dumps(t['out'], indent=1) + '\n')
    spec.OUT.mkdir(exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(spec.OUT / f'{NAME}.blend'), compress=True)


def bring_body(source, coll, name=None):
    """The built (out/) or kept body as an object of this scene."""
    path = spec.OUT / f'{NAME}.blend' if source == 'out' else HERE / f'{NAME}.blend'
    with bpy.data.libraries.load(str(path)) as (src, dst):
        dst.objects = [o for o in src.objects if o == spec.mesh_name(NAME, 'Body')]
    ob = dst.objects[0]
    coll.objects.link(ob)
    return ob


def kitten_mesh(ref):
    """The game's kitten, for looking and measuring only; it never enters a kept file."""
    with bpy.data.libraries.load(str(Path(ref) / 'kitten_part.blend')) as (src, dst):
        dst.objects = list(src.objects)
    out = []
    for o in dst.objects:
        if o and o.type == 'MESH':
            me = o.data.copy()
            me.transform(geo.TO_PART.inverted() @ o.matrix_world)
            m = next(v for k, v in (('Eye', ((.02, .03, .02), .2)), ('Sklera', ((.45, .40, .20), .4)), ('Head', ((.30, .20, .12), .8)), ('Jaw', ((.45, .38, .30), .8)),
                                    ('Tongue', ((.40, .12, .12), .6)), ('Body', ((.36, .36, .35), .7)), ('elmet', ((.40, .40, .40), .35))) if k in o.name.replace('Kitten_Kitty', ''))
            me.materials.clear()
            me.materials.append(geo.material('Look_' + o.name, *m))
            out.append((o.name, me))
    return out


def stage(a, corners=True):
    """The truck of baja_trucks.py with this body, real kittens, seats and core."""
    import baja_trucks as bt
    import baja_truck_body
    old = bt.load, baja_truck_body.build
    bt.KEPT = True                                             # the finished corners and motors, with their textures
    bt.load = lambda name: truck_data()
    baja_truck_body.build = lambda t: _dummy()
    try:
        tr = bt.Truck('MarsBajaTruck', Path(a.work))
    finally:
        bt.load, baja_truck_body.build = old
    bpy.data.objects.remove(tr.body)
    tr.body = bring_body(a.source, tr.coll)
    kit = kitten_mesh(a.ref)
    for o in tr.extra:                                         # seats, crew, core and batteries are placed here
        bpy.data.objects.remove(o)
    tr.kittens = []
    for g in (1, -1):
        for n, me in kit:
            o = bpy.data.objects.new(f'Kitten{"R" if g > 0 else "L"}_{n}', me)
            o.matrix_world = Matrix.Translation(geo.P(V(SEAT[0], g * SEAT[1], SEAT[2])))
            tr.coll.objects.link(o)
            tr.kittens.append(o)
    lib = {n: bt.grab(Path(a.work) / f'{n}.blend', n, tr.parts, lambda q: '_VM' not in q) for n in ('SeatBucket', 'CoreM', 'BatteryL')}

    def put(n, at, turn=Matrix()):
        o = bpy.data.objects.new(f'Mars_{n}', lib[n].data)
        o.matrix_world = Matrix.Translation(geo.P(V(*at))) @ turn
        tr.coll.objects.link(o)
        return o
    low = -min(v.co.z for v in lib['SeatBucket'].data.vertices)
    turn = Matrix.Rotation(math.pi, 4, 'Z') if tr.seat_flip else Matrix()
    tr.seats = [put('SeatBucket', (SEAT[0] + low, g * SEAT[1], SEAT[2]), turn) for g in (-1, 1)]
    tr.core, tr.batteries = put('CoreM', CORE), [put('BatteryL', b) for b in BATTERIES]
    tr.extra = tr.seats + [tr.core]
    tr.pose()
    bpy.context.view_layer.update()
    return tr


def _dummy():
    s = geo.Shape()
    s.box(V(0, 0, 0), V(.01, .01, .01))
    return s


def world_piece(objs, step=.015, keep=None):
    import baja_trucks as bt
    return bt.Piece(objs, step, keep)


def check(a):
    import baja_trucks as bt
    bpy.ops.wm.read_factory_settings(use_empty=True)
    tr = stage(a)
    t, k = tr.t, tr.kin
    up, down, st = t['travel'][0], t['travel'][1], t['steerDeg'] * bt.DEG
    I = Matrix()
    body = world_piece([tr.body], .012)
    lo = body.box[0]
    print(f'CHECK body h {lo[0]:.3f}..{body.box[1][0]:.3f}, width {body.box[1][1] - lo[1]:.3f}, length {body.box[1][2] - lo[2]:.3f}; lowest above ground at full bump {lo[0] - up:.3f}')
    frame = world_piece([tr.body], .03, keep=lambda c: np.abs(c[:, 1]) < .93)
    print(f'CHECK frame inside the side lips: lowest {frame.box[0][0]:.3f}, at full bump {frame.box[0][0] - up:.3f}')
    for g, n in ((1, 'right'), (-1, 'left')):
        hel = [o for o in tr.kittens if o.name.startswith('KittenR' if g > 0 else 'KittenL') and 'elmet' in o.name]
        rest = [o for o in tr.kittens if o.name.startswith('KittenR' if g > 0 else 'KittenL') and o not in hel]
        for label, objs in (('helmet', hel), ('kitten body', rest), ('seat', [tr.seats[0 if (tr.seats[0].matrix_world.translation.x > 0) == (g > 0) else 1]])):
            d, at = bt.gap(world_piece(objs, .012), I, body, I, reach=.5)
            print(f'FIT {n} {label} to body {"TOUCHES" if d < 0 else f"{d * 1000:.0f} mm"} at {tuple(round(v, 2) for v in at) if at else None}')
    hs = {n: world_piece([o for o in tr.kittens if o.name.startswith(n)], .015) for n in ('KittenR', 'KittenL')}
    print('FIT helmet to helmet', f"{bt.gap(hs['KittenR'], I, hs['KittenL'], I, reach=.5)[0] * 1000:.0f} mm")
    d, at = bt.gap(world_piece([tr.core], .012), Matrix.Translation((.001, 0, 0)), body, I)     # it stands on the deck: tried 1 mm up
    print(f'FIT core to body {d * 1000:.0f} mm at {at}')
    for o in tr.batteries:
        q = world_piece([o], .012)
        print(f'FIT battery to body {bt.gap(q, Matrix.Translation((.001, 0, 0)), body, I)[0] * 1000:.0f} mm, to core {bt.gap(q, I, world_piece([tr.core], .012), I, reach=.5)[0] * 1000:.0f} mm, '
              f'to a kitten {bt.gap(q, I, world_piece(tr.kittens, .015), I, reach=.6)[0] * 1000:.0f} mm, to a seat {bt.gap(q, I, world_piece(tr.seats, .015), I, reach=.6)[0] * 1000:.0f} mm')
    # The free decks: nothing of the body stands in the space over each one's largest rectangle.
    for q in DECKS:
        z0, z1 = sorted(q['rectangle']['z'])
        w = q['rectangle']['width'] / 2
        p = body.pts[(np.abs(body.pts[:, 1]) < w - .001) & (body.pts[:, 2] > z0 + .001) & (body.pts[:, 2] < z1 - .001) & (body.pts[:, 0] > q['h'] + .0015)]
        print(f"DECK {q['name']} h {q['h']} rectangle {2 * w:.3f} x {z1 - z0:.3f}: lowest thing above it {'none' if not len(p) else f'{p[:, 0].min() - q[chr(104)]:.3f} m up at {p[p[:, 0].argmin()].round(2)}'}")
    pieces = {n: bt.Piece([o], .015) for n, o in tr.sub.items()}
    pieces['Motor'] = bt.Piece(list(tr.motor.values()), .015)
    pieces['Wheel'] = bt.Piece([tr.wheel], .02)
    hub_x = k.hub.x
    fender = tr.sub['Upright']
    pieces['Fender'] = bt.Piece([fender], .015, keep=lambda c: c[:, 0] > hub_x + .22)
    pieces['Upright'] = bt.Piece([fender], .015, keep=lambda c: c[:, 0] <= hub_x + .22)
    pieces['Base'] = bt.Piece([tr.sub['Base']], .015, keep=lambda c: c[:, 1] > .045)   # beyond its bolted feet
    pad, outer = bt.Piece([tr.sub['Base']], .01), bt.Piece([tr.body], .006, keep=lambda c: np.abs(c[:, 1]) > .3612)
    M, _ = k.pose(0., 0.)
    for pl in bt.PLACES:                                       # the whole bolted frame against all that stands out of its plane
        d, at = bt.gap(pad, bt.place(t, *pl) @ tr.local('Base', M), outer, I, reach=.2)
        print(f"FRAME {bt.WHERE[pl]} corner frame to body beyond the bolting plane {'CLASH' if d < 0 else f'{d * 1000:.0f} mm'} at {tuple(round(v, 2) for v in at)}")
    worst = {}
    for label, dx in (('ride', 0.), ('bump', up), ('droop', -down)):
        for sl, sa in (('left', -st), ('straight', 0.), ('right', st)):
            M, _ = k.pose(dx, sa)
            for pl in bt.PLACES:
                W = bt.place(t, *pl)
                for n in ('Base', 'Wheel', 'Fender', 'Motor', 'Upright', 'SpringUpper', 'SpringLower', 'Coil', 'UpperArm', 'LowerArm', 'TieRod'):
                    key = {'Fender': 'Upright'}.get(n, n)
                    d, at = bt.gap(pieces[n], W @ tr.local(key, M), body, I, reach=.35 if n in ('Wheel', 'Fender') else .12)
                    if d < worst.get(n, (9,))[0]:
                        worst[n] = (d, f'{label} {sl} {bt.WHERE[pl]}', at)
    for n, (d, where, at) in worst.items():
        print(f"CLEAR {n:12} {'CLASH' if d < 0 else f'{d * 1000:4.0f} mm'} {where} at {tuple(round(v, 2) for v in at) if at else '-'}")
    # The lamps: heads at the tilt they are set to and at both ends of what the bracket allows.
    lim = {k: v['tiltDegrees'] for k, v in json.loads((HERE / 'rally_lamps.json').read_text())['parts'].items()}
    others = world_piece([tr.body], .012)
    helmets = world_piece([o for o in tr.kittens if 'elmet' in o.name], .02)
    for label, end in (('as set', None), ('lowest', 0), ('+15', 15), ('highest', 1)):
        for size, n in (('Large', 'RallyLampL'), ('Small', 'RallyLampS')):
            lamps = [o for o in rally_lamps(tr.coll, end if end is None or end > 1 else lim[n][end]) if o['size'] == size]
            near = [bt.gap(world_piece([o], .01), I, others, I, reach=.4) for o in lamps if 'Head' in o.name]
            foot = min(bt.gap(world_piece([o], .008), Matrix.Translation((.001, 0, 0)), others, I)[0] for o in lamps if 'Foot' in o.name)
            crew = min(bt.gap(world_piece([o], .02), I, helmets, I, reach=1.)[0] for o in lamps)
            print(f'LAMP {size} {label}: head to body {min(near)[0] * 1000:.0f} mm at {tuple(round(v, 3) for v in min(near)[1])}, foot lifted 1 mm {foot * 1000:.0f} mm, to a helmet {crew * 1000:.0f} mm')
    # The lip: a game panel must slide up to it with nothing in the way, above or below.
    for e in (1, -1):
        z = body.pts[:, 2] * e
        near = body.pts[(z > LIP_Z - .012)]
        print(f"LIP {'front' if e > 0 else 'rear'} outermost {z.max():.4f}, everything within 12 mm of it: h {near[:, 0].min():.3f}..{near[:, 0].max():.3f}, y {near[:, 1].min():.3f}..{near[:, 1].max():.3f}")
        rest = z[(body.pts[:, 0] > LIP + .026) | (body.pts[:, 0] < LIP - .026)]
        print(f'LIP next outermost thing above or below: {rest.max():.3f}')


def bake(a):
    import bake as baker
    import surfaces
    import surfaces_baja_body_mars as mine
    surfaces.BY_SET = dict(mine.SURFACES)
    bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / f'{NAME}.blend'))
    spec.TEXTURES = HERE / 'textures'
    size = a.size or 4096
    baker.cycles(a.samples)
    baker.bake_part(NAME, part(), size, min(size, 2048))


def part():
    return {'name': NAME, 'set': NAME, 'family': 'body', 'side': 1, 'subparts': [{'name': 'Body', 'pivot': [0, 0, 0]}]}


def keep(a):
    import runpy
    bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / f'{NAME}.blend'))
    for o in bpy.data.objects:
        for n in ('loc', 'meta', 'soft', 'bury'):
            if o.type == 'MESH' and n in o.data.attributes:
                o.data.attributes.remove(o.data.attributes[n])
    for im in list(bpy.data.images):
        bpy.data.images.remove(im)
    spec.TEXTURES = HERE / 'textures'
    old = spec.load
    spec.load = lambda: {'parts': {NAME: part()}, 'sets': {}}
    try:
        runpy.run_path(str(HERE / 'keep.py'), run_name='keep')
    finally:
        spec.load = old


# Pictures: direction to the camera (Blender: x right side, y forward, z up); close ones add the target and the distance.
VIEWS = {'three-quarter': ((.85, 1.25, .48), None, 0, 'body'), 'rear': ((.85, -1.25, .55), None, 0, 'body'), 'side': ((1, 0, .04), None, 0, 'body'),
         'front': ((0, 1, .06), None, 0, 'body'), 'top': ((0, .001, 1), None, 0, 'body'), 'above': ((.10, -.42, 1), None, 0, 'truck'), 'above-front': ((.35, .75, 1), None, 0, 'truck'), 'below': ((.6, .8, -.55), None, 0, 'body'),
         'cockpit-side': ((1., .10, .10), (0, -.02, 1.46), 4.0, 'crew'), 'cockpit-front': ((.42, 1., .62), (0, .0, 1.42), 3.7, 'crew'),
         'corner-mount': ((1., .62, .42), (.33, 2.0, 1.03), 2.1, 'body'), 'lip': ((.75, 1., .50), (0, 2.55, .86), 2.5, 'lip'),
         'stowage': ((.55, -1., .55), (0, -1.45, 1.25), 3.3, 'crew'), 'truck': ((.85, 1.25, .48), None, 0, 'truck'), 'truck-rear': ((.85, -1.25, .55), None, 0, 'truck'),
         'truck-side': ((1, 0, .04), None, 0, 'truck'), 'console': ((-.25, -.9, .8), (0, .25, 1.15), 1.6, 'body'), 
         'joint': ((.75, -.62, .50), (.42, 1.86, 1.12), 2.4, 'truck'), 'nose': ((.55, 1., .35), (0, 2.35, .98), 1.9, 'lamps'), 'sill': ((1., .35, .55), (.8, .0, .88), 2.6, 'body'), 'truck-front': ((0, 1, .06), None, 0, 'truck')}


def rally_lamps(coll, tilt=None):
    """The rally lamps in their places (separate parts, never merged into the body): brackets level, heads tilted by hand."""
    import baja_trucks as bt
    hide = geo.collection('LampSource')
    src = {}
    for size, n in (('Large', 'RallyLampL'), ('Small', 'RallyLampS')):
        for what, take in (('Head', lambda q: 'Head' in q), ('Foot', lambda q: 'Head' not in q)):
            src[size, what] = bt.grab(HERE / f'{n}.blend', n, hide, take)
    hide.hide_render = True
    at = json.loads((HERE / 'rally_lamps.json').read_text())['shared']['tiltAxis']['at']
    out = []
    for i, q in enumerate(json.loads((HERE / 'baja_body_mars.json').read_text())['lamps']):
        c, h = geo.P(V(*q['position'])), geo.P(V(*at))
        for what in ('Head', 'Foot'):
            o = bpy.data.objects.new(f'Lamp{i}{what}', src[q['size'], what].data)
            turn = Matrix.Rotation(math.radians(q['tiltDeg'] if tilt is None else tilt), 4, 'X') if what == 'Head' else Matrix()
            o.matrix_world = Matrix.Translation(c) @ Matrix.Translation(h) @ turn @ Matrix.Translation(-h) @ src[q['size'], what].matrix_basis
            coll.objects.link(o)
            o['size'] = q['size']
            out.append(o)
    bpy.context.view_layer.update()
    return out


def panel_dummy(ref, coll):
    """The game's 1 x 1 m panel on the front lip, to look at the joint only."""
    with bpy.data.libraries.load(str(Path(ref) / 'core_panels.blend')) as (src, dst):
        dst.objects = list(src.objects)
    best = min((o for o in dst.objects if o.type == 'MESH'), key=lambda o: abs(o.dimensions.x - 1) + abs(max(o.dimensions.y, o.dimensions.z) - 1) + (0 if o.dimensions.x > .9 else 9))
    me = best.data.copy()
    co = np.array([v.co[:] for v in me.vertices])
    lo, hi = co.min(0), co.max(0)
    thin = int(np.argmin(hi - lo))
    rot = Matrix.Rotation(math.pi / 2, 4, 'X') if thin == 1 else Matrix()
    me.transform(rot @ Matrix.Translation(-Vector((lo + hi) / 2)))
    ln = max(v.co.y for v in me.vertices)
    print('PANEL', best.name, (hi - lo).round(3), 'half length', round(ln, 3))
    me.materials.clear()
    me.materials.append(geo.material('GamePanel', (.17, .18, .19), .5, .2))
    o = bpy.data.objects.new('GamePanel', me)
    o.location = (0, LIP_Z + ln, LIP)
    coll.objects.link(o)
    return o


def render(a):
    import baja_truck_render as br
    import showcase
    from ksa_preview_display import render_hable
    from ksa_preview_lighting import preview_materials
    a.output.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    need = {VIEWS[v][3] for v in a.views}
    if need - {'body', 'lip', 'lamps'}:
        tr = stage(a)
        body, crew, gear = tr.body, tr.seats + [tr.core] + tr.batteries + tr.kittens, list(tr.placed.values())
        tr.parts.hide_render = True
        coll = tr.coll
    else:
        coll = geo.collection('MarsBajaTruck')
        body, crew, gear = bring_body(a.source, coll), [], []
    lamps, slab = rally_lamps(coll), panel_dummy(a.ref, coll) if 'lip' in need else None
    shown = {'body': [body], 'crew': [body] + crew + lamps, 'truck': [body] + crew + gear + lamps, 'lip': [body, slab] + lamps, 'lamps': [body] + lamps}
    every = [body] + crew + gear + lamps + ([slab] if slab else [])
    g = br.ground(9)
    scene.collection.objects.link(g)
    bpy.context.view_layer.update()
    cam = showcase.add_camera(scene)
    showcase.render_settings(scene, tuple(a.res), a.render_samples)
    showcase.configure_device(scene, 'OPTIX')
    scene.world = bpy.data.worlds.new('sky')
    scene.world.use_nodes = True
    scene.world.node_tree.nodes['Background'].inputs['Color'].default_value = (0, 0, 0, 1)
    scene.cycles.max_bounces = 0
    scene.cycles.use_denoising = False
    scene.render.dither_intensity = 0
    axes = preview_materials(list({o.data.name: o.data for o in every + [g]}.values()), contact=True, contact_distance=a.contact)
    for v in a.views:
        d, target, dist, what = VIEWS[v]
        d = Vector(d).normalized()
        for o in every:
            o.hide_render = o not in shown[what]
        g.hide_render = v == 'below'
        pts = [o.matrix_world @ Vector(c) for o in shown[what] for c in o.bound_box]
        lo, hi = Vector(map(min, zip(*pts))), Vector(map(max, zip(*pts)))
        if target:
            cam.data.type, cam.data.sensor_fit, cam.data.sensor_height = 'PERSP', 'VERTICAL', 24
            cam.data.lens = 12 / .28674538575880796
            cam.location = Vector(target) + d * dist
            cam.rotation_mode, cam.rotation_quaternion = 'QUATERNION', (-d).to_track_quat('-Z', 'Y')
        else:
            showcase.frame_perspective(cam, pts, (lo + hi) / 2, max(hi - lo), d, a.res, 1.02)
        cam.data.clip_start, cam.data.clip_end = .05, 80
        for axis in axes:
            for i, q in enumerate(showcase.sun_direction(d)):
                axis.inputs[i].default_value = q
        stem = a.output.resolve() / f"{'MarsBajaTruck' if what == 'truck' else NAME}--ksa--{v}"
        scene.render.image_settings.file_format, scene.render.image_settings.color_depth = 'OPEN_EXR', '16'
        scene.render.filepath = str(stem.with_suffix('.exr'))
        bpy.context.view_layer.update()
        bpy.ops.render.render(write_still=True)
        render_hable(stem, glow=True, transparent=False)
        stem.with_suffix('.exr').unlink()
        print('RENDER', stem.with_suffix('.png'), flush=True)


def main():
    a = argparse.ArgumentParser()
    a.add_argument('--stage', nargs='+', required=True)
    a.add_argument('--work', type=Path)
    a.add_argument('--ref', type=Path)
    a.add_argument('--output', type=Path, default=HERE.parents[2] / 'artifacts/showcase/baja-trucks/body-mars')
    a.add_argument('--views', nargs='+', default=['three-quarter'])
    a.add_argument('--source', default='out')
    a.add_argument('--samples', type=int, default=40)
    a.add_argument('--render-samples', type=int, default=16)
    a.add_argument('--size', type=int)
    a.add_argument('--res', nargs=2, type=int, default=(1600, 1200))
    a.add_argument('--contact', type=float, default=.12)
    a.add_argument('--pack', action='store_true')
    a = a.parse_args(sys.argv[sys.argv.index('--') + 1:])
    for name in a.stage:
        {'model': model, 'check': check, 'bake': bake, 'keep': keep, 'render': render}[name](a)


if __name__ == '__main__':
    main()
