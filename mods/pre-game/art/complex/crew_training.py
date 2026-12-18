"""The training hall of the Astronaut Hall (module crew), ground floor, in the hall's frame (crew_geo.py).

* Centrifuge: a round pit 1 m deep with a coping, railing and a closed loading stair; the hub on its pedestal; the arm
  (moves: 'centrifuge', about the hub's axis) with its counterweight, yoke and the riveted round gondola; the control desk
  with two operators' screens.
* Neutral buoyancy pool, 3 m deep: tiled lining, calm light blue water, a capsule mock-up and a docking module on the
  bottom with yellow hand rails, a jib crane holding a diver's platform at the surface, two ladders, the wet deck round
  it, a railing, lockers and a bench.
* Capsule simulator: a cab on a hexapod of six hydraulic legs, a stair to its retracted gangway, the operator's console.
* Multi-axis gimbal trainer: three nested rings round a seat, on two A-frames.
* Climbing tower with a cat tree's manners: holds, sisal posts, round carpeted perches, a lookout with a cushion.
* Under the upper floor, bay by bay between the ribs: medical corner, gym (treadmills, bikes, weights, mats), suit-up room
  (red recliners before grey air panels, six suits on stands, the helmet shelf, boots, the checklist board), lockers.
"""
import math

from crew_geo import F0, UZ, Fr, LS, ROOT, place, col_box, col_cyl, col_hull, col_ring, solid, disc
from interior_panels import panel

CF = (-20.0, 4.0)            # centrifuge axis
PIT_R = 8.6                  # pit radius (the gondola sweeps to 8.2)
PIT_Z = F0 - .7              # pit floor (the ground under the bubble lies at terrainZ, just below)
ARM = 7.0                    # arm: axis to gondola centre
PC = (5.0, 5.0)              # pool centre
POOL_R = 4.4
TANK_Z = F0 + 1.6            # the pool is a tank: its wall stands this high over the floor ...
WATER_Z = F0 + 1.45
POOL_Z = F0 - .7             # ... and its bottom is sunk to just over the ground under the bubble
PLAT_Z = F0 + 1.2            # viewing platform at the tank's side
WINDOWS = (0.0, 2.2, 3.4, 4.6)   # portholes round the tank (radians from u)
SIM = (13.5, -3.5)           # capsule simulator
GIM = (-4.0, -1.0)           # gimbal trainer
CLIMB = (-9.0, -6.2)         # climbing tower (wall face toward +v)
BACK = -18.0                 # partition behind the bays under the upper floor
UNDER = UZ - .45             # underside of the upper floor


def build(M):
    centrifuge(M)
    pool(M)
    simulator(M)
    gimbal(M)
    climbing(M)
    bays(M)
    hall_dressing(M)


