"""Model, bake, keep and measure the two rally driving lamps (RallyLampL, RallyLampS). Blender only; nothing is exported.

    blender --background --factory-startup --python-exit-code 1 --python rally_lamps.py --
            --stage model|measure|optic|bake|keep|scenes|spot [more stages] [--samples 64] [--size 2048]

model    out/RallyLamps.blend: both lamps with plain preview materials, one slot per surface, one atlas
measure  sizes, triangles, closed shells, floating pieces, UV overlap, tilt clearance; exit code 1 on a miss
optic    ray traces the mirrors (their facets modelled finely, real chrome, the LED at the focus) straight from the front:
         out/rally_optic_<L|S>_{chrome,lit,slope}.exr. The game's parts reflect nothing, so the mirror wears this picture.
bake     surfaces_rally_lamps.py into textures/ (bake.py does the work); the bezel's rounds, the housing's ribs, the hub's dish and
         the mirror's facets live in the normal map
keep     RallyLampL.blend and RallyLampS.blend wearing the baked maps
scenes   close views, lit lamps, beams at night, a row and a size comparison (showcase.py does the plain views)
spot     checks the Blender spot light of the beam pictures against the game's formula

Lamp space: x forward along the beam, y to the lamp's left, z up; r and the angle run about the lamp's axis. The optic is a
deep mirror with a slim bridge across it; the LEDs sit round a short post on the back of its hub, at the focus, and shine sideways
into the mirror, so from the front one sees a bulb shield in a lit bowl, as in a halogen lamp.
The glass is clear, so what shows is its moulded rim: the game draws an ordinary part opaque, and its glass shader at a
fixed 75 % opacity, which would hide the optic.
"""
import argparse
import json
import math
import sys
import time
from pathlib import Path

import bmesh
import bpy
import numpy as np

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import spec  # noqa: E402

NAMES = ('RallyLampL', 'RallyLampS')
JSON = spec.ART / 'rally_lamps.json'
_load = spec.load
PIVOT = (.027, 0., -.0175)                                  # tilt axis in part space, shared by both lamps


def load():
    data = _load()
    extra = json.loads(JSON.read_text(encoding='utf8'))
    data['sets'] = extra['sets']
    data['parts'] = {}
    for k, v in extra['parts'].items():
        subs = [dict(name='Bracket', pivot=[0., 0., 0.]), dict(name='Head', pivot=list(PIVOT))]
        data['parts'][k] = dict(v, name=k, side=1, subparts=subs)
    return data


spec.load = load
spec.TEXTURES = spec.ART / 'textures'
import baja_kit  # noqa: E402
import geo  # noqa: E402

sys.path.insert(0, str(spec.ART.parents[2] / 'tools' / 'modeling'))

SURFACES = ['Housing', 'BezelL', 'BezelS', 'BowlL', 'BowlS', 'GlassL', 'GlassS', 'Bridge', 'Hub', 'Post', 'Cap', 'Bracket', 'Bolt', 'Cable', 'Plug',
            'Lock']
PREVIEW = dict(Housing='#26272a', BezelL='#c9ccd0', BezelS='#c9ccd0', BowlL='#9aa4ac', BowlS='#9aa4ac', GlassL='#b9c8c4', GlassS='#b9c8c4',
               Bridge='#303236', Hub='#a5a8ac', Post='#c9a83a', Cap='#1f2022', Bracket='#84868a', Bolt='#b1ada7', Cable='#1a1a1b', Plug='#222325',
               Lock='#c8641e')

# All lengths in metres. 'front' is the bezel's face in part Z, 'axis' the height of the beam above the foot.
LAMPS = {
    'L': dict(n=52, axis=.1465, front=.0605, R=.1230, lip=.1100, bowl=.1050, back=-.0800, focus=.0400, hub=.0215, bridge=.0085,
              dome=((.0305, .1190), (.0010, .1115), (-.0225, .0925), (-.0400, .0600)),
              neck=(-.0425, .0505), cap=.0465, density=1.5, bolts=4, small=24, ring=.0280, trace=2048),
    'S': dict(n=40, axis=.1165, front=.0530, R=.0980, lip=.0855, bowl=.0810, back=-.0655, focus=.0300, hub=.0185, bridge=.0075,
              dome=((.0265, .0940), (-.0020, .0868), (-.0185, .0720), (-.0275, .0580)),
              neck=(-.0310, .0455), cap=.0415, density=1.5, bolts=4, small=22, ring=.0245, trace=1536),
}


def bowl_x(q, r):
    """The mirror: a paraboloid whose rim lies 10.5 mm behind the bezel's face."""
    rim = q['front'] - .0105
    return rim - (q['bowl'] ** 2 - r * r) / (4 * q['focus'])


