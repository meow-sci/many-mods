"""Module grounds: the site's night lighting, laid out as a lighting designer would, all from layout.json and the path network.

* Roads and cart paths: StreetLamp posts (6 m, a short arm over the road, a shielded head) on alternating sides every
  22 to 28 m, on the verge 0.8 m off the kerb; always one at a junction (on the far side from the branch), at the end
  of each spur (gates, the dish yard, the hall), and at the end of each parking row. Warm white (3000 K), shielded
  downward, pools that just touch.
* Plaza: PlazaLamp posts (5 m, two heads) round its edge; PathLamps as bollards beside every dome's entrance steps and
  ramps; downlights under every entrance canopy.
* Buildings: Uplights on the ground at the feet of the bubbles' white steel ribs, so the glass glows softly from below;
  FloodPoles either side of the VAB's apron (door and apron), two ground floods on the Simon’s Shed sign.
* Railway: PathLamps along the slab every 30 m or so, outside the platform's clearance.
* The pad's own (tower, masts, trench, ramp, stairs, tank farm) are in m_pad.py with these props.
* Far fields stay dark.

Light pools: a faint glow decal (material LampPool: glass with alpha 0 and a night-only emissive map, integration.md
"Glass and glow") on the paving under every street and plaza lamp, so the site reads from 300 m to 2 km after the real
lights stop at their budget. Nothing of it shows by day."""
import math
import struct
import zlib

import kit
import layout as lay
import materials
from kit import L
import domes
import grounds_roads
import shells_entrance

WARM = (1.0, .74, .48)          # 3000 K
NEUTRAL = (1.0, .84, .66)       # 3500 K, building floods
T0 = lay.TERRAIN
W = L['paths']['width']
VERGE = W / 2 + grounds_roads.KERB + .8         # pole from the road's centre line
ARM = (1.6, 0.0, 5.83)                          # StreetLamp lens centre in the prop's frame
PLAZA_HEADS = ((.9, 0.0, 4.68), (-.9, 0.0, 4.68))
FLOOD_HEADS = ((.42, .45, 8.85), (.42, -.45, 8.85))
POOL_ROAD, POOL_PLAZA = 10.0, 8.0               # pool radii (m)
POOL_PEAK = .42                                 # emissive value (sRGB) at a pool's centre


# -- props ------------------------------------------------------------------------------------------------------------
def props(M):
    def ring(s, z_r, n, phase=0.0, c=(0, 0)):
        s.rings([[(c[0] + r * math.cos(phase + math.tau * j / n), c[1] + r * math.sin(phase + math.tau * j / n), z) for j in range(n)]
                 for z, r in z_r])

    # StreetLamp: tapered 6 m pole on a base, a short arm toward +x, a flat shielded head, its lens below and round its rim.
    with M.prop('StreetLamp', 'Props', cell='PaintedGreyMetal', distance=2600) as s:
        ring(s, [(0, .17), (.28, .15), (.3, .095), (6.02, .06), (6.08, 0.03)], 8, math.pi / 8)
        s.beam((0, 0, 5.86), (1.25, 0, 5.98), .08, .07, up=(0, 0, 1))
        s.box((1.18, -.19, 5.89), (2.04, .19, 6.03))
        s.box((1.24, -.16, 6.03), (1.96, .16, 6.07))
        with s.cell('LampGlow'):
            s.box((1.26, -.15, 5.80), (1.94, .15, 5.89))
    # PlazaLamp: 5 m pole, a cross bar, two round heads with lenses below.
    with M.prop('PlazaLamp', 'Props', cell='PaintedGreyMetal', distance=2600) as s:
        ring(s, [(0, .16), (.3, .13), (.32, .085), (4.95, .055), (5.0, 0.03)], 8)
        s.beam((-1.0, 0, 4.86), (1.0, 0, 4.86), .07, .07, up=(0, 0, 1))
        for x, _, _ in PLAZA_HEADS:
            ring(s, [(4.75, .26), (4.93, .24), (4.98, .1)], 8, c=(x, 0))
            with s.cell('LampGlow'):
                ring(s, [(4.66, .21), (4.75, .23)], 8, c=(x, 0))
    # FloodPole: 9 m pole with a cross arm and two flood heads facing +x, tilted 25 degrees down, lenses glowing.
    tilt = math.radians(25)
    fx, fz = (math.cos(tilt), -math.sin(tilt)), (math.sin(tilt), math.cos(tilt))
    with M.prop('FloodPole', 'Props', cell='PaintedGreyMetal', distance=2600) as s:
        ring(s, [(0, .2), (.3, .17), (.33, .12), (9.0, .08), (9.05, .04)], 8, math.pi / 8)
        s.beam((.1, -.75, 8.95), (.1, .75, 8.95), .1, .1, up=(0, 0, 1))
        for hx, hy, hz in FLOOD_HEADS:
            s.obox((hx - fx[0] * .1, hy, hz - fx[1] * .1), (fx[0] * .2, 0, fx[1] * .2), (0, .26, 0), (fz[0] * .2, 0, fz[1] * .2))
            with s.cell('LampGlow'):
                s.obox((hx + fx[0] * .11, hy, hz + fx[1] * .11), (fx[0] * .015, 0, fx[1] * .015), (0, .23, 0), (fz[0] * .17, 0, fz[1] * .17))
    # Uplight: a low ground flood in a steel box, lens on top, tilted toward +x.
    with M.prop('Uplight', 'Props', cell='PaintedGreyMetal', distance=1200) as s:
        s.box((-.22, -.17, 0), (.22, .17, .16))
        with s.cell('LampGlow'):
            s.box((-.17, -.13, .16), (.17, .13, .18))


