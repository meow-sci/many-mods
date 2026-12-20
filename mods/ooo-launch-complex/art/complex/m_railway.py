"""Module railway: the double track from behind the VAB to the pad, and the launch platform with its two locomotives.

Track bed (static, cut into 48 m pieces along the rail): a concrete slab with edge kerbs and a raised walkway between the
tracks, ballast beds with sleepers (props, drawn near by; painted into the bed's strip far off), rails of a real profile in
24 m lengths with expansion gaps and fishplates, cable troughs, drains, walkway lines. Inside the VAB the rails lie flush
in the floor. Buffer stops at both ends, two signals, trackside boxes and floodlight poles (props).

The platform ('platform', moving): a steel table 24 x 22 m, deck at 8 m, on two main box girders over the tracks, cross
beams round the 10 m flame hole, cantilevered sides with an edge girder, deck plates with tread, a heavy grate over the
hole, four bogie groups (a span bolster on two two-axle trucks) under jack legs, hold-downs and folded umbilical masts
kept low, removable hand rails outside the deck edge, ladders, cabinets, lamps, pipes. Two small diesel switchers side
by side on the west end, coupled to it, ride along.

Built at rest in the VAB (rail distance 0). Pivot: the rail top between the bogie groups on the centre line; yaw the
heading there (8 degrees); the game moves pivot and yaw along the rail path. Atlases: Platform (the table), Railway (the
locomotives, rails and track equipment), see railway_kit.py; maps by railway_bake.py."""
import math

import kit
import railway_kit as rk
import railway_daishi
from kit import Module, layout as lay, L

M = Module('railway')
rk.install(M)
R = L['rail']
P = L['platform']
RAIL = lay.RAIL
TOP = R['topZ']                         # top of rail
HALF = R['trackSpacing'] / 2            # track centre lines at v = +-HALF
RC = R['gauge'] / 2 + .036              # rail centre lines at HALF +- RC (gauge between the heads' inner faces)
FOOT = TOP - rk.RAIL_H
VAB_R = lay.BUBBLES['vab'].floor_r
S_OUT = VAB_R - .5                      # the VAB floor ends here; slab and ballast outside
S_END = RAIL.end - (R['endX'] - (L['pad']['bay']['east'] - .45))    # the track ends at the buffer block on the bay wall
SLAB_W = 11.2
SLEEPER_Z, SLEEPER_STEP = FOOT - .228, .6
BALLAST_TOP = .38


def offset(s, v, z):
    x, y, h = RAIL.at(s)
    return (x - math.sin(h) * v, y + math.cos(h) * v, z)


def heading_deg(s):
    return math.degrees(RAIL.at(s)[2])


def sweep_rings(ss, profile, v0=0.0):
    """Point loops along the rail at distances ss of a (v, z) profile offset by v0."""
    return [[offset(s, v0 + v, z) for v, z in profile] for s in ss]


def stations(a, b, step):
    """a, a+step, ... up to b (b included)."""
    out = [a]
    while out[-1] + step < b - 1e-6:
        out.append(out[-1] + step)
    out.append(b)
    return out


# -- track bed ------------------------------------------------------------------------------------------------------------------------
SLAB = [(-SLAB_W, -.45), (SLAB_W, -.45), (SLAB_W, 0.0), (SLAB_W - .15, .15), (10.6, .15), (10.6, .05), (3.6, .05), (3.6, .12),
        (-3.6, .12), (-3.6, .05), (-10.6, .05), (-10.6, .15), (-SLAB_W + .15, .15), (-SLAB_W, 0.0)]
# Split at the concave top corners so the convex colliders follow the chamfer and walkway.
SLAB_SHOULDER = [(3.6, 10.6, .05, .05), (10.6, SLAB_W - .15, .15, .15),
                 (SLAB_W - .15, SLAB_W, .15, 0.0)]
BALLAST = [(-2.45, .04), (2.45, .04), (1.9, BALLAST_TOP), (-1.9, BALLAST_TOP)]
BAND = [(-1.5, BALLAST_TOP), (1.5, BALLAST_TOP), (1.5, .395), (-1.5, .395)]
BAND_CELLS = [('Dark', 0, 1), ('Dark', 0, 1), ('Band', 0, 1), ('Dark', 0, 1)]


def box_profile(v0, v1, z0, z1):
    return [(v0, z0), (v1, z0), (v1, z1), (v0, z1)]


TROUGHS = [(3.8, 4.3), (-4.3, -3.8), (10.0, 10.5), (-10.5, -10.0)]
TROUGH_CELLS = [('Dark', 0, 1), ('Trough', .82, 1.0), ('Trough', .18, .82), ('Trough', 0, .18)]
DRAINS = [(-.2, .2, .12), (9.55, 9.85, .05), (-9.85, -9.55, .05)]
LINES = [(3.42, 3.52), (-3.52, -3.42)]
CHUNK, PANEL, RAIL_LEN, GAP = 48.0, 12.0, 24.0, .008
cum = rk.perimeter(rk.RAIL_PROFILE)
PER = cum[-1]
RAIL_CELLS = [('Rail', cum[k] / PER, cum[k + 1] / PER) for k in range(len(rk.RAIL_PROFILE))]
# The head keeps the shape of the rounded steel profile. The slender web runs down to the ballast.
CONTACT_HEAD = [(-.031, -.0435), (.031, -.0435), (.036, -.032), (.033, -.009),
                (.021, -.002), (0, 0), (-.021, -.002), (-.033, -.009), (-.036, -.032)]


def u_runs(ss):
    out = []
    for a, b in zip(ss, ss[1:]):
        k = math.floor((a - S_OUT) / rk.SEG + 1e-6)
        base = S_OUT + k * rk.SEG
        out.append(((a - base) / rk.SEG, (b - base) / rk.SEG))
    return out


def seg_stations(a, b):
    """Stations at every SEG mark from S_OUT between a and b, plus a and b."""
    out = [a]
    k = math.floor((a - S_OUT) / rk.SEG) + 1
    while S_OUT + k * rk.SEG < b - 1e-6:
        out.append(S_OUT + k * rk.SEG)
        k += 1
    out.append(b)
    return out


def rail(T, a, b, v, profile=None, cells=None, z0=FOOT):
    """One rail from a to b at lateral v (its centre)."""
    ss = seg_stations(a, b)
    rings = sweep_rings(ss, [(lat, z0 + h) for lat, h in (profile or rk.RAIL_PROFILE)], v)
    with T('Rust'):
        T.strip(rings, cells or RAIL_CELLS, u_runs=u_runs(ss))


def fishplates(T, s, v):
    """Joint bars on both sides of the web at a rail gap at s, with their bolts."""
    h = RAIL.at(s)[2]
    F = rk.Local(offset(s, v, 0), math.degrees(h))
    for side in (-1, 1):
        lo, hi = sorted((side * .0095, side * .03))
        T.lbox(F, (-.33, lo, FOOT + .04), (.33, hi, FOOT + .116), 'Rust', cells={('+y' if side > 0 else '-y'): 'Fish'})


chunks = stations(S_OUT, S_END, CHUNK)
joints = [S_OUT + RAIL_LEN * k for k in range(1, int((S_END - S_OUT) / RAIL_LEN) + 1) if S_OUT + RAIL_LEN * k < S_END - 2]
for i, (a, b) in enumerate(zip(chunks, chunks[1:])):
    with M.piece(f'Slab{i}', 'CastConcrete') as s:
        for pa, pb in zip(stations(a, b, PANEL), stations(a, b, PANEL)[1:]):
            s.rings(sweep_rings(stations(pa + .01, pb - .01, 4.0), SLAB))
    with M.piece(f'Ballast{i}', 'Ballast') as s:
        for tv in (-HALF, HALF):
            s.rings(sweep_rings(stations(a, b, 6.0), BALLAST, tv))
    with M.piece(f'Track{i}', 'Railway', smooth=40) as s:
        T = rk.Tag(s, 'Railway')
        ss = seg_stations(a, b)
        with T('Concrete'):
            for tv in (-HALF, HALF):
                T.strip(sweep_rings(ss, BAND, tv), BAND_CELLS, u_runs=u_runs(ss))
            for v0, v1 in TROUGHS:
                T.strip(sweep_rings(ss, box_profile(v0, v1, .05, .21)), TROUGH_CELLS, u_runs=u_runs(ss))
            for v0, v1, z in DRAINS:
                T.strip(sweep_rings(ss, box_profile(v0, v1, z - .02, z + .004)),
                        [('Dark', 0, 1), ('Dark', 0, 1), ('Drain', 0, 1), ('Dark', 0, 1)], u_runs=u_runs(ss))
            for v0, v1 in LINES:
                T.strip(sweep_rings(ss, box_profile(v0, v1, .1, .122)),
                        [('Dark', 0, 1), ('Paint', 0, 1), ('Paint', 0, 1), ('Paint', 0, 1)], u_runs=u_runs(ss))
        cuts = [j for j in joints if a < j < b]
        for tv in (-HALF, HALF):
            for rv in (tv - RC, tv + RC):
                ends = [a] + cuts + [b]
                for k, (ra, rb) in enumerate(zip(ends, ends[1:])):
                    rail(T, ra + (GAP / 2 if k else 0), rb - (GAP / 2 if k < len(ends) - 2 else 0), rv)
                for j in cuts:
                    fishplates(T, j, rv)
    # The slab, ballast and rails all support wheels. Each straight span fits the curved steel.
    beds = stations(a, b, 16.0)
    for sa, sb in zip(beds, beds[1:]):
        M.collider_hull([offset(t, d, z) for t in (sa, sb) for d in (-3.6, 3.6) for z in (-.45, .12)])
        for d0, d1, z0, z1 in SLAB_SHOULDER:
            for side in (-1, 1):
                M.collider_hull([offset(t, side * d, z) for t in (sa, sb) for d, top in ((d0, z0), (d1, z1))
                                 for z in (-.45, top)])
        for tv in (-HALF, HALF):
            M.collider_hull([offset(t, tv + d, z) for t in (sa, sb) for d, z in BALLAST])
    ss = seg_stations(a, b)
    for sa, sb in zip(ss, ss[1:]):
        for tv in (-HALF, HALF):
            for rv in (tv - RC, tv + RC):
                M.collider_hull([offset(t, rv + d, TOP + z) for t in (sa, sb) for d, z in CONTACT_HEAD])
                M.collider_hull([offset(t, rv + d, z) for t in (sa, sb) for d in (-.009, .009)
                                 for z in (FOOT + .021, TOP - .042)])