class LampKit(baja_kit.Kit):
    """Kit in lamp space. finish() turns it into Blender's axes (x side, y forward, z up)."""

    def turn(self, rows, axis, density=1., cuts=2):
        """One closed turned body from pole to pole. rows: (x, r, n, slot, kind) front to back or any order along the
        profile; the slot and kind belong to the band after the row. r 0 is a pole. Steps between rows of n and n/2 points
        are allowed. Bands of one slot and one n share an island."""
        def pt(row, i):
            t = math.tau * i / row[2]
            return (row[0], row[1] * math.sin(t), axis + row[1] * math.cos(t))
        s = [0.]
        for a, b in zip(rows, rows[1:]):
            s.append(s[-1] + math.hypot(a[0] - b[0], a[1] - b[1]))
        k = 0
        while k < len(rows) - 1:
            a, b = rows[k], rows[k + 1]
            slot, kind = a[3], a[4]
            if slot.startswith('Bowl') or a[1] == 0 or b[1] == 0:         # a disc: unrolled about its pole
                e = k
                while e < len(rows) - 1 and rows[e][3] == slot and (slot.startswith('Bowl') or rows[e][1] == 0 or rows[e + 1][1] == 0):
                    e += 1
                pole = k if rows[k][1] == 0 else e
                isl = self.island(density * (LAMPS['L']['density'] if slot.startswith('Bowl') else 1.8 if slot == 'Cap' else 1.))
                uv = lambda row, m, i: ((abs(s[m] - s[pole])) * math.sin(math.tau * i / row[2]), (abs(s[m] - s[pole])) * math.cos(math.tau * i / row[2]))
                self._bands(rows, k, e, pt, uv, lambda c: isl, 1)
                k = e
                continue
            e = k
            while e < len(rows) - 1 and rows[e][3] == slot and rows[e][1] > 0 and rows[e + 1][1] > 0:
                e += 1
            rr = max(r[1] for r in rows[k:e + 1])
            isls = [self.island(density) for _ in range(cuts)]
            uv = lambda row, m, i: (math.tau * i / row[2] * rr, s[m])
            self._bands(rows, k, e, pt, uv, lambda c: isls[c], cuts)
            k = e

    def _bands(self, rows, k, e, pt, uv, isl, cuts):
        for m in range(k, e):
            a, b = rows[m], rows[m + 1]
            loc = lambda row, i: (math.tau * i / row[2] * row[1], row[0], row[1])
            put = lambda c, *cs: self.face([pt(r, i) for r, _, i in cs], [uv(r, q, i) for r, q, i in cs], isl(c),
                                           [loc(r, i) for r, _, i in cs], a[4], slot=a[3])
            if a[1] == 0 or b[1] == 0:
                row, q = (b, m + 1) if a[1] == 0 else (a, m)
                flat = lambda i: (-row[1] * math.sin(math.tau * i / row[2]), row[1] * math.cos(math.tau * i / row[2]), row[1])
                self.face([pt(row, i) for i in range(row[2])], [uv(row, q, i) for i in range(row[2])], isl(0),
                          [flat(i) for i in range(row[2])], a[4], slot=a[3])           # a disc's loc is plain x and z
                continue
            n = min(a[2], b[2])
            for i in range(n):
                c = i * cuts // n
                if a[2] == b[2]:
                    put(c, (a, m, i), (a, m, i + 1), (b, m + 1, i + 1), (b, m + 1, i))
                elif a[2] == 2 * n:
                    put(c, (a, m, 2 * i), (a, m, 2 * i + 1), (b, m + 1, i))
                    put(c, (a, m, 2 * i + 1), (a, m, 2 * i + 2), (b, m + 1, i + 1), (b, m + 1, i))
                else:
                    raise ValueError('rows must thin out along the profile')

    def prism(self, outline, y0, y1, density=1., chamfer=0., drop=(), kind=0.):
        """A plate cut from the x-z outline (counter-clockwise seen from -y ... fixed later by the normals), from y0 to y1.
        chamfer bevels the edge at y1. drop: outline segments that are buried."""
        n = len(outline)
        top = baja_kit.offset(outline, -chamfer) if chamfer else outline
        sg = 1 if y1 > y0 else -1
        P = lambda o, y: [(x, y, z) for x, z in o]
        A, B, C = P(outline, y0), P(outline, y1 - sg * chamfer), P(top, y1)
        isl = self.island(density)
        self.face(C, top, isl, [(*q, 0.) for q in top], kind)
        side = self.island(density)
        s = 0.
        for i in range(n):
            j = (i + 1) % n
            ln = math.dist(outline[i], outline[j])
            k9 = 9. if i in drop else kind
            if chamfer:
                self.face([B[i], B[j], C[j], C[i]], [outline[i], outline[j], top[j], top[i]], isl, kind=k9)
            h = abs(y1 - y0) - chamfer
            self.face([A[i], A[j], B[j], B[i]], [(s, 0.), (s + ln, 0.), (s + ln, h), (s, h)], side if i not in drop else self.island(.05), kind=k9)
            s += ln
        return A

    def cap(self, pts, uv, density=1., buried=False):
        if buried:
            self.hidden(pts)
        else:
            self.face(pts, uv, self.island(density))

    def tube(self, path, r, n=6, density=1., caps=(False, False)):
        rings = []
        P = [np.array(p, float) for p in path]
        u = None
        for i, p in enumerate(P):
            d = P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]
            d /= np.linalg.norm(d)
            u = np.cross(d, (0., 1., 0.)) if u is None else u - d * (u @ d)
            u /= np.linalg.norm(u)
            w = np.cross(d, u)
            rad = r[i] if isinstance(r, (list, tuple)) else r
            rings.append([tuple(p + rad * (math.cos(math.tau * j / n) * u + math.sin(math.tau * j / n) * w)) for j in range(n)])
        self.sweep(rings, density=density, cap_hidden=[not c for c in caps])

    def done(self):
        """Lamp space to Blender: x forward -> +y, y left -> -x, z up. A plain turn, so windings survive."""
        self.v = [(-y, x, z) for x, y, z in self.v]
        return self


def superbox(w, h, c):
    """A rectangle w by h with cut corners, 8 points."""
    a, b = w / 2, h / 2
    return [(a, -b + c), (a, b - c), (a - c, b), (-a + c, b), (-a, b - c), (-a, -b + c), (-a + c, -b), (a - c, -b)]


def bracket():
    """One cast foot with two ears; identical on both lamps. Two hex bolts hold it down, one goes through the tilt axis."""
    k = LampKit(11)
    k.slot = 'Bracket'
    # foot: 60 x 60 x 8 with rounded corners. Built on edge in x-z and stood up.
    c, a = .009, .030
    out = []
    for q, (sx, sz) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))):
        for g in (0., 45., 90.):
            t = math.radians(q * 90 + g)
            out.append((sx * (a - c) + c * math.cos(t), sz * (a - c) + c * math.sin(t)))
    n = len(out)
    lv = lambda o, z: [(x, y, z) for x, y in o]
    A, B = lv(out, 0.), lv(out, .008)
    k.face(B, out, k.island())
    side = k.island()
    s = 0.
    for i in range(n):
        j = (i + 1) % n
        ln = math.dist(out[i], out[j])
        k.face([A[i], A[j], B[j], B[i]], [(s, 0.), (s + ln, 0.), (s + ln, .008), (s, .008)], side)
        s += ln
    k.face(A[::-1], out[::-1], k.island(.5))
    # ears: 8 mm plates with a round eye on the tilt axis, broad feet that run into the base
    px, pz = PIVOT[2], PIVOT[0]
    R = .0125
    eye = [(px + R * math.sin(math.radians(g)), pz + R * math.cos(math.radians(g))) for g in (-100, -60, -20, 20, 60, 100)]
    ear = [(.0138, .0072)] + eye[::-1] + [(-.0290, .0120), (-.0286, .0072)]
    for sg in (1, -1):
        k.piece()
        last = len(ear) - 1
        foot = k.prism(ear, sg * .0150, sg * .0232, drop=(last,))
        isl = k.island()
        k.face(foot[::-1], [(x, z) for x, _, z in foot][::-1], isl)
        k.slot = 'Bolt'
        k.piece()
        k.hexhead((px, sg * .0232, pz), (0, sg, 0), .0088, .0058, chamfer=False, phase=math.pi / 6)
        k.slot = 'Bracket'
    k.slot = 'Bolt'
    for x, ph in ((.0218, .15), (-.0218, .8)):
        k.piece()
        k.hexhead((x, 0., .008), (0, 0, 1), .0070, .0052, chamfer=False, phase=ph)
    return k.done()


