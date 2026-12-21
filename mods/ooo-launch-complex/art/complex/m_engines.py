"""Module engines: the engine testing site south-east of the loop (layout.json "engineTest"). Scenery only: firing
engines is a later feature. Photographs: art/reference/complex/engine-test/.

Plan (site metres, x east, y north): the site is the ellipse of engineTest, entered at its gate from the path spur
(grounds builds the spur and the parking row `engines` just inside the gate). A perimeter fence with a gate and
boom, the site sign and a wind sock; the site road runs south to a junction, then east to stand 1 and west to the
cell row. The earth-covered control bunker stands in the fork, its slit windows on the stands; cable trays run from it
to the stands, one of them on a bridge over the east road. Propellants wait behind earth berms in the north-east, the
pipe rack carries them south past stand 2 to stand 1; a water tank and the burn pond with its flare stand east of
stand 1, the spillway pond south of it.

Stands, and the named places the firing feature will attach to (the game ignores them for now). Every one is both a
visit place (where a kitten appears, on something walkable, looking at the stand) and an interactable box centred on
the stand's thrust point, the point where the engine's thrust frame meets the stand:

| id | stand | thrust point (x, y, z) | thrust axis (exhaust) | free space for the engine and its plume |
|---|---|---|---|---|
| engine-stand-1 | vertical, a 28 m board-marked concrete tower | (95.0, -400.0, 24.0) | (0, 0, -1), turned south by the flame bucket | engine (exit 3 m across) within 2.4 m of the axis down to z 18.2; the hole in the lintel 5 x 5 m (x 92.5..97.5, y -402.5..-397.5) from z 24.5 to 28; under it the portal 12 m wide (x 89..101) down to the bucket's plate at z 2.4 |
| engine-stand-2 | horizontal, thrust block and rails | (121.2, -368.0, 3.2) | (1, 0, 0) | 4 m round the axis from x 121.2 to the blast wall at x 146; the cradle runs on the rails from x 122 to 141 |
| engine-stand-3 | cell row, middle cell of three | (-19.8, -390.35, 1.25) (cells 1 and 3: x -25.4 and -14.2) | (0, -1, 0) | each cell 5 m wide inside, 4.2 m high; the plume leaves the cell's open front at y -394 over the apron to the berm at y -414 |

Visit places: engines (inside the gate), engines-bunker (in the control room), engine-stand-1 (on the stand's deck,
z 28), engine-stand-2 (on the apron beside the cradle), engine-stand-3 (on the apron before the cells).

Materials: the pad's atlas `Pad` (cells in pad_util.SURF) for steel, machinery, lenses and small concrete things; the
site's tiling concrete, asphalt, grating and lawn; `PadDecals` for scorch, soot, stains and paint; the shared `Signs`
atlas for safety signs and the admin's consoles and chairs in the bunker. No atlas of its own."""
import contextlib
import math

import kit
import engines_kit as EK
import grounds_roads
from pavement import Pavement, section
import pad_util as U
from kit import Module, layout as lay, L
from pad_util import surf, decal_quad, scorch_fan, railing

M = Module('engines', zone='engines')
E = L['engineTest']
CX, CY = E['centre']
SA, SB = E['semi']
GX, GY = E['gate']
T0 = lay.TERRAIN
Z0 = 0.0                                              # top of roads and aprons (0.15 over the terrain, as the paths)
NEAR, MID, FAR = 220.0, 650.0, None
RNG = M.rng
RNG.seed(8424)     # Preserve the original bunker chair colliders and decal placement from before the stable kit seed.
EK.props(M)


def inside(x, y, margin=0.0):
    return ((x - CX) / (SA - margin)) ** 2 + ((y - CY) / (SB - margin)) ** 2 <= 1.0


@contextlib.contextmanager
def apiece(name, default, **kw):
    """A piece in the pad's atlas; faces made without an inner surf() take `default`."""
    with M.piece(name, 'Pad', **kw) as s, surf(s, default):
        yield s


def solid(s, lo, hi, collider=True):
    s.box(lo, hi)
    if collider:
        M.collider_box(((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2),
                       (hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]))


def hull_solid(s, pts, collider=True):
    s.hull(pts)
    if collider:
        M.collider_hull(pts)