# Sleepers (a prop drawn within 45 m; the bed strip shows them painted beyond). Local x along the track, y across.
with M.prop('Sleeper', 'Railway') as s:
    T = rk.Tag(s, 'Railway')
    seat = FOOT - SLEEPER_Z
    with T('Concrete'):
        for sg in (-1, 1):
            s.hull([(x * w, sg * y, z) for x in (-1, 1) for y in (.42, 1.3) for z, w in ((0.0, .15), (seat, .11))])
        s.hull([(x * w, y, z) for x in (-1, 1) for y in (-.5, .5) for z, w in ((0.0, .14), (.17, .1))])
    with T('Rust'):
        for sg in (-1, 1):
            for side in (-1, 1):
                y = sg * RC + side * .1
                # One tapered clamp: a cast shoulder embedded in the sleeper and a wider, thinner
                # toe bearing on the rail foot. Both ends still use the small Rust swatch.
                s.rings([[(x * w, y + side * offset, seat + z) for x, z in ((-1, lo), (1, lo), (1, hi), (-1, hi))]
                         for offset, w, lo, hi in ((.025, .045, -.01, .045), (-.075, .06, .008, .026))])
sleepers = []
for tv in (-HALF, HALF):
    t = S_OUT + .3
    while t < S_END - .4:
        x, y, z = offset(t, tv, SLEEPER_Z)
        M.place('Sleeper', (x, y, z), yaw=heading_deg(t), collider=False)
        t += SLEEPER_STEP

# Inside the VAB: rails flush with the floor (head only, 3 mm proud) in a steel flangeway strip.
HEAD = [(-.036, -.06), (.036, -.06), (.036, -.031), (.029, -.0025), (0.0, 0.0), (-.029, -.0025), (-.036, -.031)]
HEAD_CELLS = [('Dark', 0, 1)] + [('Rail', cum[k] / PER, cum[k + 1] / PER) for k in range(7, 13)]
for k, (a, b) in enumerate(zip(stations(RAIL.start, S_OUT, 31.0), stations(RAIL.start, S_OUT, 31.0)[1:])):
    with M.piece(f'VabRails{k}', 'Railway', interior=True, smooth=40) as s:
        T = rk.Tag(s, 'Railway')
        ss = seg_stations(a, b)
        for tv in (-HALF, HALF):
            for rv in (tv - RC, tv + RC):
                rail(T, a, b, rv, HEAD, HEAD_CELLS, z0=TOP + .003)
                with T('Grey'):
                    T.strip(sweep_rings(ss, box_profile(-.15, .15, TOP - .05, TOP + .0015), rv),
                            [('Dark', 0, 1), ('Dark', 0, 1), ('Flange', 0, 1), ('Dark', 0, 1)], u_runs=u_runs(ss))



# -- track equipment ---------------------------------------------------------------------------------------------------------------------
def buffer_stop(T, B):
    """A rail-built buffer stop at frame B (origin on the track centre at rail top, +u toward the train)."""
    s = T.s
    with T('Black', inst='BufferStop'):
        for sg in (-1, 1):
            T.lbox(B, (-.7, sg * RC - .1, 0), (.4, sg * RC + .1, .12), 'Rust')                     # shoes clamped to the rails
            T.lbox(B, (-.1, sg * .9 - .1, 0), (.1, sg * .9 + .1, 1.3), 'Yellow')                   # front posts
            s.beam(B.site(-.12, sg * .9, 1.2), B.site(-2.7, sg * RC, .1), .16, .16, up=(0, 0, 1))  # raked struts
        T.lbox(B, (-.16, -1.4, .75), (.16, 1.4, 1.35), 'Hazard')                                    # headstock
        for y in (-.875, .875):
            with T('Black'):
                s.cylinder(B.site(.16, y, 1.05), B.site(.55, y, 1.05), .17, 12)
            with T('Machined'):
                s.cylinder(B.site(.55, y, 1.05), B.site(.74, y, 1.05), .1, 10)
            with T('Black'):
                s.cylinder(B.site(.74, y, 1.05), B.site(.8, y, 1.05), .3, 14)
        with T('SignalRed'):
            s.cylinder(B.site(0, 0, 1.35), B.site(0, 0, 1.47), .09, 10)


def wall_buffers(T, B):
    """Hydraulic buffers on a steel block against the pad's bay end wall (frame B 0.45 m off the wall, +u away from
    it): their heads meet the strikers at the ends of the platform's bogie groups."""
    s = T.s
    with T('Grey', inst='WallBuffer'):
        T.lbox(B, (-.45, -1.4, .35), (.06, 1.4, 1.6), 'Galv')                                     # block against the wall
        T.lbox(B, (-.45, -1.2, -.2), (.06, 1.2, .35), 'Concrete')
        for y in (-.875, .875):
            for dz in (-.4, .4):
                with T('Machined'):
                    s.cylinder(B.site(.06, y + .25, 1.05 + dz), B.site(.1, y + .25, 1.05 + dz), .035, 6)
            with T('Yellow'):
                s.cylinder(B.site(.06, y, 1.05), B.site(.26, y, 1.05), .16, 12)
            with T('Machined'):
                s.cylinder(B.site(.26, y, 1.05), B.site(.33, y, 1.05), .09, 10)
            with T('Black'):
                s.cylinder(B.site(.33, y, 1.05), B.site(.37, y, 1.05), .28, 14)


def signal(T, S):
    """A three-aspect colour light signal at frame S (on the ground beside the track, lamps facing +u)."""
    s = T.s
    with T('Galv', inst='Signal'):
        with T('Concrete'):
            T.lbox(S, (-.45, -.45, -.4), (.45, .45, .05))
        s.cylinder(S.site(0, 0, .05), S.site(0, 0, 4.7), .085, 10)
        T.lbox(S, (-.12, -.16, .05), (.12, .16, .09), 'Galv')
        with T('Black'):
            T.lbox(S, (.08, -.3, 3.55), (.18, .3, 4.95))                                           # backplate
            T.lbox(S, (.18, -.18, 3.6), (.42, .18, 4.9))                                          # head
        for k, (zz, sf) in enumerate(((4.65, 'SignalRed'), (4.25, 'SignalAmber'), (3.85, 'SignalGreen'))):
            with T('Black'):
                s.cylinder(S.site(.42, 0, zz + .05), S.site(.62, 0, zz + .1), .15, 12)            # hood
            with T(sf):
                s.cylinder(S.site(.42, 0, zz), S.site(.45, 0, zz), .12, 12)
        with T('Galv'):                                                                             # ladder and cage ring
            for y in (-.2, .2):
                T.lbox(S, (-.32, y - .02, .1), (-.28, y + .02, 3.5))
            for k in range(11):
                T.lbox(S, (-.32, -.2, .35 + k * .3), (-.29, .2, .38 + k * .3))
            T.lbox(S, (-.5, -.5, 3.5), (.5, .5, 3.55))
        with T('Grey'):
            T.lbox(S, (-.2, .1, 1.0), (.0, .4, 1.6))                                              # cable box


with M.piece('BuffersWest', 'Railway', interior=True) as s:
    T = rk.Tag(s, 'Railway')
    sb = RAIL.start + .6
    for tv in (-HALF, HALF):
        buffer_stop(T, rk.Local(offset(sb, tv, TOP), heading_deg(sb)))
with M.piece('BuffersEast', 'Railway') as s:
    T = rk.Tag(s, 'Railway')
    xe = L['pad']['bay']['east']
    for tv in (-HALF, HALF):
        wall_buffers(T, rk.Local((xe - .45, tv, TOP), 180.0))
for name, st, v, turn in (('SignalVab', S_OUT + 10.0, HALF + 5.0, 180.0), ('SignalPad', RAIL.length - 80.0, -HALF - 5.0, 0.0)):
    with M.piece(name, 'Railway') as s:
        T = rk.Tag(s, 'Railway')
        signal(T, rk.Local(offset(st, v, .05), heading_deg(st) + turn))
        M.collider_box(offset(st, v, 2.4), (.5, .5, 5.0), yaw=heading_deg(st))