def head(size):
    q = LAMPS[size]
    k = LampKit(23 if size == 'L' else 37)
    n, h, F, R, lip, B = q['n'], q['axis'], q['front'], q['R'], q['lip'], q['bowl']
    half = n // 2
    bowl = 'Bowl' + size
    rim = F - .0105
    # The bezel, the glass's rim and the gasket get their rounding from the painters; the mesh holds the outline. The turned
    # rows thin out to half their points where only the inside of a curve shows.
    ring, glass = 'Bezel' + size, 'Glass' + size
    front = [(F - .0040, lip, n, glass, 0.)]
    inner = [(rim, B, n, bowl, 0.)] + [(bowl_x(q, f * B), f * B, m, bowl, 0.) for f, m in ((.74, half), (.44, half // 2), (.18, half // 2))]
    inner += [(bowl_x(q, 0.), 0., half // 2, bowl, 0.)]
    ring = [(F - .0040, lip, n, ring, 1.), (F, lip + .0024, n, ring, 3.), (F, R - .0036, n, ring, 5.), (F - .0036, R, n, ring, 6.),
            (F - q['ring'] + .0045, R, n, ring, 8.)]
    dome = [(x, r, n if i < 2 else half, 'Housing', 4. if size == 'L' else 5.) for i, (x, r) in enumerate(q['dome'])]
    nx, nr = q['neck']
    b, c = q['back'], q['cap']
    rear = [(nx, nr, half, 'Housing', 1.), (nx - .0020, c, half, 'Cap', 0.), (b, c - .0030, half, 'Cap', 1.), (b, 0., half, 'Cap', 1.)]
    k.turn(front + inner, h, cuts=2)
    k.turn(ring + dome + rear, h, cuts=2)

    k.slot = 'Housing'
    # the lug that hangs from the housing into the bracket's ears
    px, pz = PIVOT[2], PIVOT[0]
    re = .0108
    under = lambda x: h - np.interp(x, [p[0] for p in q['dome'][::-1]], [p[1] for p in q['dome'][::-1]]) + .004
    top = lambda x: max(under(x), pz + .004)
    x0, x1 = -.0275, -.0040
    lug = [(x1, top(x1)), (px, top(px)), (x0, top(x0))]
    lug += [(px + re * math.sin(math.radians(g)), pz + re * math.cos(math.radians(g))) for g in (-85, -140, 140, 85)]
    k.piece()
    nl = len(lug)
    isl = k.island()
    for y in (.0146, -.0146):
        k.face([(x, y, z) for x, z in lug], [(x + (.04 if y > 0 else 0.), z) for x, z in lug], isl)
    strip = k.island()
    s = 0.
    for i in range(nl):
        (xa, za), (xb, zb) = lug[i], lug[(i + 1) % nl]
        ln = math.dist(lug[i], lug[(i + 1) % nl])
        hid = i in (0, 1)
        k.face([(xa, -.0146, za), (xb, -.0146, zb), (xb, .0146, zb), (xa, .0146, za)], [(s, 0.), (s + ln, 0.), (s + ln, .0292), (s, .0292)],
               k.island(.05) if hid else strip, kind=9. if hid else 0.)
        s += ln

    # the bridge across the mirror and the hub with the light source on its back
    bz = q['bridge']
    fx = bowl_x(q, 0.) + q['focus']                            # the focus
    x_front, x_back = fx + .0175, fx + .0075
    k.slot = 'Bridge'
    k.piece()
    sec = [(x_back, -bz * .66), (x_front, -bz * .92), (x_front, bz * .92), (x_back, bz * .66)]
    reach = math.sqrt(max(4 * q['focus'] * (x_front - .003 - bowl_x(q, 0.)), 0.))
    reach = min(reach + .004, B - .0004)
    k.sweep([[(x, y, h + z) for x, z in sec] for y in (-reach, reach)], cap_hidden=(True, True), density=1.4)
    k.piece()
    hr, hn = q['hub'], q['small']
    xf = x_front + .0025
    k.turn([(xf, 0., hn, 'Hub', 0.), (xf, hr, hn, 'Hub', 5.), (fx + .0070, hr * .90, hn, 'Hub', 9.), (fx + .0070, 0., hn, 'Hub', 9.)],
           h, density=1.4, cuts=1)
    k.piece()                                                  # the LED post behind the hub, its dies round the focus
    k.turn([(fx + .0072, .0052, 6, 'Post', 0.), (fx - .0060, .0052, 6, 'Post', 0.), (fx - .0060, 0., 6, 'Post', 1.)], h, density=1.6, cuts=1)
    k.hidden([(fx + .0072, .0052 * math.sin(math.tau * i / 6), h + .0052 * math.cos(math.tau * i / 6)) for i in range(6)])

    # four small hex heads in the bezel
    k.slot = 'Bolt'
    rb = (lip + .0026 + R - .0040) / 2
    for i in range(q['bolts']):
        t = math.tau * (i + .5) / q['bolts']
        k.piece()
        k.hexhead((F, rb * math.sin(t), h + rb * math.cos(t)), (1, 0, 0), .0041, .0030, chamfer=False, phase=1.7 * i)

    # cable: out of the rear cap, a short bow, into a two-pin plug that is clipped to the lug's tail
    gx = b + .0150 if size == 'L' else b + .0130
    zc = h - c
    px0, zt = -.0465, (.0600 if size == 'L' else .0500)         # plug: middle in x, its top
    if size == 'S':
        px0 = -.0430
    k.slot = 'Cable'
    k.piece()
    z0 = zc + .003
    bow = .0085 if size == 'L' else .0045
    path = []
    for t in (0., .26, .50, .75, 1.):
        x = gx + (px0 - gx) * (3 * t * t - 2 * t ** 3)
        path.append((x - bow * math.sin(math.pi * t) * (1 - t) * 1.2, .0062 * math.sin(math.pi * t) * (1 if size == 'L' else .6), z0 + (zt - .002 - z0) * t))
    k.tube(path, .0034, n=5)
    k.slot = 'Plug'
    k.piece()
    zb = zt - .0330
    lev = [(zt, .0115, .0170), (zt - .0150, .0135, .0195), (zt - .0150, .0160, .0225), (zb, .0160, .0225)]
    k.sweep([[(px0 + sx * dx / 2, sy * dy / 2, z) for sx, sy in ((1, -1), (1, 1), (-1, 1), (-1, -1))] for z, dx, dy in lev])
    k.slot = 'Lock'
    k.piece()
    x, X, y = px0 - .0055, px0 - .0088, .0045                  # one flat tab with a sloping top
    k.sweep([[(X, -y, zt - .0150), (x, -y, zt - .0150), (x, -y, zt - .0050), (X, -y, zt - .0068)],
             [(X, y, zt - .0150), (x, y, zt - .0150), (x, y, zt - .0050), (X, y, zt - .0068)]])
    k.slot = 'Housing'
    k.piece()                                                  # the clip: a cast tail from the lug to the plug
    zc0, zc1 = zt - .0135, zt - .0060
    xa, xb = px0 + .0055, x0 + .012
    sec = lambda x, z0, z1, w: [(x, -w, z0), (x, w, z0), (x, w, z1), (x, -w, z1)]
    k.sweep([sec(xa, zc0, zc1, .0050), sec(xb, zc0 - .004, zc1 + .003, .0075)], cap_hidden=(True, True))
    return k.done()


def kits():
    return {('RallyLampL', 'Bracket'): bracket(), ('RallyLampL', 'Head'): head('L'), ('RallyLampS', 'Head'): head('S')}


def to_bmesh(kit, uvs, index, smooth=50.):
    """baja_kit.to_bmesh, but the buried faces go after the normals are settled, so open shells keep their right side out."""
    bm = bmesh.new()
    vs = [bm.verts.new(p) for p in kit.v]
    uv = bm.loops.layers.uv.new('UVMap')
    loc = bm.loops.layers.float_vector.new('loc')
    meta = bm.loops.layers.float_vector.new('meta')
    buried = []
    for f, t in zip(kit.f, uvs):
        face = bm.faces.new([vs[i] for i in f[0]])
        face.material_index = index[f[1]]
        for lp, q, lc in zip(face.loops, t, f[4]):
            lp[uv].uv, lp[loc], lp[meta] = q, lc, f[5]
            lp[uv].pin_uv = True
        if f[5][1] == 9.:
            buried.append(face)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bmesh.ops.delete(bm, geom=buried, context='FACES')
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    geo.smooth_by_angle(bm, smooth)
    ring = {index['BezelL'], index['BezelS']}                                 # its painted rounding needs normals without a break
    for e in bm.edges:
        if len(e.link_faces) == 2 and all(f.material_index in ring for f in e.link_faces):
            e.smooth = True
    return bm


def slots():
    out = []
    for s in SURFACES:
        m = bpy.data.materials.get(f'RallyLamps_{s}') or bpy.data.materials.new(f'RallyLamps_{s}')
        out.append(m)
    return out


def model():
    t = time.time()
    data = load()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    K = kits()
    # the bowl and the bezel are two turned bodies that meet on one circle: weld them so that the head is one closed shell
    for (name, sub), kit in K.items():
        ids, first = {}, {}
        for i, p in enumerate(kit.v):
            key = tuple(round(x, 6) for x in p)
            first.setdefault(key, i)
            ids[i] = first[key]
        big = {f[1] for f in kit.f} & {'BowlL', 'BowlS'}
        if big:
            kit.f = [(([ids[i] for i in f[0]] if f[1] in ('BowlL', 'BowlS', 'GlassL', 'GlassS', 'BezelL', 'BezelS', 'Housing', 'Cap') and f[5][1] != 9. else f[0]), *f[1:]) for f in kit.f]
    bad = {k: baja_kit.open_edges(v) for k, v in K.items()}
    uvs, scale, filled = baja_kit.pack([k for k in K.values()], pad=5. / 2048, border=5. / 2048)
    size = data['sets']['RallyLamps']['size']
    print(f'BUILT atlas {filled:.0%} full, {scale * size / 100:.1f} px/cm at {size} (optic x {LAMPS["L"]["density"]})', flush=True)
    mats = slots()
    index = {s: i for i, s in enumerate(SURFACES)}
    for s, m in zip(SURFACES, mats):
        geo.material(m.name, geo.srgb_to_linear(PREVIEW[s]), .45, 0.)
    K[('RallyLampS', 'Bracket')], uvs = K[('RallyLampL', 'Bracket')], uvs + [uvs[0]]
    pivots = {'Bracket': (0., 0., 0.), 'Head': PIVOT}
    for name in NAMES:
        coll = geo.collection(name)
        total = 0
        for (owner, sub), uv in zip(K, uvs):
            if owner != name:
                continue
            kit = K[(owner, sub)]
            px, py, pz = pivots[sub]
            kit2 = LampKit()
            kit2.v = [(x - py, y - pz, z - px) for x, y, z in kit.v]
            kit2.f = kit.f
            obj = geo.to_object(spec.mesh_name(name, sub), to_bmesh(kit2, uv, index), pivots[sub], coll)
            for m in mats:
                obj.data.materials.append(m)
            obj['open_edges'] = bad.get((owner, sub), 0)
            tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
            by = {}
            for p in obj.data.polygons:
                by[SURFACES[p.material_index]] = by.get(SURFACES[p.material_index], 0) + len(p.vertices) - 2
            total += tris
            print('BUILT', obj.name, tris, by, flush=True)
        print(f'BUILT {name}: {total} tris of {data["parts"][name]["budget"]}', flush=True)
    spec.OUT.mkdir(exist_ok=True)
    bpy.context.preferences.filepaths.save_version = 0
    for m in mats:
        m.use_fake_user = True
    bpy.ops.wm.save_as_mainfile(filepath=str(spec.OUT / 'RallyLamps.blend'), compress=True)
    print(f'BUILT in {time.time() - t:.1f} s', flush=True)


def measure():
    import baja_measure
    bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / 'RallyLamps.blend'))
    data, good = load(), True

    def say(ok, text):
        nonlocal good
        good = good and ok
        print('MEASURE', 'OK  ' if ok else 'MISS', text, flush=True)

    for name in NAMES:
        p = data['parts'][name]
        obs = {s: bpy.data.objects[spec.mesh_name(name, s)] for s in ('Bracket', 'Head')}
        co = {s: np.array([o.matrix_world @ v.co for v in o.data.vertices]) for s, o in obs.items()}
        a = np.concatenate(list(co.values()))
        lo, hi = a.min(0), a.max(0)
        X, Y, Z = (lo[2], hi[2]), (lo[0], hi[0]), (lo[1], hi[1])
        env = p['envelope']
        say(X[0] > -1e-6 and X[1] <= env[0] + 1e-6, f'{name} X {X[0]:.4f} to {X[1]:.4f} of {env[0]}')
        say(max(-Y[0], Y[1]) <= env[1] / 2 + 1e-6, f'{name} Y {Y[0]:.4f} to {Y[1]:.4f} of +-{env[1] / 2}')
        say(max(-Z[0], Z[1]) <= env[2] / 2 + 1e-6, f'{name} Z {Z[0]:.4f} to {Z[1]:.4f} of +-{env[2] / 2}')
        tris = sum(len(f.vertices) - 2 for o in obs.values() for f in o.data.polygons)
        say(tris <= p['budget'], f'{name} {tris} triangles of {p["budget"]}')
        say(all(o['open_edges'] == 0 for o in obs.values()), f'{name} open edges {[o["open_edges"] for o in obs.values()]} before the buried faces were left out')
        say(True, f'{name} UV overlap {baja_measure.uv_overlap(obs.values()):.3%}')
        # tilt: turn the head about the axis until something of it reaches the mounting plane or the foot
        piv = np.array((PIVOT[1], PIVOT[2], PIVOT[0]))
        d = co['Head'] - piv
        lug = (abs(d[:, 0]) < .016) & (np.hypot(d[:, 1], d[:, 2]) < .020)          # turns in place between the ears
        d = d[~lug]
        ok = []
        for deg in range(-40, 41):
            t = math.radians(deg)                                                  # positive: beam up
            y = d[:, 1] * math.cos(t) - d[:, 2] * math.sin(t) + piv[1]
            z = d[:, 1] * math.sin(t) + d[:, 2] * math.cos(t) + piv[2]
            hit = (z < .001) | ((abs(y) < .031) & (abs(d[:, 0]) < .031) & (z < .009))
            # the two foot bolts, and nothing else, stand above the foot between the ears
            hit |= (abs(abs(y) - .0218) < .008) & (abs(d[:, 0]) < .008) & (z < .0137)
            if not hit.any():
                ok.append(deg)
        # and the head must not cut into the bracket on the way
        from mathutils import Matrix, Vector
        from mathutils.bvhtree import BVHTree
        tree = lambda o, m: BVHTree.FromPolygons([m @ v.co for v in o.data.vertices], [f.vertices[:] for f in o.data.polygons])
        still = tree(obs['Bracket'], obs['Bracket'].matrix_world)
        ok = [g for g in ok if not still.overlap(tree(obs['Head'], Matrix.Translation(Vector(piv)) @ Matrix.Rotation(math.radians(g), 4, 'X')))]
        down = min(ok) if 0 in ok else None
        run = [g for g in ok if all(q in ok for q in range(min(0, g), max(0, g) + 1))]
        say(0 in ok and min(run) <= -8 and max(run) >= 12, f'{name} tilt {min(run) if run else down} to {max(run) if run else None} degrees')
    # every shell must touch the rest
    for (name, sub), kit in kits().items():
        s = baja_measure.solids(kit)
        n = len(s)
        from mathutils.bvhtree import BVHTree
        trees = [BVHTree.FromPolygons([tuple(c) for c in q[0]], q[1]) for q in s]
        seen, stack = {0}, [0]
        while stack:
            i = stack.pop()
            for j in range(n):
                if j not in seen and (trees[i].overlap(trees[j]) or any((h := trees[i].find_nearest(tuple(c)))[0] is not None and h[3] < .0006 for c in s[j][0])):
                    seen.add(j)
                    stack.append(j)
        lost = [i for i in range(n) if i not in seen]
        say(not lost, f'{name}_{sub} {n} pieces, floating: ' + ', '.join(f'{s[i][2]}@{s[i][0].mean(0).round(3).tolist()}' for i in lost))
    return good


# -- the mirror's picture ------------------------------------------------------------------------------------------------------
RINGS = ((.20, .47, 12, 0.), (.47, .74, 24, .0), (.74, 1.0, 24, .5))     # from, to (share of the mirror's radius), facets, offset


def facets(size, x, y, ring):
    """Height above the paraboloid of one ring of the mirror's facets at (x, y) metres from the axis. Neighbouring rings meet
    in a step, as pressed reflectors do."""
    q = LAMPS[size]
    a, b, n, off = RINGS[ring]
    r, t = np.hypot(x, y) / q['bowl'], np.arctan2(y, x)
    u, v = ((t / math.tau * n + off) % 1.) * 2 - 1, (r - a) / (b - a) * 2 - 1
    w = math.tau * (a + b) / 2 * q['bowl'] / n / 2                            # half width of a facet
    return -.150 * w * u * u / 2 - .070 * (b - a) * q['bowl'] / 2 * v * v / 2


def slopes(size, px):
    """The facets' slopes (dz/dx, dz/dy) over the picture, each ring on its own, so that no step turns into a spike."""
    B = LAMPS[size]['bowl']
    g = (np.arange(px) + .5) / px * 2 - 1
    x, y = np.meshgrid(g * B, g * B)
    r, e = np.hypot(x, y) / B, 2e-5
    out = np.zeros((px, px, 2))
    for i, (a, b, _, _) in enumerate(RINGS):
        m = (r >= a) & (r < b + (.1 if b == 1. else 0.))
        for c, (dx, dy) in enumerate(((e, 0.), (0., e))):
            d = (facets(size, x + dx, y + dy, i) - facets(size, x - dx, y - dy, i)) / (2 * e)
            out[..., c] = np.where(m, np.clip(d, -.3, .3), out[..., c])
    return out


def halve(path):
    """Average a traced picture two by two: the atlas has about a third of its texels, and thin lines would break up."""
    im = bpy.data.images.load(str(path))
    w, h = im.size
    a = np.empty(w * h * im.channels, np.float32)
    im.pixels.foreach_get(a)
    a = a.reshape(h, w, im.channels)[..., :3]
    bpy.data.images.remove(im)
    save(path, (a[::2, ::2] + a[1::2, ::2] + a[::2, 1::2] + a[1::2, 1::2]) / 4)


def save(path, a):
    im = bpy.data.images.new('picture', a.shape[1], a.shape[0], float_buffer=True, is_data=True)
    b = np.ones((*a.shape[:2], 4), np.float32)
    b[..., :a.shape[2]] = a
    im.pixels.foreach_set(b.ravel())
    im.filepath_raw, im.file_format = str(path), 'OPEN_EXR'
    im.save()
    bpy.data.images.remove(im)


def optic(samples=64):
    for size in ('L', 'S'):
        q = LAMPS[size]
        px = q['trace']
        bpy.ops.wm.read_factory_settings(use_empty=True)
        sc = bpy.context.scene
        import bake
        bake.cycles(samples)
        sc.cycles.use_denoising = True
        sc.cycles.max_bounces = sc.cycles.glossy_bounces = 12
        sc.cycles.sample_clamp_indirect = 20.
        # Blender axes here: the lamp looks up +z, x is the lamp's side, y up on the lamp.
        nt, tt = 1440, np.arange(1440) / 1440 * math.tau
        verts, faces, first = [], [], 0
        for a, b, ring in ((.0004, RINGS[0][0], None), *((a, b, i) for i, (a, b, _, _) in enumerate(RINGS))):
            rr = np.linspace(a, b, 110) * q['bowl']
            X, Y = rr[:, None] * np.cos(tt), rr[:, None] * np.sin(tt)
            Z = bowl_x(q, 0.) + (X * X + Y * Y) / (4 * q['focus']) + (0. if ring is None else facets(size, X, Y, ring))
            i = first + np.arange(109 * nt).reshape(109, nt)
            faces.append(np.stack([i, i + nt, np.roll(i, -1, 1) + nt, np.roll(i, -1, 1)], -1).reshape(-1, 4))
            verts.append(np.stack([X, Y, Z], -1).reshape(-1, 3))
            first += 110 * nt
        me = bpy.data.meshes.new('bowl')
        me.from_pydata(np.concatenate(verts).tolist(), [], np.concatenate(faces).tolist())
        me.polygons.foreach_set('use_smooth', [True] * len(me.polygons))
        me.set_sharp_from_angle(angle=math.radians(12))
        ob = bpy.data.objects.new('bowl', me)
        sc.collection.objects.link(ob)

        def mat(name, colour, metal, rough, emit=0.):
            m = bpy.data.materials.new(name)
            m.use_nodes = True
            b = m.node_tree.nodes['Principled BSDF']
            b.inputs['Base Color'].default_value = (*colour, 1)
            b.inputs['Metallic'].default_value = metal
            b.inputs['Roughness'].default_value = rough
            b.inputs['Emission Color'].default_value = (1, 1, 1, 1)
            b.inputs['Emission Strength'].default_value = emit
            return m
        me.materials.append(mat('chrome', (.90, .915, .93), 1., .035))
        kit = head(size)
        fx = bowl_x(q, 0.) + q['focus']
        for slot, m in (('Bridge', mat('bridge', (.02, .02, .022), .2, .45)), ('Hub', mat('hub', (.35, .36, .37), 1., .3))):
            fs = [f for f in kit.f if f[1] == slot]
            v = [(x, z - q['axis'], y) for x, y, z in kit.v]
            m2 = bpy.data.meshes.new(slot)
            m2.from_pydata(v, [], [f[0] for f in fs])
            m2.materials.append(m)
            sc.collection.objects.link(bpy.data.objects.new(slot, m2))
        # the light source: a post at the focus with six strips of dies round it and one die on its end
        phos = mat('phosphor', (.52, .44, .22), 0., .4)
        post = mat('post', (.8, .8, .8), 1., .12)

        def rod(n, rad, z0, z1, at, m):
            bpy.ops.mesh.primitive_cylinder_add(vertices=n, radius=rad, depth=z1 - z0, location=(*at, (z0 + z1) / 2))
            bpy.context.object.data.materials.append(m)
            bpy.context.object.visible_camera = False
        rod(32, .0050, fx - .0060, fx + .0072, (0, 0), post)
        off, on = [], []                                                       # lit, each die blooms to twice its size
        for rad, end, keep_ in ((.0006, .0014, off), (.0013, .0032, on)):
            for j in range(6):
                a = math.tau * (j + .5) / 6
                rod(12, rad, fx - .0042, fx + .0042, (.0050 * math.cos(a), .0050 * math.sin(a)), phos)
                keep_.append(bpy.context.object)
            rod(24, end, fx - .0064, fx - .0058, (0, 0), phos)
            keep_.append(bpy.context.object)
        # daylight that favours no direction round the axis: a pale sky broken by darker shapes
        w = bpy.data.worlds.new('w')
        sc.world = w
        w.use_nodes = True
        T = w.node_tree
        co = T.nodes.new('ShaderNodeTexCoord')
        mp = T.nodes.new('ShaderNodeMapping')
        mp.inputs['Scale'].default_value = (3.2, 3.2, 1.6)
        no = T.nodes.new('ShaderNodeTexNoise')
        no.inputs['Scale'].default_value, no.inputs['Detail'].default_value = 1.6, 1.
        ra = T.nodes.new('ShaderNodeValToRGB')
        ra.color_ramp.elements[0].position, ra.color_ramp.elements[1].position = .44, .57
        ra.color_ramp.elements[0].color, ra.color_ramp.elements[1].color = (.015, .019, .024, 1), (1.7, 1.8, 1.9, 1)
        e = ra.color_ramp.elements.new(.49)
        e.color = (.30, .34, .38, 1)
        T.links.new(co.outputs['Generated'], mp.inputs[0])
        T.links.new(mp.outputs[0], no.inputs[0])
        T.links.new(no.outputs[0], ra.inputs[0])
        T.links.new(ra.outputs[0], T.nodes['Background'].inputs[0])
        cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam'))
        sc.collection.objects.link(cam)
        sc.camera = cam
        cam.data.type, cam.data.ortho_scale = 'ORTHO', 2 * q['bowl']
        cam.location = (0, 0, 1.)
        sc.render.resolution_x = sc.render.resolution_y = px
        sc.render.image_settings.file_format = 'OPEN_EXR'
        sc.render.image_settings.color_depth = '16'
        sc.view_settings.view_transform = 'Standard'
        for o in ('Bridge', 'Hub'):                                            # they shade the mirror but are not on it
            bpy.data.objects[o].visible_camera = False
        for which in ('chrome', 'lit'):
            for o in off:
                o.hide_render = which == 'lit'
            for o in on:
                o.hide_render = which != 'lit'
            if which == 'lit':
                w.node_tree.nodes['Background'].inputs[1].default_value = 0.
                phos.node_tree.nodes['Principled BSDF'].inputs['Emission Strength'].default_value = 3.
                sc.cycles.samples = samples * 2
            sc.render.filepath = str(spec.OUT / f'rally_optic_{size}_{which}.exr')
            bpy.ops.render.render(write_still=True)
            halve(sc.render.filepath)
        d = slopes(size, px)
        save(spec.OUT / f'rally_optic_{size}_slope.exr', (d[::2, ::2] + d[1::2, ::2] + d[::2, 1::2] + d[1::2, 1::2]) / 4 + .5)
        print('OPTIC', size, flush=True)


def bake_all(samples, size):
    import bake as baker
    import surfaces
    import surfaces_rally_lamps
    surfaces.BY_SET = dict(surfaces_rally_lamps.SURFACES)                     # only ours: other sets' painters may be in work
    baker.RIGID['lamp'] = [['Bracket'], ['Head']]
    data = load()
    bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / 'RallyLamps.blend'))
    surfaces_rally_lamps.images(baja_kit.lettering, LAMPS, PIVOT[0])
    q = data['sets']['RallyLamps']
    size = size or q['size']
    twin = bpy.data.objects[spec.mesh_name('RallyLampS', 'Bracket')]           # the same mesh and texels as the large lamp's
    bpy.data.objects.remove(twin)
    s = data['parts']['RallyLampS']
    s['subparts'] = [x for x in s['subparts'] if x['name'] == 'Head']
    t = time.time()
    baker.cycles(samples)
    baker.bake_set([(n, data['parts'][n]) for n in NAMES], size, min(size, q['ormSize']), True)
    print(f'BAKED {time.time() - t:.0f} s', flush=True)


def keep():
    import runpy
    for name in NAMES:
        bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / 'RallyLamps.blend'))
        other = bpy.data.collections[[n for n in NAMES if n != name][0]]
        for o in list(other.objects):
            bpy.data.objects.remove(o)
        bpy.data.collections.remove(other)
        for o in bpy.data.objects:
            for a in ('loc', 'meta'):
                if a in o.data.attributes:
                    o.data.attributes.remove(o.data.attributes[a])
            if 'open_edges' in o:
                del o['open_edges']
        for m in bpy.data.materials:
            m.use_fake_user = False
        for me in [m for m in bpy.data.meshes if not m.users]:
            bpy.data.meshes.remove(me)
        runpy.run_path(str(spec.ART / 'keep.py'), run_name='keep')


