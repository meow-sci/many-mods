"""Module science: the Science Center, where experiments run and rovers and probes are built.

Frame: u toward the entrance (east), v to its left (north), z up; the floor at floorZ. Everything inside the bubble but
its shell:

* The heart: a glass-walled clean room (22 x 16 m) on a white epoxy floor under a ceiling of filter panels and glowing
  light strips, entered through an airlock (gowning room with suits on hooks and a shoe bench, then an air shower). A
  gantry crane runs above it; its hook hangs through the ceiling's slot. Builds in progress: the big six-wheeled rover on
  its work stand (one wheel off, electronics box open), a small four-wheeled rover nearly done, a deep-space probe on its
  rotation fixture (half wrapped in gold foil, one wing folded, its high-gain dish being lowered on), the other wing on a
  gravity-offload rig, a lander with two of three legs on. Around them an access platform, an optical bench, test
  benches with monitors, trolleys, racks, cable reels, cases.
* Open labs around it: chemistry (fume hoods, island benches, glassware), a plant growth lab (racks under pink-white
  light), an electronics workshop and 3D printers behind a partition, a thermal vacuum chamber with its door open, a
  vibration table, a sample lab (microscopes, glove box, meteorites in cases), an engine test model, whiteboards.
* The rover test yard (south-east): red sand with rocks, a ramp and a step, wheel tracks, a test rover, a fence, cameras
  on tripods, a control desk beside it.
* The visitor side toward the entrance (east): a planet model, a rover wheel, a probe model in a case, information
  boards, benches, plants, a lecture corner.

Routes: the strip from the doorway to Mission Control (north-west) along the clean room's north side to the visitor side
is kept clear (check.py's walk), and so are the ways round the clean room, into it through the airlock, and to each lab.
Hero objects are on the Builds atlas (science_builds.py, baked by bake.py); props in science_props.py.
Photographs: art/reference/complex/clean-room/, mission-control/, amazon-spheres/, materials/."""
import math

import kit
import science_builds as SB
import science_kit as sk
import science_props
from kit import Module, layout as lay
from science_kit import at, lp
from interior_panels import panel

M = Module('science')
# Keep the original bake's random sequence for the rock and plant geometry and the yard collider rotations.
M.rng.seed(27905)
B = lay.BUBBLES['science']
S = B.frame
F0 = lay.FLOOR
YAW = math.degrees(S.a)
RNG = M.rng
CU, CV, CL, CW = -2.0, 0.0, 22.0, 16.0               # clean room centre, length (u), width (v)
U0, U1, V0, V1 = CU - CL / 2, CU + CL / 2, CV - CW / 2, CV + CW / 2
CEIL = F0 + 5.6                                       # under side of the filter ceiling
RUNWAY = F0 + 7.2                                     # crane runway girders: bottom
AL = (U1, U1 + 5.0, -3.2, 3.2)                        # airlock: u0, u1, v0, v1
PROBE = (3.6, 0.0)
GLASS_T = .03

USED = {'WhitePaint': 'UsedWhitePaint', 'Aluminium': 'UsedAluminium', 'GreyPaint': 'UsedGreyPaint',
        'BluePaint': 'UsedBluePaint', 'YellowPaint': 'UsedYellowPaint'}           # test kit shows use (art.md, Wear)
FLIGHT = {'WhitePaint': 'FlightWhite', 'Aluminium': 'FlightAluminium', 'PanelPlates': 'FlightPlates'}   # faintest marks

science_props.build(M)


def P(u, v, z=None):
    return S.site(u, v, z)


def col(lo, hi):
    kit.lcollider(M, S, lo, hi)


def col_yaw(u, v, z0, size, yaw):
    """Box collider of size (along x, y, z) on the floor at (u, v), turned yaw degrees in the frame."""
    M.collider_box(P(u, v, z0 + size[2] / 2), size, yaw=YAW + yaw)


def col_cyl(u, v, z0, z1, r):
    M.collider_cylinder(P(u, v, z0), P(u, v, z1), r)


def place(prop, u, v, yaw=0.0, z=F0, scale=1.0, collider=True):
    M.place(prop, P(u, v, z), YAW + yaw, scale=scale, collider=collider)


# -- floor ---------------------------------------------------------------------------------------------------------------------------
M.slab('Floor', lay.floor_outline('science'), F0, .75, 'FloorConcrete')
with sk.piece(M, 'CleanFloor', 'EpoxyFloor', interior=True) as t:
    t.box((U0, V0, F0 - .02), (U1, V1, F0 + .006))
    t.box((AL[0], AL[2], F0 - .02), (AL[1], AL[3], F0 + .006))

# -- clean room: glass walls, white frame, filter ceiling, the crane above ---------------------------------------------------------
DOOR_E = (-1.0, 1.0)                                  # doorway in the east wall to the air shower
with M.piece('CleanRoom', 'Glass', interior=True, smooth=None) as s:
    for z0, z1, colli in ((F0 + .25, F0 + 3.0, True), (F0 + 3.1, CEIL, False)):
        for a, b in (((U0, V0), (U1, V0)), ((U0, V1), (U1, V1)), ((U0, V0), (U0, V1))):
            kit.glass_wall(M, s, P(*a), P(*b), z0, z1, t=GLASS_T, collider=colli, pane=3.7)
        for a, b in (((U1, V0), (U1, DOOR_E[0] - .1)), ((U1, DOOR_E[1] + .1), (U1, V1))):
            kit.glass_wall(M, s, P(*a), P(*b), z0, z1, t=GLASS_T, collider=colli, pane=3.7)
        if not colli:
            kit.glass_wall(M, s, P(U1, DOOR_E[0] - .1), P(U1, DOOR_E[1] + .1), z0, z1, t=GLASS_T, collider=False)
    # airlock walls: glass, a doorway in its east face
    for a, b in (((AL[0], AL[2]), (AL[1], AL[2])), ((AL[0], AL[3]), (AL[1], AL[3])),
                 ((AL[1], AL[2]), (AL[1], -1.1)), ((AL[1], 1.1), (AL[1], AL[3]))):
        kit.glass_wall(M, s, P(*a), P(*b), F0 + .2, F0 + 2.75, t=GLASS_T, pane=2.6)