# Trackside relay boxes and floodlight poles (props).
with M.prop('TrackBox', 'Railway') as s:
    T = rk.Tag(s, 'Railway')
    O = rk.Local((0, 0, 0), 0.0)
    with T('Concrete'):
        T.lbox(O, (-.35, -.5, 0), (.35, .5, .15))
    with T('Galv', inst='TrackBoxBody'):
        T.lbox(O, (-.28, -.45, .15), (.28, .45, 1.35))
        s.hull([O.site(u, v, z) for u, z in ((-.33, 1.35), (.36, 1.35), (.36, 1.4), (-.33, 1.47)) for v in (-.5, .5)])  # roof
        for v0 in (-.42, .02):
            T.lbox(O, (.28, v0, .22), (.295, v0 + .4, 1.28))                                     # doors
            with T('Black'):
                T.lbox(O, (.295, v0 + .33 if v0 > 0 else v0 + .03, .7), (.32, v0 + .37 if v0 > 0 else v0 + .07, .85))
        with T('Black'):
            T.lbox(O, (-.3, -.35, 1.1), (-.28, .35, 1.25))                                         # vent
            s.cylinder(O.site(-.2, 0, .15), O.site(-.2, 0, -.05), .05, 8)                          # conduit
with M.prop('RailFloodlight', 'Railway') as s:
    T = rk.Tag(s, 'Railway')
    O = rk.Local((0, 0, 0), 0.0)
    with T('Concrete'):
        s.cylinder(O.site(0, 0, -.1), O.site(0, 0, .25), .4, 10)
    with T('Galv'):
        T.lbox(O, (-.25, -.25, .25), (.25, .25, .3))
        s.cylinder(O.site(0, 0, .3), O.site(0, 0, 11.0), .14, 10, r1=.08)
        T.lbox(O, (.12, -.06, 1.0), (.15, .06, 1.4))                                               # hatch
        s.beam(O.site(0, 0, 10.6), O.site(1.0, 0, 10.75), .08, .08, up=(0, 0, 1))
        s.beam(O.site(1.0, -.4, 10.75), O.site(1.0, .4, 10.75), .08, .08, up=(0, 0, 1))
    for v in (-.3, .3):
        with T('Grey'):
            s.hull([O.site(u, v + dv, z) for u in (.85, 1.2) for dv in (-.18, .18) for z in (10.45, 10.7)])
        with T('Lamp'):
            s.hull([O.site(u, v + dv, 10.43) for u in (.88, 1.17) for dv in (-.15, .15)] +
                   [O.site(u, v + dv, 10.45) for u in (.88, 1.17) for dv in (-.15, .15)])
for k, t in enumerate(range(int(S_OUT + 20), int(RAIL.length - 60), 40)):
    sg = 1 if k % 2 == 0 else -1
    x, y, z = offset(t, sg * 10.85, .15)
    M.place('TrackBox', (x, y, z), yaw=heading_deg(t) - sg * 90)
for k, t in enumerate(range(int(S_OUT + 40), int(RAIL.length - 40), 60)):
    sg = -1 if k % 2 == 0 else 1
    x, y, z = offset(t, sg * 12.9, lay.TERRAIN)
    M.place('RailFloodlight', (x, y, z), yaw=heading_deg(t) - sg * 90)
    M.light('spot', offset(t, sg * 11.9, 10.4), dir=(*rk.Local((0, 0, 0), heading_deg(t)).vec(0, -sg * .6), -1), range=40,
            outer=75, inner=45, intensity=2500, when='night')


# -- the launch platform ------------------------------------------------------------------------------------------------------------------
px, py, ph = RAIL.platform(0.0)
pivot = (px, py, TOP)
yaw = math.degrees(ph)
F = rk.Local((px, py, 0.0), yaw)                     # u along the rail, v left, z site
HL, HW, HOLE = P['length'] / 2, P['width'] / 2, P['flameHole'] / 2
D, U = lay.DECK, P['undersideZ']
DT = D - .025                                        # top of the steelwork under the deck plates
RIM = HOLE + .4
EDGE = .25                                           # the hazard band round the deck
rng = M.rng
rng.seed(48837)    # Keep the original deck plate variants and UV windows from before the stable kit seed.
WEBS = ('Web0', 'Web1')


def web(k):
    return WEBS[k % 2]


def wheel(T, c, axis, r=.46):
    """A railway wheel (rim, flange inside, web, hub) about the axle direction `axis` (pointing away from the track)."""
    k = r / .46
    loop = [(.09, -.08), (.38 * k, -.035), (.40 * k, -.065), (.49 * k, -.065), (.49 * k, -.045), (r + .005, -.03),
            (r - .005, .075), (.40 * k, .075), (.09, .08)]
    T.s.revolve(loop, c, axis, n=10)


def truck(T, Tr):
    """A two-axle freight truck at frame Tr (origin on the track centre at rail top level 0; z site)."""
    s = T.s
    zA = TOP + .46
    for au in (-.865, .865):
        with T('Machined'):
            for sg in (-1, 1):
                wheel(T, Tr.site(au, sg * RC, zA), Tr.v3(0, sg))
        with T('Oily'):
            s.cylinder(Tr.site(au, -.9, zA), Tr.site(au, .9, zA), .085, 8)
    with T('DarkSteel'):
        for sg in (-1, 1):
            v0, v1 = sorted((sg * .95, sg * 1.13))
            T.lbox(Tr, (-1.32, v0, TOP + .82), (1.32, v1, TOP + 1.0))                              # top chord
            T.lbox(Tr, (-.52, v0, TOP + .27), (.52, v1, TOP + .38))                                # tension member
            for cu in (-.45, .45):
                T.lbox(Tr, (cu - .07, v0, TOP + .38), (cu + .07, v1, TOP + .82))                   # columns
            for au in (-.865, .865):
                e = 1 if au > 0 else -1
                s.hull([Tr.site(u, v, z) for v in (v0, v1) for u, z in ((au - e * .1, TOP + .62), (au - e * .1, TOP + .72),
                                                                         (e * .45, TOP + .27), (e * .45, TOP + .38))])
                with T('Oily'):
                    T.lbox(Tr, (au - .17, sg * .86 - .1, TOP + .3), (au + .17, sg * .86 + .12, TOP + .62))   # journal box
                    s.cylinder(Tr.site(au, sg * 1.0, zA), Tr.site(au, sg * 1.06, zA), .1, 8)
            with T('Machined'):
                for k in (-1, 0, 1):
                    s.cylinder(Tr.site(k * .15, sg * 1.04, TOP + .38), Tr.site(k * .15, sg * 1.04, TOP + .62), .062, 8)  # springs
        T.lbox(Tr, (-.22, -1.0, TOP + .62), (.22, 1.0, TOP + .86))                                 # truck bolster
        for au in (-.865, .865):
            e = 1 if au > 0 else -1
            T.lbox(Tr, (au - e * .44, -.88, TOP + .42), (au - e * .36, .88, TOP + .52))           # brake beam
            for sg in (-1, 1):
                T.lbox(Tr, (au - e * .49, sg * RC - .06, TOP + .32), (au - e * .44, sg * RC + .06, TOP + .62))  # shoe
        s.cylinder(Tr.site(-.1, .45, TOP + .98), Tr.site(.28, .45, TOP + .98), .11, 10)           # brake cylinder
    with T('Rubber'):
        s.tube_path([Tr.site(.3, .45, TOP + .98), Tr.site(.5, .4, TOP + 1.05), Tr.site(.62, .3, TOP + 1.2),
                     Tr.site(.7, .25, TOP + 1.4)], .022, n=6)


def bogie_group(T, G):
    """A span bolster over two trucks, carried under a jack leg; strikers at both ends meet the buffer stops."""
    s = T.s
    for tu in (-1.9, 1.9):
        with T.group('Truck'):
            truck(T, G.sub(tu, 0))
    with T('Rubber'):                                       # power, control and brake lines looping down from the girder
        for du, dv, r in ((1.25, .95, .035), (1.45, .85, .028), (1.65, .95, .03)):
            s.tube_path([G.site(du + .1, dv, U - .01), G.site(du + .25, dv + .12, U - .7), G.site(du + .2, dv + .1, TOP + 3.0),
                         G.site(du, dv - .05, TOP + 2.35), G.site(du - .25, dv - .3, TOP + 1.9)], r, n=6)
    with T('Galv'):
        T.lbox(G, (1.05, .8, U - .12), (1.85, 1.1, U - .01))                              # cable clamp under the girder
    with T('DarkSteel', inst='Bolster'):
        T.lbox(G, (-3.1, -.55, TOP + 1.15), (3.1, .55, TOP + 1.85))
        s.hull([G.site(u, v, z) for u, z0 in ((-3.45, TOP + 1.5), (-3.1, TOP + 1.15)) for v in (-.55, .55) for z in (z0, TOP + 1.85)])
        s.hull([G.site(u, v, z) for u, z0 in ((3.45, TOP + 1.5), (3.1, TOP + 1.15)) for v in (-.55, .55) for z in (z0, TOP + 1.85)])
        for e in (-1, 1):
            T.lbox(G, (e * 3.4 - .03, -1.0, TOP + .3), (e * 3.4 + .04, 1.0, TOP + 1.5), 'PaintDark')  # striker
            T.lbox(G, (e * 3.25, -.25, TOP + .3), (e * 3.4, .25, TOP + 1.5), 'PaintDark')
            with T('Oily'):
                for sg in (-1, 1):
                    T.lbox(G, (e * 1.9 - .2, sg * .75 - .12, TOP + .86), (e * 1.9 + .2, sg * .75 + .12, TOP + 1.15))  # side bearings
                s.cylinder(G.site(e * 1.9, 0, TOP + .86), G.site(e * 1.9, 0, TOP + 1.15), .3, 12)                   # centre plates
        with T('Machined'):
            s.cylinder(G.site(0, 0, TOP + 1.85), G.site(0, 0, TOP + 1.95), .55, 14)
        with T('Yellow'):
            for sg in (-1, 1):                                                                    # lifting lugs
                T.lbox(G, (-.15, sg * .55, TOP + 1.55), (.15, sg * .62, TOP + 1.8))
    with T('Paint', inst='Leg'):
        z0 = TOP + 1.95
        T.lbox(G, (-.8, -.8, z0), (.8, .8, z0 + .06), 'Machined')
        T.lbox(G, (-.6, -.6, z0 + .06), (.6, .6, U - .05))
        for e in (-1, 1):
            s.hull([G.site(u, v, z) for v in (-.6, .6) for u, z in ((e * .6, z0 + 1.6), (e * .6, U - .05), (e * 1.2, U - .05))])
            s.hull([G.site(u, v, z) for u in (-.6, .6) for v, z in ((e * .6, z0 + 1.6), (e * .6, U - .05), (e * 1.2, U - .05))])
        with T('Machined'):
            s.cylinder(G.site(0, 0, z0 - .12), G.site(0, 0, z0 + .06), .18, 10)                  # locating pin
        with T('Cabinet'):
            T.lbox(G, (-.3, .6, z0 + 1.2), (.3, .82, z0 + 1.8))                                   # junction box
            T.lbox(G, (-.25, .82, z0 + 1.25), (.25, .84, z0 + 1.75))
        with T('Rubber'):
            s.tube_path([G.site(0, .72, z0 + 1.2), G.site(0, .75, z0 + .7), G.site(.4, .6, z0 + .3), G.site(.9, .5, z0 + .05)], .03, n=6)