# -- centrifuge ------------------------------------------------------------------------------------------------------------------
def centrifuge(M):
    c = CF
    with M.piece('CentrifugePit', 'CastConcrete', interior=True) as s:
        ls = LS(s)
        ls.ring(c, PIT_R - .25, PIT_R + .02, PIT_Z - .3, F0 - .02, n=48)                 # lining
        ls.ring(c, PIT_R - .3, PIT_R + .4, F0, F0 + .12, n=48)                            # coping
        ls.cyl((c[0], c[1], PIT_Z - .3), (c[0], c[1], PIT_Z), PIT_R - .2, 32)           # pit floor
        ls.cyl((c[0], c[1], PIT_Z), (c[0], c[1], PIT_Z + .5), 1.5, 16)                  # hub pedestal
    col_cyl(M, ROOT, (c[0], c[1], PIT_Z - .3), (c[0], c[1], PIT_Z), PIT_R - .2)
    with M.piece('PitMarkings', 'HazardStripe', interior=True) as s:
        LS(s).ring(c, PIT_R - .55, PIT_R - .3, PIT_Z, PIT_Z + .006, n=48)
        LS(s).ring(c, PIT_R - .3, PIT_R + .4, F0 + .12, F0 + .126, -.35, .35, n=6)       # at the loading gate
    with M.piece('PitRailing', 'GreySteel', interior=True) as s:
        ls = LS(s)
        r = PIT_R + .2
        ls.circle_tube(c, r, F0 + 1.0, .05, .05, n=48)
        ls.circle_tube(c, r, F0 + .58, .03, .03, n=48)
        ls.ring(c, r - .015, r + .015, F0 + .12, F0 + .24, n=48)                          # toe board
        for k in range(28):
            a = math.tau * k / 28
            p = (c[0] + r * math.cos(a), c[1] + r * math.sin(a))
            ls.box((p[0] - .03, p[1] - .03, F0 + .12), (p[0] + .03, p[1] + .03, F0 + 1.0))
        # the loading stair down into the pit at a = 0 (toward the entrance), behind a closed gate
        g = Fr(c[0], c[1], 0)
        gs = LS(s, g)
        for i in range(6):
            z = F0 - .7 / 6 * (i + 1)
            gs.box((PIT_R - .3 - .28 * (i + 1), -.45, z - .05), (PIT_R - .3 - .28 * i, .45, z))
        for sg in (-1, 1):
            gs.beam((PIT_R - .3, sg * .5, F0 + .9), (PIT_R - .3 - 1.68, sg * .5, PIT_Z + .9), .04, .04)
        gs.box((r - .02, -.45, F0 + .2), (r + .02, .45, F0 + .95))                       # gate leaf
    col_ring(M, c, PIT_R - .1, PIT_R + .35, F0, F0 + 1.05, n=24)
    with M.piece('PitSigns', 'Signs', interior=True) as s:
        g = LS(s, Fr(c[0], c[1], 0))
        with g.cell('Danger', axis=(1, 0, 0)):
            g.box((PIT_R + .22, -.2, F0 + .55), (PIT_R + .24, .2, F0 + .95))
        with g.cell('Centrifuge', axis=(1, 0, 0)):
            g.box((PIT_R + .22, -.6, F0 + 1.1), (PIT_R + .24, .6, F0 + 1.4))
        g2 = LS(s, Fr(c[0], c[1], 90))
        with g2.cell('Centrifuge', axis=(1, 0, 0)):
            g2.box((PIT_R + .22, -.6, F0 + .65), (PIT_R + .24, .6, F0 + .95))

    # hub: fixed drive housing; the turning head is part of the arm
    with M.piece('CentrifugeHub', 'CrewMachines', interior=True) as s:
        ls = LS(s)
        z0 = PIT_Z + .5
        with ls.surface('GreyPaint'):
            ls.cyl((c[0], c[1], z0), (c[0], c[1], z0 + .9), 1.05, 16)
        with ls.surface('CastIron'):
            ls.cyl((c[0], c[1], z0 + .9), (c[0], c[1], z0 + 1.0), 1.15, 16)
            for k in range(6):
                a = math.tau * k / 6 + .2
                p = (c[0] + 1.06 * math.cos(a), c[1] + 1.06 * math.sin(a))
                ls.box((p[0] - .12, p[1] - .12, z0), (p[0] + .12, p[1] + .12, z0 + .7))   # ribs of the housing
        with ls.surface('StencilYellow'):
            ls.box((c[0] - 1.2, c[1] - .25, z0 + .2), (c[0] - 1.0, c[1] + .25, z0 + .6))  # terminal box
        with ls.surface('RubberHose'):
            ls.tube([(c[0] - 1.1, c[1], z0 + .25), (c[0] - 2.5, c[1] - .3, PIT_Z + .15), (c[0] - PIT_R + .3, c[1] - 1.0, PIT_Z + .15),
                     (c[0] - PIT_R + .26, c[1] - 1.2, F0 - .2)], .07, 6)
    col_cyl(M, ROOT, (c[0], c[1], PIT_Z), (c[0], c[1], PIT_Z + 1.5), 1.5)

    # the arm turns: built at rest along +v from the hub
    hub = ROOT.p((c[0], c[1], PIT_Z + 1.5))
    with M.piece('CentrifugeArm', 'CrewMachines', interior=True, moves='centrifuge', pivot=hub, axis=(0, 0, 1)) as s:
        ls = LS(s, Fr(c[0], c[1], 90))                       # a along the arm (+v), b across
        z0 = PIT_Z + 1.5
        with ls.surface('BluePaint'):
            ls.cyl((0, 0, z0), (0, 0, z0 + .55), .95, 16)                                     # turning head
        with ls.surface('GreyPaint'):
            ls.cyl((0, 0, z0 + .55), (0, 0, z0 + .7), .6, 12)
        with ls.surface('WhitePaint'):
            ls.hull([(.6, b, z) for b in (-.45, .45) for z in (z0 + .05, z0 + .75)]
                    + [(ARM - 1.4, b, z) for b in (-.28, .28) for z in (z0 + .18, z0 + .62)])         # box girder
        with ls.surface('StencilWhite'):
            ls.hull([(1.4, b, z) for b in (-.4, .4) for z in (z0 + .76, z0 + .78)] + [(4.6, b, z) for b in (-.31, .31) for z in (z0 + .63, z0 + .65)])
        with ls.surface('HazardPaint'):
            ls.box((ARM - 1.5, -.62, z0 + .1), (ARM - 1.3, .62, z0 + .7))                       # yoke cross head
        with ls.surface('BluePaint'):
            for sg in (-1, 1):
                ls.hull([(ARM - 1.5, sg * b, z) for b in (.62, 1.4) for z in (z0 + .1, z0 + .7)]
                        + [(ARM + .2, sg * b, z) for b in (1.28, 1.4) for z in (z0 + .1, z0 + .7)])   # yoke arms
        with ls.surface('BareSteel'):
            ls.cyl((ARM, -1.45, z0 + .4), (ARM, 1.45, z0 + .4), .14, 10)                        # trunnion
        with ls.surface('CastIron'):
            ls.hull([(-.6, b, z) for b in (-.4, .4) for z in (z0 + .1, z0 + .65)] + [(-2.4, b, z) for b in (-.7, .7) for z in (z0, z0 + .75)])  # counterweight arm
        # gondola: a riveted round capsule hung in the yoke, its hatch facing out
        gz = PIT_Z + 1.25
        with ls.surface('PanelPlates'):
            ls.lathe([(0, -1.0)] + [(1.05 * math.sin(t), -1.0 * math.cos(t)) for t in (.45, .9, 1.35, 1.8, 2.25, 2.7)] + [(0, 1.0)],
                     (ARM, 0, gz), (0, 0, 1), 14)
        with ls.surface('Aluminium'):
            ls.cyl((ARM, 0, gz - .08), (ARM, 0, gz + .08), 1.12, 14)                             # seam ring
        with ls.surface('GreyPaint'):
            ls.cyl((ARM + .9, 0, gz + .2), (ARM + 1.12, 0, gz + .32), .42, 12)                  # hatch rim
        with ls.surface('DarkGlass'):
            ls.cyl((ARM + 1.05, 0, gz + .28), (ARM + 1.16, 0, gz + .34), .16, 10)               # hatch window
        with ls.surface('WarningLight'):
            ls.cyl((ARM, 0, gz + .98), (ARM, 0, gz + 1.12), .07, 8)
    from crew_geo import col_box as cb
    cb(M, Fr(c[0], c[1], 90), (ARM - 1.2, -1.4, PIT_Z + .2), (ARM + 1.2, 1.4, PIT_Z + 2.3), building='centrifuge', moves='centrifuge')

    # control desk outside the pit, toward the door: two operators watch over the railing
    f = Fr(c[0] + 11.0 * math.cos(math.radians(45)), c[1] + 11.0 * math.sin(math.radians(45)), 225)   # a toward the axis
    with M.piece('CentrifugeDesk', 'Props', interior=True, cell='PaintedGreyMetal') as s:
        ls = LS(s, f)
        ls.box((-.4, -1.3, 0 + F0), (.35, 1.3, F0 + .45))
        with ls.cell('Laminate'):
            ls.box((-.45, -1.35, F0 + .45), (.38, 1.35, F0 + .48))
        with ls.cell('ControlPanel', axis=(-1, 0, 1)):
            ls.hull([(a, b, z) for b in (-1.25, 1.25) for a, z in ((-.05, F0 + .48), (.3, F0 + .48), (.3, F0 + .62), (.15, F0 + .62))])
        ls.box((.2, -1.3, F0 + .48), (.36, 1.3, F0 + .9))                                         # screen hutch
        with ls.cell('Gauges', axis=(-1, 0, 0)):
            ls.box((.14, .9, F0 + .66), (.2, 1.25, F0 + .86))
        with ls.cell('SafetyRed'):
            ls.cyl((.1, -1.0, F0 + .55), (.1, -1.0, F0 + .6), .04, 8)                             # emergency stop
    col_box(M, f, (-.45, -1.35, F0), (.38, 1.35, F0 + .9))
    with M.piece('CentrifugeScreens', 'Screens', interior=True) as s:
        ls = LS(s, f)
        for b, name in ((-.75, 'KittenMedical'), (0.0, 'CrewFeed'), (.75, 'Trajectory')):
            with ls.cell(name, axis=(-1, 0, 0)):
                ls.box((.18, b - .34, F0 + .52), (.2, b + .34, F0 + .88))
    for b, yw in ((-.6, 12), (.6, -8)):
        place(M, 'Chair', f, -.95, b, F0, yw)
    place(M, 'Headset', f, -.1, .3, F0 + .48, 30)
    place(M, 'Mug', f, -.2, 1.1, F0 + .48)
    place(M, 'Binder', f, -.25, -1.1, F0 + .48, 8)