# -- pictures ---------------------------------------------------------------------------------------------------------------------
def game_spot(name, light, scene):
    """Blender's spot light with the game's light: intensity I gives I / d^2 at distance d, times (1 - (d / range)^4), times
    the square of the way from the outer cone to the inner one in cosines (LightPrePass.comp)."""
    d = bpy.data.lights.new(name, 'SPOT')
    d.energy, d.color = 4 * math.pi * light['intensity'], light['color']
    d.spot_size, d.spot_blend, d.shadow_soft_size = 2 * light['outerAngle'], 0., 0.
    d.use_nodes = True
    t = d.node_tree
    em = next(x for x in t.nodes if x.type == 'EMISSION')
    new = lambda op, a, b: _math(t, op, a, b)
    z = t.nodes.new('ShaderNodeSeparateXYZ')
    t.links.new(t.nodes.new('ShaderNodeTexCoord').outputs['Normal'], z.inputs[0])
    ci, co = math.cos(light['innerAngle']), math.cos(light['outerAngle'])
    cone = new('MINIMUM', new('MAXIMUM', new('DIVIDE', new('SUBTRACT', new('ABSOLUTE', z.outputs[2], 0.), co), ci - co), 0.), 1.)
    far = new('DIVIDE', t.nodes.new('ShaderNodeLightPath').outputs['Ray Length'], light['range'])
    window = new('MAXIMUM', new('SUBTRACT', 1., new('POWER', far, 4.)), 0.)
    t.links.new(new('MULTIPLY', new('MULTIPLY', cone, cone), window), em.inputs['Strength'])
    o = bpy.data.objects.new(name, d)
    scene.collection.objects.link(o)
    return o


