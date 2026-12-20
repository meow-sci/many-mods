"""The props of module science (kit.PROPS): lab and clean-room things at kitten size (0.65 of human), low poly, on cells of
the shared Props atlas, except the grow rack and the rocks, which wear surfaces of the module's own Builds atlas. Local
frame: origin on the floor (or on the bench top for bench things), front facing +x.

    import science_props; science_props.build(M)

BENCH_Z is the top of the Workbench and LabIsland; things that stand on a bench are placed at that height."""
import math

BENCH_Z = .6


def workbench(M, name='Workbench', top='BrushedSteel'):
    """2.0 x 0.8 m. The Catman benches by the dome use powder coat to cut glare."""
    with M.prop(name, 'Props', cell='PaintedGreyMetal') as s:
        with s.cell(top):
            s.box((-1.0, -.4, BENCH_Z - .04), (1.0, .4, BENCH_Z))
        for x in (-.94, .94):
            s.box((x - .03, -.36, 0), (x + .03, .36, BENCH_Z - .04))          # end frames
        s.box((-.94, -.32, .12), (.94, .32, .14))                             # lower shelf


def build(M):
    # -- furniture ------------------------------------------------------------------------------------------------------
    workbench(M)
    with M.prop('Rack', 'Props', cell='PaintedGreyMetal') as s:           # ground support equipment rack, front +x
        with s.cell('BlackPlastic'):
            s.box((-.3, -.4, 0), (.3, .4, .06))
        s.box((-.3, -.4, .06), (.28, .4, 1.3))
        with s.cell('Connectors', axis=(1, 0, 0)):
            s.box((.28, -.37, .1), (.3, .37, 1.26))
    with M.prop('ToolTrolley', 'Props', cell='PaintedBlueMetal') as s:    # tool trolley with two torque wrenches on top
        s.box((-.24, -.38, .1), (.24, .38, .6))
        for i, (z0, z1) in enumerate(((.12, .27), (.29, .43), (.45, .58))):
            with s.cell('BrushedAluminium'):
                s.box((.24, -.35, z0), (.255, .35, z1))
        with s.cell('Rubber'):
            for y in (-.3, .3):
                s.box((-.2, y - .04, 0), (.2, y + .04, .1))
        with s.cell('Chrome'):
            s.beam((-.1, -.46, .55), (.1, -.46, .55), .02, .02, up=(0, 0, 1))
            s.box((-.1, -.46, .55), (-.08, -.38, .565))
            s.box((.08, -.46, .55), (.1, -.38, .565))
            for x, a in ((-.06, .2), (.08, -.15)):
                c, d = math.cos(a), math.sin(a)
                s.beam((x - .3 * d, -.3 * c, .615), (x + .3 * d, .3 * c, .615), .02, .015, up=(0, 0, 1))
                s.box((x + .3 * d - .025, .3 * c - .025, .605), (x + .3 * d + .025, .3 * c + .025, .63))
    with M.prop('LabIsland', 'Props', cell='PaintedWhiteMetal') as s:     # island bench, black epoxy top, reagent shelf
        s.box((-.45, -1.05, .06), (.45, 1.05, BENCH_Z - .03))
        with s.cell('BlackPlastic'):
            s.box((-.42, -1.02, 0), (.42, 1.02, .06))
            s.box((-.5, -1.1, BENCH_Z - .03), (.5, 1.1, BENCH_Z))
        with s.cell('BrushedSteel'):
            for y in (-1.0, 1.0):
                s.box((-.02, y - .02, BENCH_Z), (.02, y + .02, BENCH_Z + .55))
            s.box((-.12, -1.0, BENCH_Z + .36), (.12, 1.0, BENCH_Z + .38))
        with s.cell('WhitePlastic'):
            for y, h in ((-.7, .12), (-.5, .16), (.3, .1), (.55, .14)):
                s.box((-.05, y - .04, BENCH_Z + .38), (.05, y + .04, BENCH_Z + .38 + h))
    with M.prop('FumeHood', 'Props', cell='PaintedWhiteMetal') as s:      # back to -x, sash opening +x
        s.box((-.375, -.65, 0), (.3, .65, .5))                                # base cabinet
        with s.cell('BlackPlastic'):
            s.box((-.36, -.6, .5), (.32, .6, .53))                            # work surface
        for y in (-.65, .55):
            s.box((-.375, y, .53), (.375, y + .1, 1.35))                      # side cheeks
        s.box((-.375, -.65, 1.35), (.375, .65, 1.5))                          # head with the light
        s.box((-.375, -.55, .53), (-.33, .55, 1.35))                          # back baffle
        with s.cell('BrushedSteel'):
            s.box((.3, -.56, 1.0), (.36, .56, 1.04))                          # sash frame, raised half way
            s.box((.3, -.56, 1.31), (.36, .56, 1.35))
            s.cylinder((-.2, 0, 1.5), (-.2, 0, 1.75), .12, 8)                 # duct
        with s.cell('ControlPanel', axis=(1, 0, 0)):
            s.box((.375, .42, 1.38), (.38, .62, 1.47))
    with M.prop('Whiteboard', 'Props', cell='PaintedGreyMetal') as s:     # mobile whiteboard, writing faces +x
        with s.cell('Whiteboard', axis=(1, 0, 0)):
            s.box((-.02, -.75, .45), (.02, .75, 1.35))
        for y in (-.78, .78):
            s.box((-.025, y - .025, .05), (.025, y + .025, 1.38))
            s.box((-.2, y - .03, .02), (.2, y + .03, .06))
        s.box((.02, -.6, .44), (.08, .6, .46))                                # pen tray

    # -- clean room and workshop things ---------------------------------------------------------------------------------
    with M.prop('PartTray', 'Props', cell='WhitePlastic') as s:           # on a bench: a tray of brackets and fittings
        s.box((-.16, -.11, 0), (.16, .11, .025))
        with s.cell('BrushedAluminium'):
            s.box((-.12, -.07, .025), (-.02, .05, .045))
        with s.cell('Brass'):
            s.box((.02, -.06, .025), (.1, .02, .04))
    with M.prop('CableReel', 'Props', cell='Plywood') as s:               # spool on its side, axis along y
        for y in (-.17, .14):
            s.cylinder((0, y, .25), (0, y + .03, .25), .24, 10)
        with s.cell('SafetyOrange'):
            s.cylinder((0, -.14, .25), (0, .14, .25), .17, 8)
    with M.prop('CompCase', 'Props', cell='BlackPlastic') as s:           # rugged component case with a label
        s.box((-.3, -.2, 0), (.3, .2, .22))
        s.box((-.31, -.21, .22), (.31, .21, .3))
        with s.cell('Labels', axis=(1, 0, 0)):
            s.box((.3, -.12, .07), (.312, .12, .17))
    with M.prop('CleanSuit', 'Props', cell='SuitWhite') as s:             # coverall with hood hung on a wall hook (wall at -x)
        z0, z1 = .32, 1.22
        s.hull([(x, y, z) for x in (-.07, .05) for y in (-.16, .16) for z in (z0 + .42, z1 - .12)]
               + [(-.04, 0, z1 - .04), (.03, 0, z1 - .06)])                   # torso
        for y in (-.09, .09):
            s.hull([(-.06, y - .06, z0 + .44), (.05, y - .06, z0 + .44), (-.06, y + .06, z0 + .44), (.05, y + .06, z0 + .44),
                    (-.05, y - .05, z0), (.05, y - .05, z0), (-.05, y + .05, z0), (.05, y + .05, z0)])
            s.beam((0, y * 1.9, z1 - .16), (.02, y * 2.2, z0 + .4), .07, .06, up=(1, 0, 0))   # sleeves
        s.hull([(-.08, -.09, z1 - .14), (.06, -.09, z1 - .14), (-.08, .09, z1 - .14), (.06, .09, z1 - .14),
                (-.07, -.06, z1 + .06), (.04, -.06, z1 + .04), (-.07, .06, z1 + .06), (.04, .06, z1 + .04)])  # hood
        with s.cell('SafetyBlue'):
            s.box((.05, -.012, z0 + .45), (.058, .012, z1 - .1))              # zip placket
        with s.cell('BrushedSteel'):
            s.box((-.1, -.015, z1 + .04), (-.02, .015, z1 + .07))             # hook
    with M.prop('Microscope', 'Props', cell='WhitePlastic') as s:         # on a bench, eyepieces toward -x
        s.box((-.12, -.09, 0), (.12, .09, .03))
        s.box((-.11, -.03, .03), (-.06, .03, .26))                            # pillar
        s.beam((-.1, 0, .24), (.04, 0, .2), .06, .06, up=(0, 0, 1))           # arm
        with s.cell('BlackPlastic'):
            s.box((-.02, -.07, .1), (.1, .07, .115))                          # stage
            s.cylinder((.03, 0, .13), (.03, 0, .2), .02, 6)                   # objective
            s.cylinder((-.06, -.02, .26), (-.12, -.035, .3), .012, 6)         # eyepieces
            s.cylinder((-.06, .02, .26), (-.12, .035, .3), .012, 6)
        s.box((-.07, -.04, .22), (.06, .04, .27))                             # head
    with M.prop('Glassware', 'Glass') as s:                               # on a bench: beakers, a flask, cylinders
        s.cylinder((0, 0, 0), (0, 0, .09), .04, 8)
        s.cylinder((.09, .05, 0), (.09, .05, .06), .03, 8)
        s.cylinder((-.06, .1, 0), (-.06, .1, .07), .045, 8, r1=.012)          # Erlenmeyer flask
        s.cylinder((-.06, .1, .07), (-.06, .1, .12), .012, 6)
        s.cylinder((.05, -.09, 0), (.05, -.09, .17), .014, 6)                 # measuring cylinders
        s.cylinder((-.03, -.11, 0), (-.03, -.11, .13), .012, 6)
    with M.prop('Printer3D', 'Props', cell='BlackPlastic') as s:          # on a bench, door to +x
        s.box((-.2, -.2, 0), (.2, .2, .05))
        s.box((-.2, -.2, .4), (.2, .2, .44))
        for y in (-.2, .18):
            s.box((-.2, y, .05), (.2, y + .02, .4))
        s.box((-.2, -.18, .05), (-.18, .18, .4))
        with s.cell('BrushedAluminium'):
            s.box((-.14, -.14, .12), (.14, .14, .13))                         # bed
        with s.cell('SafetyRed'):
            s.box((-.05, -.04, .13), (.04, .06, .19))                         # a print in progress
        with s.cell('SafetyOrange'):
            s.cylinder((-.24, -.08, .52), (-.24, .08, .52), .08, 6)           # filament spool on top
    with M.prop('CamTripod', 'Props', cell='BlackPlastic') as s:          # test camera on a tripod, looking +x
        h = .9
        for a in (0, 120, 240):
            r = math.radians(a)
            s.beam((.28 * math.cos(r), .28 * math.sin(r), 0), (0, 0, h - .1), .025, .025, up=(0, 0, 1))
        s.box((-.03, -.03, h - .12), (.03, .03, h))
        s.box((-.08, -.06, h), (.08, .06, h + .1))
        with s.cell('ScreenOff'):
            s.cylinder((.08, 0, h + .05), (.16, 0, h + .05), .035, 8)

    # -- module atlas things ------------------------------------------------------------------------------------------
    with M.prop('GrowRack', 'Builds') as s:                               # plant growth rack, 1.4 long (y), lit pink
        _grow_rack(s, M.rng)
    with M.prop('Rock', 'Builds') as s:                                   # a basalt boulder, 0.8 x 0.7 x 0.45
        with s.surface('Basalt'):                                        # a lumpy hull of about 60 faces: rounded
            r = M.rng                                                    # mass, a few flat fractures, flat bottom
            pts = []
            for i in range(30):
                zf = 1 - 2 * (i + .5) / 30                               # Fibonacci points over an ellipsoid
                ring = math.sqrt(1 - zf * zf)
                a = i * 2.39996 + r.uniform(-.15, .15)
                k = r.uniform(.82, 1.0) * (1 - .12 * max(0.0, math.cos(a - 1.1)) ** 6)     # one flatter face
                z = max(0.0, (zf * .5 + .5) * .45 * k + r.uniform(-.02, .02))
                pts.append((.4 * ring * k * math.cos(a), .35 * ring * k * math.sin(a), z if zf > -.6 else 0.0))
            s.hull(pts)


