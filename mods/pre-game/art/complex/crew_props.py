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

    # -- Suit: an orange launch suit on its stand with the helmet on: rounded limbs, folds at elbows and knees, neck ring,
    #    bubble helmet with a dark visor and ear fairings, gloves, harness, blue hoses, patches, white boots, a tail sleeve --
    with M.prop('Suit', 'Props', cell='SuitOrange') as s:
        with s.cell('BrushedAluminium'):
            s.cylinder((-.02, 0, 0), (-.02, 0, .02), .22, 6)                                  # stand foot
            s.cylinder((-.15, 0, .02), (-.15, 0, .86), .015, 4)                               # post behind the suit
            s.box((-.16, -.12, .82), (-.11, .12, .85))                                        # shoulder yoke
        # torso: elliptic sections from the crotch to the neck
        secs = [(.33, 0, .06, .09), (.38, -.005, .1, .14), (.46, 0, .115, .155), (.56, .005, .118, .15), (.68, .01, .132, .168),
                (.78, .005, .132, .175), (.85, 0, .112, .16), (.9, 0, .075, .09)]
        s.rings([[(x + rx * math.cos(a), ry * math.sin(a), z) for a in (math.tau * k / 12 for k in range(12))] for z, x, rx, ry in secs])
        with s.cell('FabricCharcoal'):                                                      # waist belt and harness
            for sg in (-1, 1):
                s.beam((.1, sg * .12, .85), (.135, sg * .05, .53), .028, .01, up=(1, 0, .2))
                s.beam((.06, sg * .15, .85), (-.11, sg * .13, .8), .028, .01, up=(0, 0, 1))
        with s.cell('SafetyBlue'):
            s.revolve([(.072, 0), (.112, .0), (.112, .045)], (0, 0, .885), 'Z', 12)   # neck ring
        # helmet: bubble shell, visor, ear fairings
        prof = [(0, 1.2)] + [(.155 * math.sin(a), 1.04 + .155 * math.cos(a)) for a in (.45, .9, 1.35, 1.8, 2.3)] + [(0, .93)]
        with s.cell('WhitePlastic'):
            s.lathe(prof, (0, 0, 0), 'Z', 12)
            for sg in (-1, 1):
                s.hull([(-.03, sg * .07, 1.15), (.04, sg * .065, 1.15), (.0, sg * .12, 1.12), (.0, sg * .1, 1.26)])
        with s.cell('SafetyOrange'):
            for sg in (-1, 1):
                s.hull([(.03, sg * .085, 1.16), (.042, sg * .072, 1.16), (.041, sg * .108, 1.14), (.035, sg * .095, 1.235)])
        with s.cell('ScreenOff'):
            s.hull([(.158 * math.cos(e) * math.cos(a), .158 * math.cos(e) * math.sin(a), 1.04 + .158 * math.sin(e))
                    for a in (-1.05, -.5, 0, .5, 1.05) for e in (-.35, .1, .55)])
        # arms and legs: rings along a path, three folds at elbow and knee
        def limb(path, radii, n=11):
            from geo import transport_frames
            s.rings([[(p[0] + r * (u[0] * math.cos(a) + w[0] * math.sin(a)), p[1] + r * (u[1] * math.cos(a) + w[1] * math.sin(a)),
                       p[2] + r * (u[2] * math.cos(a) + w[2] * math.sin(a))) for a in (math.tau * k / n for k in range(n))]
                     for p, r, (u, w) in zip(path, radii, transport_frames(path))])
        for sg in (-1, 1):
            arm = [(0, sg * .16, .82), (.015, sg * .205, .71), (.024, sg * .208, .665), (.03, sg * .208, .64),
                   (.04, sg * .207, .615), (.08, sg * .195, .51)]
            limb(arm, [.056, .048, .052, .044, .05, .042])
            with s.bent((.1, sg * .19, .47), .6), s.cell('SuitWhite'):                         # glove, round by its normals
                s.cylinder((.085, sg * .195, .52), (.1, sg * .193, .485), .05, 9, r1=.04)                # gauntlet cuff
                s.hull(ell(.105, sg * .19, .45, .04, .032, .058, 7, 3))
                s.hull([(.12, sg * .17, .44), (.14, sg * .158, .475), (.115, sg * .175, .485), (.128, sg * .16, .5), (.142, sg * .15, .46)])  # thumb
            leg = [(.0, sg * .07, .4), (.02, sg * .078, .29), (.024, sg * .078, .26),
                   (.022, sg * .078, .235), (.015, sg * .078, .2), (.005, sg * .078, .14)]
            limb(leg, [.075, .063, .066, .058, .056, .052])
            with s.bent((.02, sg * .078, .05), .55), s.cell('SuitWhite'):                       # boot, round toe by its normals
                s.hull([(x, sg * .078 + y, z) for x in (-.06, .1) for y in (-.045, .045) for z in (.025, .06)]
                       + [(.14, sg * .078, .04), (.13, sg * .078, .07), (-.05, sg * .078 - .04, .16), (-.05, sg * .078 + .04, .16),
                          (.03, sg * .078 - .04, .16), (.03, sg * .078 + .04, .16)])
            with s.cell('Rubber'):
                s.box((-.065, sg * .078 - .048, 0), (.13, sg * .078 + .048, .025))                  # sole
        # hoses from the chest ports, looping to the hip
        with s.cell('SafetyBlue'):
            for sg in (-1, 1):
                s.tube_path([(.14, sg * .05, .63), (.19, sg * .08, .55), (.17, sg * .12, .45), (.12, sg * .14, .42)], .016, 6)
        with s.cell('SuitDetails', axis=(1, 0, 0), rect=(0, .5, .5, 1)):
            s.box((.125, .03, .72), (.145, .12, .8))                                            # mission patch
        with s.cell('SuitDetails', axis=(1, 0, 0), rect=(.5, .5, 1, 1)):
            s.box((.125, -.12, .76), (.142, -.03, .79))                                         # name tape
        with s.cell('EmblemPatch', axis=(0, 1, 0)):
            for sg in (-1, 1):
                s.box((-.03, sg * .2, .72), (.04, sg * .2 + sg * .012, .78))                     # shoulder patches
        with s.cell('GreyPlastic'):
            s.box((.12, -.035, .58), (.15, .035, .65))                                          # vent fitting
        tail = [(-.11, 0, .42), (-.2, 0, .36), (-.28, 0, .33), (-.34, .03, .38), (-.36, .05, .46)]
        s.tube_path(tail, .03, 6)
        with s.cell('SafetyBlue'):
            s.cylinder((-.355, .048, .45), (-.362, .055, .49), .033, 6)                         # tail cuff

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

    # -- Helmet: bubble shell, dark visor, ear fairings with orange insides, blue neck ring ----------------------------------
    with M.prop('Helmet', 'Props', cell='WhitePlastic') as s:
        prof = [(0, .3)] + [(.155 * math.sin(a), .14 + .155 * math.cos(a)) for a in (.45, .9, 1.35, 1.8, 2.3)] + [(0, .03)]
        s.lathe(prof, (0, 0, 0), 'Z', 12)
        for sg in (-1, 1):
            s.hull([(-.03, sg * .07, .25), (.04, sg * .065, .25), (.0, sg * .12, .22), (.0, sg * .1, .36)])
        with s.cell('SafetyOrange'):
            for sg in (-1, 1):
                s.hull([(.03, sg * .085, .26), (.042, sg * .072, .26), (.041, sg * .108, .24), (.035, sg * .095, .335)])
        with s.cell('ScreenOff'):
            s.hull([(.158 * math.cos(e) * math.cos(a), .158 * math.cos(e) * math.sin(a), .14 + .158 * math.sin(e))
                    for a in (-1.05, -.5, 0, .5, 1.05) for e in (-.35, .1, .55)])
        with s.cell('SafetyBlue'):
            s.revolve([(.08, 0), (.115, 0), (.115, .035), (.08, .035)], (0, 0, 0), 'Z', 12)       # neck ring

    # -- Boots: a pair, side by side ----------------------------------------------------------------------------------------
    with M.prop('Boots', 'Props', cell='WhitePlastic') as s:
        for y in (-.06, .06):
            with s.bent((.01, y, .06), .55):
                s.hull([(x, y + dy, z) for x in (-.07, .11) for dy in (-.04, .04) for z in (.02, .06)]
                       + [(.125, y, .045), (-.06, y - .035, .16), (-.06, y + .035, .16), (.02, y - .035, .15), (.02, y + .035, .15)])
            with s.cell('Rubber'):
                s.box((-.075, y - .045, 0), (.12, y + .045, .02))
