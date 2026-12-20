"""The Astronaut Hall's pictures and the training hall's working clutter: station numbers on the floor, the mission clock,
murals hung under the upper floor, wall bands, posters, the schedule, the dive boards and the diving rack at the tank,
umbilicals over its rim, cable covers to the machines, cable trays and ducts under the deck, instrument racks, monitors on
stands, trolleys, crates. Pictures are module crew's own atlas CrewArt (crew_art.py).

    import crew_decor; crew_decor.build(M)
"""
import math

from crew_geo import F0, UZ, ROOT, Fr, LS, place, col_box, col_cyl
from interior_panels import panel
from crew_training import BACK, PC, POOL_R, TANK_Z, WATER_Z

SLAB = .45


def build(M):
    floor_numbers(M)
    hall_walls(M)
    murals(M)
    pool_side(M)
    services(M)
    clutter(M)


# -- station numbers painted on the floor, readable walking in from the door ---------------------------------------------------
STATIONS = [(-10.4, 10.4), (-1.3, 6.8), (13.5, 1.4), (-4.0, 3.0), (-11.5, -3.6), (11.0, -7.2)]


def floor_numbers(M):
    with M.piece('StationNumbers', 'CrewArt', interior=True) as s:
        ls = LS(s)
        for k, (u, v) in enumerate(STATIONS):
            with ls.cell(f'Station{k + 1}', axis=(0, 0, 1), up=(0, -1, 0)):
                ls.box((u - .55, v - .55, F0 + .018), (u + .55, v + .55, F0 + .022))


# -- the back partition: a blue band under its cap, the mission clock over the middle door, posters, the schedule ----------------
def hall_walls(M):
    segs = [(-22.0, -14.4), (-13.6, -4.4), (-3.6, 5.6), (6.4, 15.6), (16.4, 25.0)]
    with M.piece('HallBand', 'CrewArt', interior=True) as s:
        ls = LS(s)
        for a, b in segs:
            with ls.cell('BlueBand', axis=(0, 1, 0)):
                ls.box((a, BACK, F0 + 2.5), (b, BACK + .012, F0 + 2.78))
    with M.piece('HallPictures', 'CrewArt', interior=True) as s:
        ls = LS(s)
        with ls.cell('MissionClock', axis=(0, 1, 0)):
            ls.box((.2, BACK + .04, F0 + 1.75), (1.8, BACK + .07, F0 + 2.55))
        with ls.cell('TrainingSchedule', axis=(0, 1, 0)):
            ls.box((-7.0, BACK + .01, F0 + 1.15), (-4.8, BACK + .03, F0 + 2.25))
        for u, name in ((2.6, 'PosterHydrate'), (3.5, 'PosterFloat')):
            with ls.cell(name, axis=(0, 1, 0)):
                ls.box((u - .3, BACK + .01, F0 + .95), (u + .3, BACK + .025, F0 + 2.15))
    with M.piece('ClockCase', 'Props', interior=True, cell='BlackPlastic') as s:
        ls = LS(s)
        ls.box((.15, BACK, F0 + 1.7), (1.85, BACK + .04, F0 + 2.6))


# -- murals hung as banners under the upper floor's edge, facing the hall ----------------------------------------------------------
def murals(M):
    top = UZ - SLAB
    with M.piece('Murals', 'CrewArt', interior=True) as s:
        ls = LS(s)
        for (a, b), name in (((7.4, 13.4), 'MuralTraining'), ((-12.6, -6.6), 'MuralCorps')):
            with ls.cell(name, axis=(0, 1, 0)):
                ls.box((a, -7.93, top - 1.6), (b, -7.91, top - .1))
    with M.piece('MuralRods', 'Props', interior=True, cell='BrushedAluminium') as s:
        ls = LS(s)
        for a, b in ((7.4, 13.4), (-12.6, -6.6)):
            ls.box((a - .05, -7.95, top - .14), (b + .05, -7.89, top - .1))
            ls.box((a - .05, -7.95, top - 1.64), (b + .05, -7.89, top - 1.6))
            for u in (a + .3, b - .3):
                ls.box((u - .01, -7.93, top - .1), (u + .01, -7.91, top))