# -- neutral buoyancy pool ----------------------------------------------------------------------------------------------------------
def pool(M):
    c = PC
    wr = POOL_R + .3                         # outer face of the tank wall
    ww = .5                                  # porthole half width (m along the wall)
    with M.piece('PoolLining', 'PaintedWall', interior=True) as s:
        ls = LS(s)
        ls.ring(c, POOL_R - .25, POOL_R + .02, POOL_Z - .3, F0 - .02, n=40)
        ls.cyl((c[0], c[1], POOL_Z - .3), (c[0], c[1], POOL_Z), POOL_R - .2, 32)
        # the tank wall above the floor, open at the portholes between 0.45 and 1.15 m
        cuts = sorted((w - ww / POOL_R, w + ww / POOL_R) for w in WINDOWS)
        a = cuts[-1][1] - math.tau
        for w0, w1 in cuts:
            ls.ring(c, POOL_R - .05, wr, F0 - .02, TANK_Z, a, w0, n=max(2, int((w0 - a) * 10)))
            ls.ring(c, POOL_R - .05, wr, F0 - .02, F0 + .45, w0, w1, n=2)
            ls.ring(c, POOL_R - .05, wr, F0 + 1.15, TANK_Z, w0, w1, n=2)
            a = w1
    col_cyl(M, ROOT, (c[0], c[1], POOL_Z - .3), (c[0], c[1], POOL_Z), POOL_R - .2)
    with M.piece('PoolLines', 'Props', interior=True, cell='BlackPlastic') as s:          # dark tile lines on the bottom
        ls = LS(s)
        ls.box((c[0] - POOL_R + .6, c[1] - .12, POOL_Z), (c[0] + POOL_R - .6, c[1] + .12, POOL_Z + .01))
        ls.box((c[0] - .12, c[1] - POOL_R + .6, POOL_Z), (c[0] + .12, c[1] + POOL_R - .6, POOL_Z + .01))
    with M.piece('PoolBand', 'Props', interior=True, cell='SafetyBlue') as s:
        ls = LS(s)
        ls.ring(c, wr - .01, wr + .012, F0 + 1.24, F0 + 1.5, n=40)
        ls.ring(c, wr - .01, wr + .012, F0, F0 + .12, n=40)                               # dark skirting
    with M.piece('PoolLetters', 'Props', interior=True, cell='WhitePlastic') as s:
        for w, word in ((-.35, 'NEUTRAL'), (.35, 'BUOYANCY')):
            ls = LS(s, Fr(c[0], c[1], math.degrees(w)))
            ls.text(word, (wr + .012, 0, F0 + 1.3), (0, 1, 0), (0, 0, 1), .13, .008)
    with M.piece('PoolPortholes', 'Glass', interior=True, smooth=None) as s:
        for w in WINDOWS:
            ls = LS(s, Fr(c[0], c[1], math.degrees(w)))
            ls.box((POOL_R - .02, -ww, F0 + .45), (POOL_R + .02, ww, F0 + 1.15))
    with M.piece('PortholeFrames', 'GreySteel', interior=True) as s:
        for w in WINDOWS:
            ls = LS(s, Fr(c[0], c[1], math.degrees(w)))
            for b in (-ww - .04, ww):
                ls.box((wr - .02, b, F0 + .41), (wr + .04, b + .04, F0 + 1.19))
            for z in (F0 + .41, F0 + 1.15):
                ls.box((wr - .02, -ww - .04, z), (wr + .04, ww + .04, z + .04))
    with M.piece('PoolDeck', 'Terrazzo', interior=True) as s:
        ls = LS(s)
        ls.ring(c, POOL_R - .12, wr + .1, TANK_Z, TANK_Z + .08, n=40)                     # coping on the wall
        ls.ring(c, wr, POOL_R + 2.0, F0, F0 + .015, n=40)                                 # wet floor round it
    with M.piece('PoolWater', 'CrewWater', interior=True, smooth=60) as s:                      # the water body, see-through
        ls = LS(s)
        ls.cyl((c[0], c[1], POOL_Z + .02), (c[0], c[1], WATER_Z), POOL_R - .07, 40)
    with M.piece('PoolBottom', 'CrewArt', interior=True) as s:                                  # tiles under rippling light
        ls = LS(s)
        with ls.cell('PoolCaustics', axis=(0, 0, 1)):
            ls.cyl((c[0], c[1], POOL_Z), (c[0], c[1], POOL_Z + .008), POOL_R - .22, 32)
    with M.piece('PoolPuddles', 'Glass', interior=True, smooth=None) as s:
        ls = LS(s)
        for (du, dv, r) in ((2.6, 3.9, .5), (3.6, 2.6, .35), (-.8, 5.4, .6), (4.9, -1.5, .4), (-4.6, 3.8, .3)):
            ls.cyl((c[0] + du, c[1] + dv, F0 + .016), (c[0] + du, c[1] + dv, F0 + .02), r, 10)    # puddles on the floor
    # viewing platform on the tank's east side, a stair up to it, rails
    pf = Fr(c[0], c[1], 90)                   # a toward +v, b toward -u
    A0, A1, B0, B1 = POOL_R + .2, POOL_R + 1.5, -1.6, 1.6
    with M.piece('PoolPlatform', 'GreySteel', interior=True) as s:
        ls = LS(s, pf)
        ls.box((A0, B0, PLAT_Z - .12), (A1, B1, PLAT_Z))
        for a in (A0 + .2, A1 - .1):
            for b in (B0 + .1, B1 - .1):
                ls.box((a - .05, b - .05, F0), (a + .05, b + .05, PLAT_Z - .12))
        for p0, p1 in (((A1 - .03, B0, PLAT_Z + 1.0), (A1 - .03, B1 - .02, PLAT_Z + 1.0)), ((A0, B0 + .03, PLAT_Z + 1.0), (A1, B0 + .03, PLAT_Z + 1.0))):
            ls.beam(p0, p1, .05, .05)
        for a, b in ((A1 - .03, B0 + .03), (A1 - .03, 0.0), (A0 + .05, B0 + .03)):
            ls.box((a - .025, b - .025, PLAT_Z), (a + .025, b + .025, PLAT_Z + 1.0))
    col_hull(M, pf, [(a, b, z) for a in (A0, A1) for b in (B0, B1) for z in (PLAT_Z - .4, PLAT_Z)])
    col_box(M, pf, (A1 - .1, B0, PLAT_Z), (A1 + .05, B1 - .05, PLAT_Z + 1.0))
    col_box(M, pf, (A0, B0 - .1, PLAT_Z), (A1, B0 + .05, PLAT_Z + 1.0))
    n = round((PLAT_Z - F0) / .12)
    M.stair('PoolStair', [pf.p(((A0 + A1) / 2 + .05, B1 + n * .28 + .2, F0)), pf.p(((A0 + A1) / 2 + .05, B1, PLAT_Z))], A1 - A0 - .1)
    with M.piece('PoolRailing', 'GreySteel', interior=True) as s:
        ls = LS(s)
        r = POOL_R + .12
        ls.circle_tube(c, r, TANK_Z + .62, .045, .045, n=40)
        for k in range(20):
            a = math.tau * k / 20
            p = (c[0] + r * math.cos(a), c[1] + r * math.sin(a))
            ls.box((p[0] - .025, p[1] - .025, TANK_Z + .08), (p[0] + .025, p[1] + .025, TANK_Z + .62))
    col_ring(M, c, POOL_R - .1, wr + .05, F0, TANK_Z + .62, n=20)
    # ladders: stainless rails over the coping, steps down into the water; one also down the outside to the platform
    with M.piece('PoolLadders', 'Props', interior=True, cell='BrushedSteel') as s:
        for ang in (75, 105):
            ls = LS(s, Fr(c[0], c[1], ang))
            for b in (-.22, .22):
                ls.tube([(wr + .15, b, PLAT_Z), (wr + .15, b, TANK_Z + .5), (POOL_R + .1, b, TANK_Z + .7),
                         (POOL_R - .2, b, TANK_Z + .4), (POOL_R - .25, b, WATER_Z - 1.0)], .025, 6)
            for k in range(4):
                z = WATER_Z + .05 - .3 * k
                ls.box((POOL_R - .37, -.22, z - .02), (POOL_R - .25, .22, z))
    # mock-ups on the bottom: a capsule on its cradle and a docking module with hand rails, a diver's work stand
    with M.piece('PoolMockup', 'Props', interior=True, cell='PaintedWhiteMetal') as s:
        ls = LS(s, Fr(c[0], c[1], 20))
        z0 = POOL_Z
        ls.box((-2.2, -1.0, z0), (-.2, 1.0, z0 + .25))                                     # cradle
        with ls.cell('PaintedGreyMetal'):
            ls.cyl((-1.2, 0, z0 + .25), (-1.2, 0, z0 + 1.3), .85, 14, r1=.4)                # capsule
        ls.cyl((-1.2, 0, z0 + 1.3), (-1.2, 0, z0 + 1.45), .34, 12)                           # docking tunnel
        with ls.cell('SafetyYellow'):
            for k in range(3):
                a = math.tau * k / 3 + .5
                ls.tube([(-1.2 + .82 * math.cos(a), .82 * math.sin(a), z0 + .45), (-1.2 + .55 * math.cos(a), .55 * math.sin(a), z0 + 1.0)], .03, 5)
        ls.cyl((.6, 0, z0 + .7), (3.0, 0, z0 + .7), .5, 12)                                  # docking module, lying
        with ls.cell('SafetyYellow'):
            ls.box((.4, -.7, z0), (3.2, .7, z0 + .18))
            for b in (-.5, .5):
                ls.tube([(1.0, b * .8, z0 + 1.15), (1.0, b * .8, z0 + 1.25), (2.6, b * .8, z0 + 1.25), (2.6, b * .8, z0 + 1.15)], .025, 5)
        with ls.cell('Labels', axis=(0, -1, 0)):
            ls.box((1.4, -.52, z0 + .55), (2.2, -.5, z0 + .85))
    # jib crane on the pool's far side, its trolley over the middle, a diver's platform hung at the surface
    ang = 200.0
    f = Fr(c[0], c[1], ang)
    mast = POOL_R + 1.3
    with M.piece('PoolCrane', 'CrewMachines', interior=True) as s:
        ls = LS(s, f)
        with ls.surface('YellowPaint'):
            ls.box((mast - .18, -.18, F0 + .2), (mast + .18, .18, F0 + 5.2))                    # mast
            ls.beam((mast + .2, 0, F0 + 5.0), (-.6, 0, F0 + 5.0), .22, .36)                     # jib
            ls.beam((mast, 0, F0 + 3.6), (mast - 1.8, 0, F0 + 4.82), .1, .1)                    # knee brace
        with ls.surface('GreyPaint'):
            ls.box((mast - .5, -.5, F0), (mast + .5, .5, F0 + .2))                              # base plate
            ls.box((.3, -.18, F0 + 4.6), (.8, .18, F0 + 4.82))                                  # trolley and hoist
        with ls.surface('StencilYellow'):
            ls.box((mast - .2, -.19, F0 + 2.0), (mast + .2, .19, F0 + 2.6))
        with ls.surface('BareSteel'):
            ls.cyl((.55, 0, F0 + 4.6), (.55, 0, WATER_Z + .9), .012, 4)                         # rope
        with ls.surface('HazardPaint'):
            ls.box((.4, -.15, WATER_Z + .7), (.7, .15, WATER_Z + .9))                            # hook block
        with ls.surface('Galvanised'):
            for a, b in ((-.1, -.6), (-.1, .6), (1.2, -.6), (1.2, .6)):
                ls.beam((.55, 0, WATER_Z + .72), (a, b, WATER_Z + .05), .02, .02)               # slings
            ls.box((-.2, -.7, WATER_Z - .1), (1.3, .7, WATER_Z + .05))                          # platform
            for a, b in ((-.2, -.7), (-.2, .7), (1.3, -.7), (1.3, .7)):
                ls.box((a - .03, b - .03, WATER_Z + .05), (a + .03, b + .03, WATER_Z + .75))
        with ls.surface('RubberHose'):
            ls.tube([(mast - .3, .3, F0 + .1), (POOL_R + .45, .6, TANK_Z + .15), (POOL_R - .2, .7, WATER_Z + .2),
                     (2.0, .9, POOL_Z + 1.5), (1.0, .5, POOL_Z + .9)], .04, 6)                    # diver's air hose
    col_box(M, f, (mast - .5, -.5, F0), (mast + .5, .5, F0 + 3.0))
    # lockers and a bench on the pool's east side, a towel rail, a dive board of tanks
    lk = Fr(12.6, 2.2, 180)
    for i in range(6):
        place(M, 'Locker', lk, 0, -.38 * i, F0, 0)
    with M.piece('PoolBench', 'OakSlats', interior=True) as s:
        ls = LS(s, lk)
        ls.box((.6, -2.0, F0 + .26), (.9, .1, F0 + .3))
        for b in (-1.8, -.1):
            ls.box((.65, b - .03, F0), (.85, b + .03, F0 + .26))
    with M.piece('PoolKit', 'Props', interior=True, cell='Towel') as s:
        ls = LS(s, lk)
        ls.box((.6, -1.4, F0 + .3), (.9, -1.0, F0 + .33))                                    # folded towel on the bench
        ls.box((.15, -2.4, F0 + .3), (.17, -2.0, F0 + .8))                                   # towel hung on the locker end
        with ls.cell('SafetyYellow'):
            for k in range(3):
                ls.cyl((-.05, -2.75 - .25 * k, F0), (-.05, -2.75 - .25 * k, F0 + .55), .09, 8)   # air tanks
        with ls.cell('Rubber'):
            ls.box((.95, -.9, F0), (1.2, -.6, F0 + .04))                                     # fins
    with M.piece('PoolSigns', 'Signs', interior=True) as s:
        ls = LS(s, Fr(c[0], c[1], 60))
        with ls.cell('Pool', axis=(1, 0, 0)):
            r = POOL_R + .31
            ls.box((r, -.5, F0 + 1.25), (r + .02, .5, F0 + 1.53))