def _math(t, op, a, b):
    m = t.nodes.new('ShaderNodeMath')
    m.operation = op
    for i, v in enumerate((a, b)):
        if isinstance(v, bpy.types.NodeSocket):
            t.links.new(v, m.inputs[i])
        else:
            m.inputs[i].default_value = v
    return m.outputs[0]


def scenes(out, only, size, samples):
    """Pictures the showcase tool has no view for, in the same 'ksa' light: a close look into the optic, the lamps lit, the
    beams on the ground at night, four on a bar, and the large lamp beside the LED spotlight of ooo-electrics."""
    from mathutils import Euler, Vector
    import showcase
    from ksa_preview_display import render_hable
    from ksa_preview_lighting import preview_materials
    data = load()['parts']
    out = Path(out).resolve()
    out.mkdir(parents=True, exist_ok=True)

    def bring(path, name):
        """Evaluated meshes of a kept .blend as (mesh, matrix)."""
        with bpy.data.libraries.load(str(path), link=False) as (src, dst):
            dst.scenes = src.scenes[:1]
        sc = dst.scenes[0]
        old = bpy.context.window.scene
        bpy.context.window.scene = sc
        bpy.context.view_layer.update()
        g = bpy.context.evaluated_depsgraph_get()
        got = []
        for i in g.object_instances:
            if i.object.type == 'MESH' and not showcase.excluded(i.object.original) and not i.object.name.endswith('_VM'):
                got.append((bpy.data.meshes.new_from_object(i.object.original.evaluated_get(g), preserve_all_data_layers=True, depsgraph=g), i.matrix_world.copy()))
        bpy.context.window.scene = old
        return got

    def start():
        bpy.ops.wm.read_factory_settings(use_empty=True)
        sc = bpy.context.scene
        cam = showcase.add_camera(sc)
        showcase.render_settings(sc, tuple(size), samples)
        showcase.configure_device(sc, 'OPTIX')
        sc.world = bpy.data.worlds.new('night')
        sc.world.use_nodes = True
        sc.world.node_tree.nodes['Background'].inputs['Color'].default_value = (0, 0, 0, 1)
        sc.cycles.max_bounces, sc.cycles.use_denoising, sc.render.dither_intensity = 0, False, 0
        return sc, cam

    def put(sc, things, at, turn=(0, 0, 0)):
        from mathutils import Matrix
        T = Matrix.Translation(at) @ Euler(turn).to_matrix().to_4x4()
        for me, m in things:
            o = bpy.data.objects.new(me.name, me)
            sc.collection.objects.link(o)
            o.matrix_world = T @ m

    def plain(name, colour, metal, rough):
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        b = m.node_tree.nodes['Principled BSDF']
        b.inputs['Base Color'].default_value, b.inputs['Metallic'].default_value, b.inputs['Roughness'].default_value = (*colour, 1), metal, rough
        return m

    def tube(sc, a, b, r, m):
        d = Vector(b) - Vector(a)
        bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=r, depth=d.length, location=(Vector(a) + Vector(b)) / 2, rotation=d.to_track_quat('Z', 'Y').to_euler())
        o = bpy.context.object
        for f in o.data.polygons:
            f.use_smooth = len(f.vertices) == 4
        o.data.materials.append(m)
        return o

    def plate(sc, at, dims, m):
        bpy.ops.mesh.primitive_cube_add(size=1., location=at)
        o = bpy.context.object
        o.scale = dims
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        o.data.materials.append(m)
        return o

    def shoot(sc, cam, name, target, direction, distance, sun=1., glow=0., contact=True, fov=32., axes=None):
        meshes = [o.data for o in sc.objects if o.type == 'MESH']
        if axes is None:
            axes = preview_materials(list({m.name: m for m in meshes}.values()), contact=contact, emission_scale=glow)
        d = Vector(direction).normalized()
        cam.data.type, cam.data.sensor_fit, cam.data.sensor_height = 'PERSP', 'VERTICAL', 24
        cam.data.lens = 12 / math.tan(math.radians(fov / 2))
        cam.data.clip_start, cam.data.clip_end = .005, 500
        showcase.aim(cam, Vector(target), Vector(target) + d * distance)
        for a in axes:
            for i, v in enumerate(showcase.sun_direction(direction)):
                a.inputs[i].default_value = v * sun
        stem = out / name
        sc.render.image_settings.file_format, sc.render.image_settings.color_depth = 'OPEN_EXR', '16'
        sc.render.filepath = str(stem.with_suffix('.exr'))
        bpy.context.view_layer.update()
        bpy.ops.render.render(write_still=True)
        render_hable(stem, glow=True)
        stem.with_suffix('.exr').unlink()
        print('RENDER', stem.with_suffix('.png'), flush=True)

    want = lambda n: not only or any(n.startswith(o) for o in only)
    high = {'RallyLampL': LAMPS['L']['axis'], 'RallyLampS': LAMPS['S']['axis']}
    for name in NAMES:
        k = 1. if name.endswith('L') else .80
        if want(f'{name}--optic'):
            sc, cam = start()
            put(sc, bring(spec.ART / f'{name}.blend', name), (0, 0, 0))
            shoot(sc, cam, f'{name}--optic', (-.012 * k, .035, high[name] + .008), (-.40, 1., .22), .40 * k)
        if want(f'{name}--close-rear'):
            sc, cam = start()
            put(sc, bring(spec.ART / f'{name}.blend', name), (0, 0, 0))
            shoot(sc, cam, f'{name}--close-rear', (0, -.030, .075 if k == 1. else .062), (.62, -1., .20), .42 * k)
        if want(f'{name}--mounts'):                    # standing, hanging and on a side wall
            sc, cam = start()
            things = bring(spec.ART / f'{name}.blend', name)
            put(sc, things, (.34, 0, -high[name]))
            put(sc, things, (0, 0, high[name]), (0, math.pi, 0))
            put(sc, things, (-.34 - high[name], 0, 0), (0, math.pi / 2, 0))
            shoot(sc, cam, f'{name}--mounts', (0, 0, 0), (-.35, 1., .15), 1.45)
        if want(f'{name}--lit'):
            sc, cam = start()
            put(sc, bring(spec.ART / f'{name}.blend', name), (0, 0, 0))
            shoot(sc, cam, f'{name}--lit', (0, 0, high[name] * .93), (-.62, 1., .34), .62 * k, sun=.35, glow=1.)
        if want(f'{name}--beam'):
            sc, cam = start()
            L = data[name]['light']
            up = Vector((0, 0, 1.10))
            for me, m in bring(spec.ART / f'{name}.blend', name):
                o = bpy.data.objects.new(me.name, me)
                sc.collection.objects.link(o)
                o.matrix_world = m
                o.location = o.location + up
            axes = preview_materials(list({o.data.name: o.data for o in sc.objects if o.type == 'MESH'}.values()), contact=False, emission_scale=1.)
            ground = plain('ground', (.30, .235, .175), 0., 1.)
            t = ground.node_tree
            ns = t.nodes.new('ShaderNodeTexNoise')
            ns.inputs['Scale'].default_value, ns.inputs['Detail'].default_value = .9, 9.
            mx = t.nodes.new('ShaderNodeMix')
            mx.data_type = 'RGBA'
            mx.inputs[6].default_value, mx.inputs[7].default_value = (.16, .135, .115, 1), (.38, .33, .285, 1)
            geo_ = t.nodes.new('ShaderNodeNewGeometry')
            t.links.new(geo_.outputs['Position'], ns.inputs['Vector'])
            t.links.new(ns.outputs[0], mx.inputs[0])
            b = t.nodes['Principled BSDF']
            t.links.new(mx.outputs[2], b.inputs['Base Color'])
            b.inputs['Specular IOR Level'].default_value = 0.
            plate(sc, (0, 90, -.05), (400, 400, .1), ground)
            white, dark = plain('white', (.6, .6, .58), 0., .8), plain('dark', (.05, .05, .05), 0., .8)
            for y in (10, 20, 30, 40, 60, 80, 100):                            # stakes, 1 m high, a band for every one
                for x in (-3., 3.):
                    plate(sc, (x, y, .5), (.12, .12, 1.), white)
            plate(sc, (0, 0, .55), (.10, .08, 1.098), dark)
            spot = game_spot('beam', L, sc)
            down = math.radians(2.0 if k == 1. else 3.5)
            spot.location = up + Vector((0, L['positionHead'][2] + PIVOT[2], L['positionHead'][0] + PIVOT[0]))
            spot.rotation_euler = (math.pi / 2 - down, 0, 0)
            sc.cycles.max_bounces = 1
            sc.cycles.samples = 96
            shoot(sc, cam, f'{name}--beam', (0., 9., -.3), (-1.3, -13.2, 2.9), 13.58, sun=.2, axes=axes, fov=36.)
    if want('RallyLampL--row'):
        sc, cam = start()
        lamp = bring(spec.ART / 'RallyLampL.blend', 'RallyLampL')
        steel = plain('bar', (.030, .031, .033), .30, .42)
        for i in range(4):
            x = (i - 1.5) * .29
            put(sc, lamp, (x, 0, 0))
            plate(sc, (x, 0, -.003), (.08, .08, .006), steel)
        r = .0222
        tube(sc, (-.66, 0, -.006 - r + .002), (.66, 0, -.006 - r + .002), r, steel)
        for s in (-1, 1):
            tube(sc, (.52 * s, 0, -.02), (.52 * s, -.02, -.20), r, steel)
        shoot(sc, cam, 'RallyLampL--row', (-.02, 0, .085), (-.42, 1., .24), 1.92)
    if want('RallyLampL--beside-LightPod'):
        sc, cam = start()
        put(sc, bring(spec.ART / 'RallyLampL.blend', 'RallyLampL'), (.10, 0, 0))
        put(sc, bring(spec.ART.parents[1] / 'ooo-electrics' / 'art' / 'LightPod.blend', 'LightPod'), (-.125, 0, 0))
        shoot(sc, cam, 'RallyLampL--beside-LightPod', (0, 0, .128), (-.30, 1., .28), .74)