def _grow_rack(s, rng):
    W, D = .7, .25
    shelves = (.1, .4, .7, 1.0)
    with s.surface('WhitePaint'):
        for x in (-D, D - .03):
            for y in (-W, W - .03):
                s.box((x, y, 0), (x + .03, y + .03, 1.25))
        for z in shelves:
            s.box((-D, -W, z - .03), (D, W, z))
        s.box((-D, -W, 1.22), (D, W, 1.25))
    with s.surface('GrowLight'):
        for z in shelves[1:] + (1.25,):
            for x in (-.1, .1):
                s.box((x - .02, -W + .05, z - .045), (x + .02, W - .05, z - .03))
    with s.surface('PlasticBlack'):
        for z in shelves:
            s.box((-D + .03, -W + .05, z), (D - .03, W - .05, z + .05))
    with s.surface('LeafGreen'):
        for z in shelves:
            for k in range(5):
                y = -W + .17 + k * (2 * W - .34) / 4 + rng.uniform(-.04, .04)
                h = rng.uniform(.1, .2)
                c = (rng.uniform(-.08, .08), y)
                pts = [(c[0] + .12 * math.cos(a), c[1] + .1 * math.sin(a), z + .05 + rng.uniform(0, .04)) for a in (0, 2.1, 4.2)]
                pts += [(c[0] + .07 * math.cos(a + 1), c[1] + .06 * math.sin(a + 1), z + .05 + h) for a in (0, 2.1, 4.2)]
                s.hull(pts)