# -- at the tank: dive boards on a stand, a rack of diving gear, umbilicals over the rim from a reel ------------------------------
def pool_side(M):
    st = Fr(11.0, 3.6, 180)                         # a toward the tank (-u)
    with M.piece('DiveStand', 'Props', interior=True, cell='BrushedAluminium') as s:
        ls = LS(s, st)
        for b in (-1.1, 1.1):
            ls.box((-.03, b - .03, F0), (.03, b + .03, F0 + 1.9))
            ls.box((-.25, b - .03, F0), (.25, b + .03, F0 + .04))
    with M.piece('DiveBoards', 'CrewArt', interior=True) as s:
        ls = LS(s, st)
        with ls.cell('PlanBoard', axis=(1, 0, 0)):
            ls.box((.03, -1.05, F0 + 1.0), (.05, .0, F0 + 1.55))
        with ls.cell('DiveBoard', axis=(1, 0, 0)):
            ls.box((.03, .05, F0 + 1.0), (.05, 1.05, F0 + 1.55))
        with ls.cell('PosterFloat', axis=(-1, 0, 0)):
            ls.box((-.05, -.3, F0 + .5), (-.03, .3, F0 + 1.7))
    col_box(M, st, (-.25, -1.15, F0), (.25, 1.15, F0 + 1.9))
    # diving rack: tanks, fins, masks, a weight belt
    rk = Fr(9.6, 9.9, 225)
    with M.piece('DiveRack', 'Props', interior=True, cell='PaintedGreyMetal') as s:
        ls = LS(s, rk)
        for b in (-.8, .8):
            ls.box((-.2, b - .03, F0), (.2, b + .03, F0 + 1.2))
        for z in (.35, .8, 1.18):
            ls.box((-.2, -.8, F0 + z), (.2, .8, F0 + z + .03))
        for k in range(4):
            b = -.6 + k * .4
            with ls.cell(('SafetyYellow', 'SafetyYellow', 'SafetyBlue', 'PaintedWhiteMetal')[k]):
                ls.cyl((0, b, F0 + .38), (0, b, F0 + .78), .09, 10)                                       # tanks
            with ls.cell('BlackPlastic'):
                ls.cyl((0, b, F0 + .78), (0, b, F0 + .84), .03, 6)
        with ls.cell('SafetyBlue'):
            for k in range(3):
                ls.prism([(0, 0), (.3, -.08), (.3, .08)], (-.1 + .05 * k, -.5 + .35 * k, F0 + .83), (0, 1, 0), (0, 0, 1), -.05, .05)
        with ls.cell('BlackPlastic'):
            for k in range(3):
                ls.hull([(a, .3 + .25 * k + b, F0 + 1.21 + z) for a in (-.06, .06) for b in (-.08, .08) for z in (0, .05)])   # masks
            ls.box((-.18, -.8, F0 + .02), (.18, .8, F0 + .07))
    col_box(M, rk, (-.22, -.85, F0), (.22, .85, F0 + 1.3))
    # umbilicals: a reel by the tank, three hoses up over the rim and down into the water
    a = math.radians(200)
    rim = (PC[0] + (POOL_R + .3) * math.cos(a), PC[1] + (POOL_R + .3) * math.sin(a))
    inn = (PC[0] + (POOL_R - .5) * math.cos(a), PC[1] + (POOL_R - .5) * math.sin(a))
    reel = (PC[0] + (POOL_R + 1.6) * math.cos(a), PC[1] + (POOL_R + 1.6) * math.sin(a))
    place(M, 'CableReel', ROOT, reel[0], reel[1], F0, math.degrees(a) + 90)
    with M.piece('Umbilicals', 'Props', interior=True, cell='SafetyYellow') as s:
        ls = LS(s)
        for k, d in enumerate((-.12, 0, .12)):
            o = (-math.sin(a) * d, math.cos(a) * d)
            with ls.cell(('SafetyYellow', 'SafetyBlue', 'SafetyRed')[k]):
                ls.tube([(reel[0] + o[0], reel[1] + o[1], F0 + .35), ((reel[0] + rim[0]) / 2 + o[0], (reel[1] + rim[1]) / 2 + o[1], F0 + .05),
                         (rim[0] + .3 * math.cos(a) + o[0], rim[1] + .3 * math.sin(a) + o[1], F0 + .05),
                         (rim[0] + .1 * math.cos(a) + o[0], rim[1] + .1 * math.sin(a) + o[1], TANK_Z + .15),
                         (inn[0] + .4 * math.cos(a) + o[0], inn[1] + .4 * math.sin(a) + o[1], TANK_Z + .2),
                         (inn[0] + o[0], inn[1] + o[1], WATER_Z - .6)], .025, 6)