POSTS_U = [U0 + CL * i / 6 for i in range(7)]
with M.piece('CleanRoomFrame', 'WhiteSteel', interior=True) as s:
    with sk.local(s) as t:
        for u in POSTS_U:
            for v in (V0, V1):
                main = u in (POSTS_U[0], POSTS_U[3], POSTS_U[6])
                w = .16 if main else .07
                t.box((u - w, v - w, F0), (u + w, v + w, (RUNWAY if main else CEIL + .25)))
        for v in (V0 + CW * i / 4 for i in range(1, 4)):           # end posts already inside the corner columns
            for u in (U0, U1):
                if u == U1 and DOOR_E[0] - .2 < v < DOOR_E[1] + .2:
                    continue
                t.box((u - .07, v - .07, F0), (u + .07, v + .07, CEIL + .25))
        for u in (U1,):
            for v in (DOOR_E[0] - .12, DOOR_E[1] + .12):
                t.box((u - .07, v - .07, F0), (u + .07, v + .07, CEIL))
            t.box((u - .07, DOOR_E[0] - .12, F0 + 2.3), (u + .07, DOOR_E[1] + .12, F0 + 2.5))       # door head
        # sills, kick plates, transoms and the head beam on the four walls
        for (a0, b0), (a1, b1) in (((U0, V0), (U1, V0)), ((U0, V1), (U1, V1)), ((U0, V0), (U0, V1)), ((U1, V0), (U1, V1))):
            horiz = b0 == b1
            for z0, z1, w, skip in ((F0, F0 + .25, .06, True), (F0 + 2.98, F0 + 3.12, .07, False), (CEIL, CEIL + .25, .12, False)):
                segs = [((a0, b0), (a1, b1))]
                if skip and not horiz and a0 == U1:
                    segs = [((U1, V0), (U1, DOOR_E[0] - .1)), ((U1, DOOR_E[1] + .1), (U1, V1))]
                for (p0, q0), (p1, q1) in segs:
                    if horiz:
                        t.box((p0, q0 - w, z0), (p1, q0 + w, z1))
                    else:
                        t.box((p0 - w, q0, z0), (p0 + w, q1, z1))
        # runway girders on the main posts, end stops
        for v in (V0, V1):
            t.box((U0 - .2, v - .25, RUNWAY), (U1 + .2, v + .25, RUNWAY + .7))
            t.box((U0 - .2, v - .3, RUNWAY + .7), (U1 + .2, v + .3, RUNWAY + .74))
        # ceiling grid of T-bars under the filter panels
        for i in range(int(CL / 2.2) + 1):
            u = U0 + i * CL / int(CL / 2.2)
            for v0, v1 in ((V0, -1.2), (1.2, V1)):
                t.box((u - .03, v0, CEIL - .05), (u + .03, v1, CEIL))
        for v in (-1.2, 1.2) + tuple(V0 + CW * i / 6 for i in range(1, 6)):
            if abs(v) < 1.15:
                continue
            t.box((U0, v - .03, CEIL - .05), (U1, v + .03, CEIL))
        # bridge: two box girders spanning the room at the probe, end trucks on the runways
        pu = PROBE[0]
        for du in (-.65, .65):
            t.box((pu + du - .18, V0 - .45, RUNWAY + .74), (pu + du + .18, V1 + .45, RUNWAY + 1.45))
        for v in (V0, V1):
            t.box((pu - 1.1, v - .35, RUNWAY + .74), (pu + 1.1, v + .35, RUNWAY + 1.2))
with M.piece('CleanCeiling', 'CeilingPanel', interior=True) as s:
    with sk.local(s) as t:
        for v0, v1 in ((V0, -1.2), (1.2, V1)):
            t.box((U0, v0, CEIL), (U1, v1, CEIL + .18))
        t.box((AL[0], AL[2], F0 + 2.75), (AL[1], AL[3], F0 + 2.9))
with sk.piece(M, 'CeilingLights', 'Builds', default='LampAlways', interior=True) as t:
    for i in range(5):
        u = U0 + 1.6 + i * (CL - 3.2) / 4
        for v in (-5.0, -2.6, 2.6, 5.0):
            t.box((u - 1.0, v - .14, CEIL - .03), (u + 1.0, v + .14, CEIL - .005))
    for u in (AL[0] + 3.0,):
        t.box((u - .8, -.14, F0 + 2.72), (u + .8, .14, F0 + 2.745))

# crane trolley over the probe and its hook block, hanging through the ceiling slot
with sk.piece(M, 'Crane', 'Builds', default='YellowPaint', remap=USED, interior=True) as t:
    with at(t, PROBE[0], 0, RUNWAY + 1.45, 90) as q:
        SB.crane_trolley(q, CW)
    with at(t, PROBE[0], PROBE[1], F0) as q:
        SB.hook_block(q, SB.PROBE_HOOK_Z, RUNWAY + 1.45 - F0)
    with t.surface('StencilYellow'):
        for v in (V0 - .46, V1 + .45):
            t.box((PROBE[0] - .5, v, RUNWAY + .85), (PROBE[0] + .5, v + .01, RUNWAY + 1.3))

# -- airlock: gowning room, then the air shower ---------------------------------------------------------------------------------------
ASH = (AL[0] + .15, AL[0] + 2.15, -1.1, 1.1)          # air shower booth: u0, u1, v0, v1 (outer)
with sk.piece(M, 'AirShower', 'Builds', default='Stainless', interior=True) as t:
    u0, u1, v0, v1 = ASH
    for v in (v0, v1 - .08):
        t.box((u0, v, F0), (u1, v + .08, F0 + 2.3))
        with t.surface('Perforated'):
            t.box((u0 + .3, v - .01 if v > 0 else v + .08, F0 + .5), (u1 - .3, v + .09 if v > 0 else v + .09, F0 + 2.0))
    t.box((u0, v0, F0 + 2.3), (u1, v1, F0 + 2.45))
    for u in (u0, u1 - .1):
        t.box((u, v0, F0), (u + .1, v0 + .12, F0 + 2.3))
        t.box((u, v1 - .12, F0), (u + .1, v1, F0 + 2.3))
        t.box((u, v0, F0 + 2.1), (u + .1, v1, F0 + 2.3))
    with t.surface('Grille'):
        t.box((u0 + .3, v0 + .2, F0 + 2.29), (u1 - .3, v1 - .2, F0 + 2.3))
    with t.surface('LampAlways'):
        t.box((u1 - .02, -.15, F0 + 2.32), (u1 + .02, -.02, F0 + 2.42))
    with t.surface('WarningLight'):
        t.box((u1 - .02, .02, F0 + 2.32), (u1 + .02, .15, F0 + 2.42))
    with t.surface('PlasticGrey'):
        t.box((u1 + .02, 1.25, F0 + 1.0), (u1 + .08, 1.45, F0 + 1.3))            # push button panel
for v in (ASH[2], ASH[3] - .08):
    col((ASH[0], v, F0), (ASH[1], v + .08, F0 + 2.45))
with sk.piece(M, 'Gowning', 'Props', interior=True, cell='PaintedWhiteMetal') as t:
    # shoe bench along the south wall, a boot cover dispenser, the hook rail on the north wall
    with t.cell('Oak'):
        t.box((AL[0] + 2.5, AL[2] + .15, F0 + .26), (AL[1] - .3, AL[2] + .5, F0 + .3))
    for u in (AL[0] + 2.6, AL[1] - .4):
        t.box((u - .03, AL[2] + .17, F0), (u + .03, AL[2] + .48, F0 + .26))
    t.box((AL[0] + 2.5, AL[3] - .12, F0 + 1.3), (AL[1] - .2, AL[3] - .06, F0 + 1.34))
    t.box((AL[1] - .5, AL[2] + .02, F0 + .7), (AL[1] - .2, AL[2] + .12, F0 + 1.1))
    with t.cell('SafetyBlue'):
        t.box((AL[1] - .48, AL[2] + .11, F0 + .74), (AL[1] - .22, AL[2] + .13, F0 + 1.06))
    with t.cell('WhitePlastic'):                                                      # tacky mats at both doors
        t.box((AL[0] + 2.3, -.9, F0 + .006), (AL[0] + 3.3, .9, F0 + .012))
        t.box((U1 - 1.2, -.9, F0 + .006), (U1 - .2, .9, F0 + .012))
        t.box((AL[1] + .2, -.9, F0), (AL[1] + 1.2, .9, F0 + .008))