# -- capsule simulator ----------------------------------------------------------------------------------------------------------
def simulator(M):
    f = Fr(SIM[0], SIM[1], 90)                 # a toward +v (the gangway side)
    TOPZ = F0 + 1.3
    base = [(1.9 * math.cos(math.radians(a)), 1.9 * math.sin(math.radians(a))) for a in (10, 110, 130, 230, 250, 350)]
    top = [(1.35 * math.cos(math.radians(a)), 1.35 * math.sin(math.radians(a))) for a in (50, 70, 170, 190, 290, 310)]
    with M.piece('Simulator', 'CrewMachines', interior=True) as s:
        ls = LS(s, f)
        with ls.surface('GreyPaint'):
            ls.prism_z([(2.2 * math.cos(math.tau * k / 6), 2.2 * math.sin(math.tau * k / 6)) for k in range(6)], F0, F0 + .14)
        with ls.surface('HazardPaint'):
            ls.ring((0, 0), 2.2, 2.3, F0, F0 + .14, n=6)
        for k in range(6):
            p0 = (*base[k], F0 + .14)
            p1 = (*top[(k + 1) % 6 if k % 2 else k], TOPZ - .1)
            p1 = (*top[k], TOPZ - .1)
            m = tuple(a + (b - a) * .55 for a, b in zip(p0, p1))
            with ls.surface('BluePaint'):
                ls.cyl(p0, m, .12, 8)                                                            # actuator body
            with ls.surface('Chrome'):
                ls.cyl(m, p1, .06, 8)                                                            # rod
            with ls.surface('CastIron'):
                ls.box((p0[0] - .14, p0[1] - .14, F0 + .14), (p0[0] + .14, p0[1] + .14, F0 + .3))
        with ls.surface('GreyPaint'):
            ls.prism_z([(1.6 * math.cos(math.tau * k / 6 + .52), 1.6 * math.sin(math.tau * k / 6 + .52)) for k in range(6)], TOPZ - .12, TOPZ)
        with ls.surface('TreadPlate'):
            ls.prism_z([(1.55 * math.cos(math.tau * k / 6 + .52), 1.55 * math.sin(math.tau * k / 6 + .52)) for k in range(6)], TOPZ, TOPZ + .02)
        with ls.surface('PanelPlates'):                                                          # the cab, a capsule
            ls.cyl((-.2, 0, TOPZ), (-.2, 0, TOPZ + 1.2), 1.2, 16, r1=.7)
            ls.cyl((-.2, 0, TOPZ + 1.2), (-.2, 0, TOPZ + 1.45), .7, 16, r1=.55)
        with ls.surface('StencilWhite'):
            ls.cyl((-.2, 0, TOPZ + .02), (-.2, 0, TOPZ + .2), 1.25, 16, r1=1.17)
        with ls.surface('GreyPaint'):
            ls.hull([(a, b, z) for b in (-.32, .32) for a, z in ((.72, TOPZ + .08), (.86, TOPZ + .08), (.5, TOPZ + .95), (.62, TOPZ + .95))])   # hatch
        with ls.surface('DarkGlass'):
            for b in (-.55, .55):
                ls.hull([(a, b + db, z) for db in (-.14, .14) for a, z in ((.68, TOPZ + .8), (.78, TOPZ + .8), (.55, TOPZ + 1.05), (.64, TOPZ + 1.05))])
        with ls.surface('RubberHose'):
            ls.tube([(-1.1, -.6, TOPZ + .4), (-1.7, -1.0, F0 + .7), (-2.3, -1.3, F0 + .1), (-3.4, -1.4, F0 + .05)], .06, 6)
        with ls.surface('WarningLight'):
            ls.cyl((-.2, 0, TOPZ + 1.45), (-.2, 0, TOPZ + 1.6), .08, 8)
    col_cyl(M, ROOT, (SIM[0], SIM[1], F0), (SIM[0], SIM[1], TOPZ), 2.0)
    col_cyl(M, ROOT, (SIM[0], SIM[1], TOPZ), (SIM[0], SIM[1], TOPZ + 1.5), 1.2)
    # stair up to the retracted gangway (toward +v), its landing closed by a chain gate
    gz = TOPZ - .04
    rise = gz - F0
    n = round(rise / .12)
    M.stair('SimStair', [ROOT.p((SIM[0], SIM[1] + 2.4 + n * .28, F0)), ROOT.p((SIM[0], SIM[1] + 2.4, gz)), ROOT.p((SIM[0], SIM[1] + 1.95, gz))], 1.0)
    with M.piece('SimGate', 'Props', interior=True, cell='SafetyYellow') as s:
        ls = LS(s)
        ls.box((SIM[0] - .5, SIM[1] + 1.9, gz), (SIM[0] + .5, SIM[1] + 1.95, gz + .06))
        ls.box((SIM[0] - .5, SIM[1] + 1.9, gz + .5), (SIM[0] + .5, SIM[1] + 1.93, gz + .55))
        with ls.cell('HazardBands'):
            ls.box((SIM[0] - .5, SIM[1] + 1.88, gz + .3), (SIM[0] + .5, SIM[1] + 1.92, gz + .4))
    col_box(M, ROOT, (SIM[0] - .6, SIM[1] + 1.75, gz), (SIM[0] + .6, SIM[1] + 1.95, gz + 1.0))
    # operator's console, west of the stair, looking at the cab
    op = Fr(SIM[0] + 3.2, SIM[1] + 1.0, 180)
    place(M, 'Console', op, 0, 0, F0, 0)
    place(M, 'Chair', op, -.9, .2, F0, 6)
    place(M, 'Monitor', op, .05, -.3, F0 + .48, 0)
    place(M, 'Headset', op, -.2, .4, F0 + .48, 40)
    place(M, 'Mug', op, -.25, -.55, F0 + .48)
    with M.piece('SimScreens', 'Screens', interior=True) as s:
        ls = LS(s, op)
        for b, name in ((-.5, 'CrewFeed'), (0.0, 'OrbitMap'), (.5, 'Checklist')):
            with ls.cell(name, axis=(-1, 0, .3)):
                ls.hull([(a, b + db, z) for db in (-.22, .22) for a, z in ((.13, F0 + .55), (.15, F0 + .55), (.2, F0 + .8), (.22, F0 + .8))])