# -- under the deck: cable trays and a duct between the ribs; cable covers along the floor to the simulator and the centrifuge -----
def services(M):
    top = UZ - SLAB
    spans = [(-23.6, -14.4), (-13.6, -4.4), (-3.6, 5.6), (6.4, 15.6), (16.4, 24.0)]
    # A single U-shaped channel replaces three overlapping plates. Only the
    # final bay is shorter. The two trays and neighbouring duct share hangers.
    trays = (-15.2, -13.6)
    duct = -16.8
    section = [(-.2, -.42), (.2, -.42), (.2, -.33), (.19, -.33),
               (.19, -.4), (-.19, -.4), (-.19, -.33), (-.2, -.33)]
    for name, (a, b) in (('CrewCableTray', spans[0]), ('CrewShortTray', spans[-1])):
        length = b - a
        with M.prop(name, 'Props', structure='interior', cell='BrushedSteel') as s:
            s.prism(section, (0, 0, 0), (0, 1, 0), (0, 0, 1), 0, length)
            with s.cell('Cables', axis=(0, 0, 1)):
                s.box((.05, -.17, -.4), (length - .05, .17, -.36))
    with M.prop('CrewTrayHanger', 'Props', structure='interior', cell='BrushedSteel') as s:
        for v in trays:
            d = v - duct
            s.box((-.01, d - .21, -.42), (.01, d - .2, 0))
            s.box((-.01, d + .2, -.42), (.01, d + .21, 0))
        with s.cell('PaintedWhiteMetal'):
            s.box((-.01, -.01, -.1), (.01, .01, 0))
    with M.piece('Ducts', 'Props', interior=True, cell='PaintedWhiteMetal') as s:
        ls = LS(s)
        for a, b in spans:
            name = 'CrewShortTray' if (a, b) == spans[-1] else 'CrewCableTray'
            for v in trays:
                place(M, name, ROOT, a, v, top)
            ls.cyl((a, duct, top - .32), (b, duct, top - .32), .22, 12)
            for u in range(int(a) + 1, int(b), 3):
                place(M, 'CrewTrayHanger', ROOT, u, duct, top)
        for u in (-9.0, 1.0, 11.0):                                                                     # vents down into the bays
            ls.box((u - .25, -16.8 - .25, top - .66), (u + .25, -16.8 + .25, top - .5))
            ls.cyl((u, -16.8, top - .5), (u, -16.8, top - .32), .14, 10)
    with M.piece('CableCovers', 'Props', interior=True, cell='HazardBands') as s:
        ls = LS(s)
        for p, q in (((14.6, BACK + .1), (14.6, -5.6)), ((-11.0, BACK + .1), (-11.0, -9.0)), ((-11.0, -9.0), (-13.6, 1.4))):
            d = (q[0] - p[0], q[1] - p[1])
            ln = math.hypot(*d)
            n = (-d[1] / ln, d[0] / ln)
            ls.hull([(p[0] + n[0] * w, p[1] + n[1] * w, F0 + h) for w, h in ((-.18, .002), (.18, .002), (-.07, .028), (.07, .028))]
                    + [(q[0] + n[0] * w, q[1] + n[1] * w, F0 + h) for w, h in ((-.18, .002), (.18, .002), (-.07, .028), (.07, .028))])