for k in range(5):
    place('CleanSuit', AL[0] + 2.75 + .45 * k, AL[3] - .08, -90)

# -- builds in progress -----------------------------------------------------------------------------------------------------------------
BIG = (-7.4, -3.9)
SMALL = (-8.6, 4.6)
LANDER = (5.6, -4.9)
WING = (-1.9, 5.6)
with sk.piece(M, 'RoverBig', 'Builds', default='WhitePaint', remap=FLIGHT, interior=True) as t:
    with at(t, BIG[0], BIG[1], F0, 0) as q:
        SB.rover_big(q, RNG)
col((BIG[0] - 1.45, BIG[1] - 1.4, F0), (BIG[0] + 1.45, BIG[1] + 1.4, F0 + 1.2))
col((BIG[0] - .95, BIG[1] - 2.45, F0), (BIG[0] + .95, BIG[1] - 1.25, F0 + .2))
col((BIG[0] - 2.2, BIG[1] + .5, F0), (BIG[0] - 1.5, BIG[1] + 1.2, F0 + .5))
with sk.piece(M, 'RoverSmall', 'Builds', default='Aluminium', remap=FLIGHT, interior=True) as t:
    with at(t, SMALL[0], SMALL[1], F0, 0) as q:
        SB.rover_small(q, RNG)
col((SMALL[0] - .8, SMALL[1] - .85, F0), (SMALL[0] + .8, SMALL[1] + .85, F0 + .8))
with sk.piece(M, 'Probe', 'Builds', default='WhitePaint', remap=FLIGHT, interior=True) as t:
    with at(t, PROBE[0], PROBE[1], F0, 0) as q:
        SB.probe(q, RNG)
col((PROBE[0] - 1.45, PROBE[1] - .97, F0), (PROBE[0] + 1.45, PROBE[1] + .97, F0 + .35))
col_cyl(PROBE[0], PROBE[1], F0, F0 + 2.85, 1.07)
with sk.piece(M, 'WingRig', 'Builds', default='WhitePaint', remap=FLIGHT, interior=True) as t:
    with at(t, WING[0], WING[1], F0, 0) as q:
        end = SB.wing_rig(q, RNG)
col((WING[0] - .5, WING[1] - 1.0, F0), (WING[0] + end + .5, WING[1] + 1.0, F0 + 1.1))
with sk.piece(M, 'Lander', 'Builds', default='Aluminium', remap=FLIGHT, interior=True) as t:
    with at(t, LANDER[0], LANDER[1], F0, 0) as q:
        SB.lander(q, RNG)
col_cyl(LANDER[0], LANDER[1], F0, F0 + 1.9, 1.0)
for a in (30, 150):
    x, y = lp(LANDER[0], LANDER[1], 0, 1.55 * math.cos(math.radians(a)), 1.55 * math.sin(math.radians(a)))
    col_cyl(x, y, F0, F0 + .45, .22)
col((LANDER[0] - 2.35, LANDER[1] - 1.12, F0), (LANDER[0] - 1.05, LANDER[1] - .58, F0 + .5))
with sk.piece(M, 'CleanKit', 'Builds', default='Aluminium', remap=USED, interior=True) as t:
    with at(t, BIG[0] - .5, BIG[1] + 2.35, F0, 0) as q:                     # access platform on the rover's north side
        SB.access_platform(q, RNG)
    with at(t, -4.6, 6.85, F0, 0) as q:
        SB.optical_bench(q, RNG)
col((BIG[0] - 2.1, BIG[1] + 1.93, F0), (BIG[0] + .75, BIG[1] + 2.77, F0 + 1.9))
col((-5.45, 6.4, F0), (-3.75, 7.3, F0 + .62))

# floor tape round the work zones (yellow), keep-clear hatching under the hook
def tape_rect(q, u0, v0, u1, v1, w=.05, cell='SafetyYellow'):
    for a, b, c, d in ((u0, v0, u1, v0 + w), (u0, v1 - w, u1, v1), (u0, v0, u0 + w, v1), (u1 - w, v0, u1, v1)):
        panel(q, cell, ((a + c) / 2, (b + d) / 2, F0 + .009), ((c - a) / 2, 0, 0), (0, (d - b) / 2, 0))


with sk.piece(M, 'FloorTape', 'Props', interior=True, cell='SafetyYellow') as t:
    tape_rect(t, BIG[0] - 2.4, BIG[1] - 2.7, BIG[0] + 2.2, BIG[1] + 3.0)
    tape_rect(t, SMALL[0] - 1.6, SMALL[1] - 1.3, SMALL[0] + 1.6, SMALL[1] + 1.3)
    tape_rect(t, LANDER[0] - 2.5, LANDER[1] - 1.9, LANDER[0] + 1.9, LANDER[1] + 1.4)
    tape_rect(t, PROBE[0] - 1.9, PROBE[1] - 1.9, PROBE[0] + 1.9, PROBE[1] + 1.9, w=.12, cell='HazardBands')
    tape_rect(t, WING[0] - .7, WING[1] - 1.2, WING[0] + 6.6, WING[1] + 1.2, cell='SafetyRed')

# benches, racks, trolleys, reels and cases round the builds
place('Workbench', -1.2, V0 + .75, 0)
place('Workbench', 1.1, V0 + .75, 0)
place('Workbench', U0 + .75, -.6, 90)
place('Rack', U0 + .45, -3.6, 0)
place('Rack', U0 + .45, -4.5, 0)
place('Rack', U0 + .45, -5.4, 0)
place('Rack', 7.9, V1 - .45, -90)
place('ToolTrolley', -4.9, -6.4, 80)
place('ToolTrolley', 1.0, -2.6, 20)
place('ToolTrolley', -10.6, 1.8, -95)
place('CableReel', -10.6, -1.6, 30)
place('CableReel', 7.3, 2.9, -10)
place('CableReel', -1.2, 2.2, 75)
place('CompCase', U0 + .5, 6.9, 90)
place('CompCase', U0 + .5, 6.9, 90, z=F0 + .3)
place('CompCase', U0 + .5, 7.5, 95)
place('CompCase', 8.1, -2.6, 180)
place('CompCase', 8.1, -3.3, 170)
place('CompCase', 2.4, -7.1, 0)
place('Stool', -1.6, V0 + 1.5, 0)
place('Stool', .7, V0 + 1.6, 0)
for u, v, yaw in ((-1.6, V0 + .75, 0), (1.3, V0 + .75, 0), (U0 + .75, -.2, 90)):
    place('PartTray', u, v, yaw + RNG.uniform(-10, 10), z=F0 + science_props.BENCH_Z, collider=False)