# -- multi-axis gimbal trainer ----------------------------------------------------------------------------------------------------
def gimbal(M):
    f = Fr(GIM[0], GIM[1], 0)
    hz = F0 + 2.05
    with M.piece('Gimbal', 'CrewMachines', interior=True) as s:
        ls = LS(s, f)
        with ls.surface('GreyPaint'):
            ls.box((-2.3, -.9, F0), (2.3, .9, F0 + .12))                                         # base
        with ls.surface('HazardPaint'):
            ls.box((-2.35, -.95, F0), (2.35, -.88, F0 + .13))
            ls.box((-2.35, .88, F0), (2.35, .95, F0 + .13))
        with ls.surface('WhitePaint'):
            for sg in (-1, 1):                                                                   # A-frames
                for b in (-.7, .7):
                    ls.beam((sg * 2.05, b, F0 + .12), (sg * 2.0, 0, hz + .15), .14, .14, up=(1, 0, 0))
                ls.cyl((sg * 1.85, 0, hz), (sg * 2.15, 0, hz), .2, 10)                           # bearing
        rings = ((1.75, 'BluePaint', 25.0, 0.0), (1.42, 'RedPaint', 25.0, 55.0), (1.1, 'Aluminium', 60.0, 30.0))
        # outer ring: pivots on the A-frames (axis a), tilted 25 degrees; middle: pivots on the outer ring; inner: on the middle
        def ring_pts(r, tilt_a, spin, n=20):
            pts = []
            for k in range(n):
                t = math.tau * k / n
                x, y, z = r * math.cos(t), r * math.sin(t), 0.0                  # ring in its own plane (a, b)
                # tilt about a (the outer axis)
                ca, sa = math.cos(math.radians(tilt_a)), math.sin(math.radians(tilt_a))
                y, z = y * ca, y * sa
                # spin about the vertical
                cs, ss = math.cos(math.radians(spin)), math.sin(math.radians(spin))
                x, y = x * cs - y * ss, x * ss + y * cs
                pts.append((x, y, hz + z))
            return pts
        for r, surf, tilt, spin in rings:
            pts = ring_pts(r, tilt, spin)
            ups = []
            for q in pts:
                d = (q[0], q[1], q[2] - hz)
                ln = math.sqrt(sum(x * x for x in d)) or 1
                ups.append(tuple(x / ln for x in d))
            with ls.surface(surf):
                ls.sweep(pts, [(-.07, -.05), (.07, -.05), (.07, .05), (-.07, .05)], up=ups, closed=True)
        with ls.surface('BareSteel'):
            ls.cyl((-1.82, 0, hz), (1.82, 0, hz), .05, 6)                                         # outer axle stubs (seen)
        with ls.surface('RubberBlack'):                                                         # the seat in the middle
            ls.hull([(a, b, z) for a in (-.25, .2) for b in (-.22, .22) for z in (hz - .45, hz - .35)])
            ls.hull([(a, b, z) for b in (-.22, .22) for a, z in ((-.28, hz - .35), (-.36, hz + .35), (-.2, hz - .35), (-.28, hz + .35))])
        with ls.surface('OrangePaint'):
            for b in (-.18, .18):
                ls.beam((-.26, b, hz + .3), (.15, b * .6, hz - .3), .05, .015, up=(1, 0, 1))      # harness
        with ls.surface('Aluminium'):
            ls.beam((0, 0, hz - .45), (0, 0, hz - 1.05), .08, .08)                                # seat post to the inner ring
            ls.beam((.3, 0, hz - .4), (.55, 0, hz - .75), .05, .05)                               # foot rest
        with ls.surface('GreyPaint'):
            ls.box((1.0, -.5, F0 + .12), (1.6, .5, F0 + .36))                                     # step
    col_cyl(M, ROOT, (GIM[0], GIM[1], F0), (GIM[0], GIM[1], F0 + 4.0), 2.0)
    place(M, 'Console', Fr(GIM[0] - 1.4, GIM[1] + 3.0, 0), 0, 0, F0, -90)
    place(M, 'Chair', Fr(GIM[0] - 1.4, GIM[1] + 3.0, 0), 0, .95, F0, -90)


# -- climbing tower ---------------------------------------------------------------------------------------------------------------
def climbing(M):
    f = Fr(CLIMB[0], CLIMB[1], 90)            # a toward +v (the climbing face looks into the hall), b along the wall
    H = 6.2
    with M.piece('ClimbingTower', 'Props', interior=True, cell='Plywood') as s:
        ls = LS(s, f)
        ls.box((-.25, -1.6, F0), (0, 1.6, F0 + H))                                                # the wall
        with ls.cell('Cardboard'):                                                               # sisal-wrapped posts at its ends
            for b in (-1.8, 1.8):
                ls.cyl((-.1, b, F0), (-.1, b, F0 + H + .6), .17, 10)
        with ls.cell('CarpetEdge'):                                                              # round carpeted perches
            for b, z, r in ((-1.8, 1.4, .45), (1.8, 2.6, .5), (-1.8, 3.8, .5), (1.8, 5.0, .45), (0.0, H + .2, .9)):
                ls.cyl((.15, b, F0 + z - .08), (.15, b, F0 + z), r, 12)
        with ls.cell('FabricMustard'):
            ls.hull([(.15 + .45 * math.cos(t), .45 * math.sin(t), F0 + H + .2 + dz) for t in [k * .8 for k in range(8)] for dz in (0, .12)])   # lookout cushion
        with ls.cell('Rubber'):
            ls.cyl((-.1, 0, F0 + H - .02), (-.1, 0, F0 + H + .2), .2, 10)                         # the lookout's post top
        k = 0
        for i in range(9):                                                                       # holds, bright and many
            for j in range(-3, 4):
                if (i * 7 + j * 3) % 4 == 1:
                    continue
                b = j * .42 + (.12 if i % 2 else -.1)
                z = F0 + .45 + i * .62 + ((j * 13) % 5) * .04
                cellname = ('SafetyRed', 'SafetyYellow', 'SafetyBlue', 'FabricGreen', 'SafetyOrange')[k % 5]
                k += 1
                with ls.cell(cellname):
                    ls.hull([(0, b - .07, z - .05), (0, b + .08, z - .04), (0, b, z + .07), (.09, b + .01, z)])
        with ls.cell('FabricGrey'):
            ls.tube([(.3, 1.2, F0 + H + .1), (.32, 1.25, F0 + 4.0), (.35, 1.2, F0 + 2.2)], .03, 5)  # knotted rope
            for z in (2.6, 3.2, 3.8):
                ls.cyl((.33, 1.22, F0 + z - .06), (.33, 1.22, F0 + z + .06), .055, 6)
        with ls.cell('Brass'):
            ls.cyl((.35, 1.2, F0 + 2.12), (.35, 1.2, F0 + 2.22), .06, 6)                          # the bell at its end
        with ls.cell('FabricBlue'):
            ls.box((0, -2.2, F0), (2.0, 2.2, F0 + .25))                                           # crash mats
            ls.box((2.0, -1.4, F0), (2.8, 1.4, F0 + .2))
    col_box(M, f, (-.3, -2.0, F0), (.02, 2.0, F0 + H + .6))