# -- racks, monitors on stands, trolleys, crates, mats, a whiteboard ---------------------------------------------------------------
def clutter(M):
    with M.prop('CrewMonitor', 'Props', structure='interior', cell='BlackPlastic') as s:
        s.cyl_z((0, 0), .22, 0, .03, 8)
        s.box((-.025, -.025, 0), (.025, .025, 1.05))
        s.box((-.03, -.3, 1.02), (.02, .3, 1.38))
        panel(s, 'ScreenOff', (.025, 0, 1.2), (0, .28, 0), (0, 0, .16))
    with M.piece('MonitorPictures', 'Screens', interior=True) as s:
        for u, v, yaw, cell in ((15.8, -6.4, 150, 'CrewFeed'), (-10.4, 13.6, 250, 'KittenMedical'), (-6.4, 1.2, 200, 'Trajectory')):
            place(M, 'CrewMonitor', ROOT, u, v, F0, yaw)
            f = Fr(u, v, yaw)
            panel(s, cell, f.p((.03, 0, F0 + 1.2)), f.d((0, .27, 0)), (0, 0, .15))
            col_cyl(M, ROOT, (u, v, F0), (u, v, F0 + 1.4), .25)
    # instrument racks
    racks = ((16.4, -7.2, 180), (17.0, -7.2, 180), (-12.9, 14.0, 230), (-13.4, 13.5, 230))
    with M.prop('CrewRackFace', 'Props', structure='interior', cell='PaintedGreyMetal') as s:
        s.box((-.22, -.26, 0), (.2, .26, 1.15))
        for cell, z0, z1 in (('ControlPanel', .7, 1.1), ('Gauges', .35, .65), ('Vents', .05, .3)):
            with s.cell(cell, axis=(1, 0, 0)):
                s.box((.2, -.24, z0), (.21, .24, z1))
    for u, v, yaw in racks:
        place(M, 'Rack', ROOT, u, v, F0, yaw)
    for u, v, yaw in racks:
        place(M, 'CrewRackFace', ROOT, u, v, F0, yaw)
        col_box(M, Fr(u, v, yaw), (-.22, -.26, F0), (.21, .26, F0 + 1.15))
    # trolleys and tool chests by the machines
    for (u, v, yaw) in ((17.6, 1.2, 90), (-7.0, -3.4, 20), (8.6, 0.8, 300), (-14.6, 12.0, 140)):
        place(M, 'ToolTrolley', ROOT, u, v, F0, yaw)
    place(M, 'ToolChest', ROOT, -21.0, -9.2, F0, 90)
    # crates stacked by the medical end and the lockers
    for (u, v, z, yaw) in ((-23.2, -8.6, 0, 5), (-23.2, -9.3, 0, -4), (-23.2, -8.95, .4, 12), (24.0, -9.0, 0, 3), (24.0, -9.7, 0, -6)):
        place(M, 'Crate', ROOT, u, v, F0 + z, yaw, collider=False)
    col_box(M, ROOT, (-23.6, -9.7, F0), (-22.8, -8.2, F0 + .8))
    col_box(M, ROOT, (23.6, -10.1, F0), (24.4, -8.6, F0 + .4))
    # stacked mats by the climbing tower, a whiteboard by the gimbal
    with M.piece('MatStack', 'Props', interior=True, cell='FabricBlue') as s:
        ls = LS(s, Fr(-12.6, -7.0, 10))
        for k in range(4):
            with ls.cell(('FabricBlue', 'FabricRed', 'FabricBlue', 'FabricMustard')[k]):
                ls.box((-.5 - .02 * k, -.7 + .03 * k, F0 + .1 * k), (.5 - .02 * k, .7 + .03 * k, F0 + .1 * k + .1))
    col_box(M, Fr(-12.6, -7.0, 10), (-.55, -.75, F0), (.5, .75, F0 + .4))
    place(M, 'Whiteboard', ROOT, -6.6, -2.2, F0, 60)