place('PartTray', -.4, V0 + .7, 12, z=F0 + science_props.BENCH_Z, collider=False)
place('PartTray', U0 + .8, -1.3, 80, z=F0 + science_props.BENCH_Z, collider=False)

# test monitors: on the benches (low), and on rolling stands beside the builds (big)
MONITORS = []                                         # (u, v, z_base, yaw, screen cell, big)
MONITORS += [(-1.0, V0 + .95, F0 + science_props.BENCH_Z, 90, 'Spectrum', False),
             (-.4, V0 + .9, F0 + science_props.BENCH_Z, 95, 'Checklist', False),
             (1.4, V0 + .95, F0 + science_props.BENCH_Z, 88, 'PowerGrid', False),
             (U0 + .95, -.9, F0 + science_props.BENCH_Z, 0, 'CadRover', False),
             (BIG[0] + 1.9, BIG[1] - 1.5, F0, 150, 'TextConsole', True),
             (SMALL[0] + 1.6, SMALL[1] - 1.2, F0, -150, 'CodeEditor', True),
             (PROBE[0] - 2.2, -2.3, F0, 30, 'Trajectory', True)]

# -- open labs ------------------------------------------------------------------------------------------------------------------------------
# a partition north of the route: chemistry and plants on its south face, electronics and printers on its north face
WALL_V = 22.0
with M.piece('Partitions', 'PaintedWall', interior=True) as s:
    with sk.local(s) as t:
        t.box((-7.0, WALL_V - .08, F0), (11.0, WALL_V + .08, F0 + 2.4))
        t.box((-25.0, -21.0, F0), (-17.5, -20.84, F0 + 2.4))                          # behind the vibration table
col((-7.0, WALL_V - .08, F0), (11.0, WALL_V + .08, F0 + 2.4))
col((-25.0, -21.0, F0), (-17.5, -20.84, F0 + 2.4))
with M.piece('PartitionTrim', 'GreySteel', interior=True) as s:
    with sk.local(s) as t:
        t.box((-7.05, WALL_V - .1, F0 + 2.4), (11.05, WALL_V + .1, F0 + 2.46))
        t.box((-7.05, WALL_V - .1, F0), (11.05, WALL_V + .1, F0 + .1))
        t.box((-25.05, -21.02, F0 + 2.4), (-17.45, -20.82, F0 + 2.46))

# chemistry: fume hoods on the partition, two island benches, a safety shower and eye wash
for u in (-5.6, -4.1, -2.6):
    place('FumeHood', u, WALL_V - .08 - .375, -90)
with M.piece('LabGlass', 'Glass', interior=True, smooth=None) as s:
    with sk.local(s) as t:
        for u in (-5.6, -4.1, -2.6):
            x, y = lp(u, WALL_V - .08 - .375, -90, .33, 0)
            t.box((u - .55, y - .01, F0 + 1.04), (u + .55, y + .01, F0 + 1.31))          # sashes
        # glove box front and sample case glass (south)
        t.box((-7.6, -14.05, F0 + .72), (-6.0, -14.0, F0 + 1.22))
        for u in (-12.4, -10.2):
            t.box((u - .55, -17.95, F0 + .75), (u + .55, -17.05, F0 + 1.25))
        t.box((19.6, 12.6, F0 + .9), (20.4, 13.4, F0 + 1.6))                            # probe model case
for u in (-4.9, -2.0):
    for v in (17.3, 14.6):
        place('LabIsland', u, v, 90)
        for k in (-.6, .5):
            x, y = lp(u, v, 90, (-.25 if k < 0 else .25), k)
            place('Glassware', x, y, RNG.uniform(0, 360), z=F0 + science_props.BENCH_Z, collider=False)
for u, v, yaw in ((-4.6, 16.4, 0), (-2.3, 18.2, 180), (-1.7, 13.6, 30)):
    place('Stool', u, v, yaw)
with sk.piece(M, 'LabFittings', 'Props', interior=True, cell='SafetyYellow') as t:
    with at(t, -6.75, 19.6, F0) as q:                                                 # safety shower and eye wash
        q.box((-.05, -.05, 0), (.05, .05, 2.1))
        q.box((-.05, -.05, 2.05), (.4, .05, 2.12))
        q.cylinder((.4, 0, 2.0), (.4, 0, 2.08), .14, 8)
        q.box((-.03, -.04, 1.4), (.03, .04, 1.65))
        with q.cell('SafetyRed'):
            q.box((-.15, -.15, 0), (.15, .15, .02))
        with q.cell('BrushedSteel'):
            q.cylinder((.12, 0, .8), (.12, 0, .86), .12, 8)
    with at(t, 0.9, 18.3, F0) as q:                                                   # sink bench at the island end
        with q.cell('PaintedWhiteMetal'):
            q.box((-.4, -.6, 0), (.4, .6, .57))
        with q.cell('BlackPlastic'):
            q.box((-.42, -.62, .57), (.42, .62, .6))
        with q.cell('BrushedSteel'):
            q.box((-.25, -.3, .5), (.25, .3, .601))
            q.beam((-.3, 0, .6), (-.3, 0, .9), .03, .03, up=(1, 0, 0))
            q.beam((-.3, 0, .9), (-.1, 0, .85), .03, .03, up=(0, 0, 1))
col((.5, 17.7, F0), (1.3, 18.9, F0 + .6))

# plant growth lab: racks under pink-white light, a potting bench
for i, u in enumerate((3.2, 5.0, 6.8, 8.6)):
    place('GrowRack', u, 17.4, 0)
place('Workbench', 6.0, 13.4, 0)
with sk.piece(M, 'Seedlings', 'Builds', default='PlasticBlack', interior=True) as t:
    for k in range(4):
        u = 5.25 + .5 * k
        t.box((u - .2, 13.2, F0 + .6), (u + .2, 13.6, F0 + .66))
        with t.surface('LeafGreen'):
            for j in range(3):
                c = (u - .12 + .12 * j, 13.4 + RNG.uniform(-.1, .1))
                t.hull([(c[0] + .07 * math.cos(a), c[1] + .07 * math.sin(a), F0 + .66) for a in (0, 2.1, 4.2)]
                       + [(c[0], c[1], F0 + .66 + RNG.uniform(.06, .12))])

# electronics workshop and printers, north of the partition
for u in (-5.6, -3.4, -1.2):
    place('Workbench', u, WALL_V + .5, 0)
for u in (3.2, 5.4):
    place('Workbench', u, WALL_V + .5, 0)
for k, u in enumerate((2.6, 3.5, 4.8, 5.8)):
    place('Printer3D', u, WALL_V + .45, -90 + RNG.uniform(-4, 4), z=F0 + science_props.BENCH_Z, collider=False)