def local(pos, yaw, p):
    a = math.radians(yaw)
    return (pos[0] + p[0] * math.cos(a) - p[1] * math.sin(a), pos[1] + p[0] * math.sin(a) + p[1] * math.cos(a), pos[2] + p[2])


def street_lamp(M, pos, yaw, scale=1.0):
    """A StreetLamp at pos, its arm along yaw; returns the lens centre."""
    M.place('StreetLamp', pos, yaw, scale)
    h = local(pos, yaw, tuple(x * scale for x in ARM))
    M.light('spot', h, dir=(0, 0, -1), range=24 * scale, outer=150, inner=100, color=WARM, intensity=1400 * scale * scale, when='night')
    return h


def flood_pole(M, pos, yaw, targets, intensity=15000, range_=90, outer=46):
    """A FloodPole at pos facing yaw, its two heads aimed at the two targets."""
    M.place('FloodPole', pos, yaw)
    for head, t in zip(FLOOD_HEADS, targets):
        h = local(pos, yaw, head)
        M.light('spot', h, dir=lay.sub(t, h), range=range_, outer=outer, inner=outer * .6, color=NEUTRAL, intensity=intensity, when='night')


def bollard(M, pos, yaw=0.0):
    M.place('PathLamp', pos, yaw)
    M.light('point', (pos[0], pos[1], pos[2] + .86), range=6, intensity=45, color=WARM, when='night')