def lcollider(Fr, lo, hi, moves=None):
    """A box collider from (u, v, z) corners in a frame."""
    c = Fr.site((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2)
    M.collider_box(c, (hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]), yaw=math.degrees(Fr.a), moves=moves)


def deck_plate(T, u0, u1, v0, v1, cell, rot, frac=None):
    g = .004
    T.lbox(F, (u0 + g, v0 + g, DT), (u1 - g, v1 - g, D), 'Paint',
           cells={'+z': cell, '-z': 'Under', '+x': 'Gap', '-x': 'Gap', '+y': 'Gap', '-y': 'Gap'}, rot={'+z': rot},
           frac={'+z': frac} if frac else None)


def breaks(a, b, n):
    return [a + (b - a) * i / n for i in range(n + 1)]


with M.piece('Platform', 'Platform', moves='platform', pivot=pivot, yaw=yaw, zone='railway', smooth=40) as s:
    T = rk.Tag(s, 'Platform')
    # Deck: plates with tread, a heavy rim round the hole, a hazard band round the edge.
    us = breaks(-HL + EDGE, -RIM, 3) + breaks(-RIM, RIM, 4)[1:] + breaks(RIM, HL - EDGE, 3)[1:]
    vs = breaks(-HW + EDGE, -RIM, 2) + breaks(-RIM, RIM, 4)[1:] + breaks(RIM, HW - EDGE, 2)[1:]
    for u0, u1 in zip(us, us[1:]):
        for v0, v1 in zip(vs, vs[1:]):
            if max(abs(u0), abs(u1)) <= RIM + 1e-6 and max(abs(v0), abs(v1)) <= RIM + 1e-6:
                continue
            near = min(abs(u0), abs(u1)) < RIM + .1 and min(abs(v0), abs(v1)) < RIM + 3 or \
                min(abs(v0), abs(v1)) < RIM + .1 and min(abs(u0), abs(u1)) < RIM + 3
            if near:                       # sooted plates, turned so the picture's sooty bottom edge faces the hole
                mu, mv = (u0 + u1) / 2, (v0 + v1) / 2
                rot = (90 if mu > 0 else 270) if abs(mu) > abs(mv) else (0 if mv > 0 else 180)
                a = rng.uniform(0, .3)
                deck_plate(T, u0, u1, v0, v1, 'Deck2', rot, (a, 0, a + .7, 1))
            else:                          # a random window of a random variant, turned at random: no visible repeat
                a, b = rng.uniform(0, .32), rng.uniform(0, .32)
                deck_plate(T, u0, u1, v0, v1, rng.choice(('Deck0', 'Deck1', 'Deck3')), rng.choice((0, 90, 180, 270)),
                           (a, b, a + .68, b + .68))
    for sg in (-1, 1):                                     # the hazard band, in lengths of about 2.4 m
        for a, b in zip(breaks(-HL, HL, 10), breaks(-HL, HL, 10)[1:]):
            v0, v1 = sorted((sg * (HW - EDGE), sg * HW))
            T.lbox(F, (a + .003, v0, DT), (b - .003, v1, D), 'Paint', cells={'+z': 'Hazard', '+y': 'Gap', '-y': 'Gap', '+x': 'Gap', '-x': 'Gap', '-z': 'Gap'})
        for a, b in zip(breaks(-HW + EDGE, HW - EDGE, 9), breaks(-HW + EDGE, HW - EDGE, 9)[1:]):
            u0, u1 = sorted((sg * (HL - EDGE), sg * HL))
            T.lbox(F, (u0, a + .003, DT), (u1, b - .003, D), 'Paint', cells={'+z': 'Hazard', '+y': 'Gap', '-y': 'Gap', '+x': 'Gap', '-x': 'Gap', '-z': 'Gap'}, rot={'+z': 90})
        for a, b in zip(breaks(-RIM, RIM, 4), breaks(-RIM, RIM, 4)[1:]):
            v0, v1 = sorted((sg * HOLE, sg * RIM))
            T.lbox(F, (a, v0, D - .09), (b, v1, D), 'Scorch', cells={'+z': 'Rim', '+x': 'Gap', '-x': 'Gap', '-z': 'Gap'})
            u0, u1 = sorted((sg * HOLE, sg * RIM))
            T.lbox(F, (u0, a, D - .09), (u1, b, D), 'Scorch', cells={'+z': 'Rim', '+y': 'Gap', '-y': 'Gap', '-z': 'Gap'}, rot={'+z': 90})

    # Main box girders over the tracks, from the hole's side out past the rails.
    for sg in (-1, 1):
        v0, v1 = sorted((sg * HOLE, sg * 8.4))
        outer, inner = ('+y', '-y') if sg > 0 else ('-y', '+y')
        segs = breaks(-HL, HL, 10)
        for k, (a, b) in enumerate(zip(segs, segs[1:])):
            mid = (a + b) / 2
            cells = {outer: web(k), inner: 'Under' if abs(mid) < RIM else web(k + 1), '-z': 'Under', '+z': 'Gap',
                     '+x': web(k) if b > HL - .01 else 'Gap', '-x': web(k) if a < -HL + .01 else 'Gap'}
            T.lbox(F, (a, v0, U + .05), (b, v1, DT), 'Paint', cells=cells)
            T.lbox(F, (a, v0 - .1, U), (b, v1 + .1, U + .05), 'PaintDark', cells={'-z': 'Under', '+z': 'Gap', outer: 'Edge', inner: 'Edge'})
        with T('Paint'):
            for u in segs[1:-1]:
                with T('Paint', inst='Stiffener'):
                    so = sg * 8.4
                    T.lbox(F, (u - .015, min(so, so + sg * .16), U + .05), (u + .015, max(so, so + sg * .16), DT))
        # cable tray and its cables along the outer web
        with T('Galv'):
            ta, tb = sorted((sg * 8.42, sg * 8.82))
            T.lbox(F, (-HL + .3, ta, 6.85), (HL - .3, tb, 6.9))
            for e in (ta, tb):
                T.lbox(F, (-HL + .3, e - .015, 6.85), (HL - .3, e + .015, 6.98))
        with T('Rubber'):
            for dv in (.12, .22, .3):
                s.cylinder(F.site(-HL + .3, sg * (8.42 + dv), 6.93), F.site(HL - .3, sg * (8.42 + dv), 6.93), .04, 6)
    # Cross beams round the hole, end beams, stringers.
    for su in (-1, 1):
        u0, u1 = sorted((su * HOLE, su * 6.2))
        hole_face, other = ('-x', '+x') if su > 0 else ('+x', '-x')
        for k, (a, b) in enumerate(zip(breaks(-HOLE, HOLE, 4), breaks(-HOLE, HOLE, 4)[1:])):
            T.lbox(F, (u0, a, U + .05), (u1, b, DT), 'Scorch' if False else 'Paint',
                   cells={hole_face: 'Under', other: web(k), '-z': 'Under', '+z': 'Gap', '+y': 'Gap', '-y': 'Gap'})
        u0, u1 = sorted((su * 10.8, su * HL))
        out_face, in_face = ('+x', '-x') if su > 0 else ('-x', '+x')
        for k, (a, b) in enumerate(zip(breaks(-HOLE, HOLE, 4), breaks(-HOLE, HOLE, 4)[1:])):
            T.lbox(F, (u0, a, U + .05), (u1, b, DT), 'Paint',
                   cells={out_face: 'WebText' if k in (1, 2) else web(k), in_face: web(k + 1), '-z': 'Under', '+z': 'Gap',
                          '+y': 'Gap', '-y': 'Gap'}, frac={out_face: (.5 * (k - 1), 0, .5 * k, 1)} if k in (1, 2) else None)
        for v in (-2.5, 0.0, 2.5):
            a, b = sorted((su * 6.2, su * 10.8))
            with T('Paint', inst='Stringer'):
                T.lbox(F, (a, v - .15, 6.95), (b, v + .15, DT))
                T.lbox(F, (a, v - .2, 6.9), (b, v + .2, 6.95))
        for v in (-3.4, 3.4):                                                                       # seats on the pad's pedestals
            with T('Machined', inst='Seat'):
                a, b = sorted((su * 9.8, su * 11.0))
                T.lbox(F, (a, v - .6, U - .04), (b, v + .6, U + .05))
    # Cantilevered sides: edge girders, brackets, corner plates.
    for sg in (-1, 1):
        v0, v1 = sorted((sg * 10.6, sg * HW))
        outer, inner = ('+y', '-y') if sg > 0 else ('-y', '+y')
        segs = breaks(-HL, HL, 15)
        for k, (a, b) in enumerate(zip(segs, segs[1:])):
            oc = 'WebText' if k in (6, 7, 8) else web(k)
            fr = {outer: ((k - 6) / 3, 0, (k - 5) / 3, 1)} if k in (6, 7, 8) else None
            if sg < 0 and k in (6, 7, 8):
                fr = {outer: ((k - 6) / 3, 0, (k - 5) / 3, 1)}
            T.lbox(F, (a, v0, 6.6), (b, v1, DT), 'Paint', frac=fr,
                   cells={outer: oc, inner: web(k + 1), '-z': 'Under', '+z': 'Gap',
                          '+x': web(k) if b > HL - .01 else 'Gap', '-x': web(k) if a < -HL + .01 else 'Gap'})
        for u in (-11.2, -8.4, -5.6, -2.8, 0.0, 2.8, 5.6, 8.4, 11.2):
            with T('Paint', inst='Rib'):
                s.hull([F.site(uu, v, z) for uu in (u - .1, u + .1) for v, z in ((sg * 8.4, U + .05), (sg * 8.4, DT),
                                                                                  (sg * 10.6, 6.6), (sg * 10.6, DT))])
        for su in (-1, 1):
            a, b = sorted((su * 11.8, su * HL))
            va, vb = sorted((sg * 8.4, sg * 10.6))
            T.lbox(F, (a, va, 6.6), (b, vb, DT), 'Paint', cells={('+x' if su > 0 else '-x'): web(0), '-z': 'Under'})
        # deluge water main under the cantilever, with flanges
        with T('Red'):
            s.cylinder(F.site(-HL + .2, sg * 9.2, 7.45), F.site(HL - .2, sg * 9.2, 7.45), .1, 10)
            for u in (-8.0, -2.0, 4.0, 10.0):
                s.cylinder(F.site(u - .03, sg * 9.2, 7.45), F.site(u + .03, sg * 9.2, 7.45), .17, 10)
        # locating pins into the pad's sockets, on brackets under the edge girder
        for bx in P['bogieX']:
            with T('PaintDark', inst='PinBracket'):
                va, vb = sorted((sg * 10.62, sg * 10.98))
                T.lbox(F, (bx - .22, va, 4.15), (bx + .22, vb, 6.6))
                s.hull([F.site(u, v, z) for u in (bx - .22, bx + .22) for v, z in ((sg * 10.62, 6.6), (sg * 10.62, 5.4), (sg * 9.9, 6.6))])
                with T('Machined'):
                    s.cylinder(F.site(bx, sg * 10.98, 4.4), F.site(bx, sg * 11.24, 4.4), .11, 10)
    # Grate over the flame hole: heavy bars on four cross beams, all burnt.
    for u in (-3.75, -1.25, 1.25, 3.75):
        with T('Scorch', inst='GrateBeam'):
            T.lbox(F, (u - .16, -HOLE, D - .32), (u + .16, HOLE, D - .28))
            T.lbox(F, (u - .025, -HOLE, D - .95), (u + .025, HOLE, D - .32))
            T.lbox(F, (u - .16, -HOLE, D - .99), (u + .16, HOLE, D - .95))
    for k in range(40):
        v = -HOLE + .125 + .25 * k
        with T('Scorch', inst='GrateBar'):
            T.lbox(F, (-HOLE, v - .035, D - .28), (HOLE, v + .035, D))
    for u in breaks(-HOLE, HOLE, 8)[1:-1]:
        with T('Scorch', inst='GrateTie'):
            T.lbox(F, (u - .02, -HOLE, D - .2), (u + .02, HOLE, D - .14))
    # Hold-down posts at the hole's corners, their clamps folded down below kitten step height.
    for su in (-1, 1):
        for sg in (-1, 1):
            Hf = F.sub(su * 5.75, sg * 5.75, 0, math.degrees(math.atan2(-sg, -su)))
            with T('DarkSteel', inst='HoldDown'):
                T.lbox(Hf, (-.45, -.45, D), (.45, .45, D + .06))
                T.lbox(Hf, (-.22, -.22, D + .06), (.22, .22, D + .2), 'Yellow')
                s.hull([Hf.site(u, v, z) for v in (-.14, .14) for u, z in ((-.1, D + .2), (-.1, D + .28), (.55, D + .2), (.55, D + .23))])
                with T('Machined'):
                    s.cylinder(Hf.site(-.05, -.2, D + .2), Hf.site(-.05, .2, D + .2), .05, 8)
                    for bu, bv in ((-.35, -.35), (-.35, .35), (.35, -.35), (.35, .35)):
                        s.cylinder(Hf.site(bu, bv, D + .06), Hf.site(bu, bv, D + .1), .035, 6)
            M.collider_box(Hf.site(0, 0, D + .14), (.9, .9, .28), yaw=yaw, moves='platform')
    # Umbilical masts folded flat along both sides (hinged at the east end), with their hoses.
    for sg in (-1, 1):
        Mf = F.sub(0, sg * 9.85)
        with T('Yellow', inst='Mast'):
            for cv in (-.42, .42):
                for cz in (.06, .5):
                    T.lbox(Mf, (2.4, cv - .04, D + cz - .04), (10.9, cv + .04, D + cz + .04))
            n = 10
            for k in range(n + 1):
                u = 2.4 + (10.9 - 2.4) * k / n
                for cv in (-.42, .42):
                    T.lbox(Mf, (u - .03, cv - .03, D + .06), (u + .03, cv + .03, D + .5))
                if k < n:
                    u1 = 2.4 + (10.9 - 2.4) * (k + 1) / n
                    for cv in (-.42, .42):
                        a, b = (u, u1) if k % 2 == 0 else (u1, u)
                        s.beam(Mf.site(a, cv, D + .08), Mf.site(b, cv, D + .48), .05, .05, up=Mf.v3(0, 1))
                    s.beam(Mf.site(u, -.42, D + .5), Mf.site(u1, .42, D + .5), .05, .05, up=(0, 0, 1))
            with T('DarkSteel'):
                T.lbox(Mf, (10.9, -.55, D), (11.5, .55, D + .14))
                for cv in (-.5, .5):
                    T.lbox(Mf, (11.0, cv - .05, D + .14), (11.4, cv + .05, D + .62))
            with T('Machined'):
                s.cylinder(Mf.site(11.2, -.58, D + .45), Mf.site(11.2, .58, D + .45), .07, 10)
            with T('Rubber'):
                for dz, dv in ((.12, .6), (.12, .78), (.3, .69)):
                    s.tube_path([Mf.site(2.0, dv, D + dz), Mf.site(6.0, dv + .02, D + dz), Mf.site(10.6, dv, D + dz),
                                 Mf.site(11.6, dv - .2, D + dz + .1)], .07, n=6)
        M.collider_box(Mf.site(6.95, .1, D + .3), (9.4, 1.3, .6), yaw=yaw, moves='platform')
    # Hydraulic jacks at the four corners under the cantilevers.
    for su in (-1, 1):
        for sg in (-1, 1):
            J = F.sub(su * 11.2, sg * 9.6)
            with T('Paint', inst='Jack'):
                T.lbox(J, (-.35, -.35, 6.5), (.35, .35, 6.6))
                s.cylinder(J.site(0, 0, 6.5), J.site(0, 0, 4.8), .22, 12)
                with T('Machined'):
                    s.cylinder(J.site(0, 0, 4.8), J.site(0, 0, 4.25), .11, 10)
                with T('DarkSteel'):
                    T.lbox(J, (-.35, -.35, 4.1), (.35, .35, 4.25))
                with T('Rubber'):
                    s.tube_path([J.site(.2, .1, 6.3), J.site(.5, .2, 6.0), J.site(.6, .2, 6.6)], .025, n=6)
    # Electrical cabinets hung under the cantilevers.
    for su in (-1, 1):
        for sg in (-1, 1):
            C = F.sub(su * 4.2, sg * 9.5, 0, 0 if sg > 0 else 180)
            with T('Cabinet', inst='Cabinet'):
                T.lbox(C, (-.65, -.32, 6.25), (.65, .32, 7.85))
                for a in (-.6, .02):
                    T.lbox(C, (a, .32, 6.32), (a + .58, .335, 7.78))
                    with T('DarkSteel'):
                        T.lbox(C, (a + .48 if a > 0 else a + .04, .335, 6.95), (a + .54 if a > 0 else a + .1, .36, 7.15))
                with T('DarkSteel'):
                    for k in range(5):
                        T.lbox(C, (-.5, .335, 6.4 + k * .06), (-.15, .345, 6.43 + k * .06))
                    T.lbox(C, (-.55, -.32, 7.85), (-.45, .3, DT))
                    T.lbox(C, (.45, -.32, 7.85), (.55, .3, DT))
                with T('Red'):
                    T.lbox(C, (.35, .335, 7.55), (.45, .35, 7.65))
                with T('Lamp'):
                    T.lbox(C, (.2, .335, 7.57), (.28, .35, 7.63))
                with T('Galv'):
                    s.cylinder(C.site(0, -.1, 7.85), C.site(0, -.1, DT), .05, 8)
    # Couplers on the west end beam for the two locomotives, and their jumper cables.
    for sg in (-1, 1):
        Cp = F.sub(-HL, sg * HALF)
        with T('DarkSteel', inst='Coupler'):
            T.lbox(Cp, (-.35, -.3, 1.75), (.15, .3, U + .05))
            T.lbox(Cp, (-.6, -.28, TOP + .65), (.15, .28, TOP + 1.15))
            s.hull([Cp.site(u, v, z) for u in (-.6, -.78) for v in (-.15, .15) for z in (TOP + .76, TOP + 1.0)])
            with T('Yellow'):
                T.lbox(Cp, (-.37, -.31, 2.4), (-.35, .31, 4.8))
            with T('Rubber'):
                s.tube_path([Cp.site(-.36, .2, 3.5), Cp.site(-.6, .28, 2.6), Cp.site(-.8, .3, 2.0), Cp.site(-1.0, .32, 1.9)], .035, n=6)
    # Ladders from the walkway between the tracks up the west end, with grab rails past the deck.
    for sg in (-1, 1):
        Lf = F.sub(-HL - .3, sg * 2.2)
        with T('Galv', inst='Ladder'):
            for v in (-.25, .25):
                T.lbox(Lf, (-.03, v - .03, .15), (.03, v + .03, D + 1.05))
            for k in range(int((D - .3) / .3)):
                z = .45 + k * .3
                T.lbox(Lf, (-.02, -.25, z), (.02, .25, z + .035))
            for z in (2.0, 5.0, 7.6):
                T.lbox(Lf, (.0, -.32, z), (.3, -.26, z + .08))
                T.lbox(Lf, (.0, .26, z), (.3, .32, z + .08))
    # Hand rails across the open ends: removable stanchions in sockets. West, outside the deck with a gate for the
    # ladders; east, in sockets just inside the edge band (the sides meet the galleries and the pad's gap plates).
    for su, ux, spans in ((-1, -HL - .07, ((-HW + .2, -3.0), (3.0, HW - .2))), (1, HL - .12, ((-HW + .2, HW - .2),))):
        for a, b in spans:
            n = max(1, round((b - a) / 1.8))
            with T('Yellow'):
                for z in (D + .5, D + 1.0):
                    T.lbox(F, (ux - .025, a, z - .025), (ux + .025, b, z + .025))
            for k in range(n + 1):
                v = a + (b - a) * k / n
                with T('Yellow', inst='Stanchion'):
                    T.lbox(F, (ux - .025, v - .025, D - .25 if su < 0 else D), (ux + .025, v + .025, D + 1.03))
                    with T('DarkSteel'):
                        T.lbox(F, (ux - .045, v - .045, D - .3 if su < 0 else D), (ux + .045, v + .045, D + .08))
            c = F.site(ux, (a + b) / 2, D + .52)
            M.collider_box(c, (.1, b - a, 1.05), yaw=yaw, moves='platform')
    # Lamps: floods on the west corners over the deck, and two lamps under the girders over the tracks.
    for sg in (-1, 1):
        Fl = F.sub(-HL - .07, sg * (HW - .2), 0, -sg * 35)
        with T('DarkSteel', inst='Flood'):
            T.lbox(Fl, (-.04, -.04, D + 1.0), (.04, .04, D + 1.45))
            s.hull([Fl.site(u, v, z) for u in (-.05, .22) for v in (-.18, .18) for z in (D + 1.3, D + 1.55)])
            with T('Lamp'):
                T.lbox(Fl, (.22, -.15, D + 1.33), (.24, .15, D + 1.52))
        Dn = F.sub(0, sg * 7.0)
        with T('DarkSteel', inst='DownLamp'):
            s.cylinder(Dn.site(0, 0, U), Dn.site(0, 0, U - .25), .22, 12)
            with T('Lamp'):
                s.cylinder(Dn.site(0, 0, U - .25), Dn.site(0, 0, U - .27), .18, 12)
    # Under the deck: deep stiffened cross girders between the main girders, pipe and conduit bundles, junction boxes.
    for su in (-1, 1):
        C = F.sub(su * 8.6, 0)
        with T('PaintDark', inst='CrossGirder'):
            for a, b in zip(breaks(-HOLE, HOLE, 4), breaks(-HOLE, HOLE, 4)[1:]):
                T.lbox(C, (-.02, a, U - .4), (.02, b, 6.86), cells={'+x': 'Under', '-x': 'Under'})
            for z0, z1 in ((U - .44, U - .4), (6.86, 6.9)):
                T.lbox(C, (-.2, -HOLE, z0), (.2, HOLE, z1))
            for v in [-HOLE + .5 + k for k in range(10)]:
                for e in (-1, 1):
                    a, b = sorted((e * .02, e * .19))
                    T.lbox(C, (a, v - .008, U - .4), (b, v + .008, 6.86))
    for sg in (-1, 1):
        with T('Galv'):
            for k, (dv, r, sf) in enumerate(((10.0, .07, 'Galv'), (10.2, .05, 'Red'), (10.38, .045, 'Galv'))):
                with T(sf):
                    s.cylinder(F.site(-HL + .3, sg * dv, 7.2), F.site(HL - .3, sg * dv, 7.2), r, 8)
            for u in (-11.2, -8.4, -5.6, -2.8, 0.0, 2.8, 5.6, 8.4, 11.2):          # hangers at the ribs
                a, b = sorted((sg * 9.9, sg * 10.5))
                T.lbox(F, (u + .12, a, 7.1), (u + .17, b, 7.13))
                T.lbox(F, (u + .12, a, 7.13), (u + .17, a + .03, DT))
        with T('DarkSteel'):
            for k in range(4):                                                        # conduit bundle on the girder
                s.cylinder(F.site(-HL + .4, sg * (8.5 + .07 * k), 6.2 - .015 * k), F.site(HL - .4, sg * (8.5 + .07 * k), 6.2 - .015 * k), .03, 6)
            for u in [-HL + 1.2 + 2.4 * k for k in range(10)]:
                a, b = sorted((sg * 8.4, sg * 8.82))
                T.lbox(F, (u - .03, a, 6.08), (u + .03, b, 6.3))
        for u in (-9.5, -1.6, 6.4):
            with T('Cabinet', inst='JunctionBox'):
                Jb = F.sub(u, sg * 8.4, 0, 0 if sg > 0 else 180)
                T.lbox(Jb, (-.3, 0, 6.35), (.3, .24, 6.95))
                T.lbox(Jb, (-.26, .24, 6.4), (.26, .255, 6.9))
                with T('DarkSteel'):
                    s.cylinder(Jb.site(-.15, .12, 6.35), Jb.site(-.15, .12, 6.22), .025, 6)
                    s.cylinder(Jb.site(.15, .12, 6.35), Jb.site(.15, .12, 6.22), .025, 6)
                with T('Yellow'):
                    T.lbox(Jb, (-.1, .255, 6.75), (.1, .26, 6.85))
    # Bogie groups and their legs.
    T.instance('BogieGroup', [F.sub(bx, by) for bx in P['bogieX'] for by in (-HALF, HALF)], lambda G: bogie_group(T, G))