for u in (-6.0, -4.9, -3.0, -1.6):
    place('PartTray', u, WALL_V + .45, RNG.uniform(-20, 20), z=F0 + science_props.BENCH_Z, collider=False)
for u, yaw in ((-5.4, 90), (-3.2, 90), (-1.0, 80)):
    place('Chair', u, WALL_V + 1.3, -90 + yaw - 90)
place('Rack', -8.0, 25.0, 0)
place('Rack', -8.0, 25.8, 0)
place('Rack', 8.6, 25.0, 180)
place('CompCase', 7.4, 26.6, 10)
place('CompCase', 7.4, 26.6, 4, z=F0 + .3)
place('Whiteboard', 1.0, 27.5, -90)
MONITORS += [(-5.9, WALL_V + .25, F0 + science_props.BENCH_Z, -90, 'CodeEditor', False),
             (-3.7, WALL_V + .25, F0 + science_props.BENCH_Z, -90, 'Spectrum', False),
             (-1.2, WALL_V + .25, F0 + science_props.BENCH_Z, -90, 'TextConsole', False),
             (4.4, WALL_V + .25, F0 + science_props.BENCH_Z, -90, 'CadRover', False)]
with sk.piece(M, 'Workshop', 'Props', interior=True, cell='GreyPlastic') as t:
    for u in (-5.0, -2.8):                                                           # oscilloscopes, a soldering station
        with at(t, u, WALL_V + .3, F0 + science_props.BENCH_Z, -90) as q:
            q.box((-.12, -.18, 0), (.12, .18, .16))
            with q.cell('Gauges', axis=(1, 0, 0)):
                q.box((.12, -.16, .02), (.125, .16, .14))
    with at(t, -.6, WALL_V + .35, F0 + science_props.BENCH_Z, -90) as q:
        q.box((-.08, -.1, 0), (.08, .1, .07))
        with q.cell('Chrome'):
            q.cylinder((0, .12, 0), (0, .12, .12), .015, 6)

# -- west: thermal vacuum chamber, vibration table ------------------------------------------------------------------------------
CH = (-23.6, -3.6)
with sk.piece(M, 'ChamberShell', 'WhiteSteel', interior=True, smooth=40) as shell, \
        sk.piece(M, 'Chamber', 'Builds', default='GreyPaint', remap=USED, interior=True) as parts:
    with at(shell, CH[0], CH[1], F0) as qs, at(parts, CH[0], CH[1], F0) as qp:
        CZ = SB.chamber(qs, qp, RNG)
M.collider_cylinder(P(CH[0] - 5.95, CH[1], F0 + CZ), P(CH[0] + .1, CH[1], F0 + CZ), 2.08)
col((CH[0] - 5.0, CH[1] - 1.6, F0), (CH[0] - .6, CH[1] + 1.6, F0 + 1.0))
col((CH[0] + .05, CH[1] - 1.0, F0), (CH[0] + .85, CH[1] + 1.0, F0 + .3))
col((CH[0] - 1.6, CH[1] - 3.55, F0), (CH[0] - .4, CH[1] - 2.65, F0 + 1.0))
# the open door: a thin box along its face
a = math.radians(105)
dc = lp(CH[0], CH[1], 0, .4 * math.cos(a) + 2.35 * math.sin(a), .4 * math.sin(a) - 2.35 * math.cos(a) + 2.35)
M.collider_box(P(dc[0], dc[1], F0 + CZ), (.6, 4.3, 4.3), yaw=YAW + 105)
SH = (-21.2, -16.6)
with sk.piece(M, 'Shaker', 'Builds', default='GreyPaint', remap=USED, interior=True) as t:
    with at(t, SH[0], SH[1], F0, 0) as q:
        SB.shaker(q, RNG)
col((SH[0] - 1.0, SH[1] - .95, F0), (SH[0] + 1.0, SH[1] + .95, F0 + 1.8))
place('Rack', -23.8, -19.6, 90)
place('Rack', -23.0, -19.6, 90)
place('Workbench', -18.0, -19.9, 0)
MONITORS += [(-18.3, -20.0, F0 + science_props.BENCH_Z, 90, 'Spectrum', False),
             (-17.5, -20.05, F0 + science_props.BENCH_Z, 95, 'Radar', False),
             (CH[0] + 1.6, CH[1] - 3.3, F0, 80, 'PowerGrid', True)]
place('Chair', -17.9, -19.1, -90)
place('CableReel', -19.4, -14.2, 40)

# -- south: sample lab, engine, whiteboards, yard control desk -------------------------------------------------------------------
for u in (-13.2, -11.0):
    place('Workbench', u, -13.4, 0)
    place('Microscope', u - .4, -13.5, 180 + RNG.uniform(-10, 10), z=F0 + science_props.BENCH_Z, collider=False)
    place('Stool', u - .4, -12.7, 0)
place('PartTray', -10.5, -13.5, 20, z=F0 + science_props.BENCH_Z, collider=False)
with sk.piece(M, 'SampleLab', 'Builds', default='Stainless', remap=USED, interior=True) as t:
    # glove box on its stand: steel box, glass front (LabGlass), two glove ports with gloves inside
    t.box((-7.7, -14.85, F0 + .62), (-5.9, -14.05, F0 + 1.3))
    with t.surface('GreyPaint'):
        for u in (-7.6, -6.0):
            for v in (-14.75, -14.15):
                t.box((u - .04, v - .04, F0), (u + .04, v + .04, F0 + .62))
        t.box((-7.7, -14.85, F0 + .25), (-5.9, -14.05, F0 + .28))
    with t.surface('RubberBlack'):
        for u in (-7.2, -6.4):
            t.cylinder((u, -14.0, F0 + .9), (u, -13.96, F0 + .9), .1, 10)
            t.cylinder((u, -14.05, F0 + .9), (u + .05, -14.45, F0 + .75), .06, 8, r1=.045)
    with t.surface('BareSteel'):
        t.cylinder((-5.9, -14.45, F0 + .9), (-5.6, -14.45, F0 + .9), .12, 10)     # transfer lock
    with t.surface('Basalt'):                                                     # a sample inside, and meteorites in the cases
        t.hull([(-6.95 + .08 * math.cos(a), -14.5 + .06 * math.sin(a), F0 + .66 + .05 * (k % 2)) for k, a in
                enumerate((0, 1.3, 2.4, 3.6, 4.8, 5.7))])
        for u in (-12.4, -10.2):
            for k in range(3):
                c = (u - .3 + .3 * k + RNG.uniform(-.05, .05), -17.5 + RNG.uniform(-.15, .15))
                r = RNG.uniform(.07, .13)
                t.hull([(c[0] + r * math.cos(a) * RNG.uniform(.7, 1), c[1] + r * math.sin(a) * RNG.uniform(.7, 1),
                         F0 + .78 + RNG.uniform(0, r)) for a in (0, 1, 2, 3.1, 4.2, 5.2)] + [(c[0], c[1], F0 + .76)])
    with t.surface('Wood'):                                                       # case plinths
        for u in (-12.4, -10.2):
            t.box((u - .6, -18.0, F0), (u + .6, -17.0, F0 + .75))
    with t.surface('StencilGrey'):
        for u in (-12.4, -10.2):
            t.box((u - .35, -18.01, F0 + .45), (u + .35, -18.0, F0 + .6))