def check_spot():
    """The game's light formula against Blender's picture of a white wall: prints both at a few distances."""
    d = json.loads(JSON.read_text())['parts']['RallyLampL']['light']
    bpy.ops.wm.read_factory_settings(use_empty=True)
    sc = bpy.context.scene
    import showcase
    for dist in (10., 40., 90.):
        sc = bpy.data.scenes.new('t')
        bpy.context.window.scene = sc
        cam = showcase.add_camera(sc)
        showcase.render_settings(sc, (33, 33), 16)
        sc.cycles.use_denoising, sc.cycles.max_bounces = False, 0
        sc.world = bpy.data.worlds.new('n')
        o = game_spot('s', d, sc)
        bpy.ops.mesh.primitive_plane_add(size=100, location=(0, 0, -dist))
        m = bpy.data.materials.new('w')
        m.use_nodes = True
        m.node_tree.nodes.clear()
        df, ou = m.node_tree.nodes.new('ShaderNodeBsdfDiffuse'), m.node_tree.nodes.new('ShaderNodeOutputMaterial')
        df.inputs[0].default_value = (1, 1, 1, 1)
        m.node_tree.links.new(df.outputs[0], ou.inputs[0])
        bpy.context.object.data.materials.append(m)
        off = dist * math.tan(math.radians(7))
        for ang, x in ((0, 0.), (7, off)):
            cam.data.type, cam.data.ortho_scale = 'ORTHO', .01
            cam.location = (x, 0, -dist + .5)
            sc.render.image_settings.file_format, sc.render.filepath = 'OPEN_EXR', str(spec.OUT / 'spot_test.exr')
            bpy.ops.render.render(write_still=True)
            im = bpy.data.images.load(str(spec.OUT / 'spot_test.exr'), check_existing=False)
            got = np.array(im.pixels[:]).reshape(33, 33, -1)[16, 16, 0]
            q = math.hypot(dist, x)
            co, ci, c = math.cos(d['outerAngle']), math.cos(d['innerAngle']), dist / q
            att = min(max((c - co) / (ci - co), 0), 1) ** 2
            want = d['intensity'] / q ** 2 * (1 - (q / d['range']) ** 4) * att * c / math.pi
            print(f'RENDER spot at {dist} m, {ang} deg: Blender {got:.4f}, game {want:.4f}', flush=True)
    (spec.OUT / 'spot_test.exr').unlink()


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    a = argparse.ArgumentParser()
    a.add_argument('--stage', nargs='+', default=['model', 'measure', 'optic', 'bake', 'keep'])
    a.add_argument('--samples', type=int, default=64)
    a.add_argument('--size', type=int)
    a.add_argument('--output', help='folder of the scenes stage')
    a.add_argument('--only', nargs='+', help='scenes whose name starts with one of these')
    a.add_argument('--picture', nargs=2, type=int, default=(1400, 1050))
    a = a.parse_args(argv)
    ok = True
    for stage in a.stage:
        if stage == 'bake':
            bake_all(a.samples, a.size)
        elif stage == 'measure':
            ok = measure() and ok
        elif stage == 'scenes':
            scenes(a.output or spec.ART.parents[2] / 'artifacts' / 'showcase' / 'rally-lamps', a.only, a.picture, a.samples)
        else:
            {'model': model, 'keep': keep, 'optic': optic, 'spot': check_spot}[stage]()
    if not ok:
        raise SystemExit('measure failed')


if __name__ == '__main__':
    main()