# Colliders that ride along: the deck (whole: the grate covers the hole), girders, legs and running gear.
lcollider(F, (-HL, -HW, D - .6), (HL, HW, D), moves='platform')
for sg in (-1, 1):
    v0, v1 = sorted((sg * HOLE, sg * 8.5))
    lcollider(F, (-HL, v0, U), (HL, v1, D - .6), moves='platform')
for bx in P['bogieX']:
    for by in (-HALF, HALF):
        lcollider(F, (bx - 3.45, by - 1.15, TOP + .05), (bx + 3.45, by + 1.15, TOP + 1.95), moves='platform')
        lcollider(F, (bx - .8, by - .8, TOP + 1.95), (bx + .8, by + .8, U), moves='platform')
M.interactable('platform', 'box', F.site(0, 0, D + 1.0), (P['length'], P['width'], 2.0), yaw)
for sg in (-1, 1):
    M.light('spot', F.site(-HL + .1, sg * (HW - .3), D + 1.45), dir=(*F.vec(1, -sg * .8), -.35), range=30, outer=60,
            inner=40, intensity=600, when='night')
    M.light('point', F.site(0, sg * HALF, U - .4), range=14, intensity=250, when='night')
for l in M.lights[-4:]:
    l['moves'] = 'platform'



# -- the two locomotives --------------------------------------------------------------------------------------------------------------------
LOCO_U = -HL - 7.1                                   # centre of each locomotive on its track, west of the platform
WALK, CAB0, CAB1 = 1.8, 2.3, 4.9                     # walkway top; cab from u 2.3 to 4.9 (the cab end toward the platform)
HOOD_W, CAB_W, BODY_W = .98, 1.5, 1.52
GLASS = []                                           # panes: (frame, lo, hi)