# -- the bays under the upper floor -------------------------------------------------------------------------------------------------
def partition(M, s, u0, u1, v, h=2.8, doors=()):
    """Partition wall along u at v (faces +v), with closed door leaves drawn on it at (u, width)."""
    ls = LS(s)
    solid(M, ls, (u0, v - .12, F0), (u1, v, F0 + h))


def bays(M):
    # back partition with closed doors (stores, showers, plant room), and a white cap
    segs = [(-22.0, -14.4), (-13.6, -4.4), (-3.6, 5.6), (6.4, 15.6), (16.4, 25.0)]
    with M.piece('BayWalls', 'PaintedWall', interior=True) as s:
        for a, b in segs:
            partition(M, s, a, b, BACK)
        ls = LS(s)
        for u0, u1, v0, v1 in ((-22.3, -22.0, BACK - 2.5, BACK), (24.9, 25.2, BACK - 2.5, BACK)):
            solid(M, ls, (u0, v0, F0), (u1, v1, F0 + 2.8))
    with M.piece('BayDoors', 'Props', interior=True, cell='Oak') as s:
        ls = LS(s)
        for u, sign in ((-17.0, 'FirstAid'), (-8.0, None), (1.0, None), (11.0, None), (22.0, None)):
            ls.box((u - .5, BACK, F0), (u + .5, BACK + .03, F0 + 1.55))
            with ls.cell('BrushedSteel'):
                ls.box((u + .32, BACK + .03, F0 + .7), (u + .42, BACK + .06, F0 + .74))
            with ls.cell('PaintedWhiteMetal'):
                ls.box((u - .58, BACK, F0), (u + .58, BACK + .02, F0 + 1.62))
    with M.piece('BayCaps', 'WhiteSteel', interior=True) as s:
        ls = LS(s)
        for a, b in segs:
            ls.box((a, BACK - .15, F0 + 2.8), (b, BACK + .03, F0 + 2.86))
            ls.box((a, BACK - .14, F0), (b, BACK + .02, F0 + .08))                               # skirting
    medical(M)
    gym(M)
    suitup(M)
    lockers(M)


def medical(M):
    f = Fr(-19.0, -13.0, 0)
    with M.piece('Medical', 'Props', interior=True, cell='PaintedWhiteMetal') as s:
        ls = LS(s, f)
        # examination couch, its head raised
        ls.box((-1.2, -3.5, F0), (-1.1, -3.4, F0 + .4))
        with ls.cell('BrushedSteel'):
            ls.box((-1.3, -3.9, F0 + .02), (.1, -3.2, F0 + .08))
            for a in (-1.2, 0.0):
                ls.box((a - .04, -3.6, F0 + .08), (a + .04, -3.5, F0 + .4))
        with ls.cell('Leather'):
            ls.box((-1.35, -3.85, F0 + .4), (-.25, -3.25, F0 + .48))
            ls.hull([(a, b, z) for b in (-3.85, -3.25) for a, z in ((-.25, F0 + .4), (-.25, F0 + .48), (.15, F0 + .7), (.12, F0 + .78))])
        with ls.cell('Paper'):
            ls.box((-1.3, -3.7, F0 + .48), (.0, -3.4, F0 + .485))                                # paper roll on the couch
        # cabinet with the first aid sign, a sink, a scale, the vision chart
        with ls.cell('PaintedWhiteMetal'):
            ls.box((1.0, -4.9, F0), (2.6, -4.5, F0 + .5))
        with ls.cell('Laminate'):
            ls.box((.98, -4.92, F0 + .5), (2.62, -4.45, F0 + .53))
        with ls.cell('Ceramic'):
            ls.box((1.6, -4.85, F0 + .45), (2.0, -4.55, F0 + .56))
        with ls.cell('Chrome'):
            ls.beam((1.8, -4.85, F0 + .53), (1.8, -4.7, F0 + .68), .02, .02)
        ls.box((.9, -4.95, F0 + .9), (2.7, -4.75, F0 + 1.5))                                     # wall cupboard
        with ls.cell('GreyPlastic'):
            ls.box((3.2, -3.0, F0), (3.55, -2.65, F0 + .05))                                     # scale
            ls.beam((3.5, -2.82, F0 + .05), (3.5, -2.82, F0 + 1.3), .03, .03)
        with ls.cell('PrintedPaper', axis=(0, 1, 0)):
            ls.box((-.6, -4.98, F0 + .9), (-.2, -4.95, F0 + 1.45))                               # chart
        # privacy curtain on a rail
        with ls.cell('FabricGreen'):
            for k in range(6):
                a = -1.6 + k * .32
                ls.box((a, -2.6 - .04 * (k % 2), F0 + .25), (a + .3, -2.56 - .04 * (k % 2), F0 + 2.4))
        with ls.cell('Chrome'):
            ls.box((-1.7, -2.6, F0 + 2.42), (.4, -2.56, F0 + 2.45))
            for a in (-1.7, .4):
                ls.box((a, -2.6, F0 + 2.45), (a + .03, -2.57, UZ - .45))
        # monitor on its stand
        with ls.cell('GreyPlastic'):
            ls.cyl((.7, -3.2, F0), (.7, -3.2, F0 + .05), .25, 5)
            ls.cyl((.7, -3.2, F0 + .05), (.7, -3.2, F0 + 1.0), .025, 5)
            ls.box((.6, -3.4, F0 + 1.0), (.75, -3.0, F0 + 1.3))
    col_box(M, f, (-1.35, -3.9, F0), (.15, -3.2, F0 + .78))
    # a second bay: a bed with its curtain, a stretcher trolley, oxygen bottles, a bench for the waiting
    g = f.sub(-3.4, 0, 0)
    with M.piece('Medical', 'Props', interior=True, cell='PaintedWhiteMetal') as s:
        ls = LS(s, g)
        with ls.cell('BrushedSteel'):
            ls.box((-1.3, -3.9, F0 + .3), (.1, -3.2, F0 + .36))
            for a in (-1.2, 0.0):
                for b in (-3.8, -3.3):
                    ls.box((a - .02, b - .02, F0), (a + .02, b + .02, F0 + .3))
        with ls.cell('Mattress'):
            ls.box((-1.28, -3.88, F0 + .36), (.08, -3.22, F0 + .44))
        with ls.cell('Towel'):
            ls.hull([(a, b, F0 + .44 + dz) for a in (-1.2, -.95) for b in (-3.8, -3.3) for dz in (0, .06)])
        with ls.cell('FabricGreen'):
            for k in range(4):
                a = -1.4 + k * .32
                ls.box((a, -2.6 - .04 * (k % 2), F0 + .25), (a + .3, -2.56 - .04 * (k % 2), F0 + 2.4))
        with ls.cell('Chrome'):
            ls.box((-1.5, -2.6, F0 + 2.42), (.4, -2.56, F0 + 2.45))
        with ls.cell('FabricBlue'):                                                              # stretcher trolley
            ls.box((.8, -1.6, F0 + .42), (1.2, -.4, F0 + .48))
        with ls.cell('BrushedSteel'):
            ls.box((.82, -1.55, F0 + .1), (1.18, -.45, F0 + .13))
            for a in (.85, 1.15):
                for b in (-1.5, -.5):
                    ls.box((a - .015, b - .015, F0 + .05), (a + .015, b + .015, F0 + .42))
                    with ls.cell('Rubber'):
                        ls.cyl((a - .02, b, F0 + .04), (a + .02, b, F0 + .04), .04, 6)
        with ls.cell('PaintedGreenMetal'):
            for k in range(3):
                ls.cyl((-1.9 + k * .2, -4.6, F0), (-1.9 + k * .2, -4.6, F0 + .7), .08, 8)            # oxygen
        with ls.cell('Oak'):
            ls.box((2.6, -1.2, F0 + .27), (3.0, .4, F0 + .3))                                    # bench
            for b in (-1.0, .2):
                ls.box((2.65, b - .03, F0), (2.95, b + .03, F0 + .27))
    col_box(M, g, (-1.3, -3.9, F0), (.1, -3.2, F0 + .5))
    col_box(M, g, (.8, -1.6, F0), (1.2, -.4, F0 + .48))
    col_box(M, g, (-2.0, -4.7, F0), (-1.4, -4.5, F0 + .7))
    col_box(M, f, (.95, -4.95, F0), (2.65, -4.45, F0 + .55))
    with M.piece('MedicalScreens', 'Screens', interior=True) as s:
        ls = LS(s, f)
        with ls.cell('KittenMedical', axis=(-1, 0, 0)):
            ls.box((.58, -3.38, F0 + 1.02), (.6, -3.02, F0 + 1.28))
    with M.piece('MedicalSigns', 'Signs', interior=True) as s:
        ls = LS(s, f)
        with ls.cell('FirstAid', axis=(0, 1, 0)):
            ls.box((1.5, -4.75, F0 + 1.55), (1.9, -4.73, F0 + 1.95))
    place(M, 'Chair', f, 1.2, -2.6, F0, 160)
    place(M, 'Bin', f, 2.8, -4.4, F0)
    place(M, 'Plant', f, 3.6, -4.5, F0)