col((-7.75, -14.9, F0), (-5.85, -14.0, F0 + 1.3))
for u in (-12.4, -10.2):
    col((u - .6, -18.0, F0), (u + .6, -17.0, F0 + 1.25))
EN = (-.8, -17.6)
with sk.piece(M, 'Engine', 'Builds', default='BluePaint', remap=USED, interior=True) as t:
    with at(t, EN[0], EN[1], F0, 30) as q:
        SB.engine(q, RNG)
col_yaw(EN[0], EN[1], F0, (1.8, 1.8, 2.3), 30)
place('Whiteboard', -4.0, -13.2, 90)
place('Whiteboard', 2.4, -14.8, 120)
place("Whiteboard", -17.2, 12.8, -60)
place('Workbench', 8.6, -14.2, 90)
place('Chair', 7.8, -14.2, 0)
MONITORS += [(8.75, -14.8, F0 + science_props.BENCH_Z, 0, 'PadCamera', False),
             (8.8, -14.2, F0 + science_props.BENCH_Z, 0, 'Trajectory', False),
             (8.75, -13.6, F0 + science_props.BENCH_Z, 0, 'Radar', False)]

# -- rover test yard ---------------------------------------------------------------------------------------------------------------------
YARD = [(12.0, -9.5), (28.0, -9.5), (28.5, -12.5), (24.5, -20.5), (18.0, -26.0), (12.0, -26.0)]
SAND = .15
GATE = (-13.6, -11.6)                                   # v of the gate gap in the west fence
with M.piece('Yard', 'RedSand', interior=True) as s:
    with sk.local(s) as t:
        t.prism_z(YARD, F0, F0 + SAND)
        # dunes and mounds
        for (u, v, ru, rv, h) in ((22.5, -14.0, 2.2, 1.6, .5), (15.5, -22.5, 1.8, 2.4, .4), (25.5, -11.5, 1.4, 1.0, .3)):
            pts = [(u + ru * math.cos(a), v + rv * math.sin(a), F0 + SAND) for a in (math.tau * i / 10 for i in range(10))]
            pts += [(u + ru * .55 * math.cos(a + .3), v + rv * .55 * math.sin(a + .3), F0 + SAND + h * .7) for a in
                    (math.tau * i / 7 for i in range(7))]
            pts += [(u + .2, v - .1, F0 + SAND + h)]
            t.hull(pts)
        # a ramp and a step
        t.hull([(17.0, -14.8, F0 + SAND), (17.0, -13.0, F0 + SAND), (18.6, -14.8, F0 + .7), (18.6, -13.0, F0 + .7),
                (17.0, -14.8, F0), (17.0, -13.0, F0), (18.6, -14.8, F0), (18.6, -13.0, F0)])
    # wheel tracks: shallow ridges either side of each wheel lane
    for path, w in (([(14.5, -12.5), (17.0, -13.9), (19.0, -13.9), (20.6, -15.0), (21.0, -17.0)], .74),
                    ([(13.5, -20.5), (16.0, -19.5), (19.5, -19.8), (22.0, -18.2), (21.5, -16.0)], .74),
                    ([(20.0, -24.0), (19.0, -21.5), (20.5, -18.5)], .74)):
        pts = []
        for a, b in zip(path, path[1:]):
            n = max(1, int(math.dist(a, b) / .6))
            pts += [lay.lerp(a, b, i / n) for i in range(n)]
        pts.append(path[-1])
        for side in (-1, 1):
            for e in (-.13, .13):
                q = []
                for i, p in enumerate(pts):
                    a, b = pts[max(0, i - 1)], pts[min(len(pts) - 1, i + 1)]
                    d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
                    o = side * w + e
                    q.append((p[0] - d[1] * o, p[1] + d[0] * o, F0 + SAND))
                # The samples shape the shoulders of the bends. Each straight stretch
                # between them needs only its end sections.
                ridge = [q[0]]
                for a, b, c in zip(q, q[1:], q[2:]):
                    if math.dist(b, lay.lerp(a, c, .5)) > 1e-6:
                        ridge.append(b)
                ridge.append(q[-1])
                s.sweep([P(x, y, z) for x, y, z in ridge], [(-.03, -.01), (.03, -.01), (0, .025)], (0, 0, 1))
col((17.0, -14.8, F0), (18.6, -13.0, F0 + .7))
M.collider_hull([P(u, v, z) for u, v in YARD for z in (F0 - .2, F0 + SAND)])
with M.piece('YardStep', 'CastConcrete', interior=True) as s:
    with sk.local(s) as t:
        t.box((14.0, -18.0, F0 + SAND), (15.6, -16.2, F0 + SAND + .25))
        t.box((18.6, -14.8, F0 + .55), (19.8, -13.0, F0 + .7))                       # top of the ramp
        t.hull([(19.8, -14.8, F0 + .7), (19.8, -13.0, F0 + .7), (21.3, -14.8, F0 + SAND), (21.3, -13.0, F0 + SAND),
                (19.8, -14.8, F0 + SAND), (19.8, -13.0, F0 + SAND)])
col((14.0, -18.0, F0), (15.6, -16.2, F0 + SAND + .25))
col((18.6, -14.8, F0), (19.8, -13.0, F0 + .7))
with M.piece('Kerb', 'Kerb', interior=True) as s:
    with sk.local(s) as t:
        for a, b in zip(YARD, YARD[1:] + YARD[:1]):
            if a[0] == b[0] == 12.0:                                                  # west side: gap for the gate
                t.box((11.85, -26.0, F0), (12.15, GATE[0] - .9, F0 + .25))
                t.box((11.85, GATE[1] + .9, F0), (12.15, -9.5, F0 + .25))
                continue
            d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
            L_ = math.dist(a, b)
            c = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, F0 + .125)
            t.obox(c, (d[0] * (L_ / 2 + .15), d[1] * (L_ / 2 + .15), 0), (-d[1] * .15, d[0] * .15, 0), (0, 0, .125))
with M.piece('YardFence', 'GreySteel', interior=True) as s:
    with sk.local(s) as t:
        rail = [(12.0, GATE[1] + .9), *YARD, (12.0, GATE[0] - .9)]
        sk.frame_rail(t, [(u, v, F0 + .25) for u, v in rail], h=.75, post=2.0, w=.045)