def wall(T, Lf, axis, at, t, a0, a1, z0, z1, holes, surf, inner=None):
    """A wall of thickness t across axis 'u' or 'v' at `at`, from a0 to a1 along the other, z0 to z1, with window holes
    (a, b) all from hz0 to hz1: holes = (hz0, hz1, [(a, b), ...]). The glass panes go to GLASS."""
    def bx(p0, p1, q0, q1):
        if axis == 'u':
            lo, hi = (at - t / 2, p0, q0), (at + t / 2, p1, q1)
        else:
            lo, hi = (p0, at - t / 2, q0), (p1, at + t / 2, q1)
        T.lbox(Lf, lo, hi, surf, surfs={k: inner for k in (('-x', '+x') if axis == 'u' else ('-y', '+y'))} if inner else None)
    if not holes:
        bx(a0, a1, z0, z1)
        return
    hz0, hz1, hs = holes
    bx(a0, a1, z0, hz0)
    bx(a0, a1, hz1, z1)
    edges = [a0] + [x for h in hs for x in h] + [a1]
    for p, q in zip(edges[0::2], edges[1::2]):
        if q - p > 1e-4:
            bx(p, q, hz0, hz1)
    for a, b in hs:
        if axis == 'u':
            GLASS.append((Lf, (at - .02, a, hz0), (at + .02, b, hz1)))
        else:
            GLASS.append((Lf, (a, at - .02, hz0), (b, at + .02, hz1)))