def gym(M):
    f = Fr(0, 0, 0)
    for i, u in enumerate((-12.9, -11.6, -10.3, -9.0)):
        place(M, 'Treadmill', f, u, -10.4, F0, 90 + (i % 2) * 2 - 1)
    for i, u in enumerate((-12.6, -11.4, -10.2, -9.0, -7.8)):
        place(M, 'ExerciseBike', f, u, -13.0, F0, 90 + (i * 3) % 5 - 2)
    with M.piece('GymFloor', 'Props', interior=True, cell='Rubber') as s:
        ls = LS(s)
        ls.box((-13.7, -17.8, F0), (-4.3, -8.4, F0 + .02))
        ls.box((-3.7, -17.8, F0), (5.5, -8.4, F0 + .02))
    with M.piece('Weights', 'Props', interior=True, cell='PaintedGreyMetal') as s:
        ls = LS(s)
        # power rack with a bar on its hooks
        for a in (-2.9, -1.7):
            for b in (-16.6, -15.8):
                ls.box((a - .03, b - .03, F0), (a + .03, b + .03, F0 + 1.6))
        ls.box((-2.95, -16.65, F0 + 1.6), (-1.65, -15.75, F0 + 1.64))
        with ls.cell('Chrome'):
            ls.cyl((-3.3, -15.8, F0 + .95), (-1.3, -15.8, F0 + .95), .015, 5)
        with ls.cell('Rubber'):
            for a in (-3.15, -1.45):
                ls.cyl((a - .03, -15.8, F0 + .95), (a + .03, -15.8, F0 + .95), .16, 10)
        # bench
        with ls.cell('Leather'):
            ls.box((-2.6, -14.9, F0 + .27), (-2.0, -13.4, F0 + .33))
        ls.box((-2.35, -14.6, F0), (-2.25, -13.7, F0 + .27))
        # dumbbell rack and dumbbells, kettlebells, a plate tree
        ls.box((.0, -17.6, F0), (2.4, -17.0, F0 + .5))
        with ls.cell('BlackPlastic'):
            for k in range(8):
                a = .2 + k * .28
                r = .035 + .006 * k
                ls.cyl((a, -17.45, F0 + .52 + r), (a, -17.15, F0 + .52 + r), r * 1.6, 6)
            for k in range(5):
                ls.lathe([(0, 0), (.08 + .01 * k, .02), (.09 + .01 * k, .1), (.03, .16), (0, .2)], (.3 + k * .4, -16.6, F0), n=6)
        with ls.cell('Rubber'):
            ls.box((3.1, -17.3, F0), (3.5, -16.9, F0 + .06))
            ls.cyl((3.3, -17.1, F0 + .06), (3.3, -17.1, F0 + .8), .025, 5)
            for k in range(4):
                ls.cyl((3.3 - .015 - .03 * k, -17.1, F0 + .25 + .1 * k), (3.3 + .015 + .03 * k, -17.1, F0 + .25 + .1 * k), .22 - .03 * k, 10)
        with ls.cell('FabricBlue'):
            for a, b, r in ((1.0, -12.0, .3), (1.7, -12.4, .25)):
                ls.hull([(a + r * math.sin(t) * math.cos(p), b + r * math.sin(t) * math.sin(p), F0 + r + r * math.cos(t))
                         for t in (0, .8, 1.6, 2.4, math.pi) for p in (0, 1.3, 2.6, 3.9, 5.2)])     # exercise balls
        with ls.cell('FabricGreen'):
            for k in range(3):
                ls.box((-1.2 + k * .9, -11.5, F0 + .02), (-.6 + k * .9, -10.0, F0 + .035))       # yoga mats
        with ls.cell('Chrome'):
            ls.box((-3.6, -17.86, F0 + .3), (.0, -17.82, F0 + 2.0))                              # mirror
        with ls.cell('WhitePlastic'):
            ls.box((4.4, -17.7, F0), (4.8, -17.3, F0 + .75))                                     # water cooler
            ls.cyl((4.6, -17.5, F0 + .75), (4.6, -17.5, F0 + 1.05), .14, 8)
    for lo, hi in (((-2.95, -16.65, F0), (-1.65, -15.75, F0 + 1.64)), ((0, -17.6, F0), (2.4, -17.0, F0 + .5)),
                   ((4.4, -17.7, F0), (4.8, -17.3, F0 + 1.05))):
        col_box(M, ROOT, lo, hi)
    with M.piece('GymSigns', 'Signs', interior=True) as s:
        ls = LS(s)
        with ls.cell('Training', axis=(0, 1, 0)):
            ls.box((-10.0, BACK + .01, F0 + 2.0), (-7.6, BACK + .03, F0 + 2.6))
    with M.piece('GymScreens', 'Screens', interior=True) as s:
        ls = LS(s)
        with ls.cell('Clocks', axis=(0, 1, 0)):
            ls.box((-12.8, BACK + .01, F0 + 1.7), (-11.0, BACK + .03, F0 + 2.8))


