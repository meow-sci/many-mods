"""The props of module crew (kit.PROPS): lockers, bunks, launch suits on stands, recliners, treadmills, exercise bikes,
helmets and boots, at kitten size (0.65 of human), every face on a cell of the shared Props atlas.

Local frame: origin on the floor, front facing +x (a locker's doors, a bunk's open side and ladder, a suit's chest, the
way a recliner, treadmill or bike user faces).

    import crew_props; crew_props.build(M)
"""
import math


def ell(cx, cy, cz, rx, ry, rz, n=8, m=5):
    """Points of an ellipsoid (for hulls)."""
    pts = []
    for j in range(1, m):
        t = math.pi * j / m
        for i in range(n):
            a = math.tau * i / n
            pts.append((cx + rx * math.sin(t) * math.cos(a), cy + ry * math.sin(t) * math.sin(a), cz + rz * math.cos(t)))
    return pts + [(cx, cy, cz + rz), (cx, cy, cz - rz)]


def build(M):
    # -- Locker: one column of two doors, navy enamel, a name card, louvres at the top of each door ------------------------
    with M.prop('Locker', 'Props', cell='PaintedBlueMetal') as s:
        s.box((-.2, -.18, 0), (.19, .18, 1.3))
        for z0, z1 in ((.06, .64), (.68, 1.26)):
            s.box((.19, -.165, z0), (.2, .165, z1))                                           # door leaf
            if z0 > .5:
                with s.cell('Vents', axis=(1, 0, 0)):
                    s.box((.2, -.12, z1 - .14), (.203, .12, z1 - .04))
        with s.cell('Chrome'):
            s.box((.2, .11, .5), (.215, .13, .82))                                            # latch bar over both doors
        with s.cell('Labels', axis=(1, 0, 0), rect=(0, .5, .5, 1)):
            s.box((.2, -.1, 1.0), (.204, .05, 1.04))                                          # name card

    # -- Bunk: two-tier oak bunk, 1.5 long, ladder at the foot, reading lamps, a shelf at the head, curtain rail below ----
    with M.prop('Bunk', 'Props', cell='Oak') as s:
        X0, X1, Y0, Y1 = -.4, .4, -.75, .75
        for x in (X0, X1 - .05):
            for y in (Y0, Y1 - .05):
                s.box((x, y, 0), (x + .05, y + .05, 1.25))                                    # posts
        for zr in (.18, .86):
            for x in (X0 + .01, X1 - .04):
                s.box((x, Y0 + .05, zr), (x + .03, Y1 - .05, zr + .08))                       # side rails
            for y in (Y0 + .01, Y1 - .04):
                s.box((X0 + .05, y, zr), (X1 - .05, y + .03, zr + .32))                       # head and foot boards
        with s.cell('Mattress'):
            s.box((X0 + .04, Y0 + .04, .26), (X1 - .04, Y1 - .04, .36))
            s.box((X0 + .04, Y0 + .04, .94), (X1 - .04, Y1 - .04, 1.04))
        with s.cell('Towel'):                                                                  # pillows at the head (-y)
            for z in (.36, 1.04):
                s.hull([(x, y, z + dz) for x in (-.24, .24) for y in (Y0 + .08, Y0 + .32) for dz in (0, .05)]
                       + [(0, Y0 + .2, z + .09)])
        s.box((X1 - .03, Y0 + .05, 1.04), (X1, Y1 - .5, 1.22))                               # guard rail of the top bunk
        # ladder at the foot
        s.box((X1, Y1 - .42, 0), (X1 + .04, Y1 - .39, 1.22))
        s.box((X1, Y1 - .12, 0), (X1 + .04, Y1 - .09, 1.22))
        for z in (.3, .55, .8):
            s.box((X1 + .005, Y1 - .39, z), (X1 + .035, Y1 - .12, z + .03))
        with s.cell('Plywood'):
            s.box((X0, Y0 - .12, .7), (X0 + .3, Y0, .73))                                     # little shelf at the head
        with s.cell('Chrome'):
            s.box((X1 + .01, Y0, .82), (X1 + .03, Y1, .84))                                   # curtain rail of the lower bunk
        for z in (.48, 1.16):                                                                  # reading lamps at the head
            with s.cell('PaintedWhiteMetal'):
                s.cylinder((X0 + .1, Y0 + .06, z), (X0 + .18, Y0 + .1, z - .05), .035, 5, r1=.05)
            with s.cell('LampGlow', axis=(0, 0, -1)):
                s.box((X0 + .14, Y0 + .06, z - .08), (X0 + .2, Y0 + .12, z - .07))
        with s.cell('Labels', axis=(1, 0, 0), rect=(.5, 0, 1, .5)):
            s.box((X1 - .01, -.12, .66), (X1 + .005, .12, .72))                               # name plate holder

    # -- Suit: an orange launch suit on its stand, gloves and boots on, a sleeve for the tail --------------------------------
    with M.prop('Suit', 'Props', cell='SuitOrange') as s:
        with s.cell('BrushedAluminium'):
            s.cylinder((0, 0, 0), (0, 0, .02), .22, 8)                                        # stand foot
            s.cylinder((-.12, 0, .02), (-.12, 0, 1.02), .015, 5)                              # post behind the suit
            s.box((-.13, -.2, .98), (-.1, .2, 1.01))                                          # shoulder bar
        s.hull(ell(0, 0, .72, .13, .17, .2, 8, 5))                                            # torso
        s.hull(ell(0, 0, .48, .12, .15, .1, 8, 3))                                            # hips
        with s.cell('SuitDetails', axis=(1, 0, 0), rect=(0, .5, .5, 1)):
            s.box((.105, .03, .76), (.13, .11, .84))                                          # mission patch
        with s.cell('EmblemPatch', axis=(1, 0, 0)):
            s.box((.105, -.12, .76), (.128, -.04, .84))                                       # emblem on the chest
        with s.cell('SafetyBlue'):
            s.revolve([(.07, 0), (.11, 0), (.11, .04), (.07, .04)], (0, 0, .91), 'Z', 8)      # neck ring
            for sg in (-1, 1):                                                               # harness straps
                s.beam((.12, sg * .1, .9), (.13, sg * .04, .52), .03, .012, up=(1, 0, 0))
        with s.cell('GreyPlastic'):
            s.box((.11, -.05, .6), (.16, .05, .68))                                           # suit vent fitting
        for sg in (-1, 1):
            arm = [(0, sg * .17, .86), (.02, sg * .22, .72), (.05, sg * .22, .58), (.1, sg * .2, .48)]
            s.tube_path(arm, .045, 6)
            with s.cell('BlackPlastic'):
                s.hull(ell(.12, sg * .19, .43, .045, .03, .05, 6, 3))                         # glove
            leg = [(0, sg * .07, .46), (.02, sg * .08, .3), (.0, sg * .08, .14)]
            s.tube_path(leg, .06, 6)
            with s.cell('Rubber'):
                s.hull([(x, sg * .08 + y, z) for x in (-.07, .1) for y in (-.045, .045) for z in (.0, .06)]
                       + [(-.05, sg * .08, .14), (.03, sg * .08, .12)])                       # boot
        tail = [(-.13, 0, .5), (-.22, 0, .42), (-.3, 0, .36), (-.36, .03, .4), (-.38, .06, .48)]
        s.tube_path(tail, .03, 5)
        with s.cell('SafetyBlue'):
            s.cylinder((-.375, .055, .46), (-.38, .065, .5), .032, 5)                         # tail cuff

    # -- Recliner: red leatherette, back half reclined, footrest up -------------------------------------------------------
    with M.prop('Recliner', 'Props', cell='FabricRed') as s:
        with s.cell('BlackPlastic'):
            s.box((-.24, -.24, 0), (.2, .24, .08))
        s.hull([(x, y, z) for x in (-.26, .22) for y in (-.21, .21) for z in (.16, .27)])     # seat
        s.hull([(x, y, z) for y in (-.21, .21) for x, z in ((-.24, .27), (-.42, .66), (-.32, .27), (-.5, .64))])   # back
        s.hull([(x, y, z) for y in (-.2, .2) for x, z in ((.22, .18), (.46, .26), (.22, .26), (.47, .32))])        # footrest
        for sg in (-1, 1):
            s.hull([(x, sg * .27 + y, z) for x in (-.3, .2) for y in (-.05, .05) for z in (.06, .38)])
        with s.cell('Chrome'):
            s.box((-.05, .32, .22), (.0, .33, .32))                                           # lever

    # -- Treadmill: belt deck, motor hood at the front, two uprights to a console, hand rails -----------------------------
    with M.prop('Treadmill', 'Props', cell='GreyPlastic') as s:
        s.box((-.6, -.26, 0), (.45, .26, .1))                                                 # frame
        with s.cell('RubberTread'):
            s.box((-.58, -.19, .1), (.42, .19, .12))                                          # belt
        s.hull([(x, y, z) for x in (.42, .6) for y in (-.26, .26) for z in (0, .16)] + [(.6, 0, .2)])    # motor hood
        with s.cell('BrushedAluminium'):
            for sg in (-1, 1):
                s.beam((.5, sg * .23, .14), (.4, sg * .23, .82), .04, .04)
                s.beam((.4, sg * .23, .62), (-.05, sg * .23, .62), .03, .03)
        with s.cell('ControlPanel', axis=(-1, 0, 1)):
            s.hull([(x, y, z) for y in (-.25, .25) for x, z in ((.32, .8), (.44, .86), (.36, .9), (.46, .92))])

    # -- Exercise bike ------------------------------------------------------------------------------------------------------
    with M.prop('ExerciseBike', 'Props', cell='PaintedWhiteMetal') as s:
        with s.cell('BlackPlastic'):
            s.box((-.35, -.16, 0), (-.25, .16, .04))
            s.box((.25, -.16, 0), (.35, .16, .04))
        s.beam((-.3, 0, .04), (.3, 0, .04), .06, .04)
        s.beam((-.22, 0, .04), (-.12, 0, .5), .05, .05)                                       # seat post
        s.beam((.22, 0, .04), (.18, 0, .7), .05, .05)                                         # bar post
        with s.cell('Chrome'):
            s.cylinder((.12, -.05, .28), (.12, .05, .28), .17, 10)                            # flywheel
        with s.cell('BlackPlastic'):
            s.hull([(-.24, -.07, .5), (-.24, .07, .5), (-.04, -.03, .52), (-.04, .03, .52), (-.2, 0, .55), (-.08, 0, .55)])
            s.beam((.18, -.2, .72), (.18, .2, .72), .025, .025, up=(0, 0, 1))
        with s.cell('ControlPanel', axis=(-1, 0, 1)):
            s.box((.13, -.07, .7), (.2, .07, .76))

    # -- Helmet: white shell, gold visor up, two small fairings where the ears go ----------------------------------------
    with M.prop('Helmet', 'Props', cell='WhitePlastic') as s:
        prof = [(0, .27)] + [(.13 * math.sin(a), .14 + .13 * math.cos(a)) for a in (.6, 1.25, 1.9, 2.5)] + [(0, .02)]
        s.lathe(prof, (0, 0, 0), 'Z', 7)
        with s.cell('Visor', axis=(1, 0, .3)):
            s.hull([(.12 * math.cos(a), .12 * math.sin(a), z) for a in (-.9, -.45, 0, .45, .9) for z in (.08, .2)]
                   + [(.135, 0, .14)])
        with s.cell('SafetyBlue'):
            s.revolve([(.1, 0), (.125, 0), (.125, .03), (.1, .03)], (0, 0, 0), 'Z', 6)       # neck ring
        for sg in (-1, 1):
            s.hull([(-.02, sg * .07, .25), (.04, sg * .07, .25), (0, sg * .1, .24), (.0, sg * .085, .31)])

    # -- Boots: a pair, side by side ----------------------------------------------------------------------------------------
    with M.prop('Boots', 'Props', cell='WhitePlastic') as s:
        for y in (-.06, .06):
            s.hull([(x, y + dy, z) for x in (-.07, .11) for dy in (-.04, .04) for z in (.02, .06)]
                   + [(-.06, y - .035, .16), (-.06, y + .035, .16), (.02, y - .035, .15), (.02, y + .035, .15)])
            with s.cell('Rubber'):
                s.box((-.075, y - .045, 0), (.12, y + .045, .02))