def handrail(T, Lf, pts, r=.025):
    with T('Yellow'):
        T.s.tube_path([Lf.site(*p) for p in pts], r, n=6)


def locomotive(T, Lf):
    s = T.s
    with T('Navy'):
        # running gear: two trucks with three... no, two axles each, as on the switchers
        for tu in (-3.3, 3.3):
            Tr = Lf.sub(tu, 0)
            for au in (-1.0, 1.0):
                with T('Machined'):
                    for sg in (-1, 1):
                        wheel(T, Tr.site(au, sg * RC, TOP + .5), Tr.v3(0, sg), r=.5)
                with T('Oily'):
                    s.cylinder(Tr.site(au, -.88, TOP + .5), Tr.site(au, .88, TOP + .5), .09, 8)
            with T('Black'):
                for sg in (-1, 1):
                    v0, v1 = sorted((sg * .92, sg * 1.12))
                    s.hull([Tr.site(u, v, z) for v in (v0, v1) for u, z in
                            ((-1.75, TOP + .55), (-1.75, TOP + .95), (1.75, TOP + .55), (1.75, TOP + .95),
                             (-1.3, TOP + .25), (1.3, TOP + .25))])
                    for au in (-1.0, 1.0):
                        with T('Oily'):
                            T.lbox(Tr, (au - .2, v0 - .03, TOP + .32), (au + .2, v1 + .03, TOP + .72))
                    with T('Machined'):
                        for k in (-1, 1):
                            s.cylinder(Tr.site(k * .2, sg * 1.02, TOP + .2), Tr.site(k * .2, sg * 1.02, TOP + .55), .07, 8)
                    with T('Black'):
                        s.cylinder(Tr.site(0, sg * 1.14, TOP + .75), Tr.site(0, sg * 1.38, TOP + .75), .1, 8)  # brake cylinders
                T.lbox(Tr, (-.3, -1.0, TOP + .9), (.3, 1.0, 1.35))                                  # bolster
        # frame, walkway, pilots
        T.lbox(Lf, (-5.8, -1.45, 1.35), (5.8, 1.45, 1.75), 'Yellow')
        T.lbox(Lf, (-5.85, -BODY_W, 1.75), (5.85, BODY_W, WALK), 'Black')
        for e in (-1, 1):
            u0, u1 = sorted((e * 5.8, e * 6.0))
            T.lbox(Lf, (u0, -1.45, .95), (u1, 1.45, 1.75), 'Hazard')
            s.hull([Lf.site(u, v, z) for v in (-1.4, 1.4) for u, z in ((e * 5.6, .95), (e * 5.8, .95), (e * 5.6, 1.35), (e * 5.95, .7), (e * 5.75, .7))])
            with T('Black'):
                T.lbox(Lf, (min(e * 6.0, e * 6.3), -.18, 1.0), (max(e * 6.0, e * 6.3), .18, 1.25))   # draft gear
                s.hull([Lf.site(e * u, v, z) for u in (6.3, 6.55) for v in (-.25, .2) for z in (1.0, 1.3)])  # knuckle
            with T('Rubber'):
                for sg in (-1, 1):
                    s.tube_path([Lf.site(e * 5.98, sg * .55, 1.2), Lf.site(e * 6.15, sg * .6, .95), Lf.site(e * 6.3, sg * .5, .9)], .03, n=6)
            with T('Black'):                                                                         # steps at the corners
                for sg in (-1, 1):
                    v0, v1 = sorted((sg * 1.05, sg * 1.45))
                    for k, z in enumerate((.85, 1.3)):
                        T.lbox(Lf, (e * 5.3 - .35 if e > 0 else e * 5.3 - .35, v0, z), (e * 5.3 + .35, v1, z + .04))
                    for du in (-.35, .35):
                        T.lbox(Lf, (e * 5.3 + du - .02, v0, .85), (e * 5.3 + du + .02, v1, 1.35))
        # fuel tank and air tanks under the frame
        with T('Black'):
            s.hull([Lf.site(u, v, z) for u in (-1.8, 1.8) for v in (-1.2, 1.2) for z in (1.35, 1.1)] +
                   [Lf.site(u, v, .85) for u in (-1.7, 1.7) for v in (-1.0, 1.0)])
            for sg in (-1, 1):
                s.cylinder(Lf.site(-1.0, sg * 1.25, 1.12), Lf.site(1.0, sg * 1.25, 1.12), .17, 10)
        with T('Machined'):
            s.cylinder(Lf.site(-.8, -1.25, 1.2), Lf.site(-.8, -1.3, 1.2), .08, 8)                    # fuel filler
        # long hood: engine and generator, doors, radiator, stack
        T.lbox(Lf, (-5.4, -HOOD_W, WALK), (CAB0, HOOD_W, 4.0), 'Navy')
        for sg in (-1, 1):                                                                          # name boards
            a, b = sorted((sg * (HOOD_W + .015), sg * (HOOD_W + .03)))
            T.lbox(Lf, (-3.6, a, 2.95), (1.1, b, 3.5), 'Navy', cells={('+y' if sg > 0 else '-y'): 'HoodL'})
        s.hull([Lf.site(u, v, z) for u in (-5.4, CAB0) for v, z in ((-HOOD_W, 4.0), (HOOD_W, 4.0), (-.75, 4.15), (.75, 4.15))])
        for sg in (-1, 1):
            for k in range(6):
                u0 = -4.6 + k * 1.1
                T.lbox(Lf, (u0, min(sg * HOOD_W, sg * (HOOD_W + .015)), 2.1), (u0 + 1.0, max(sg * HOOD_W, sg * (HOOD_W + .015)), 3.85), 'Navy')
                with T('Machined'):
                    T.lbox(Lf, (u0 + .85, min(sg * (HOOD_W + .015), sg * (HOOD_W + .04)), 2.9), (u0 + .92, max(sg * (HOOD_W + .015), sg * (HOOD_W + .04)), 3.05))
            with T('Black'):
                T.lbox(Lf, (-5.35, min(sg * HOOD_W, sg * (HOOD_W + .01)), 2.0), (-4.75, max(sg * HOOD_W, sg * (HOOD_W + .01)), 3.9))   # radiator shutters
        with T('Black'):
            T.lbox(Lf, (-5.45, -.85, 2.0), (-5.4, .85, 3.9))                                       # radiator grille
            for k in range(14):
                T.lbox(Lf, (-5.47, -.84, 2.05 + k * .13), (-5.45, .84, 2.1 + k * .13))
            s.cylinder(Lf.site(-4.6, 0, 3.95), Lf.site(-4.6, 0, 4.35), .45, 14)                    # radiator fan
            with T('Grey'):
                s.cylinder(Lf.site(-4.6, 0, 4.35), Lf.site(-4.6, 0, 4.38), .47, 14)
            s.cylinder(Lf.site(-1.2, 0, 4.1), Lf.site(-1.2, 0, 4.5), .14, 10)                      # exhaust stack
            s.cylinder(Lf.site(-1.2, 0, 4.5), Lf.site(-1.2, 0, 4.55), .17, 10)
        with T('Grey'):
            s.cylinder(Lf.site(.6, .35, 4.1), Lf.site(.6, .35, 4.35), .1, 8)                       # bell
            s.cylinder(Lf.site(.6, .35, 4.35), Lf.site(.6, .35, 4.42), .16, 10, r1=.13)
            s.cylinder(Lf.site(1.4, -.3, 4.15), Lf.site(1.9, -.3, 4.35), .05, 8, r1=.09)            # horn
        with T('Cream'):                                                                            # livery band
            for sg in (-1, 1):
                T.lbox(Lf, (-5.4, min(sg * HOOD_W, sg * (HOOD_W + .006)), 1.85), (CAB0, max(sg * HOOD_W, sg * (HOOD_W + .006)), 2.05))
        # hood end: headlights, number board, hand rails
        with T('Navy'):
            T.lbox(Lf, (-5.55, -.35, 3.55), (-5.4, .35, 3.85), 'Black')
            for v in (-.17, .17):
                with T('Black'):
                    s.cylinder(Lf.site(-5.45, v, 3.7), Lf.site(-5.6, v, 3.7), .13, 12)
                with T('Lamp'):
                    s.cylinder(Lf.site(-5.6, v, 3.7), Lf.site(-5.61, v, 3.7), .1, 12)
        # cab: walls with windows, roof, interior
        hz = (3.05, 4.25)
        wall(T, Lf, 'u', CAB0 + .03, .06, -CAB_W, CAB_W, WALK, 4.85, (hz[0], hz[1], [(-1.3, -1.0), (1.0, 1.3)]), 'Navy', 'Interior')
        wall(T, Lf, 'u', CAB1 - .03, .06, -CAB_W, CAB_W, WALK, 4.85, (hz[0], hz[1], [(-1.25, -.25), (.25, 1.25)]), 'Navy', 'Interior')
        for sg in (-1, 1):
            wall(T, Lf, 'v', sg * (CAB_W - .03), .06, CAB0 + .06, CAB1 - .06, WALK, 4.85,
                 (hz[0], hz[1], [(CAB0 + .2, CAB0 + 1.1), (CAB0 + 1.3, CAB1 - .25)]), 'Navy', 'Interior')
        s.hull([Lf.site(u, v, z) for u in (CAB0 - .08, CAB1 + .08) for v, z in
                ((-CAB_W - .08, 4.85), (CAB_W + .08, 4.85), (-CAB_W - .08, 4.92), (CAB_W + .08, 4.92), (-.9, 5.05), (.9, 5.05))])
        with T('Cream'):
            for sg in (-1, 1):
                T.lbox(Lf, (CAB0, min(sg * CAB_W, sg * (CAB_W + .006)), 2.6), (CAB1, max(sg * CAB_W, sg * (CAB_W + .006)), 2.8))
        with T('Black'):
            for sg in (-1, 1):                                                                       # window frames
                T.lbox(Lf, (CAB0 + .1, min(sg * CAB_W, sg * (CAB_W + .02)), hz[0] - .05), (CAB1 - .15, max(sg * CAB_W, sg * (CAB_W + .02)), hz[0]))
        with T('Interior'):
            T.lbox(Lf, (CAB0 + .06, -CAB_W + .06, WALK), (CAB1 - .06, CAB_W - .06, WALK + .03), 'Black')
            T.lbox(Lf, (CAB0 + .06, -CAB_W + .06, 4.8), (CAB1 - .06, CAB_W - .06, 4.85))
            with T('Panel'):
                T.lbox(Lf, (CAB0 + .4, .3, WALK + .03), (CAB0 + .9, 1.1, WALK + 1.15))              # control stand
                s.hull([Lf.site(u, v, z) for v in (.3, 1.1) for u, z in ((CAB0 + .4, WALK + 1.15), (CAB0 + .9, WALK + 1.15), (CAB0 + .4, WALK + 1.35))])
            with T('Machined'):
                s.cylinder(Lf.site(CAB0 + .75, .5, WALK + 1.18), Lf.site(CAB0 + .75, .5, WALK + 1.3), .02, 6)
                s.cylinder(Lf.site(CAB0 + .65, .9, WALK + 1.22), Lf.site(CAB0 + .65, .9, WALK + 1.32), .02, 6)
            for v in (-.8, .7):
                with T('Seat'):
                    T.lbox(Lf, (CAB0 + 1.2, v - .25, WALK + .5), (CAB0 + 1.7, v + .25, WALK + .62))
                    T.lbox(Lf, (CAB0 + 1.65, v - .25, WALK + .62), (CAB0 + 1.75, v + .25, WALK + 1.25))
                with T('Black'):
                    s.cylinder(Lf.site(CAB0 + 1.45, v, WALK + .03), Lf.site(CAB0 + 1.45, v, WALK + .5), .05, 8)
            with T('Panel'):
                T.lbox(Lf, (CAB1 - .4, -1.4, WALK + .03), (CAB1 - .07, -.6, WALK + 1.0))             # electrical locker
        # cab end: headlights, emblem, coupler side
        with T('Black'):
            for v in (-.17, .17):
                s.cylinder(Lf.site(CAB1, v, 4.55), Lf.site(CAB1 + .15, v, 4.55), .13, 12)
                with T('Lamp'):
                    s.cylinder(Lf.site(CAB1 + .15, v, 4.55), Lf.site(CAB1 + .16, v, 4.55), .1, 12)
        T.lbox(Lf, (CAB1, -.35, 2.15), (CAB1 + .02, .35, 2.75), 'Navy', cells={'+x': 'Emblem'})
        T.lbox(Lf, (-5.42, -.35, 2.3), (-5.4, .35, 2.9), 'Navy', cells={'-x': 'Emblem'})
        # hand rails along the walkway and at the ends
        for sg in (-1, 1):
            v = sg * 1.45
            handrail(T, Lf, [(-5.75, v, WALK), (-5.75, v, WALK + 1.0), (-4.0, v, WALK + 1.0), (-2.0, v, WALK + 1.0),
                             (0.0, v, WALK + 1.0), (CAB0 - .15, v, WALK + 1.0), (CAB0 - .15, v, WALK)])
            for u in (-4.0, -2.0, 0.0):
                handrail(T, Lf, [(u, v, WALK + 1.0), (u, v, WALK)], .02)
            handrail(T, Lf, [(CAB1 + .1, v, WALK), (CAB1 + .1, v, WALK + 1.0), (5.75, v, WALK + 1.0), (5.75, v, WALK)])
            handrail(T, Lf, [(CAB0 + .05, sg * (CAB_W + .05), WALK + .3), (CAB0 + .05, sg * (CAB_W + .1), WALK + 2.0)], .02)
        for e in (-1, 1):
            handrail(T, Lf, [(e * 5.75, -1.45, WALK + 1.0), (e * 5.75, -.5, WALK + 1.0)])
            handrail(T, Lf, [(e * 5.75, .5, WALK + 1.0), (e * 5.75, 1.45, WALK + 1.0)])