# -- pool textures: black, see-through, a warm night-only glow falling off to the rim ------------------------------------
def _png(path, size, rgba):
    raw = b''.join(b'\x00' + b''.join(bytes(rgba(x, y)) for x in range(size)) for y in range(size))

    def chunk(tag, body):
        return struct.pack('>I', len(body)) + tag + body + struct.pack('>I', zlib.crc32(tag + body))

    path.write_bytes(b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', size, size, 8, 6, 0, 0, 0))
                     + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def pool_textures():
    n = 128
    flat = {'Diffuse': (0, 0, 0, 255), 'Normal': (128, 128, 255, 255), 'ORM': (255, 255, 0, 255), 'Alpha': (0, 0, 0, 255)}
    for which, c in flat.items():
        # A grounds model rebuild must not reintroduce four private copies of the shared swatches.
        if (lay.TEXTURES / f'{materials.tex_file("LampPool", which)}.png').exists():
            continue
        _png(lay.TEXTURES / f'Complex_LampPool_{which}.png', n, lambda x, y, c=c: c)

    def glow(x, y):
        r = math.hypot((x + .5) / n * 2 - 1, (y + .5) / n * 2 - 1)
        f = max(0.0, 1 - r * r) ** 2 * POOL_PEAK
        return tuple(int(round(255 * f * k)) for k in WARM) + (0,)            # alpha 0: after dusk only
    _png(lay.TEXTURES / 'Complex_LampPool_Emissive.png', n, glow)


def pool(M, c, r, z):
    with M.piece('LampPools', 'LampPool', interior=False, shadow=False, smooth=None) as s, s.cell('LightPool', axis=(0, 0, 1)):
        s.prism_z([(c[0] + r * math.cos(math.tau * k / 12), c[1] + r * math.sin(math.tau * k / 12)) for k in range(12)], z, z + .01)


# -- placement --------------------------------------------------------------------------------------------------------
def build(M, NET, plaza):
    props(M)
    pool_textures()
    path_lines = [(pts, closed) for pts, closed in lay.paths()]
    path_pts = [p for pts, _ in path_lines for p in pts]
    rail_pts = [lay.RAIL.at(s)[:2] for s in lay.RAIL.samples(4.0)]
    bays = lay.bays()
    posts = []
    mc = L['domes']['admin']['centre']

    def sight(p):
        ab = (-mc[0], -mc[1])
        t = max(0, min(1, ((p[0] - mc[0]) * ab[0] + (p[1] - mc[1]) * ab[1]) / (ab[0] ** 2 + ab[1] ** 2)))
        return math.dist(p, (mc[0] + ab[0] * t, mc[1] + ab[1] * t))

    def clear(p, road=W / 2 + grounds_roads.KERB + .4, rail=13.5, near=8.0):
        if any(math.dist(p, q) < road for q in path_pts):
            return False
        if lay.inside_poly(p, plaza) or any(math.dist(p, b.c) < b.floor_r + 7 for b in lay.BUBBLES.values()):
            return False
        if math.hypot(*p) < L['pad']['bermRadius'] + 3 or any(math.dist(p, q) < rail for q in rail_pts):
            return False
        if any(math.dist(p, b['centre']) < 3.2 for b in bays) or sight(p) < 4:
            return False
        return all(math.dist(p, q) > near for q in posts)

    # roads: stations divided evenly between the fixed ones (junctions, ends), 22 to 28 m apart
    lamps = []
    for bi, (pts, closed) in enumerate(path_lines):
        total = grounds_roads.lengths(pts)[-1]
        fixed = {}
        if bi == 0:
            cum = grounds_roads.lengths(pts)
            for b in NET['branches']:
                for j in b['joins']:
                    fixed[(cum[j['i']] + W / 2 + grounds_roads.FLARE + 4) % total] = -j['side']
            stations = sorted(fixed) or [0.0]
            segs = list(zip(stations, stations[1:] + [stations[0] + total]))
            last = False
        else:
            br = NET['branches'][bi - 1]
            start = W / 2 + grounds_roads.FLARE + 6 if any(j['end'] == 0 for j in br['joins']) else 1.0
            end = total - (W / 2 + grounds_roads.FLARE + 6) if any(j['end'] == -1 for j in br['joins']) else total - 1.0
            segs, last = [(start, end)], True
        side = 1
        for a, b in segs:
            n = max(1, round((b - a) / 25.0))
            for k in range(n + (1 if last else 0)):
                if k == 0 and a in fixed:
                    side = fixed[a]
                p, d = grounds_roads.at(pts, (a + (b - a) * k / n) % total)
                lamps.append((p, d, side))
                side = -side
    for p, d, side in lamps:
        nrm = (-d[1] * side, d[0] * side)
        q = (p[0] + nrm[0] * VERGE, p[1] + nrm[1] * VERGE)
        if not clear(q) or grounds_roads.near_mouth(q, NET, W / 2 + grounds_roads.FLARE + 2.5):
            continue
        posts.append(q)
        yaw = math.degrees(math.atan2(-nrm[1], -nrm[0]))
        h = street_lamp(M, (q[0], q[1], T0), yaw)
        pool(M, (h[0], h[1]), POOL_ROAD, .02)
    roads = len(posts)

    # parking rows: one at the far end of each row, its arm over the bays
    bw, bl = L['parking']['bay']
    for row in L['parking']['rows']:
        a, hd = math.radians(row['along']), math.radians(row['heading'])
        o = row['from']
        q = (o[0] + math.cos(a) * (bw * row['bays'] + 1.0) + math.cos(hd) * bl * .5,
             o[1] + math.sin(a) * (bw * row['bays'] + 1.0) + math.sin(hd) * bl * .5)
        if not clear(q, near=6.0):
            continue
        posts.append(q)
        h = street_lamp(M, (q[0], q[1], T0), math.degrees(a) + 180)
        pool(M, (h[0], h[1]), POOL_ROAD * .8, .02)

    # plaza: double heads round its edge, 1.5 m in, every 22 to 26 m, not where a road comes in
    pl = plaza
    for a, b in zip(pl, pl[1:] + pl[:1]):
        ln = math.dist(a, b)
        n = max(1, round(ln / 24))
        d = ((b[0] - a[0]) / ln, (b[1] - a[1]) / ln)
        inward = (-d[1], d[0])                       # plaza is counter-clockwise
        for k in range(n):
            t = (k + .5) / n
            q = (a[0] + (b[0] - a[0]) * t + inward[0] * 1.5, a[1] + (b[1] - a[1]) * t + inward[1] * 1.5)
            if any(math.dist(q, p) < W / 2 + 2 for p in path_pts) or any(math.dist(q, bb.c) < bb.floor_r + 7 for bb in lay.BUBBLES.values()):
                continue
            if any(math.dist(q, p) < 10 for p in posts):
                continue
            posts.append(q)
            yaw = math.degrees(math.atan2(d[1], d[0]))
            M.place('PlazaLamp', (q[0], q[1], 0.0), yaw)
            M.light('spot', (q[0], q[1], 4.66), dir=(0, 0, -1), range=20, outer=150, inner=100, color=WARM, intensity=1000, when='night')
            pool(M, q, POOL_PLAZA, .02)
    plaza_posts = len(posts) - roads

    # dome entrances: bollards beside the ramps at both ends of the steps, downlights under the canopy's edge
    nb = 0
    for name in ('admin', 'science', 'crew'):
        B, a0, a1, rf, rs, inset = shells_entrance.geometry(name)
        for ang, sg in ((a0, -1), (a1, 1)):
            for r in (rf + 2.6, rf + 6.6):
                a = ang + sg * (shells_entrance.RAMP + .9) / r
                p = (B.c[0] + r * math.cos(a), B.c[1] + r * math.sin(a))
                bollard(M, (p[0], p[1], 0.0))
                nb += 1
        r = rf + 4.7
        zc = lay.FLOOR + L['entrances']['height'] + 1.0 - .3
        n = max(3, int((a1 - a0) * r / 5))
        with M.piece('EntranceLamps', 'Props', interior=False, distance=900) as s, s.cell('LampGlow'):
            for k in range(n):
                a = a0 + (a1 - a0) * (k + .5) / n
                p = (B.c[0] + r * math.cos(a), B.c[1] + r * math.sin(a))
                s.cylinder((p[0], p[1], zc - .06), (p[0], p[1], zc), .16, 8)
                M.light('spot', (p[0], p[1], zc - .08), dir=(0, 0, -1), range=13, outer=140, inner=80, color=WARM, intensity=360, when='night')

    # bubble ribs: an uplight on the ground outside the plinth at the foot of each rib, at least 10 m apart
    ups = []
    rh = domes.F['ringBeam'][2]
    for name, B in lay.BUBBLES.items():
        fr = domes.Frame(name)
        seen, mine = set(), []
        for pent in fr.pents:
            for k in range(5):
                ia, ib = pent[k], pent[(k + 1) % 5]
                if (min(ia, ib), max(ia, ib)) in seen:
                    continue
                seen.add((min(ia, ib), max(ia, ib)))
                pa, pb = fr.pos[ia], fr.pos[ib]
                if (pa[2] - domes.ZP) * (pb[2] - domes.ZP) >= 0:
                    continue
                lo, hi = (0.0, 1.0) if pa[2] < pb[2] else (1.0, 0.0)
                for _ in range(24):
                    m = (lo + hi) / 2
                    if fr.curve(ia, ib, m)[2] < domes.ZP + rh:
                        lo = m
                    else:
                        hi = m
                q = fr.curve(ia, ib, lo)
                if lay.keep(name, q, z_cut=-1e9) < 1.0 or lay.door_outside(name, (q[0], q[1], lay.FLOOR + .5)) < 3.0:
                    continue
                rq = math.dist(q[:2], B.c)
                u = ((q[0] - B.c[0]) / rq, (q[1] - B.c[1]) / rq)
                g = (q[0] + u[0] * (L['plinth']['outside'] + 2.2), q[1] + u[1] * (L['plinth']['outside'] + 2.2))
                if any(math.dist(g, o.c) < o.r_at(lay.FLOOR) + 1 for nm, o in lay.BUBBLES.items() if nm != name):
                    continue
                if any(math.dist(g, p) < W / 2 + .5 for p in path_pts) or any(math.dist(g, p) < 13 for p in rail_pts):
                    continue
                if all(math.dist(g, p) > 10 for p in mine):
                    mine.append(g)
                    top = (B.c[0] + u[0] * (rq - 4), B.c[1] + u[1] * (rq - 4), 14.0)
                    M.place('Uplight', (g[0], g[1], 0.0), math.degrees(math.atan2(-u[1], -u[0])))
                    M.light('spot', (g[0], g[1], .3), dir=lay.sub(top, (g[0], g[1], .3)), range=30, outer=44, inner=20,
                            color=NEUTRAL, intensity=600, when='night')
        ups += mine

    # VAB: floods either side of the apron (one head on the door, one on the apron), two on the lettering
    V, VB = lay.VAB, lay.BUBBLES['vab']
    for sg in (1, -1):
        pos = V.site(64.0, sg * 25.0, 0.0)
        door = V.site(VB.r_at(30.0), -sg * 4.0, 30.0)
        apron = V.site(46.0, 0.0, 0.0)
        yaw = math.degrees(math.atan2(door[1] - pos[1], door[0] - pos[0]))
        flood_pole(M, (pos[0], pos[1], T0), yaw, [door, apron], intensity=26000, range_=110)
    # Each existing flood softly reveals the red channel interiors on one half of Simon's Shed from clear ground.
    for lamp, face in (((55.0, -32.0), (23.79, -35.67)), ((66.0, -21.0), (31.72, -26.66))):
        p = V.site(*lamp, T0)
        t = V.site(*face, 66.13)
        M.place('Uplight', p, math.degrees(math.atan2(t[1] - p[1], t[0] - p[0])))
        origin = (p[0], p[1], p[2] + .3)
        M.light('spot', origin, dir=lay.sub(t, origin), range=110, outer=22, inner=16, color=NEUTRAL,
                intensity=36000, when='night')

    # railway: low lamps beside the slab every 30 m, alternating, outside the platform's clearance
    nr, side = 0, 1
    for s in lay.RAIL.samples(30.0):
        p0, p1 = lay.RAIL.at(s)[:2], lay.RAIL.at(s + 1.0)[:2]
        d = lay.norm((p1[0] - p0[0], p1[1] - p0[1], 0))
        q = (p0[0] - d[1] * 12.8 * side, p0[1] + d[0] * 12.8 * side)
        side = -side
        if (any(b.contains((q[0], q[1], 1.0), 6) for b in lay.BUBBLES.values()) or math.hypot(*q) < L['pad']['bermRadius'] + 3
                or any(math.dist(q, p) < W / 2 + 2 for p in path_pts) or lay.inside_poly(q, plaza)):
            continue
        bollard(M, (q[0], q[1], T0))
        nr += 1
    print(f'LIGHTS grounds: {roads} street lamps, {plaza_posts} plaza lamps, {nb} entrance bollards, {len(ups)} uplights, '
          f'{nr} rail lamps, {len(M.lights)} lights in the module')