def rect(x0, y0, x1, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


# =====================================================================================================================
# Roads (asphalt, 6 m, top at z 0) and the concrete aprons of the stands.
RW = L['paths']['width']
paved = Pavement()
# The incoming road owns the half-plane on its side of the shared gate section.
# At this angled corner a curved site's first strip can otherwise stray back over it.
approach = next(p for p, closed in lay.paths() if not closed and p[-1] == (GX, GY))
gate_tangent = grounds_roads.tangents(approach, False)[-1]
back = lay.sub((GX, GY), lay.mul(gate_tangent, 12))
paved.reserve(section((GX, GY), gate_tangent, -20, 20) + section(back, gate_tangent, -20, 20))
# Grounds owns the parking slab inside this gate. Keep both the road and its
# kerbs out of that footprint, allowing a flush connection to the parking bays.
paved.reserve(lay.parking_outline(next(row for row in L['parking']['rows'] if row['id'] == 'engines')))
APRON1 = (74.0, -410.0, 118.0, -381.0)               # stand 1
APRON2 = (104.0, -381.0, 146.0, -354.0)               # stand 2
APRON3 = (-40.0, -412.0, -14.0, -386.0)               # cell row
for k, (x0, y0, x1, y1) in enumerate((APRON1, APRON2, APRON3)):
    nx, ny = math.ceil((x1 - x0) / 30), math.ceil((y1 - y0) / 30)
    for i in range(nx):
        for j in range(ny):
            lo = (x0 + (x1 - x0) * i / nx, y0 + (y1 - y0) * j / ny)
            hi = (x0 + (x1 - x0) * (i + 1) / nx, y0 + (y1 - y0) * (j + 1) / ny)
            with M.piece(f'Apron{k + 1}_{i * ny + j}', 'PadConcrete', interior=False) as s:
                paved.slab(s, rect(*lo, *hi), -.3, Z0)
ROADS = {
    # A cubic curve with the incoming spur's tangent at the gate. The control
    # points guide the road gently south toward the fork without a kerb dogleg.
    'Main': [(GX, GY), lay.add((GX, GY), lay.mul(gate_tangent, 15.0)), (54.0, -334.0), (56.0, -350.0)],
    'East': [(56.0, -350.0), (68.0, -362.0), (82.0, -372.0), (88.0, -381.0)],
    'West': [(56.0, -350.0), (38.0, -364.0), (14.0, -378.0), (-2.0, -392.0), (-15.0, -400.0)],
}
road_lines = {}
fork_sections = []
borders = grounds_roads.RoadBorders(paved, Z0, -.3)
for name, ctrl in ROADS.items():
    if name == 'Main':
        a, b, c, d = ctrl
        pts, tangents = [], []
        for i in range(25):
            t = i / 24
            u = 1 - t
            pts.append(tuple(u**3 * a[j] + 3 * u*u*t * b[j] + 3 * u*t*t * c[j] + t**3 * d[j] for j in (0, 1)))
            tangents.append(lay.norm(tuple(u*u * (b[j] - a[j]) + 2*u*t * (c[j] - b[j])
                                           + t*t * (d[j] - c[j]) for j in (0, 1))))
        tangents[0] = gate_tangent
        main_edges = list(zip(*(section(p, tangent, -RW / 2 - grounds_roads.KERB, RW / 2 + grounds_roads.KERB)
                                for p, tangent in zip(pts, tangents))))
    else:
        pts = lay.spline(ctrl, False, n=5)
        tangents = grounds_roads.tangents(pts, False)
    road_lines[name] = pts
    fork = -1 if name == 'Main' else 0
    fork_sections.extend(section(pts[fork], tangents[fork], -RW / 2, RW / 2))
    with M.piece(f'Road{name}', 'Asphalt') as s:
        borders.strip(s, pts, tangents, RW)
with M.piece('RoadJunction', 'Asphalt', interior=False) as s:
    borders.junction(s, fork_sections)
borders.finish(M, 'RoadKerb')
paved.colliders(M)

# =====================================================================================================================
# Stand 1, vertical (Stennis' A and B stands, Marshall's S-IC tower): two battered legs of board-marked concrete and a
# lintel make a portal 12 m wide; the deck at z 28 carries the steel head frame with its run tank, decks, stairs and
# crane beam; the engine hangs in the lintel's hole and fires into a steel flame bucket that turns the plume south down
# a spillway into the pond.
S1X, S1Y = 95.0, -400.0
DECK1 = 28.0
LEG_Y = (-407.0, -393.0)
LW, LE = (82.0, 89.0), (101.0, 108.0)                 # the legs' x at the deck (outer faces battered 2 m out at the foot)
THRUST1 = (S1X, S1Y, 24.0)
HOLE = (92.5, -402.5, 97.5, -397.5)
LINTEL_Z = 24.5
with M.piece('Stand1Legs', 'CastConcrete', distance=FAR) as s:
    for (xa, xb), out in ((LW, -1), (LE, 1)):
        xo, xi = (xa, xb) if out < 0 else (xb, xa)
        pts = [(x, y, z) for y in LEG_Y for x, z in ((xo + 2.0 * out, T0 - .2), (xi, T0 - .2), (xi, DECK1), (xo, DECK1))]
        hull_solid(s, pts)
    # lintel round the engine hole (four blocks), and its upstand kerb round the deck
    hx0, hy0, hx1, hy1 = HOLE
    for lo, hi in (((LW[1], LEG_Y[0], LINTEL_Z), (hx0, LEG_Y[1], DECK1)), ((hx1, LEG_Y[0], LINTEL_Z), (LE[0], LEG_Y[1], DECK1)),
                   ((hx0, LEG_Y[0], LINTEL_Z), (hx1, hy0, DECK1)), ((hx0, hy1, LINTEL_Z), (hx1, LEG_Y[1], DECK1))):
        solid(s, lo, hi)
    # a deep beam under the lintel on the south face, as in the photograph (louvres sit in its shadow)
    solid(s, (LW[1], LEG_Y[0] - .6, LINTEL_Z - 1.6), (LE[0], LEG_Y[0] + .8, LINTEL_Z))
    # pour lines: shallow bands standing 2 cm proud every 3.6 m on the south and north faces
    for z in [3.6 * i for i in range(1, 8)]:
        for (xa, xb), out in ((LW, -1), (LE, 1)):
            xo = (xa if out < 0 else xb) + 2.0 * out * (1 - z / DECK1)
            xi = xb if out < 0 else xa
            x0, x1 = sorted((xo, xi))
            for y, dy in ((LEG_Y[0], -.02), (LEG_Y[1], .02)):
                s.box((x0 + .05, min(y, y + dy), z - .1), (x1 - .05, max(y, y + dy), z + .1))

# flame bucket: a quarter round of steel plate from the north wall down to the floor and out south, its face yellow
BUCKET_C, BUCKET_R = (-404.0, 9.0), 8.0               # (y, z) centre and radius of the turning curve
BUCKET_FLOOR = 1.0
arc = [(BUCKET_C[0] + BUCKET_R * math.cos(a), BUCKET_C[1] + BUCKET_R * math.sin(a))
       for a in (math.radians(-90 + 90 * i / 10) for i in range(11))]               # from the floor (y -404) up to y -396
PL = .3                                                # plate (with its stiffeners) on the concrete
plate_arc = [(BUCKET_C[0] + (BUCKET_R - PL) * math.cos(a), BUCKET_C[1] + (BUCKET_R - PL) * math.sin(a))
             for a in (math.radians(-90 + 90 * i / 10) for i in range(11))]
bx0, bx1 = LW[1] + .02, LE[0] - .02
with M.piece('Stand1BucketFill', 'CastConcrete', distance=MID) as s:      # convex slices: no concave caps
    for a, b in zip(arc, arc[1:]):
        s.hull([(x, y, z) for x in (bx0 - .01, bx1 + .01) for y, z in (a, b, (a[0], T0 - .2), (b[0], T0 - .2))])
    s.box((bx0 - .01, LEG_Y[0] - .2, T0 - .2), (bx1 + .01, arc[0][0], BUCKET_FLOOR))
    s.box((bx0 - .01, arc[-1][0], T0 - .2), (bx1 + .01, LEG_Y[1], 9.0))
with apiece('Stand1Bucket', 'YellowPaint', distance=MID) as s:
    for a, b, c, d in zip(arc, arc[1:], plate_arc, plate_arc[1:]):
        s.hull([(x, y, z) for x in (bx0, bx1) for y, z in (a, b, c, d)])
    s.box((bx0, LEG_Y[0] - .2, BUCKET_FLOOR), (bx1, arc[0][0], BUCKET_FLOOR + PL))
    with surf(s, 'Plate'):                          # cheek plates and the lip
        for x in (bx0 + .05, bx1 - .05):
            s.box((x - .06, LEG_Y[0] - .2, BUCKET_FLOOR), (x + .06, LEG_Y[1], 9.4))
        s.box((bx0, arc[-1][0] - PL, 9.0), (bx1, LEG_Y[1], 9.3))
    with surf(s, 'Hazard'):
        s.box((bx0, LEG_Y[0] - .25, BUCKET_FLOOR), (bx1, LEG_Y[0] - .05, BUCKET_FLOOR + PL + .06))
for i, (a, b) in enumerate(zip(plate_arc, plate_arc[1:])):
    M.collider_hull([(x, y, z) for x in (LW[1], LE[0]) for y, z in (a, b, (a[0], T0), (b[0], T0))])
M.collider_box(((LW[1] + LE[0]) / 2, (LEG_Y[0] - .2 + arc[0][0]) / 2, (T0 + BUCKET_FLOOR + PL) / 2),
               (LE[0] - LW[1], arc[0][0] - LEG_Y[0] + .2, BUCKET_FLOOR + PL - T0))
M.collider_box(((LW[1] + LE[0]) / 2, (arc[-1][0] + LEG_Y[1]) / 2, (T0 + 9.3) / 2), (LE[0] - LW[1], LEG_Y[1] - arc[-1][0], 9.3 - T0))

# spillway: a raised concrete channel south to the pond, side walls stepping down; the pond's rim walls
SPILL = (90.0, 100.0, LEG_Y[0] - .2, -432.0)
POND = (82.0, -452.0, 110.0, -432.0)
with M.piece('Stand1Spillway', 'CastConcrete', distance=MID) as s:
    x0, x1, ya, yb = SPILL
    solid(s, (x0, yb, T0 - .2), (x1, ya, BUCKET_FLOOR + PL))
    for xa, xb in ((x0 - .6, x0), (x1, x1 + .6)):
        hull_solid(s, [(x, y, z) for x in (xa, xb) for y, z in ((ya, T0 - .2), (yb, T0 - .2), (ya, 4.0), (yb, 2.0))])
    px0, py0, px1, py1 = POND
    for lo, hi in (((px0, py0, T0 - .2), (px1, py0 + .6, 1.6)), ((px0, py0, T0 - .2), (px0 + .6, py1, 1.6)),
                   ((px1 - .6, py0, T0 - .2), (px1, py1, 1.6)), ((px0, py1 - .6, T0 - .2), (x0 - .6, py1, 1.6)),
                   ((x1 + .6, py1 - .6, T0 - .2), (px1, py1, 1.6))):
        solid(s, lo, hi)
    s.box((px0 + .6, py0 + .6, T0 - .2), (px1 - .6, py1 - .6, .1))      # pond floor
M.collider_box(((POND[0] + POND[2]) / 2, (POND[1] + POND[3]) / 2, -.05), (POND[2] - POND[0], POND[3] - POND[1], .3))
with M.piece('Stand1Pond', 'CrewWater', distance=MID) as s:
    s.box((POND[0] + .6, POND[1] + .6, .74), (POND[2] - .6, POND[3] - .6, .78))
    s.box((SPILL[0], POND[3] - .6, .74), (SPILL[1], POND[3] + 2.0, .78))
with M.piece('PondScum', 'PadDecals', distance=MID) as s:      # silt and scum: the water is run-off, not a pool
    for k in range(7):
        x, y = RNG.uniform(POND[0] + 4, POND[2] - 4), RNG.uniform(POND[1] + 4, POND[3] - 4)
        a = math.radians(RNG.uniform(0, 180))
        decal_quad(s, RNG.choice(['Stain0', 'Stain0', 'Oil']), (x, y, .78), (math.cos(a), math.sin(a), 0), RNG.uniform(8, 13),
                   RNG.uniform(6, 9), lift=.01 + .003 * k)
    decal_quad(s, 'Stain0', (140.0, -420.0, .76), (1, 0, 0), 12.0, 12.0, lift=.01)

# head frame: steel columns and girts on the deck, three decks, the run tank, a crane beam out to the north
HF = (85.0, -405.0, 105.0, -395.0)
HZ = (DECK1, 31.5, 35.0, 38.5)
with apiece('Stand1Frame', 'WhitePaint', distance=FAR) as s:
    cols = [(x, y) for x in (HF[0], 91.6, 98.4, HF[2]) for y in (HF[1], HF[3])]
    for x, y in cols:
        s.box((x - .2, y - .2, DECK1), (x + .2, y + .2, HZ[-1] + .4))
        M.collider_box((x, y, (DECK1 + HZ[-1]) / 2), (.4, .4, HZ[-1] - DECK1))
    for z in HZ[1:]:
        for y in (HF[1], HF[3]):
            s.beam((HF[0], y, z), (HF[2], y, z), .25, .35, up=(0, 0, 1))
        for x in (HF[0], 91.6, 98.4, HF[2]):
            s.beam((x, HF[1], z), (x, HF[3], z), .25, .35, up=(0, 0, 1))
    for z0, z1 in zip(HZ, HZ[1:]):                    # X bracing in the long faces, single diagonals at the ends
        for y in (HF[1], HF[3]):
            for xa, xb in ((HF[0], 91.6), (98.4, HF[2])):
                s.beam((xa, y, z0), (xb, y, z1), .16, .16, up=(0, 1, 0))
                s.beam((xb, y, z0), (xa, y, z1), .16, .16, up=(0, 1, 0))
        for x in (HF[0], HF[2]):
            s.beam((x, HF[1], z0), (x, HF[3], z1), .16, .16, up=(1, 0, 0))
    # crane beam: a heavy girder across the top, cantilevered 9 m north over the truck bay, a trolley and hook
    s.beam((S1X, HF[1] - .5, HZ[-1] + .7), (S1X, HF[3] + 9.0, HZ[-1] + .7), .5, 1.0, up=(0, 0, 1))
    s.beam((S1X, HF[3], HZ[-1] + .4), (S1X, HF[3] + 9.0, HZ[-1] + 1.2), .2, .2, up=(1, 0, 0))
    with surf(s, 'YellowPaint'):
        s.box((S1X - .5, HF[3] + 6.5, HZ[-1] - .1), (S1X + .5, HF[3] + 7.7, HZ[-1] + .2))
        s.box((S1X - .2, HF[3] + 6.9, HZ[-1] - 3.4), (S1X + .2, HF[3] + 7.3, HZ[-1] - 3.0))
    with surf(s, 'DarkSteel'):
        s.cylinder((S1X, HF[3] + 7.1, HZ[-1] - .1), (S1X, HF[3] + 7.1, HZ[-1] - 3.0), .03, 4)
        s.cylinder((S1X, HF[3] + 7.1, HZ[-1] - 3.4), (S1X, HF[3] + 7.1, HZ[-1] - 3.9), .12, 8, r1=.02)
    # lightning mast with its red light
    with surf(s, 'GreyPaint'):
        s.cylinder((HF[2], HF[3], HZ[-1] + .4), (HF[2], HF[3], HZ[-1] + 9.0), .12, 8, r1=.06)
    with surf(s, 'RedLamp'):
        s.cylinder((HF[2], HF[3], HZ[-1] + 9.0), (HF[2], HF[3], HZ[-1] + 9.3), .12, 8)
M.light('point', (HF[2], HF[3], HZ[-1] + 9.4), range=8, intensity=50, color=(1, .12, .05), when='night')
# run tank in the frame (frosted white), thrust structure over the hole and the engine hanging in it
with apiece('Stand1Tank', 'Frost', distance=FAR) as s:
    s.lathe([(0, 0), (1.3, .25), (1.9, .9), (2.0, 1.6), (2.0, 5.2), (1.9, 5.9), (1.3, 6.55), (0, 6.8)],
            (S1X, -400.0, HZ[1] + .1), 'Z', 16)
    with surf(s, 'WhitePaint'):
        for sx in (-1, 1):
            for sy in (-1, 1):
                s.beam((S1X + 1.4 * sx, -400 + 1.4 * sy, HZ[1] - .2), (S1X + 2.4 * sx, -400 + 2.4 * sy, HZ[1] + 1.4), .18, .18)
with apiece('Stand1Engine', 'DarkSteel', distance=MID) as s:
    # thrust structure: a cruciform of deep girders over the hole carrying the load cells and the engine's mount
    for d in ((1, 0), (0, 1)):
        s.beam((S1X - d[0] * 3.4, S1Y - d[1] * 3.4, DECK1 + .4), (S1X + d[0] * 3.4, S1Y + d[1] * 3.4, DECK1 + .4), .4, .8, up=(0, 0, 1))
    with surf(s, 'BlueSteel'):
        s.cylinder((S1X, S1Y, THRUST1[2] + .2), (S1X, S1Y, DECK1), .35, 10)               # thrust column and load cell
        s.box((S1X - .5, S1Y - .5, THRUST1[2]), (S1X + .5, S1Y + .5, THRUST1[2] + .25))
    EK.engine(s, THRUST1, (0, 0, -1), k=1.25, n=16)
    with surf(s, 'Stainless'):                        # feed lines from the run tank down to the pumps
        for sx in (-1, 1):
            s.tube_path([(S1X + 1.0 * sx, S1Y + .6, HZ[1] + .1), (S1X + 1.0 * sx, S1Y + .6, DECK1 + 1.0),
                         (S1X + .9 * sx, S1Y + .3, THRUST1[2] - .5), (S1X + .78 * sx, S1Y + .1, THRUST1[2] - .6)], .12, 8)
M.interactable('engine-stand-1', 'box', THRUST1, (2.0, 2.0, 2.0))

# instrument shack on the deck east of the frame (Redstone's corrugated hut), its door, window and air conditioner
with apiece('Stand1Shack', 'WhitePaint', distance=MID) as s:
    s.box((105.4, -406.4, DECK1), (107.7, -401.0, DECK1 + 2.6))
    s.box((105.3, -406.5, DECK1 + 2.6), (107.8, -400.9, DECK1 + 2.75))
    with surf(s, 'BlueSteel'):
        s.box((105.36, -402.6, DECK1), (105.4, -401.7, DECK1 + 2.0))
    with surf(s, 'Glass'):
        s.box((105.36, -405.6, DECK1 + 1.2), (105.4, -404.2, DECK1 + 1.9))
    with surf(s, 'Louvre'):
        s.box((106.0, -406.9, DECK1 + .4), (107.2, -406.4, DECK1 + 1.3))
M.collider_box((106.55, -403.7, DECK1 + 1.35), (2.3, 5.4, 2.7))

# decks of grating in the head frame and round the hole (the deck's own top is the concrete), railings everywhere
with M.piece('Stand1Grating', 'Grating', distance=MID) as s:
    for z in HZ[1:3]:
        for xa, xb in ((HF[0], 91.6), (98.4, HF[2])):
            solid(s, (xa + .2, HF[1] + .2, z), (xb - .2, HF[3] - .2, z + .08))
    # service ledges on the inner faces of the legs at z 14, cantilevered into the portal
    for xa, xb in ((LW[1], LW[1] + 1.2), (LE[0] - 1.2, LE[0])):
        solid(s, (xa, LEG_Y[0] + .4, 14.0), (xb, LEG_Y[1] - .4, 14.1))
with apiece('Stand1Rails', 'GreyPaint', distance=MID) as s:
    e = .15
    xw, xe = LW[0], LE[1]
    railing(s, [(xw + e, LEG_Y[0] + e, DECK1), (xe - e, LEG_Y[0] + e, DECK1), (xe - e, LEG_Y[1] - e, DECK1),
                (89.0, LEG_Y[1] - e, DECK1)])
    railing(s, [(xw + e, LEG_Y[1] - 2.0, DECK1), (xw + e, LEG_Y[0] + e, DECK1)])
    hx0, hy0, hx1, hy1 = HOLE
    railing(s, [(hx0 - .2, hy0 - .2, DECK1), (hx1 + .2, hy0 - .2, DECK1), (hx1 + .2, hy1 + .2, DECK1), (hx0 - .2, hy1 + .2, DECK1),
                (hx0 - .2, hy0 - .2, DECK1)])
    for z in HZ[1:3]:
        for xa, xb in ((HF[0], 91.6), (98.4, HF[2])):
            railing(s, [(xa + .2, HF[1] + .25, z + .08), (xb - .2, HF[1] + .25, z + .08)], h=1.0)
            railing(s, [(xa + .2, HF[3] - .25, z + .08), (xb - .2, HF[3] - .25, z + .08)], h=1.0)
    for xa, xb in ((LW[1], LW[1] + 1.2), (LE[0] - 1.2, LE[0])):
        x = xb - .05 if xa == LW[1] else xa + .05
        railing(s, [(x, LEG_Y[0] + .45, 14.1), (x, LEG_Y[1] - .45, 14.1)], h=1.0)
for lo, hi in (((LW[0], LEG_Y[0], DECK1), (LE[1], LEG_Y[0] + .3, DECK1 + 1.1)), ((89.0, LEG_Y[1] - .3, DECK1), (LE[1], LEG_Y[1], DECK1 + 1.1)),
               ((LE[1] - .3, LEG_Y[0], DECK1), (LE[1], LEG_Y[1], DECK1 + 1.1)), ((LW[0], LEG_Y[0], DECK1), (LW[0] + .3, LEG_Y[1] - 2.0, DECK1 + 1.1)),
               ((HOLE[0] - .3, HOLE[1] - .3, DECK1), (HOLE[2] + .3, HOLE[1], DECK1 + 1.1)),
               ((HOLE[0] - .3, HOLE[3], DECK1), (HOLE[2] + .3, HOLE[3] + .3, DECK1 + 1.1)),
               ((HOLE[0] - .3, HOLE[1], DECK1), (HOLE[0], HOLE[3], DECK1 + 1.1)),
               ((HOLE[2], HOLE[1], DECK1), (HOLE[2] + .3, HOLE[3], DECK1 + 1.1))):
    M.collider_box(tuple((a + b) / 2 for a, b in zip(lo, hi)), tuple(b - a for a, b in zip(lo, hi)))

# stair tower on the north side of the west leg: eight flights of 3.5 m in two lanes, landings at both ends
ST = (81.0, 89.0)                                     # x of the tower
LANE = {0: -391.95, 1: -390.65}                       # y centre of the up (+x) and down (-x) lanes
SW_ = 1.2
FX0, FX1 = 82.2, 87.8
with apiece('Stand1StairFrame', 'GreyPaint', distance=MID) as s:
    for x in ST:
        for y in (-393.0, -389.9):
            s.box((x - .12, y - .12, T0), (x + .12, y + .12, DECK1 + 1.1))
            M.collider_box((x, y, DECK1 / 2), (.24, .24, DECK1 + .2))
    for k in range(1, 9):
        z = 3.5 * k
        for y in (-393.0, -389.9):
            s.beam((ST[0], y, z - .15), (ST[1], y, z - .15), .15, .3, up=(0, 0, 1))
        for x in ST:
            s.beam((x, -393.0, z - .15), (x, -389.9, z - .15), .15, .3, up=(0, 0, 1))
        if k % 2:
            for y in (-393.0, -389.9):
                s.beam((ST[0], y, z - 3.5), (ST[1], y, z - .15), .1, .1, up=(0, 1, 0))
with M.piece('Stand1Landings', 'Grating', distance=MID) as s:
    for k in range(1, 9):
        z = 3.5 * k
        xa, xb = ((FX1, ST[1]) if k % 2 else (ST[0], FX0))
        solid(s, (xa, -392.6, z - .1), (xb, -390.0, z))
    solid(s, (ST[0], -393.0, DECK1 - .1), (FX1, -392.6, DECK1))      # top: across to the deck's edge
FLIGHTS = []
for k in range(8):
    up = k % 2 == 0
    y = LANE[0] if up else LANE[1]
    xa, xb = (FX0, FX1) if up else (FX1, FX0)
    FLIGHTS.append(((xa, y, 3.5 * k), (xb, y, 3.5 * (k + 1))))
with M.piece('Stand1Treads', 'Grating', distance=MID) as s:
    for a, b in FLIGHTS:                              # open treads of grating, 0.12 m risers
        n = round((b[2] - a[2]) / kit.STEP_RISE)
        for i in range(n):
            x0, x1 = sorted((a[0] + (b[0] - a[0]) * i / n, a[0] + (b[0] - a[0]) * (i + 1) / n))
            z = a[2] + (b[2] - a[2]) * (i + 1) / n
            s.box((x0 - .02, a[1] - SW_ / 2 + .06, z - .04), (x1 + .02, a[1] + SW_ / 2 - .06, z))
        M.ramp(a, b, SW_)
with apiece('Stand1StairGuard', 'GreyPaint', distance=MID) as s:
    for a, b in FLIGHTS:                              # channel stringers and hand rails
        for sg in (-1, 1):
            yy = a[1] + sg * SW_ / 2
            s.beam((a[0], yy, a[2] - .15), (b[0], yy, b[2] - .15), .06, .25, up=(0, 0, 1))
            railing(s, [(a[0], yy, a[2]), (b[0], yy, b[2])], h=1.0, post=2.0)
    railing(s, [(ST[0] + .05, -392.6, DECK1), (ST[0] + .05, -390.05, DECK1), (FX0, -390.05, DECK1)])
    for k in range(1, 9):
        z = 3.5 * k
        x = ST[1] - .05 if k % 2 else ST[0] + .05
        railing(s, [(x, -392.55, z), (x, -390.05, z)], h=1.0)
M.collider_box((ST[0] + .05, -391.3, DECK1 + .55), (.1, 2.6, 1.1))

# water: two risers down the south faces of the legs, a header along the bucket's lip, the supply from the tank;
# the propellant line up the north face of the east leg
WT = (126.0, -402.0)
with apiece('Stand1Water', 'GreyPaint', distance=MID) as s:
    for x in (86.0, 104.0):
        s.tube_path([(x, LEG_Y[0] - .7, DECK1 - 1.0), (x, LEG_Y[0] - .7, 2.4), (x, LEG_Y[0] - 1.6, 1.4),
                     (x, LEG_Y[0] - 3.5, 1.4)], .45, 12)
        s.cylinder((x, LEG_Y[0] - .7, DECK1 - 1.2), (x, LEG_Y[0] - .7, DECK1 - .8), .6, 12)
        for z in (7.0, 14.0, 21.0):
            s.box((x - .6, LEG_Y[0] - .25, z - .15), (x + .6, LEG_Y[0] + .02, z + .15))
    s.tube_path([(86.0, LEG_Y[0] - 3.5, 1.4), (104.0, LEG_Y[0] - 3.5, 1.4)], .5, 12)
    s.tube_path([(104.0, LEG_Y[0] - 3.5, 1.4), (WT[0] - 4.5, LEG_Y[0] - 3.5, 1.4), (WT[0] - 4.5, WT[1], 1.4)], .5, 12)
    for x in (88.0, 92.0, 96.0, 100.0, 108.0, 114.0, 120.0):
        with surf(s, 'Concrete'):
            s.box((x - .4, LEG_Y[0] - 4.2, Z0), (x + .4, LEG_Y[0] - 2.8, .9))
    for x in (90.5, 95.0, 99.5):                       # nozzles over the bucket's lip
        s.tube_path([(x, LEG_Y[0] - 3.5, 1.9), (x, LEG_Y[0] - 1.2, 2.6)], .14, 8)
    with surf(s, 'RedPaint'):                          # big gate valves on the supply
        for x in (110.0, 117.0):
            s.box((x - .45, LEG_Y[0] - 4.0, .9), (x + .45, LEG_Y[0] - 3.0, 2.1))
            s.cylinder((x, LEG_Y[0] - 3.5, 2.1), (x, LEG_Y[0] - 3.5, 2.8), .07, 6)
            s.cylinder((x, LEG_Y[0] - 3.5, 2.8), (x, LEG_Y[0] - 3.5, 2.86), .45, 12)
for x0, x1 in ((86.0, 104.0), (104.0, WT[0] - 4.5)):
    M.collider_box(((x0 + x1) / 2, LEG_Y[0] - 3.5, .9), (x1 - x0, 1.4, 1.6))

# =====================================================================================================================
# Stand 2, horizontal: a battered thrust block, rails with the cradle and its engine, a hoist frame, the scorched blast
# wall that turns the plume up and the earth berm behind it.
S2Y = -368.0
TB = (108.0, 121.0)                                   # thrust block from its battered back to its face
THRUST2 = (121.2, S2Y, 3.2)
with M.piece('Stand2Block', 'CastConcrete', distance=FAR) as s:
    hull_solid(s, [(x, y, z) for y in (S2Y - 7, S2Y + 7) for x, z in ((TB[0], T0 - .2), (TB[1], T0 - .2), (TB[1], 9.0), (TB[0] + 5.0, 9.0))])
    for y in (S2Y - 7.6, S2Y + 7.0):                   # wing walls
        solid(s, (TB[1] - 1.0, y, T0 - .2), (TB[1] + 1.5, y + .6, 3.0))
    # rail plinths
    for sg in (-1, 1):
        solid(s, (TB[1] + .2, S2Y + 1.6 * sg - .35, Z0), (141.0, S2Y + 1.6 * sg + .35, .2))
    # blast wall: leaning back from the plume, wings at its ends
    hull_solid(s, [(x, y, z) for y in (S2Y - 10, S2Y + 10) for x, z in ((146.0, T0 - .2), (149.5, T0 - .2), (150.5, 10.0), (148.6, 10.0))])
    for y in (S2Y - 10.6, S2Y + 10.0):
        hull_solid(s, [(x, yy, z) for yy in (y, y + .6) for x, z in ((140.0, T0 - .2), (147.0, T0 - .2), (147.0, 6.0), (143.0, 2.0))])
with M.piece('Stand2Berm', 'Lawn', distance=FAR) as s:
    hull_solid(s, [(x, y, z) for x, ys, z in ((149.5, (S2Y - 11, S2Y + 11), T0 - .2), (150.5, (S2Y - 10, S2Y + 10), 9.6),
                                             (152.0, (S2Y - 9, S2Y + 9), 9.6), (157.0, (S2Y - 11, S2Y + 11), T0 - .2)) for y in ys])
with apiece('Stand2Rig', 'BlueSteel', distance=MID) as s:
    with surf(s, 'Plate'):
        s.box((TB[1], S2Y - 2.2, 1.0), (TB[1] + .12, S2Y + 2.2, 5.4))                # thrust plate on the block's face
    with surf(s, 'Stainless'):
        s.cylinder((TB[1] + .12, S2Y, THRUST2[2]), (THRUST2[0], S2Y, THRUST2[2]), .2, 10)
    # cradle: a deck on four wheels, two saddle frames up to the engine's axis
    cx0, cx1 = 122.0, 128.2
    s.box((cx0, S2Y - 2.0, .55), (cx1, S2Y + 2.0, .85))
    for x in (cx0 + .7, cx1 - .7):
        for sg in (-1, 1):
            with surf(s, 'DarkSteel'):
                s.cylinder((x, S2Y + 1.6 * sg - .1, .48), (x, S2Y + 1.6 * sg + .1, .48), .28, 12)
    for x in (122.4, 125.2):
        for sg in (-1, 1):
            s.beam((x, S2Y + 1.8 * sg, .85), (x, S2Y + .6 * sg, THRUST2[2] - .2), .2, .2, up=(1, 0, 0))
        s.beam((x, S2Y - 1.0, THRUST2[2] - .6), (x, S2Y + 1.0, THRUST2[2] - .6), .25, .3, up=(0, 0, 1))
    EK.engine(s, THRUST2, (1, 0, 0), k=.9, n=16)
    # rails: heads polished below (Stand2RailHeads), webs here in dark steel
    with surf(s, 'RustSteel'):
        for sg in (-1, 1):
            s.box((TB[1] + .3, S2Y + 1.6 * sg - .04, .2), (141.0, S2Y + 1.6 * sg + .04, .33))
        for sg in (-1, 1):                              # end stops
            s.box((140.4, S2Y + 1.6 * sg - .3, .2), (141.0, S2Y + 1.6 * sg + .3, .8))
    # run lines from the block's top down to the engine's pumps, with valves
    with surf(s, 'Stainless'):
        for sg in (-1, 1):
            s.tube_path([(TB[0] + 6.0, S2Y + 2.5 * sg, 9.2), (TB[1] + .6, S2Y + 2.5 * sg, 8.4), (TB[1] + 1.2, S2Y + 1.6 * sg, 5.2),
                         (THRUST2[0] + .9, S2Y + .75 * sg, THRUST2[2] + .4)], .11, 8)
    with surf(s, 'RedPaint'):
        for sg in (-1, 1):
            s.box((TB[1] + .4, S2Y + 2.5 * sg - .25, 8.1), (TB[1] + .9, S2Y + 2.5 * sg + .25, 8.7))
    # hoist frame: two legs each side of the rails and a beam across, the chain block parked
    with surf(s, 'YellowPaint'):
        for sg in (-1, 1):
            s.beam((124.0, S2Y + 4.6 * sg, Z0), (125.4, S2Y + 3.8 * sg, 7.0), .25, .25, up=(1, 0, 0))
            s.beam((126.8, S2Y + 4.6 * sg, Z0), (125.4, S2Y + 3.8 * sg, 7.0), .25, .25, up=(1, 0, 0))
            M.collider_cylinder((124.0, S2Y + 4.6 * sg, Z0), (125.4, S2Y + 3.8 * sg, 7.0), .15)
            M.collider_cylinder((126.8, S2Y + 4.6 * sg, Z0), (125.4, S2Y + 3.8 * sg, 7.0), .15)
        s.beam((125.4, S2Y - 4.2, 7.2), (125.4, S2Y + 4.2, 7.2), .3, .5, up=(0, 0, 1))
    with surf(s, 'DarkSteel'):
        s.box((125.1, S2Y + 2.1, 6.4), (125.7, S2Y + 2.7, 6.95))
        s.cylinder((125.4, S2Y + 2.4, 6.4), (125.4, S2Y + 2.4, 4.6), .03, 4)
with M.piece('Stand2RailHeads', 'RailHead', distance=MID) as s:
    for sg in (-1, 1):
        s.box((TB[1] + .3, S2Y + 1.6 * sg - .04, .33), (141.0, S2Y + 1.6 * sg + .04, .35))
M.collider_box((125.1, S2Y, .55), (6.2, 4.0, .6))
M.collider_cylinder((THRUST2[0], S2Y, THRUST2[2]), (THRUST2[0] + 4.6 * .9, S2Y, THRUST2[2]), 1.1)
M.interactable('engine-stand-2', 'box', THRUST2, (1.6, 1.6, 1.6))

# =====================================================================================================================
# Stand 3: a row of three open concrete cells (Edwards' Test Stand E): splitter walls standing proud in front and over
# the roof, a steel roof deck on I-beams, blast door leaves hinged at the cells' mouths, a small engine on its thrust
# frame in each, valve panels and cables on the back walls, a hoist in each cell.
CELL_W, CELL_D, CELL_H, WALL = 5.0, 6.0, 4.2, .6
RX0 = -36.0
BACK = -388.0                                         # inner face of the back wall
FRONT = BACK - CELL_D                                 # open fronts
cells = [RX0 + WALL + k * (CELL_W + WALL) + CELL_W / 2 for k in range(3)]
RX1 = RX0 + 3 * (CELL_W + WALL) + WALL
with M.piece('Cells', 'CastConcrete', distance=FAR) as s:
    solid(s, (RX0, BACK, T0 - .2), (RX1, BACK + WALL, CELL_H + .4))
    for k in range(4):
        x = RX0 + k * (CELL_W + WALL)
        solid(s, (x, FRONT - 2.6, T0 - .2), (x + WALL, BACK + WALL, CELL_H + 1.2))
        s.box((x - .05, FRONT - 2.65, CELL_H + 1.2), (x + WALL + .05, BACK + WALL + .05, CELL_H + 1.32))     # coping
with apiece('CellsSteel', 'GreyPaint', distance=MID) as s:
    for k, xc in enumerate(cells):
        x0, x1 = xc - CELL_W / 2, xc + CELL_W / 2
        with surf(s, 'Galvanised'):                    # roof deck, ribbed
            s.box((x0, FRONT, CELL_H), (x1, BACK, CELL_H + .08))
            for i in range(9):
                x = x0 + .3 + i * (CELL_W - .6) / 8
                s.box((x - .05, FRONT, CELL_H - .1), (x + .05, BACK, CELL_H))
        s.beam((x0, FRONT + .15, CELL_H - .35), (x1, FRONT + .15, CELL_H - .35), .3, .5, up=(0, 0, 1))      # front I-beam
        s.beam((xc, FRONT, CELL_H - .55), (xc, BACK, CELL_H - .55), .2, .3, up=(0, 0, 1))                  # hoist runway
        with surf(s, 'YellowPaint'):
            s.box((xc - .2, BACK - 2.4, CELL_H - 1.05), (xc + .2, BACK - 1.8, CELL_H - .7))
        with surf(s, 'DarkSteel'):
            s.cylinder((xc, BACK - 2.1, CELL_H - 1.05), (xc, BACK - 2.1, 2.2), .02, 4)
        # back wall: valve panel, cable bundles, junction box, conduit
        with surf(s, 'Stainless'):
            s.box((xc - .8, BACK - .05, .9), (xc + .8, BACK, 2.6))
            for z in (1.3, 1.8, 2.2):
                s.cylinder((xc - .7, BACK - .1, z), (xc + .7, BACK - .1, z), .03, 6)
        with surf(s, 'RedPaint'):
            for dx in (-.4, .1, .5):
                s.box((xc + dx - .06, BACK - .2, 1.55), (xc + dx + .06, BACK - .05, 1.67))
        with surf(s, 'Cable'):
            for sg in (-1, 1):
                x = xc + 1.5 * sg
                s.tube_path([(x, BACK - .08, CELL_H - .3), (x, BACK - .08, .3), (x - .2 * sg, BACK - .3, .08),
                             (xc + .5 * sg, BACK - 1.5, .08), (xc + .45 * sg, BACK - 1.9, .6)], .045, 6)
        with surf(s, 'WhitePaint'):
            s.box((xc + 1.7, BACK - .25, 1.1), (xc + 2.3, BACK, 1.9))
        # lamp under the roof
        with surf(s, 'Lamp'):
            s.box((xc - .5, BACK - 1.0, CELL_H - .14), (xc + .5, BACK - .8, CELL_H - .02))
        # blast door leaves: wide open, half open, shut back to the splitter walls
        opening = (95, 50, 95)[k]
        for sg in (-1, 1):
            hx = xc + sg * CELL_W / 2
            dx, dy = -sg * math.cos(math.radians(opening)), -math.sin(math.radians(opening))
            p = (hx + dx * 1.25, FRONT + dy * 1.25)
            with surf(s, 'Plate'):
                s.obox((p[0], p[1], 2.0), (dx * 1.25, dy * 1.25, 0), (-dy * .1, dx * .1, 0), (0, 0, 2.0))
            M.collider_box((p[0], p[1], 2.0), (2.5, .2, 4.0), yaw=math.degrees(math.atan2(dy, dx)))
            with surf(s, 'DarkSteel'):
                for z in (.6, 3.4):
                    s.cylinder((hx, FRONT, z - .2), (hx, FRONT, z + .2), .08, 8)
    with surf(s, 'Concrete'):                          # door sills
        for xc in cells:
            s.box((xc - CELL_W / 2, FRONT - .15, Z0), (xc + CELL_W / 2, FRONT + .05, .06))
M.collider_box(((RX0 + RX1) / 2, (FRONT + BACK) / 2, CELL_H + .05), (RX1 - RX0, CELL_D, .3))
THRUST3 = []
for xc in cells:
    M.place('EngSmall', (xc, BACK - 2.35, Z0), yaw=-90, collider=False)
    M.collider_box((xc, BACK - 2.6, .8), (1.0, 1.4, 1.6))
    THRUST3.append((xc, BACK - 2.35 - .25 + 0.0, 1.25))
M.interactable('engine-stand-3', 'box', THRUST3[1], (1.0, 1.0, 1.0))
# blast berm south of the apron
with M.piece('CellsBerm', 'Lawn', distance=FAR) as s:
    hull_solid(s, [(x, y, z) for x0, x1, y, z in ((-38.0, -16.0, -413.5, T0 - .2), (-36.0, -18.0, -415.2, 2.6),
                                                 (-36.0, -18.0, -416.2, 2.6), (-38.0, -16.0, -419.0, T0 - .2)) for x in (x0, x1)])

# =====================================================================================================================
# Control bunker in the fork: a concrete room under earth, slit windows of thick glass toward the stands, periscopes
# through the roof, a blast door at the back behind a shielding wall; inside three consoles, chairs, racks and a lamp.
BX, BY = 52.0, -382.0
BA = -25.0
F = lay.Frame((BX, BY), BA)
IU, IV, IH = 3.5, 6.0, 3.0                             # inside half length (toward the stands), half width, height
WT_, RT = 1.0, .8
SLITS = [(-5.0, -3.0), (-1.0, 1.0), (3.0, 5.0)]
SZ = (.85, 1.25)
DOOR_V = (4.4, 5.6)


def lsolid(s, lo, hi, collider=True):
    kit.lsolid(M, s, F, lo, hi, collider=collider)


with M.piece('Bunker', 'CastConcrete', distance=MID) as s:
    u0, u1 = -IU - WT_, IU + WT_
    v0, v1 = -IV - WT_, IV + WT_
    lsolid(s, (u0, v0, T0 - .2), (u1, -IV, IH))                                     # side walls
    lsolid(s, (u0, IV, T0 - .2), (u1, v1, IH))
    lsolid(s, (IU, -IV, T0 - .2), (u1, IV, SZ[0]))                                  # front wall round the slits
    lsolid(s, (IU, -IV, SZ[1]), (u1, IV, IH))
    edges = [-IV] + [v for sl in SLITS for v in sl] + [IV]
    for a, b in zip(edges[::2], edges[1::2]):
        lsolid(s, (IU, a, SZ[0]), (u1, b, SZ[1]))
    lsolid(s, (u0, -IV, T0 - .2), (-IU, DOOR_V[0], IH))                              # back wall round the door
    lsolid(s, (u0, DOOR_V[1], T0 - .2), (-IU, IV, IH))
    lsolid(s, (u0, DOOR_V[0], 2.2), (-IU, DOOR_V[1], IH))
    lsolid(s, (u0 - .2, v0 - .2, IH), (u1 + .7, v1 + .2, IH + RT))                    # roof, its visor over the slits
    # shield wall before the door and its cheek, wing walls holding the mound back
    lsolid(s, (-7.0, 2.6, T0 - .2), (-6.4, v1 + .2, 3.0))
    lsolid(s, (-6.4, 2.0, T0 - .2), (u0, 2.6, 3.0))
    for v in (v1, v0 - 6.0):
        kit.lbox(s, F, (u0 - .4, v, T0 - .2), (u0, v + 6.0, .6))
with M.piece('BunkerFloor', 'FloorConcrete', distance=NEAR) as s:
    lsolid(s, (-IU, -IV, -.3), (IU, IV, 0.0))
with M.piece('BunkerWalk', 'PadConcrete', distance=MID) as s:
    lsolid(s, (-6.4, 2.6, -.3), (-IU - WT_, 11.0, 0.0))
    lsolid(s, (-7.0, 7.4, -.3), (-6.4, 11.0, 0.0))
with M.piece('BunkerMound', 'Lawn', distance=MID) as s:
    for sg in (-1, 1):
        va, vb = sg * (IV + WT_), sg * 13.0
        hull_solid(s, [F.site(u, v, z) for u, v, z in ((-IU - WT_ - .2, va, IH + RT), (IU + WT_, va, IH + RT),
                                                       (-IU - WT_ - .2, va, T0 - .2), (IU + WT_ + 1.0, va, T0 - .2),
                                                       (-IU - WT_ - .2, vb, T0 - .2), (IU + WT_ + 2.5, vb, T0 - .2))])
    hull_solid(s, [F.site(u, v, z) for u in (-IU - WT_ - .2, IU + WT_ + .5) for v in (-IV - WT_ - .2, IV + WT_ + .2)
                   for z in (IH + RT - .1,)] + [F.site(u, v, IH + RT + .9) for u in (-IU, IU - .5) for v in (-IV + 1, IV - 1)])
    hull_solid(s, [F.site(u, v, z) for v in (-IV - WT_ - .5, IV + WT_ + .5) for u, z in ((IU + WT_, .7), (IU + WT_, T0 - .2),
                                                                                        (IU + WT_ + 3.0, T0 - .2))])
with apiece('BunkerGear', 'DarkSteel', distance=NEAR) as s:
    with surf(s, 'Glass'):
        for a, b in SLITS:
            for uu in (IU + .25, IU + .7):
                kit.lbox(s, F, (uu, a, SZ[0]), (uu + .04, b, SZ[1]))
    with surf(s, 'GreyPaint'):                       # slit frames
        for a, b in SLITS:
            kit.lbox(s, F, (IU - .06, a - .05, SZ[0] - .06), (IU, b + .05, SZ[0]))
            kit.lbox(s, F, (IU - .06, a - .05, SZ[1]), (IU, b + .05, SZ[1] + .06))
    # blast door: a thick steel leaf swung open flat against the wall, its frame
    with surf(s, 'BlueSteel'):
        kit.lbox(s, F, (-IU - WT_ - .2, DOOR_V[0] - 1.3, 0.0), (-IU - WT_ - .02, DOOR_V[0], 2.25))
    with surf(s, 'DarkSteel'):
        kit.lbox(s, F, (-IU - WT_ - .08, DOOR_V[0] - .08, 0.0), (-IU - WT_, DOOR_V[0], 2.3))
        kit.lbox(s, F, (-IU - WT_ - .08, DOOR_V[1], 0.0), (-IU - WT_, DOOR_V[1] + .08, 2.3))
        kit.lbox(s, F, (-IU - WT_ - .08, DOOR_V[0], 2.2), (-IU - WT_, DOOR_V[1], 2.3))
        for z in (.3, 1.9):
            kit.lbox(s, F, (-IU - WT_ - .3, DOOR_V[0] - .05, z), (-IU - WT_ - .2, DOOR_V[0] + .05, z + .2))
    with surf(s, 'Lamp'):
        kit.lbox(s, F, (-IU - WT_ - .25, 4.75, 2.5), (-IU - WT_, 5.25, 2.65))
        kit.lbox(s, F, (-.6, -.2, IH - .08), (.6, .2, IH))                           # ceiling lamp inside
    with surf(s, 'Hazard'):
        kit.lbox(s, F, (-IU - WT_ - .04, DOOR_V[0] - .2, 0.0), (-IU - WT_ + .02, DOOR_V[0] - .1, 2.2))
    # periscopes through the roof, eyepieces inside at a kitten's eye
    with surf(s, 'GreyPaint'):
        for v in (-2.0, 2.0):
            p = F.site(2.6, v)
            s.cylinder((p[0], p[1], .95), (p[0], p[1], IH + RT + 2.0), .11, 8)
            kit.lbox(s, F, (2.45, v - .2, IH + RT + 2.0), (2.95, v + .2, IH + RT + 2.45))
            kit.lbox(s, F, (2.3, v - .12, .85), (2.55, v + .12, 1.08))
            for sg in (-1, 1):
                q = F.site(2.6, v + .3 * sg)
                s.beam((p[0], p[1], 1.0), (q[0], q[1], 1.0), .04, .04)
            with surf(s, 'Glass'):
                kit.lbox(s, F, (2.95, v - .14, IH + RT + 2.1), (2.97, v + .14, IH + RT + 2.32))
    # cable entry: a duct on the front face running out under the berm
    with surf(s, 'Concrete'):
        kit.lbox(s, F, (IU + WT_, -IV - .5, T0), (IU + WT_ + .6, -IV + .7, .5))
    with surf(s, 'GreyPaint'):                       # sockets for cables inside, conduit along the walls
        kit.lbox(s, F, (-IU + .05, -IV + .05, 2.4), (IU - .05, -IV + .15, 2.5))
        kit.lbox(s, F, (-IU + .05, IV - .15, 2.4), (IU - .05, IV - .05, 2.5))
for v in (-2.0, 2.0):
    p = F.site(2.6, v)
    M.collider_cylinder((p[0], p[1], IH + RT), (p[0], p[1], IH + RT + 2.4), .3)
for k, v in enumerate((-3.4, 0.0, 3.4)):
    M.place('Console', F.site(2.7, v, 0.0), BA)
    M.place('Chair', F.site(1.75, v + RNG.uniform(-.3, .3), 0.0), BA + RNG.uniform(-25, 25))
for v in (-5.2, -4.4):
    M.place('Rack', F.site(-3.1, v, 0.0), BA)
M.place('FilingCabinet', F.site(-3.2, 2.2, 0.0), BA)
M.place('Headset', F.site(2.75, -3.0, .47), BA + 40, collider=False)
M.place('Mug', F.site(2.6, .4, .47), BA, collider=False)
M.place('Binder', F.site(2.6, 3.8, .47), BA + 15, collider=False)
M.light('point', F.site(0, 0, IH - .4), range=9, intensity=260, color=(1, .9, .75), when='indoor')
M.light('point', F.site(-IU - WT_ - .6, 5.0, 2.5), range=9, intensity=120, color=(1, .86, .66), when='night')
M.visit('engines-bunker', 'Engine test control bunker', F.site(.6, 1.0, 0.0), BA)

# =====================================================================================================================
# Propellants behind earth berms (north-east), the pipe rack south to the stands, the water tank, the burn pond.
FARM = (98.0, -346.0, 126.0, -331.0)
with M.piece('FarmBerm', 'Lawn', distance=FAR) as s:
    x0, y0, x1, y1 = FARM
    for (ax, ay), (bx, by), out in ((((x0, y1), (x1, y1), (0, 1))), (((x0, y0), (x0, y1), (-1, 0))),
                                    (((x1, y0), (x1, y1), (1, 0))), (((x0, y0), (99.0, y0), (0, -1))),
                                    (((103.5, y0), (x1, y0), (0, -1)))):
        ext = (-out[1], out[0])
        hull_solid(s, [(px + out[0] * o + ext[0] * e, py + out[1] * o + ext[1] * e, z)
                       for (px, py), e in (((ax, ay), -2.4), ((bx, by), 2.4)) for o, z in ((-2.5, T0 - .2), (-.5, 2.6), (.5, 2.6), (2.5, T0 - .2))])
with apiece('Farm', 'Frost', distance=FAR) as s:
    # liquid oxygen sphere on eight legs, its stair is the ladder; the fuel tank on saddles; a gas bottle bank
    c = (106.0, -339.5, 6.2)
    s.lathe([(4.0 * math.sin(math.radians(a)), -4.0 * math.cos(math.radians(a))) for a in range(0, 181, 15)], c, 'Z', 16)
    with surf(s, 'WhitePaint'):
        for i in range(8):
            a = math.tau * i / 8
            p = (c[0] + 3.4 * math.cos(a), c[1] + 3.4 * math.sin(a))
            s.cylinder((p[0], p[1], Z0), (p[0], p[1], c[2] + .4), .18, 6)
            M.collider_cylinder((p[0], p[1], Z0), (p[0], p[1], c[2]), .2)
            b = math.tau * (i + 1) / 8
            q = (c[0] + 3.4 * math.cos(b), c[1] + 3.4 * math.sin(b))
            s.beam((p[0], p[1], 1.2), (q[0], q[1], 3.6), .1, .1)
        s.lathe([(0, 0), (1.0, .1), (1.6, .5), (1.75, 1.2), (1.75, 10.8), (1.6, 11.5), (1.0, 11.9), (0, 12.0)],
                (112.0, -335.5, 2.4), 'X', 16)
        for x in (114.5, 119.5, 122.0):
            s.box((x - .3, -337.0, Z0), (x + .3, -334.0, 1.6))
    with surf(s, 'GreyPaint'):
        for i in range(3):
            for j in range(2):
                s.cylinder((113.0, -344.5 + .6 * i, .6 + .6 * j), (124.0, -344.5 + .6 * i, .6 + .6 * j), .27, 8)
        for x in (114.0, 123.0):
            s.box((x - .2, -345.0, Z0), (x + .2, -342.8, 1.5))
M.collider_hull([(x, y, z) for x in (112.0, 124.0) for y in (-337.3, -333.7) for z in (Z0, 4.2)])
M.collider_box((118.5, -343.9, .8), (11.0, 2.0, 1.6))
M.collider_cylinder((106.0, -339.5, 2.2), (106.0, -339.5, 10.2), 4.0)
M.slab('FarmFloor', rect(FARM[0], FARM[1], FARM[2], FARM[3]), Z0, .3, 'PadConcrete', tile=30, interior=False)

# pipe rack: T frames every 5.5 m along x 101 from the farm to stand 1, a branch east into the thrust block
RACK_X = 101.0
RACK_Z = 3.3
racks = [(-348.5 - 5.5 * i) for i in range(8)]       # down to about y -387
with apiece('PipeRack', 'GreyPaint', distance=MID) as s:
    for y in racks:
        s.box((RACK_X - .12, y - .12, Z0), (RACK_X + .12, y + .12, RACK_Z))
        s.beam((RACK_X - 1.3, y, RACK_Z + .1), (RACK_X + 1.3, y, RACK_Z + .1), .2, .25, up=(0, 0, 1))
        with surf(s, 'Concrete'):
            s.box((RACK_X - .35, y - .35, T0 - .1), (RACK_X + .35, y + .35, .25))
        M.collider_box((RACK_X, y, RACK_Z / 2), (.3, .3, RACK_Z))
    ya, yb = -341.0, -392.4
    lines = [(-.9, .2, 'Frost'), (-.25, .14, 'Stainless'), (.35, .14, 'Stainless'), (.95, .09, 'YellowPaint')]
    for dx, r, sf in lines:
        with surf(s, sf):
            x = RACK_X + dx
            s.tube_path([(x, ya, 1.2), (x, ya - 2.0, RACK_Z + .22 + r), (x, yb + 1.0, RACK_Z + .22 + r), (x, yb, RACK_Z + .22 + r)], r, 10)
            s.tube_path([(x, yb, RACK_Z + .22 + r), (x, yb, DECK1 - .5)], r, 10)          # up the leg's north face
    for dx, r, sf in lines[1:3]:                       # branch to stand 2's block
        with surf(s, sf):
            x = RACK_X + dx
            y = S2Y + (1.0 if dx > 0 else -1.0)
            s.tube_path([(x, y, RACK_Z + .22 + r), (TB[0] + 1.5, y, RACK_Z + .22 + r), (TB[0] + 2.0, y, 4.8)], r, 10)
    with surf(s, 'RedPaint'):                          # valves with hand wheels at the foot of the leg and at the farm
        for y in (-389.5, -343.5):
            for dx, r, sf in lines:
                x = RACK_X + dx
                s.box((x - r - .08, y - .3, RACK_Z + .22 - .08), (x + r + .08, y + .3, RACK_Z + .22 + 2 * r + .08))
                s.cylinder((x, y, RACK_Z + .3 + 2 * r), (x, y, RACK_Z + .75 + 2 * r), .03, 6)
                s.cylinder((x, y, RACK_Z + .75 + 2 * r), (x, y, RACK_Z + .8 + 2 * r), .22, 10)
    for k in range(1, 8):                               # clamps up the leg
        z = RACK_Z + 3.0 * k
        if z < DECK1 - 1:
            s.box((RACK_X - 1.2, yb - .25, z), (RACK_X + 1.2, yb + .1, z + .15))

# water tank east of stand 1 and the burn pond with its flare stack
with apiece('WaterTank', 'WhitePaint', distance=FAR) as s:
    with surf(s, 'Concrete'):
        s.cylinder((WT[0], WT[1], T0 - .2), (WT[0], WT[1], .6), 4.4, 16)
    s.cylinder((WT[0], WT[1], .6), (WT[0], WT[1], 12.6), 4.0, 16)
    s.lathe([(0, 0), (4.05, 0), (3.0, .6), (0, 1.1)], (WT[0], WT[1], 12.6), 'Z', 16)
    with surf(s, 'GreyPaint'):
        U.ladder(s, (WT[0] - 4.0, WT[1], .6), (WT[0] - 4.0, WT[1], 12.8), (-1, 0), cage=True)
        railing(s, [(WT[0] + 3.0 * math.cos(math.radians(a)), WT[1] + 3.0 * math.sin(math.radians(a)), 13.4) for a in range(120, 241, 30)], h=.9)
M.collider_cylinder((WT[0], WT[1], T0), (WT[0], WT[1], 13.7), 4.2)
BP = (140.0, -420.0)
with M.piece('BurnPond', 'CastConcrete', distance=MID) as s:
    s.ring(BP, 6.4, 7.0, T0 - .2, 1.0, n=24)
    s.cyl_z(BP, 6.5, T0 - .2, .1, n=24)
M.collider_cylinder((BP[0], BP[1], T0), (BP[0], BP[1], .1), 6.6)
for i in range(12):
    a = math.tau * i / 12
    M.collider_box((BP[0] + 6.7 * math.cos(a), BP[1] + 6.7 * math.sin(a), .45), (.6, 3.6, 1.3), yaw=math.degrees(a))
with M.piece('BurnPondWater', 'CrewWater', distance=MID) as s:
    s.cyl_z(BP, 6.42, .72, .76, n=24)
with apiece('Flare', 'DarkSteel', distance=FAR) as s:
    with surf(s, 'Concrete'):
        s.box((BP[0] - 1.0, BP[1] - 1.0, .1), (BP[0] + 1.0, BP[1] + 1.0, 1.1))
    with surf(s, 'GreyPaint'):
        s.cylinder((BP[0], BP[1], 1.1), (BP[0], BP[1], 13.0), .45, 10, r1=.35)
    with surf(s, 'Soot'):
        s.cylinder((BP[0], BP[1], 13.0), (BP[0], BP[1], 14.4), .55, 10, r1=.6)
    with surf(s, 'GreyPaint'):                          # the hydrogen line along the ground from stand 1, on sleepers
        path = [(118.0, -408.5, .6), (128.0, -414.0, .6), (BP[0] - 7.6, BP[1] + .5, .6), (BP[0] - 6.0, BP[1] + .5, 1.6),
                (BP[0] - 1.0, BP[1] + .5, 1.6), (BP[0] - .45, BP[1], 1.8)]
        s.tube_path(path, .15, 8)
        for t in (.15, .35, .55, .75):
            p = U.lerp(path[0], path[2], t)
            s.box((p[0] - .3, p[1] - .3, T0), (p[0] + .3, p[1] + .3, .45))
M.collider_cylinder((BP[0], BP[1], 1.1), (BP[0], BP[1], 14.4), .55)

# =====================================================================================================================
# Cable trays from the bunker to the stands; the bridge over the east road.
TRAYS = [
    [F.site(IU + WT_ + .3, -3.0), (75.0, -386.0)],
    [F.site(2.0, -IV - WT_ - 4.0), (10.0, -408.5), (-8.0, -413.0)],
    [F.site(-2.0, IV + WT_ + 5.0), (66.0, -372.5)],
    [(75.5, -359.5), (106.0, -352.5)],
]
BRIDGE = ((66.0, -372.5), (75.5, -359.5))
TRAY_Z, BRIDGE_Z = .8, 5.6
with apiece('CableTrays', 'Galvanised', distance=MID) as s:
    for route in TRAYS:
        for a, b in zip(route, route[1:]):
            n = max(1, int(math.dist(a, b) / 3.0))
            d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
            sd = (-d[1] * .3, d[0] * .3)
            s.beam((a[0], a[1], TRAY_Z), (b[0], b[1], TRAY_Z), .6, .12, up=(0, 0, 1))
            with surf(s, 'Cable'):
                s.beam((a[0], a[1], TRAY_Z + .1), (b[0], b[1], TRAY_Z + .1), .45, .08, up=(0, 0, 1))
            for i in range(n + 1):
                p = U.lerp(a, b, i / n)
                s.box((p[0] - .05, p[1] - .05, T0), (p[0] + .05, p[1] + .05, TRAY_Z - .06))
                s.beam((p[0] - sd[0], p[1] - sd[1], TRAY_Z - .08), (p[0] + sd[0], p[1] + sd[1], TRAY_Z - .08), .06, .06, up=(0, 0, 1))
    (a, b) = BRIDGE
    d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
    for p in (a, b):
        EK.bridge_portal(s, (p[0], p[1], T0), d, 1.6, BRIDGE_Z)
        M.collider_box((p[0], p[1], BRIDGE_Z / 2), (.4, 1.9, BRIDGE_Z + .3), yaw=math.degrees(math.atan2(d[1], d[0])))
    with surf(s, 'GreyPaint'):
        U.truss(s, (a[0], a[1], BRIDGE_Z + .12), (b[0], b[1], BRIDGE_Z + .12), .9, .9, 6, chord=.1, web=.06)
    with surf(s, 'Cable'):
        s.beam((a[0], a[1], BRIDGE_Z + .25), (b[0], b[1], BRIDGE_Z + .25), .6, .12, up=(0, 0, 1))
        for p, q in ((a, TRAYS[2][-1]), (b, TRAYS[3][0])):
            s.tube_path([(p[0], p[1], TRAY_Z + .15), (p[0] + .05, p[1] + .05, BRIDGE_Z - .5), (p[0], p[1], BRIDGE_Z + .3)], .12, 6)

# =====================================================================================================================
# Fence round the site (posts every 5 m, rails and two strands), its gate with a raised boom, the site sign, the wind
# sock, beacons, huts, cameras and safety signs.
FENCE_Y = -318.0


def crossing_x(edge, y):
    for a, b in zip(edge, edge[1:]):
        if a[1] >= y >= b[1]:
            t = (y - a[1]) / (b[1] - a[1])
            return a[0] + t * (b[0] - a[0])
    raise ValueError('Engine road does not cross the fence')


# Centre the fence opening on the completed road, leaving clearance beyond both kerbs.
road_extent = sorted(crossing_x(edge, FENCE_Y) for edge in main_edges)
GATE = (road_extent[0] - 1.2, road_extent[1] + 1.2)


def fence_line():
    dense = []
    for i in range(1440):
        a = math.tau * i / 1440
        x, y = CX + (SA - 3.0) * math.cos(a), CY + (SB - 2.0) * math.sin(a)
        dense.append((x, min(y, FENCE_Y)))
    k0 = min(range(len(dense)), key=lambda i: math.dist(dense[i], (GATE[1], FENCE_Y)) + (0 if dense[i][0] > GATE[1] else 99))
    ring = dense[k0:] + dense[:k0]
    ring = [(GATE[1], FENCE_Y)] + [p for p in reversed(ring)]                # clockwise from the gate's east post
    out, run = [ring[0]], 0.0
    for a, b in zip(ring, ring[1:]):
        run += math.dist(a, b)
        if b[1] >= FENCE_Y - 1e-6 and GATE[0] <= b[0] <= GATE[1]:
            break
        if run >= 5.0:
            out.append(b)
            run = 0.0
    out.append((GATE[0], FENCE_Y))
    return out


FENCE = fence_line()
with M.piece('Fence', 'GreySteel', distance=MID) as s:
    # Join the rails at their posts. Four continuous closed sweeps need caps only at the gate.
    for z, width in ((2.0, .05), (.25, .04), (1.0, .03), (1.55, .03)):
        w = width / 2
        s.sweep([(x, y, z) for x, y in FENCE], [(-w, -w), (w, -w), (w, w), (-w, w)], (0, 0, 1))
    for i, (a, b) in enumerate(zip(FENCE, FENCE[1:])):
        s.box((a[0] - .05, a[1] - .05, T0), (a[0] + .05, a[1] + .05, 2.1))
        s.beam((a[0], a[1], 2.1), (a[0] + .02, a[1] + .02, 2.45), .04, .04)           # barbed wire arm
        M.collider_box(((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, 1.0), (math.dist(a, b), .12, 2.1),
                       yaw=math.degrees(math.atan2(b[1] - a[1], b[0] - a[0])))
    b = FENCE[-1]
    s.box((b[0] - .05, b[1] - .05, T0), (b[0] + .05, b[1] + .05, 2.1))
with apiece('Gate', 'GreyPaint', distance=MID) as s:
    for x in GATE:
        with surf(s, 'Concrete'):
            s.box((x - .25, FENCE_Y - .25, T0), (x + .25, FENCE_Y + .25, .3))
        s.box((x - .1, FENCE_Y - .1, .3), (x + .1, FENCE_Y + .1, 2.4))
        M.collider_box((x, FENCE_Y, 1.2), (.5, .5, 2.4))
    # the boom stands up, pivoted on its post west of the road; its counterweight
    px = GATE[0] - .8
    s.box((px - .3, FENCE_Y + .3, T0), (px + .3, FENCE_Y + .9, 1.1))
    with surf(s, 'Hazard', along=(0, 0, 1)):
        s.beam((px, FENCE_Y + .6, 1.0), (px + 1.0, FENCE_Y + .6, 7.4), .1, .1, up=(0, 1, 0))
    with surf(s, 'DarkSteel'):
        s.box((px - .7, FENCE_Y + .45, .75), (px - .2, FENCE_Y + .75, 1.15))
    M.collider_box((px, FENCE_Y + .6, .55), (.6, .6, 1.1))
    with surf(s, 'Hazard', along=(1, 0, 0)):          # painted kerb stones beside the gate
        for x in (GATE[0] - .4, GATE[1] + .4):
            s.box((x - .2, FENCE_Y - 1.5, Z0 - .1), (x + .2, FENCE_Y + 1.5, .2))

# site sign west of the gate, facing arrivals
SG = lay.Frame((35.0, -312.5), 0.0)
with M.piece('SiteSign', 'CastConcrete', distance=FAR) as s:
    kit.lbox(s, SG, (-6.0, -.6, T0 - .2), (6.0, .6, 1.0))
    kit.lbox(s, SG, (-5.6, -.4, 1.0), (5.6, .4, 1.2))
kit.lcollider(M, SG, (-6.0, -.6, T0), (6.0, .6, 2.4))
with apiece('SiteSignLetters', 'SignBlue', distance=MID) as s:
    U.letters(s, 'ENGINE TEST SITE', SG.site(0, .1, 1.2), (-1, 0, 0), (0, 0, 1), .9, .12)
    with surf(s, 'SignWhite'):
        U.letters(s, 'OWW', SG.site(0, .6, .35), (-1, 0, 0), (0, 0, 1), .36, .04)
    with surf(s, 'DarkSteel'):
        for sg in (-1, 1):
            s.box((35.0 + 4.5 * sg - .25, -307.6, T0), (35.0 + 4.5 * sg + .25, -307.1, .25))
    with surf(s, 'Lamp'):
        for sg in (-1, 1):
            s.box((35.0 + 4.5 * sg - .18, -307.53, .25), (35.0 + 4.5 * sg + .18, -307.17, .28))
for sg in (-1, 1):
    M.light('spot', (35.0 + 4.5 * sg, -307.35, .3), dir=(-4.5 * sg, -5.0, 1.6), range=12, outer=45, inner=28, intensity=500,
            color=(1, .93, .82), when='night')

# safety signs on the gate posts and at the farm, the cells, the stands
SIGNS = [((GATE[0] - .1, FENCE_Y + .11, 1.5), 90, 'Danger'), ((GATE[1] + .1, FENCE_Y + .11, 1.5), 90, 'HearingProtection'),
         ((GATE[1] + 5.0, FENCE_Y + .07, 1.4), 90, 'HardHat'), ((99.0, -327.5, 1.4), 90, 'Cryogenic'),
         ((-12.0, -385.0, 1.4), 90, 'HearingProtection'), ((76.0, -380.8, 1.4), 90, 'Danger'),
         ((106.0, -353.8, 1.4), 90, 'Danger'), ((76.5, -386.0, 1.6), 0, 'HighVoltage')]
with M.piece('SafetySigns', 'Signs', distance=NEAR) as s:
    for (x, y, z), yaw, name in SIGNS:
        a = math.radians(yaw)
        f = (math.cos(a), math.sin(a))
        sd = (-f[1], f[0])
        n0 = len(s.bm.faces)
        s.obox((x, y, z), (f[0] * .01, f[1] * .01, 0), (sd[0] * .3, sd[1] * .3, 0), (0, 0, .3))
        s.bm.faces.ensure_lookup_table()
        new = [s.bm.faces[i] for i in range(n0, len(s.bm.faces))]
        front = [fc for fc in new if (fc.calc_center_median()[0] - x) * f[0] + (fc.calc_center_median()[1] - y) * f[1] > .005]
        s.cell_faces(front, name, mode='fit', axis=(f[0], f[1], 0))
with apiece('SignPosts', 'Galvanised', distance=NEAR) as s:
    for (x, y, z), yaw, name in SIGNS[3:7]:
        a = math.radians(yaw)
        s.box((x - math.cos(a) * .05 - .03, y - math.sin(a) * .05 - .03, T0), (x - math.cos(a) * .05 + .03, y - math.sin(a) * .05 + .03, z + .25))

# wind sock near the gate
WS = (30.0, -326.0)
with apiece('WindSock', 'DarkSteel', distance=MID) as s:
    with surf(s, 'Concrete'):
        s.box((WS[0] - .3, WS[1] - .3, T0), (WS[0] + .3, WS[1] + .3, .2))
    s.cylinder((WS[0], WS[1], .2), (WS[0], WS[1], 8.0), .08, 8, r1=.05)
    s.cylinder((WS[0], WS[1], 7.8), (WS[0] + .1, WS[1], 7.8), .2, 8)
    with surf(s, 'Windsock', along=(1, 0, 0)):
        s.cylinder((WS[0] + .1, WS[1], 7.8), (WS[0] + 3.3, WS[1] - .8, 7.2), .32, 10, r1=.14)
M.collider_cylinder((WS[0], WS[1], T0), (WS[0], WS[1], 8.0), .12)

# huts, beacons, cameras
for p, yaw in (((77.0, -387.0), 90), ((108.5, -350.0), 180), ((-8.0, -415.0), 90), ((115.0, -386.5), 180)):
    M.place('EngHut', (p[0], p[1], Z0 if (APRON1[0] <= p[0] <= APRON1[2] and APRON1[1] <= p[1] <= APRON1[3]) else T0), yaw)
for p in ((GATE[1] + 1.5, FENCE_Y - 1.2), (44.0, -372.0), (78.0, -383.0), (104.8, -356.0), (-14.8, -387.5), (120.0, -394.0)):
    M.place('EngBeacon', (p[0], p[1], Z0 if any(a[0] <= p[0] <= a[2] and a[1] <= p[1] <= a[3] for a in (APRON1, APRON2, APRON3)) else T0), 0)
    M.light('point', (p[0], p[1], 4.85), range=8, intensity=45, color=(1, .1, .04), when='night')


def aim(p, q):
    return math.degrees(math.atan2(q[1] - p[1], q[0] - p[0]))


CAMS = [((78.0, -428.0), (95.0, -405.0)), ((116.0, -426.0), (95.0, -405.0)), ((70.0, -404.0), (95.0, -400.0)),
        ((134.0, -386.0), (125.0, -368.0)), ((134.0, -350.0), (125.0, -368.0)),
        ((-27.0, -409.0), (-25.0, -392.0)), ((-38.5, -404.0), (-20.0, -392.0)), ((-15.0, -409.0), (-14.0, -392.0))]
for p, q in CAMS:
    on = any(a[0] <= p[0] <= a[2] and a[1] <= p[1] <= a[3] for a in (APRON1, APRON2, APRON3))
    M.place('EngCamBox', (p[0], p[1], Z0 if on else T0), aim(p, q))

# deck lamps on stand 1 lighting its legs at night, with their fixtures
with apiece('Stand1Lamps', 'DarkSteel', distance=MID) as s:
    for x in (LW[0] + .6, LE[1] - .6):
        s.box((x - .3, LEG_Y[0] + .3, DECK1), (x + .3, LEG_Y[0] + .8, DECK1 + .5))
        with surf(s, 'Lamp'):
            s.box((x - .25, LEG_Y[0] + .26, DECK1 + .08), (x + .25, LEG_Y[0] + .3, DECK1 + .42))
for x in (LW[0] + .6, LE[1] - .6):
    M.light('spot', (x, LEG_Y[0] + .2, DECK1 + .25), dir=(0, -.5, -1.0), range=40, outer=40, inner=25, intensity=2500,
            color=(1, .9, .75), when='night')
for xc in cells[1:2]:
    M.light('point', (xc, BACK - .9, CELL_H - .3), range=7, intensity=120, color=(1, .9, .75), when='night')

# =====================================================================================================================
# Overlays (blended): scorch and soot round every stand, stains and oil on the aprons, tyre tracks, the stand numbers,
# the observation line across the road.
with M.piece('Decals', 'PadDecals', distance=MID) as s:
    # stand 1: soot up the portal's inner faces and under the lintel, scorch out along the spillway
    for x, nx in ((LW[1] + .0, 1), (LE[0] - .0, -1)):
        decal_quad(s, 'SootWall', (x, -400.0, 10.0), (0, 0, 1), 18.0, LEG_Y[1] - LEG_Y[0] - .4, normal=(nx, 0, 0), lift=.03)
    decal_quad(s, 'SootWall', (95.0, LEG_Y[0] - .6, LINTEL_Z - .8), (1, 0, 0), LE[0] - LW[1] - .2, 1.4, normal=(0, -1, 0), lift=.03)
    for x in (LW[0] + 3.0, LE[1] - 3.0):
        decal_quad(s, 'SootWall', (x, LEG_Y[0], 6.0), (0, 0, 1), 11.0, 5.0, normal=(0, -1, 0), lift=.03)
    spill_top = BUCKET_FLOOR + PL
    decal_quad(s, 'SootFloor', (95.0, (SPILL[2] + SPILL[3]) / 2, spill_top), (0, -1, 0), SPILL[2] - SPILL[3], 9.6, lift=.02)
    scorch_fan(s, (95.0, SPILL[2], spill_top), (0, -1, 0), 14.0, 9.8, lift=.03)
    for sg in (-1, 1):
        scorch_fan(s, (95.0 + 7.8 * sg, -407.5, Z0), (sg * .5, -1, 0), 10.0, 9.0, lift=.02)
    # weathering: rust run from the pipe clamps, grime up from the feet of the legs, streaks under the deck's edge
    for x in (86.0, 104.0):
        for z in (7.0, 14.0, 21.0):
            decal_quad(s, 'Stain1', (x + .9, LEG_Y[0], z - 1.6), (1, 0, 0), 1.0, 3.0, normal=(0, -1, 0), lift=.02)
    for (xa, xb) in (LW, LE):
        for y, ny in ((LEG_Y[0], -1), (LEG_Y[1], 1)):
            decal_quad(s, 'SootWall', ((xa + xb) / 2, y, 1.6), (0, 0, 1), 3.2, xb - xa + 1.0, normal=(0, ny, 0), lift=.025)
            for k in range(3):
                x = RNG.uniform(xa + .6, xb - .6)
                decal_quad(s, 'Stain1', (x, y, DECK1 - 2.5 - RNG.uniform(0, 6)), (ny * -1, 0, 0), RNG.uniform(.8, 1.6),
                           RNG.uniform(3.0, 6.0), normal=(0, ny, 0), lift=.022 + .002 * k)
    # stand 2: scorch from the nozzle to the blast wall, soot up the wall's face
    scorch_fan(s, (128.0, S2Y, Z0), (1, 0, 0), 18.0, 18.0, lift=.025)
    decal_quad(s, 'SootFloor', (134.0, S2Y, Z0), (1, 0, 0), 12.0, 3.0, lift=.03)
    decal_quad(s, 'SootWall', (147.3, S2Y, 5.0), (.252, 0, .968), 9.0, 18.0, normal=(-.968, 0, .252), lift=.04)
    decal_quad(s, 'SootWall', (TB[1], S2Y, 3.2), (0, 0, 1), 6.0, 8.0, normal=(1, 0, 0), lift=.04)
    # stand 3: soot out of each cell's mouth, scorch on the apron
    for xc in cells:
        decal_quad(s, 'SootWall', (xc, BACK, 2.2), (0, 0, 1), 4.0, CELL_W - .2, normal=(0, -1, 0), lift=.03)
        scorch_fan(s, (xc, FRONT, Z0), (0, -1, 0), 14.0, 8.0, lift=.02 + .002 * cells.index(xc))
        decal_quad(s, 'SootFloor', (xc, (BACK + FRONT) / 2 - .5, Z0), (0, -1, 0), CELL_D + 1.0, 3.0, lift=.03)
    # stains, patches, oil on the aprons; tyre tracks on the roads
    for k, (x0, y0, x1, y1) in enumerate((APRON1, APRON2, APRON3) * 3):
        for _ in range(3):
            x, y = RNG.uniform(x0 + 3, x1 - 3), RNG.uniform(y0 + 3, y1 - 3)
            name = RNG.choice(['Stain0', 'Stain0', 'Patch', 'Oil', 'Stain1'])
            a = math.radians(RNG.uniform(0, 180))
            size = RNG.uniform(2.0, 5.0)
            decal_quad(s, name, (x, y, Z0), (math.cos(a), math.sin(a), 0), size, size * RNG.uniform(.6, 1.0), lift=.01 + .0015 * (k % 4))
    for name, pts in road_lines.items():
        for a, b in zip(pts[::2], pts[2::2]):
            d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
            decal_quad(s, 'Tyres', ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, Z0), d, math.dist(a, b) + .5, 2.4, lift=.012)
    # bunker: rust and grime on the back wall
    nn = F.vec(-1, 0)
    for v in (-4.0, -1.0, 2.6):
        decal_quad(s, 'Stain1', F.site(-IU - WT_, v, 2.2), (-nn[1], nn[0], 0), 1.2, 2.4, normal=(nn[0], nn[1], 0), lift=.02)
    decal_quad(s, 'SootWall', F.site(-IU - WT_, -1.0, .8), (0, 0, 1), 1.6, 10.0, normal=(nn[0], nn[1], 0), lift=.025)
    # stand numbers on the aprons, readable from the road
    decal_quad(s, 'Digit1', (84.0, -384.5, Z0), (1, 0, 0), 3.0, 3.0, lift=.026)
    decal_quad(s, 'Digit2', (112.0, -357.5, Z0), (1, 0, 0), 3.0, 3.0, lift=.026)
    decal_quad(s, 'Digit3', (-18.5, -408.5, Z0), (1, 0, 0), 3.0, 3.0, lift=.026)
    # observation line across the main road: visitors stop here during a firing
    p = road_lines['Main'][len(road_lines['Main']) // 2]
    q = road_lines['Main'][len(road_lines['Main']) // 2 + 1]
    d = lay.norm((q[0] - p[0], q[1] - p[1], 0))
    sd = (-d[1], d[0], 0)
    decal_quad(s, 'HazardLine', (p[0], p[1], Z0), sd, RW - .4, .5, lift=.02)
    decal_quad(s, 'WhiteLine', (p[0] - d[0] * .8, p[1] - d[1] * .8, Z0), sd, RW - .4, .2, lift=.02)
    decal_quad(s, 'YellowLine', (55.5, -369.0, Z0), (0, 1, 0), 8.0, .16, lift=.02)

# =====================================================================================================================
M.visit('engines', 'Engine testing site', (54.0, -326.0, Z0), -90)
M.visit('engine-stand-1', 'Engine stand 1', (86.0, -396.0, DECK1), -20)
M.visit('engine-stand-2', 'Engine stand 2', (124.0, -376.5, Z0), 80)
M.visit('engine-stand-3', 'Engine stand 3', (-20.0, -404.0, Z0), 90)