for a, b in zip(YARD, YARD[1:] + YARD[:1]):
    if a[0] == b[0] == 12.0:
        for v0, v1 in ((-26.0, GATE[0] - .9), (GATE[1] + .9, -9.5)):
            col((11.8, v0, F0), (12.2, v1, F0 + 1.0))
        continue
    d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
    M.collider_box(P((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, F0 + .5), (math.dist(a, b) + .3, .3, 1.0),
                   yaw=YAW + math.degrees(math.atan2(d[1], d[0])))
YR = (20.6, -17.0, 130)
with sk.piece(M, 'YardRover', 'Builds', default='Aluminium', remap=USED, interior=True) as t:
    with at(t, YR[0], YR[1], F0 + SAND, YR[2]) as q:
        SB.yard_rover(q, RNG)
col_yaw(YR[0], YR[1], F0 + SAND, (2.0, 1.8, .9), YR[2])
for u, v, s_ in ((14.0, -11.0, .6), (16.2, -10.6, 1.1), (24.4, -10.8, .5), (26.2, -13.4, .9), (23.0, -17.6, 1.3),
                 (21.5, -21.0, .7), (18.6, -23.6, 1.0), (15.0, -24.6, .55), (13.3, -15.0, .8), (16.4, -17.0, .4),
                 (19.4, -11.6, .45), (24.0, -15.6, .35), (17.2, -21.0, .3), (13.6, -18.6, .5), (26.6, -11.0, .3),
                 (20.6, -24.2, .35), (14.6, -13.2, .3), (22.4, -12.4, .25)):
    place('Rock', u, v, RNG.uniform(0, 360), z=F0 + SAND - .04 * s_, scale=s_, collider=s_ >= .9)
for u, v, yaw in ((13.0, -10.4, -40), (27.0, -10.4, -150), (13.0, -25.0, 40)):
    place('CamTripod', u, v, yaw, z=F0 + SAND)

# -- visitor side ----------------------------------------------------------------------------------------------------------------------
with sk.piece(M, 'Exhibits', 'Builds', default='PlasticWhite', interior=True) as t:
    for u, v, r, h in ((22.5, 7.5, .55, .7), (26.0, 13.0, .45, .45), (20.0, 13.0, .45, .9)):
        t.cylinder((u, v, F0), (u, v, F0 + h), r, 16)
        with t.surface('Stainless'):
            t.cylinder((u, v, F0 + h), (u, v, F0 + h + .02), r + .02, 16)
    SB.planet(t, (22.5, 7.5, F0 + .72 + .62), .6)
    with t.surface('Stainless'):
        t.cylinder((22.5, 7.5, F0 + .72), (22.5, 7.5, F0 + .78), .08, 8)
    with at(t, 26.0, 13.0, F0 + .47, 20) as q:
        SB.wheel(q, (0, 0, .263 + .02), 1, .263, .336)
        with q.surface('Stainless'):
            q.box((-.12, -.12, 0), (.12, .12, .02))
    SB.probe_model(t, (20.0, 13.0, F0 + .95), .18)
    with t.surface('Stainless'):
        for u, v in ((20.0, 13.0),):
            for du in (-.4, .4):
                for dv in (-.4, .4):
                    t.box((u + du - .01, v + dv - .01, F0 + .9), (u + du + .01, v + dv + .01, F0 + 1.6))
            t.box((u - .41, v - .41, F0 + 1.6), (u + .41, v + .41, F0 + 1.62))
for u, v, r in ((22.5, 7.5, .6), (26.0, 13.0, .45), (20.0, 13.0, .45)):
    col_cyl(u, v, F0, F0 + 1.2, r)
# information boards on posts, benches, plants
BOARDS = [(28.0, 4.0, 180, 'OrbitMap'), (27.0, 9.0, 200, 'GroundTrack'), (17.5, 9.6, -60, 'CadRover'), (24.0, 17.6, -100, 'Spectrum'),
          (29.2, 15.4, -150, 'Weather')]
with sk.piece(M, 'BoardFrames', 'Props', interior=True, cell='BrushedAluminium') as t:
    for u, v, yaw, _ in BOARDS:
        with at(t, u, v, F0, yaw) as q:
            for y in (-.55, .55):
                q.box((-.03, y - .03, 0), (.03, y + .03, 1.45))
            with q.cell('BlackPlastic'):
                q.box((-.05, -.62, .55), (.0, .62, 1.4))
                q.box((-.15, -.6, 0), (.15, .6, .03))
for u, v, yaw, _ in BOARDS:
    col_yaw(u, v, F0, (.3, 1.25, 1.45), yaw)
with M.piece('Benches', 'OakSlats', interior=True) as s:
    for u, v, yaw in ((24.8, 4.2, 90), (21.0, 16.8, 0), (27.6, 7.0, 15)):
        with sk.local(s, u, v, F0, yaw) as q:
            kit.materials.ensure_layers(q.bm)
            q.box((-.25, -.9, .3), (.25, .9, .36))
            # The two vertical cuts at the ends of the seat, before its placement and turn.
            corners = {(v.co.x > 0, v.co.y > 0, v.co.z > .33): v for v in q.bm.verts}
            cuts = [[corners[x, y, z] for x, z in ((0, 0), (1, 0), (1, 1), (0, 1))] for y in (0, 1)]
            kit.oak_boards(q, cuts)
with M.piece('BenchFeet', 'CastConcrete', interior=True) as s:
    for u, v, yaw in ((24.8, 4.2, 90), (21.0, 16.8, 0), (27.6, 7.0, 15)):
        with sk.local(s, u, v, F0, yaw) as q:
            for y in (-.65, .65):
                q.box((-.2, y - .1, 0), (.2, y + .1, .3))
        col_yaw(u, v, F0, (.5, 1.8, .36), yaw)
for u, v in ((29.0, 6.5), (23.6, 10.8), (18.4, 15.6), (27.2, 17.0), (19.2, 4.8), (25.4, 20.4)):
    place('Plant', u, v, RNG.uniform(0, 360))
for u, v in ((30.6, 11.0), (21.8, 21.4), (28.6, 19.8), (18.2, 18.8)):
    place('Shrub', u, v, RNG.uniform(0, 360))
# lecture corner: rows of seats facing a screen on a stand
for r_, v in enumerate((22.6, 23.6, 24.6)):
    for k in range(4):
        place('TheatreSeat', 13.4 + .72 * k + .3 * r_, v, 90)
with sk.piece(M, 'LectureStand', 'Props', interior=True, cell='BlackPlastic') as t:
    with at(t, 14.9, 27.0, F0, -90) as q:
        q.box((-.05, -1.1, .6), (.0, 1.1, 1.85))
        for y in (-.9, .9):
            q.box((-.04, y - .03, 0), (.04, y + .03, .6))
            q.box((-.3, y - .04, 0), (.3, y + .04, .04))
    with at(t, 13.2, 26.2, F0, -60) as q:                                            # lectern
        with q.cell('Oak'):
            q.hull([(-.2, -.25, 0), (.2, -.25, 0), (-.2, .25, 0), (.2, .25, 0), (-.22, -.27, .75), (.1, -.27, .68),
                    (-.22, .27, .75), (.1, .27, .68)])
col_yaw(14.9, 27.0, F0, (.3, 2.3, 1.85), -90)
col_yaw(13.2, 26.2, F0, (.45, .55, .75), -60)

# -- screens and monitors ----------------------------------------------------------------------------------------------------------------
SCREENS = []                                          # (u, v, z, yaw, width, height, cell): faces at local x = 0 looking +x
# The two cases are shared. The readout on each one still selects its own cell.
MONITOR_SIZE = {False: (.4, .25, .08), True: (.7, .44, 1.05)}
with M.prop('RollingMonitor', 'Props', cell='BlackPlastic', structure='interior') as q:
    w, h, z0 = MONITOR_SIZE[True]
    q.box((-.25, -.25, .05), (.25, .25, .09))
    q.box((-.03, -.03, .09), (.03, .03, z0))
    q.box((-.06, -w / 2 - .02, z0 - .02), (-.01, w / 2 + .02, z0 + h + .02))
    for x, y in ((-.2, -.2), (-.2, .2), (.2, -.2), (.2, .2)):
        q.box((x - .025, y - .025, 0), (x + .025, y + .025, .05))
with M.prop('BenchMonitor', 'Props', cell='BlackPlastic', structure='interior') as q:
    w, h, z0 = MONITOR_SIZE[False]
    q.box((-.1, -.08, 0), (.03, .08, .015))
    q.box((-.06, -.02, .015), (-.035, .02, z0 + .05))
    q.box((-.04, -w / 2 - .012, z0 - .012), (-.005, w / 2 + .012, z0 + h + .012))
for u, v, z, yaw, cell, big in MONITORS:
    place('RollingMonitor' if big else 'BenchMonitor', u, v, yaw, z)
    SCREENS.append((u, v, z, yaw, *MONITOR_SIZE[big], cell))
    if big:
        col_yaw(u, v, z, (.5, .5, 1.5), yaw)
for u, v, yaw, cell in BOARDS:
    SCREENS.append((u, v, F0, yaw, 1.14, .8, .58, cell))
SCREENS.append((14.9, 27.0, F0, -90, 2.1, 1.15, .65, 'OrbitMap'))
with sk.piece(M, 'Screens', 'Screens', interior=True) as t:
    for u, v, z, yaw, w, h, z0, cell in SCREENS:
        with at(t, u, v, z, yaw) as q:
            panel(q, cell, (.002, 0, z0 + h / 2), (0, w / 2, 0), (0, 0, h / 2))

# -- signs ---------------------------------------------------------------------------------------------------------------------------------
SIGNS = [  # (u, v, z, yaw, w, h, cell): plates looking +x of their own frame
    (AL[1] + .02, 0, F0 + 2.82, 0, 1.6, .4, 'CleanRoom'),
    (U1 + .1, 3.5, F0 + 3.3, 0, 2.4, .6, 'CleanRoom'),
    (U0 - .1, 0, F0 + 3.3, 180, 2.4, .6, 'CleanRoom'),
    (-2.0, WALL_V - .1, F0 + 1.95, -90, 1.6, .4, 'InstrumentLab'),
    (2.0, WALL_V + .1, F0 + 1.95, 90, 1.6, .4, 'InstrumentLab'),
    (12.0, -9.6, F0 + 1.2, 90, 1.4, .35, 'TestYard'),
    (11.9, -12.6, F0 + 1.15, 180, 1.4, .35, 'TestYard'),
    (14.9, 27.0, F0 + 2.0, -90, 1.4, .35, 'LectureCorner'),
    (CH[0] + .2, CH[1] - 2.3, F0 + 1.8, 0, .5, .5, 'Danger'),
    (SH[0] + 1.0, SH[1] - .4, F0 + .9, 0, .4, .4, 'HighVoltage'),
    (-6.9, 19.9, F0 + 2.2, 0, .4, .4, 'FirstAid'),
    (-6.9, 18.6, F0 + 1.5, 0, .3, .3, 'FireExtinguisher'),
]
TOTEM = (31.0, 1.5, 180)
with sk.piece(M, 'SignPosts', 'Props', interior=True, cell='BrushedAluminium') as t:
    with at(t, TOTEM[0], TOTEM[1], F0, TOTEM[2]) as q:
        q.box((-.12, -.6, 0), (.12, .6, 2.4))
col_yaw(TOTEM[0], TOTEM[1], F0, (.25, 1.2, 2.4), TOTEM[2])
tu, tv = lp(TOTEM[0], TOTEM[1], TOTEM[2], .121, 0)
SIGNS += [(tu, tv, F0 + 1.15, TOTEM[2], 1.1, 1.1, 'Emblem'), (tu, tv, F0 + .6, TOTEM[2], 1.1, .28, 'ScienceCenter')]
o, al, n, w_, h_ = lay.portal_door('admin', 'science')
du, dv = S.local(o)
nu, nv = n[0], n[1]
SIGNS += [(du + nu * .3, dv + nv * .3, F0 + 4.0, math.degrees(math.atan2(nv, nu)), 2.0, .5, 'ToMissionControlR')]
with sk.piece(M, 'Signs', 'Signs', interior=True) as t:
    for u, v, z, yaw, w, h, cell in SIGNS:
        with at(t, u, v, z, yaw) as q:
            with q.cell(cell, axis=(1, 0, 0)):
                q.box((0, -w / 2, 0), (.02, w / 2, h))

# -- lights: few, each with a fixture -----------------------------------------------------------------------------------------------------
LAMPS = [(-17.0, 16.0), (2.0, 17.0), (-2.0, 27.0), (-21.0, -6.0), (-12.0, -16.0), (2.0, -18.0), (20.0, -18.0), (24.0, 10.0),
         (16.0, 24.5)]
LAMP_Z = F0 + 8.0
with sk.piece(M, 'Pendants', 'Builds', default='GreyPaint', interior=True) as t:
    for u, v in LAMPS:
        r = math.hypot(u, v)
        top = B.zc + math.sqrt(max(0.0, B.R ** 2 - r * r)) - 1.0
        t.cylinder((u, v, LAMP_Z + .25), (u, v, LAMP_Z), .18, 12, r1=.5)
        with t.surface('LampAlways'):
            t.cylinder((u, v, LAMP_Z - .02), (u, v, LAMP_Z), .45, 12)
        with t.surface('BlackPaint'):
            t.box((u - .01, v - .01, LAMP_Z + .25), (u + .01, v + .01, top))
for u, v in LAMPS:
    M.light('spot', P(u, v, LAMP_Z - .2), dir=(0, 0, -1), outer=150, inner=90, range=16, intensity=900, when='indoor')
M.light('point', P(-7.0, 0, CEIL - .3), range=12, intensity=500, color=(.95, .97, 1.0), when='indoor')
M.light('point', P(4.0, -2.0, CEIL - .3), range=12, intensity=500, color=(.95, .97, 1.0), when='indoor')
M.light('point', P(AL[0] + 3.0, 0, F0 + 2.5), range=5, intensity=80, color=(.95, .97, 1.0), when='indoor')
M.light('point', P(5.9, 17.4, F0 + 2.0), range=6, intensity=150, color=(1.0, .6, .9), when='indoor')

M.visit('science', 'Science Center', P(25.0, 1.0, F0), YAW + 180)