def number_plates(T, Lf, number):
    """Number plates on the cab sides (each locomotive its own)."""
    for sg in (-1, 1):
        a, b = sorted((sg * CAB_W, sg * (CAB_W + .012)))
        T.lbox(Lf, (CAB0 + .45, a, 2.05), (CAB0 + 1.48, b, 2.5), 'Navy',
               cells={('+y' if sg > 0 else '-y'): 'CabNum%d' % number})


with M.piece('Locomotives', 'Railway', moves='platform', pivot=pivot, yaw=yaw, zone='railway', smooth=40) as s:
    T = rk.Tag(s, 'Railway')
    LOCOS = [F.sub(LOCO_U, sg * HALF) for sg in (1, -1)]
    T.instance('Loco', LOCOS, lambda Lf: locomotive(T, Lf))
    for k, Lf in enumerate(LOCOS):
        number_plates(T, Lf, k + 1)
    # multiple-unit jumper cables between the two (one drives both), from the pilots across the walkway
    with T('Rubber'):
        for du, dz, r in ((0.0, 0.0, .055), (.25, .05, .045)):
            u = LOCO_U - 5.92 - du * .2
            pts = []
            for k in range(13):
                f = k / 12
                v = (HALF - 1.25) * (1 - 2 * f)
                z = 1.42 + dz - (1 - (2 * f - 1) ** 2) * .35                   # a slight sag across the walkway
                pts.append(F.site(u - du - .12 * math.sin(f * math.pi), v, z))
            s.tube_path(pts, r, n=6)
        for sg in (-1, 1):                                                          # receptacles on the pilots
            for du in (0.0, .25):
                s.cylinder(F.site(LOCO_U - 5.9 - du, sg * (HALF - 1.25), 1.42), F.site(LOCO_U - 5.98 - du, sg * (HALF - 1.25), 1.42), .06, 8)
with M.piece('LocoGlass', 'Glass', moves='platform', pivot=pivot, yaw=yaw, zone='railway', smooth=None) as s:
    for Lf in LOCOS:
        for _, lo, hi in GLASS:
            s.hull([Lf.site(u, v, z) for u in (lo[0], hi[0]) for v in (lo[1], hi[1]) for z in (lo[2], hi[2])])
for sg in (-1, 1):
    Lf = F.sub(LOCO_U, sg * HALF)
    lcollider(Lf, (-6.0, -1.5, TOP + .1), (6.0, 1.5, WALK), moves='platform')
    lcollider(Lf, (-5.45, -HOOD_W, WALK), (CAB0, HOOD_W, 4.15), moves='platform')
    lcollider(Lf, (CAB0, -CAB_W, 4.85), (CAB1, CAB_W, 5.05), moves='platform')
    for a, b in ((-CAB_W, -CAB_W + .06), (CAB_W - .06, CAB_W)):
        lcollider(Lf, (CAB0, a, WALK), (CAB1, b, 4.85), moves='platform')
    lcollider(Lf, (CAB0, -CAB_W, WALK), (CAB0 + .06, CAB_W, 4.85), moves='platform')
    lcollider(Lf, (CAB1 - .06, -CAB_W, WALK), (CAB1, CAB_W, 4.85), moves='platform')
    M.light('spot', Lf.site(CAB1 + .2, 0, 4.55), dir=(*Lf.vec(1, 0), -.15), range=30, outer=40, inner=25, intensity=500,
            when='night')
    M.light('point', Lf.site((CAB0 + CAB1) / 2, 0, 4.6), range=4, intensity=60, when='night')
for l in M.lights[-4:]:
    l['moves'] = 'platform'

rk.layout_uvs(M)
# The admin-side locomotive has a single pencil mark. Apply after shared-instance UV layout so
# neither the opposite locomotive nor the inward face inherits the painted atlas island.
railway_daishi.add_mark(M, LOCOS[1])