def suitup(M):
    # air panels on the back wall, red recliners before them, suits on stands facing the hall, the helmet shelf, boots
    with M.piece('SuitPanels', 'Props', interior=True, cell='PaintedGreyMetal') as s:
        ls = LS(s)
        for k, u in enumerate((7.2, 9.4, 11.6, 13.8)):
            ls.box((u - .8, BACK, F0 + .75), (u + .8, BACK + .05, F0 + 2.0))
            for a in (u - .7, u + .7):
                ls.box((a - .04, BACK, F0), (a + .04, BACK + .1, F0 + .75))                      # its legs
            with ls.cell('Gauges', axis=(0, 1, 0)):
                ls.box((u - .6, BACK + .05, F0 + 1.15), (u + .1, BACK + .07, F0 + 1.75))
            with ls.cell('Connectors', axis=(0, 1, 0)):
                ls.box((u + .2, BACK + .05, F0 + .95), (u + .7, BACK + .07, F0 + 1.35))
            with ls.cell('BrushedSteel'):
                ls.tube([(u + .45, BACK + .08, F0 + .95), (u + .45, BACK + .25, F0 + .6), (u + .1, BACK + .6, F0 + .1), (u - .3, BACK + .9, F0 + .02)], .02, 5)
        with ls.cell('Whiteboard', axis=(0, 1, 0)):
            ls.box((15.0, BACK, F0 + .8), (15.6, BACK + .04, F0 + 2.2))                           # the checklist board
        with ls.cell('Labels', axis=(0, 1, 0)):
            ls.box((15.05, BACK + .04, F0 + 1.7), (15.55, BACK + .05, F0 + 2.1))
        # little tables with orange cases between the recliners
        for u in (8.3, 10.5, 12.7):
            with ls.cell('Laminate'):
                ls.box((u - .2, -16.0, F0), (u + .2, -15.6, F0 + .38))
            with ls.cell('SafetyOrange'):
                ls.box((u - .16, -15.95, F0 + .38), (u + .16, -15.7, F0 + .62))
        # helmet shelf, freestanding, two tiers
        with ls.cell('PaintedWhiteMetal'):
            for v in (-10.0, -12.0, -14.0):
                ls.box((15.3, v - .03, F0), (15.36, v + .03, F0 + 1.3))
            for z in (.55, 1.0):
                ls.box((15.05, -14.05, F0 + z), (15.4, -9.95, F0 + z + .03))
    for i, u in enumerate((7.2, 9.4, 11.6, 13.8)):
        place(M, 'Recliner', ROOT, u, -16.7, F0, 90 + (5, -8, 3, -4)[i])
        place(M, 'Boots', ROOT, u + .5, -15.5, F0, 70 + 30 * (i % 2))
    for i in range(6):
        u = 7.0 + 1.35 * i
        place(M, 'Suit', ROOT, u, -11.0, F0, 90 + (i % 3 - 1) * 4)
    for k in range(7):
        b = -10.3 - .52 * k
        z = F0 + (.58 if k % 2 else 1.03)
        place(M, 'Helmet', ROOT, 15.22, b, z, 180 + (k * 23) % 40 - 20, collider=False)
    place(M, 'Helmet', ROOT, 12.0, -15.85, F0 + .62, 150, collider=False)
    for k in range(4):
        place(M, 'Boots', ROOT, 15.2, -10.2 - .9 * k, F0, 180)
    col_box(M, ROOT, (15.0, -14.1, F0), (15.45, -9.9, F0 + 1.3))
    with M.piece('SuitSigns', 'Signs', interior=True) as s:
        ls = LS(s)
        with ls.cell('SuitUp', axis=(0, 1, 0)):
            ls.box((9.3, BACK + .01, F0 + 2.15), (11.7, BACK + .03, F0 + 2.75))


def lockers(M):
    # two back-to-back rows of lockers with benches, near the stair
    for row, (v, yaw) in enumerate(((-13.0, 90), (-13.42, -90), (-16.5, 90))):
        for i in range(14):
            u = 17.2 + .38 * i
            place(M, 'Locker', ROOT, u, v, F0, yaw)
    with M.piece('LockerBenches', 'OakSlats', interior=True) as s:
        ls = LS(s)
        for v in (-11.9, -14.8):
            ls.box((17.4, v - .17, F0 + .27), (21.8, v + .17, F0 + .31))
            for u in (17.6, 19.6, 21.6):
                ls.box((u - .03, v - .12, F0), (u + .03, v + .12, F0 + .27))
    with M.piece('LockerThings', 'Props', interior=True, cell='Towel') as s:
        ls = LS(s)
        ls.box((18.0, -12.0, F0 + .31), (18.4, -11.8, F0 + .34))
        ls.hull([(19.5, -14.9, F0 + .31), (19.9, -14.7, F0 + .31), (19.7, -14.8, F0 + .36), (19.45, -14.65, F0 + .31)])
        with ls.cell('FabricBlue'):
            ls.box((21.0, -11.95, F0 + .31), (21.35, -11.75, F0 + .44))                        # a kit bag
        with ls.cell('WhitePlastic'):
            ls.cyl((20.6, -11.85, F0 + .31), (20.6, -11.85, F0 + .5), .035, 6)                  # water bottle
    for u in (18.2, 20.9):
        place(M, 'Boots', ROOT, u, -12.4, F0, 90)
    with M.piece('LockerSigns', 'Signs', interior=True) as s:
        ls = LS(s)
        with ls.cell('CrewQuarters', axis=(0, 1, 0)):
            ls.box((18.0, BACK + .01, F0 + 2.0), (20.4, BACK + .03, F0 + 2.6))


# -- the hall: signs, extinguishers, bins, plants, a notice board, the way from the door ----------------------------------------------
def hall_dressing(M):
    with M.piece('Walkway', 'Props', interior=True, cell='SafetyYellow') as s:
        path = [(-6.5, 20.5), (0.0, 17.2), (20.0, 8.2), (29.0, 1.0)]
        for side in (-1.3, 1.3):
            for p, q in zip(path, path[1:]):
                d = (q[0] - p[0], q[1] - p[1])
                ln = math.hypot(*d)
                n = (-d[1] / ln * side, d[0] / ln * side)
                k = int(ln / 1.0)
                for i in range(k):                                                          # dashed edge lines
                    a = (p[0] + d[0] * i / k + n[0], p[1] + d[1] * i / k + n[1])
                    b = (p[0] + d[0] * (i + .6) / k + n[0], p[1] + d[1] * (i + .6) / k + n[1])
                    mid = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, F0 + .004)
                    along = ((b[0] - a[0]) / 2, (b[1] - a[1]) / 2, 0)
                    across = (-d[1] / ln * .04, d[0] / ln * .04, 0)
                    panel(s, 'SafetyYellow', ROOT.p(mid), ROOT.d(along), ROOT.d(across))
    for (u, v) in ((-13.2, 21.2), (-3.4, 24.6), (24.0, 12.0), (26.0, 9.0)):
        place(M, 'Plant', ROOT, u, v, F0, u * 17)
    for (u, v, a) in ((-10.0, 17.0, 0), (16.0, 6.5, 90), (24.0, -7.0, 90)):
        place(M, 'Extinguisher', ROOT, u, v, F0, a)
        place(M, 'Bin', ROOT, u + .6, v, F0)
    # sign posts: at the door from Mission Control and at the foot of the stair
    with M.piece('HallSignPosts', 'GreySteel', interior=True) as s:
        ls = LS(s)
        for (u, v) in ((-2.5, 21.6), (22.4, 1.2)):
            ls.box((u - .04, v - .04, F0), (u + .04, v + .04, F0 + 2.2))
            ls.box((u - .25, v - .25, F0), (u + .25, v + .25, F0 + .04))
    with M.piece('HallSigns', 'Signs', interior=True) as s:
        for (u, v), plates in (((-2.5, 21.6), ('Training', 'ToMissionControlR', 'CrewQuarters')),
                               ((22.4, 1.2), ('CrewQuarters', 'Training', 'ToMissionControlL'))):
            ls = LS(s, Fr(u, v, 0))
            for k, name in enumerate(plates):
                with ls.cell(name, axis=(1, 0, 0)):
                    ls.box((.04, -.6, F0 + 1.95 - .32 * k), (.06, .6, F0 + 2.2 - .32 * k))
            with ls.cell('AstronautHall', axis=(-1, 0, 0)):
                ls.box((-.06, -.6, F0 + 1.95), (-.04, .6, F0 + 2.2))
    with M.piece('NoticeBoard', 'Props', interior=True, cell='Corkboard') as s:
        ls = LS(s, Fr(26.5, -6.5, 180))
        ls.box((-.03, -.8, F0 + .6), (0, .8, F0 + 1.6))
        with ls.cell('Oak'):
            ls.box((-.04, -.85, F0 + .55), (0, .85, F0 + .6))
            for b in (-.75, .75):
                ls.box((-.04, b - .03, F0), (.0, b + .03, F0 + 1.65))
        for k, (b, z, name) in enumerate(((-.5, 1.3, 'PrintedPaper'), (.1, 1.35, 'PhotoFrame'), (.5, 1.0, 'StickyNotes'), (-.2, .85, 'PrintedPaper'))):
            with ls.cell(name, axis=(-1, 0, 0)):
                ls.box((-.045, b - .14, F0 + z - .18), (-.03, b + .14, F0 + z + .18))
    col_box(M, Fr(26.5, -6.5, 180), (-.05, -.9, F0), (.01, .9, F0 + 1.65))
