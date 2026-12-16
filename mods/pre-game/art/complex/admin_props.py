"""The office props of module admin (kit.PROPS): very low poly, kitten size (0.65 of human), every face on a cell of the
shared Props atlas. Local frame: origin on the floor (or on the desk top for desk things), front facing +x; a seated user
sits at -x and looks along +x.

    import admin_props; admin_props.build(M)

Screens of monitors and consoles are switched-off glass here (ScreenOff); the rooms lay lit pictures over them as pieces
(admin_rooms.screen_quad), so every screen can show something else."""
import math

# Console geometry, shared with the rooms (they lay the lit screens over these faces).
CON_W, CON_D = 1.56, .8                 # width along y, depth along x
DESK_Z = .48                            # desk tops (kitten size)
CON_SCREENS = [(-.5, .46), (0.0, .46), (.5, .46)]     # (y centre, width) of the three hutch screens
CON_SCREEN_Z = (.53, .82)               # bottom and top of the screen faces
CON_HUTCH_X = (.12, .34)                # hutch foot (front) and back at desk level; the screens lean back
MON_W, MON_H, MON_Z0 = .36, .22, .08    # monitor screen width, height, height of its lower edge over the desk


def hutch_x(z):
    """x of the hutch's sloped front at height z (for laying screens on it)."""
    z0, z1 = CON_SCREEN_Z[0] - .05, .86
    return CON_HUTCH_X[0] + (z - z0) / (z1 - z0) * .1


def build(M):
    # -- small desk things ----------------------------------------------------------------------------------------------
    with M.prop('Mug', 'Props', cell='Ceramic') as s:
        r, h = .028, .064
        s.revolve([(.001, 0), (r, 0), (r, h), (.001, h - .01)], (0, 0, 0), 'Z', 6)
        s.box((r - .006, -.004, .016), (r + .016, .004, .05))                 # handle
    with M.prop('PaperPad', 'Props', cell='Paper') as s:
        with s.cell('PrintedPaper', axis=(0, 0, 1)):
            s.box((-.07, -.05, 0), (.07, .05, .006))
    with M.prop('Pen', 'Props', cell='SafetyBlue') as s:
        s.prism([(-.045, 0), (.045, 0), (.04, .006)], (0, 0, 0), (1, 0, 0), (0, 0, 1), -.003, .003)
    with M.prop('Keyboard', 'Props', cell='BlackPlastic') as s:
        with s.cell('Keyboard', axis=(0, 0, 1), up=(1, 0, 0)):
            s.hull([(x, y, z) for y in (-.145, .145) for x, z in ((-.05, 0), (.05, 0), (.045, .016), (-.05, .008))])
    with M.prop('Mouse', 'Props', cell='GreyPlastic') as s:
        s.hull([(-.03, -.018, 0), (-.03, .018, 0), (.03, -.015, 0), (.03, .015, 0),
                (-.015, -.012, .02), (-.015, .012, .02), (.02, -.01, .012), (.02, .01, .012)])
    with M.prop('Monitor', 'Props', cell='BlackPlastic') as s:
        z0, z1 = MON_Z0, MON_Z0 + MON_H
        s.box((-.03, -MON_W / 2 - .01, z0 - .01), (0, MON_W / 2 + .01, z1 + .01))            # case
        with s.cell('ScreenOff', axis=(1, 0, 0)):
            s.box((0, -MON_W / 2, z0), (.004, MON_W / 2, z1))
        s.hull([(-.1, -.08, 0), (-.1, .08, 0), (.03, -.08, 0), (.03, .08, 0), (-.05, -.02, z0 + .03), (-.05, .02, z0 + .03)])   # foot and neck
    with M.prop('DeskPhone', 'Props', cell='GreyPlastic') as s:
        with s.cell('Buttons', axis=(0, 0, 1)):
            s.hull([(-.06, -.07, 0), (-.06, .07, 0), (.06, -.07, 0), (.06, .07, 0),
                    (-.055, -.065, .05), (-.055, .065, .05), (.05, -.065, .025), (.05, .065, .025)])
        with s.cell('BlackPlastic'):
            s.box((-.065, -.075, .05), (-.035, .075, .07))                                    # handset
    with M.prop('Lamp', 'Props', cell='PaintedWhiteMetal') as s:
        s.hull([(.07 * math.cos(a), .07 * math.sin(a), z) for a in (0, 2.1, 4.2) for z in (0, .015)])
        s.beam((-.03, 0, .012), (.02, 0, .24), .014, .014, up=(1, 0, 0))
        s.beam((.02, 0, .24), (.16, 0, .27), .014, .014, up=(0, 0, 1))
        s.cylinder((.13, 0, .26), (.2, 0, .18), .03, 5, r1=.06)
        with s.cell('LampGlow', axis=(0, 0, -1)):
            s.box((.15, -.03, .19), (.19, .03, .195))
    with M.prop('Bin', 'Props', cell='GreyPlastic') as s:
        s.cylinder((0, 0, 0), (0, 0, .2), .075, 7, r1=.09)
    with M.prop('Binder', 'Props', cell='SafetyBlue') as s:
        with s.cell('PrintedPaper', axis=(0, 0, 1), rot=90):
            s.box((-.11, -.075, 0), (.11, .075, .028))
    with M.prop('Headset', 'Props', cell='BlackPlastic') as s:          # lying on the desk, band up
        band = [(0, -.06 * math.cos(a), .012 + .06 * math.sin(a)) for a in (math.pi * i / 4 for i in range(5))]
        s.sweep(band, [(-.008, -.004), (.008, -.004), (0, .004)], (1, 0, 0), cap=True)
        for sg in (-1, 1):
            s.box((-.022, sg * .06 - .012, 0), (.022, sg * .06 + .012, .04))
    with M.prop('CatToy', 'Props', cell='SafetyRed') as s:               # a felt mouse and a feather on a stick
        s.hull([(-.04, -.02, 0), (-.04, .02, 0), (.03, -.015, 0), (.03, .015, 0), (-.03, 0, .03), (.02, 0, .022), (.05, 0, .006)])
        with s.cell('SafetyYellow'):
            s.prism([(0, 0), (.25, .01), (.25, .02), (0, .008)], (.05, .02, 0), (1, .3, 0), (0, 0, 1), -.003, .003)
            s.prism([(0, 0), (.06, .02), (.1, 0), (.06, -.02)], (.3, .1, .015), (1, .3, 0), (0, 0, 1), -.002, .002)

    # -- furniture ------------------------------------------------------------------------------------------------------
    with M.prop('Chair', 'Props', cell='FabricCharcoal') as s:           # task chair, seat 0.29, back 0.7
        star = []
        for k in range(10):
            a = math.tau * k / 10
            r = .26 if k % 2 == 0 else .04
            star.append((r * math.cos(a), r * math.sin(a)))
        with s.cell('BlackPlastic'):
            s.prism_z(star, .03, .06)
            for k in range(5):
                a = math.tau * k / 5
                c = (.24 * math.cos(a), .24 * math.sin(a))
                s.hull([(c[0] - .02, c[1] - .02, .032), (c[0] + .02, c[1] - .02, .032), (c[0], c[1] + .02, .032), (c[0], c[1], 0)])
        with s.cell('Chrome'):
            s.cylinder((0, 0, .06), (0, 0, .25), .025, 6)
        with s.bent((0, 0, .2), .55):                                                              # seat: soft by its normals
            s.hull([(x, y, z) for x in (-.2, .2) for y in (-.21, .21) for z in (.25, .3)] +
                   [(x, y, .31) for x in (-.18, .18) for y in (-.19, .19)])
        with s.bent((-.2, 0, .51), .55):                                                           # back
            s.hull([(x, y, z) for x, z in ((-.22, .36), (-.27, .66), (-.25, .36), (-.3, .66)) for y in (-.18, .18)] +
                   [(-.24, 0, .7), (-.29, 0, .7)])
        with s.cell('BlackPlastic'):
            s.beam((-.22, 0, .25), (-.24, 0, .38), .05, .02, up=(1, 0, 0))                       # back post
            for sg in (-1, 1):
                s.box((-.12, sg * .2 - .02, .4), (.12, sg * .2 + .02, .43))                       # arm pads
                s.box((-.02, sg * .2 - .012, .28), (.02, sg * .2 + .012, .4))
    with M.prop('Cubicle', 'Props', cell='FabricGrey') as s:              # 1.6 x 1.6, panels 1.1, desk at +x, open at -x
        t = .05
        s.box((.8 - t, -.8, 0), (.8, .8, 1.06))                                                   # back panel
        for sg in (-1, 1):
            s.box((-.8, sg * .8 - t if sg > 0 else -.8, 0), (.8 - t, .8 if sg > 0 else -.8 + t, 1.06))
        with s.cell('BrushedAluminium'):
            s.box((.8 - t - .005, -.805, 1.06), (.805, .805, 1.09))
            for sg in (-1, 1):
                y0, y1 = (sg * .8 - t - .005, sg * .8 + .005) if sg > 0 else (-.805, -.8 + t + .005)
                s.box((-.8, y0, 1.06), (.8 - t - .005, y1, 1.09))
        with s.cell('Laminate'):
            s.box((.15, -.75, DESK_Z - .03), (.75, .75, DESK_Z))                                   # desk along the back
            s.box((-.45, .2, DESK_Z - .03), (.15, .75, DESK_Z))                                    # return on the left
        with s.cell('PaintedGreyMetal'):
            s.box((-.42, .3, 0), (-.02, .72, DESK_Z - .03))                                         # pedestal
        with s.cell('Corkboard'):
            s.box((.8 - t - .012, -.55, .6), (.8 - t, .3, .98))
    with M.prop('Console', 'Props', cell='PaintedGreyMetal') as s:       # control console, user at -x
        W, D = CON_W / 2, CON_D / 2
        with s.cell('Laminate'):
            s.box((-D, -W, DESK_Z - .03), (CON_HUTCH_X[0], W, DESK_Z))                              # desk top
        with s.cell('DarkWood'):
            s.box((-D - .02, -W, DESK_Z - .04), (-D, W, DESK_Z + .005))                            # front edge
        for sg in (-1, 1):
            s.box((-D + .04, sg * W - (.32 if sg > 0 else 0), 0), (D, sg * W + (0 if sg > 0 else .32), DESK_Z - .03))  # pedestals
        s.box((.02, -W + .32, .05), (.06, W - .32, DESK_Z - .03))                                    # modesty panel
        x0, x1 = CON_HUTCH_X
        z0, z1 = CON_SCREEN_Z[0] - .05, .86
        s.hull([(x, y, z) for y in (-W, W) for x, z in ((x0, DESK_Z), (x0 + .1, z1), (D, z1), (D, DESK_Z))])   # hutch
        with s.cell('Oak'):
            s.box((x0 + .08, -W - .01, z1), (D + .02, W + .01, z1 + .03))                           # wood cap (as at KSC)
            for sg in (-1, 1):
                s.box((-D, sg * W - .015, 0), (D, sg * W + .015, DESK_Z + .01))                     # end panels
        for yc, w in CON_SCREENS:
            za, zb = CON_SCREEN_Z
            xa, xb = hutch_x(za), hutch_x(zb)
            with s.cell('ScreenOff', axis=(-1, 0, .4)):
                s.hull([(x - e, y, z) for e in (0, .006) for y in (yc - w / 2, yc + w / 2) for x, z in ((xa, za), (xb, zb))])
        with s.cell('ControlPanel', axis=(0, 0, 1), up=(1, 0, 0)):
            s.hull([(x, y, z) for y in (-W + .05, W - .05) for x, z in ((x0 - .1, DESK_Z), (x0 - .1, DESK_Z + .01), (x0, DESK_Z), (x0, DESK_Z + .03))])
        with s.cell('Vents', axis=(1, 0, 0)):
            s.box((D, -W + .1, .08), (D + .005, W - .1, .3))
    with M.prop('TheatreSeat', 'Props', cell='FabricRed') as s:           # tip-up seat, seat .3, back .72
        with s.bent((0, 0, .22), .5):
            s.hull([(x, y, z) for x in (-.22, .2) for y in (-.25, .25) for z in (.25, .32)])
        with s.bent((-.15, 0, .53), .5):
            s.hull([(x, y, z) for y in (-.25, .25) for x, z in ((-.24, .34), (-.31, .72), (-.18, .34), (-.25, .72))])
        with s.cell('DarkWood'):
            s.box((-.3, -.25, .7), (-.22, .25, .74))
        with s.cell('PaintedGreyMetal'):
            for sg in (-1, 1):
                s.box((-.3, sg * .28 - .025, 0), (.2, sg * .28 + .025, .5))                          # standards
            s.box((-.28, -.3, 0), (-.24, .3, .04))
        with s.cell('DarkWood'):
            for sg in (-1, 1):
                s.box((-.3, sg * .28 - .03, .5), (.22, sg * .28 + .03, .53))                         # arm rests
    with M.prop('Sofa', 'Props', cell='FabricGreen') as s:               # 0.9 x 2.0, seat .3, back .6
        with s.cell('DarkWood'):
            for x in (-.38, .38):
                for y in (-.88, .88):
                    s.box((x - .03, y - .03, 0), (x + .03, y + .03, .09))
        # The inset frame meets the inside of the arms and the undersides of the cushions.
        s.box((-.435, -.852, .085), (.435, .852, .207))
        for y0, y1 in ((-.84, 0), (0, .84)):                                    # cushions, soft by their normals
            ym = (y0 + y1) / 2
            with s.bent((.08, ym, .2), .6):
                s.hull([(x, y, z) for x in (-.27, .45) for y in (y0 + .01, y1 - .01) for z in (.2, .3)] + [(.45, ym, .31), (.1, ym, .32)])
            with s.bent((-.38, ym, .38), .6):
                s.hull([(x, y, z) for y in (y0 + .01, y1 - .01) for x, z in ((-.45, .2), (-.28, .2), (-.45, .6), (-.38, .6))] +
                       [(-.4, ym, .62)])
        for sg in (-1, 1):
            with s.bent((0, sg * .88, .25), .45):
                s.hull([(x, sg * .92 + d, z) for x in (-.45, .45) for d in (0, -sg * .08) for z in (.08, .42)] +
                       [(x, sg * .92 - sg * .04, .45) for x in (-.43, .43)])
    with M.prop('Table', 'Props', cell='Oak') as s:                      # 1.0 x 1.6, top .47
        s.box((-.5, -.8, .44), (.5, .8, .47))
        with s.cell('BrushedSteel'):
            for x in (-.42, .42):
                for y in (-.72, .72):
                    s.box((x - .02, y - .02, 0), (x + .02, y + .02, .44))
    with M.prop('Stool', 'Props', cell='Chrome') as s:                   # bar stool, seat .5
        s.cylinder((0, 0, 0), (0, 0, .015), .15, 5)
        s.cylinder((0, 0, .015), (0, 0, .46), .02, 4)
        s.box((-.12, -.012, .16), (.12, .012, .18))
        with s.cell('Leather'):
            s.cylinder((0, 0, .46), (0, 0, .5), .15, 6, r1=.14)
    with M.prop('FilingCabinet', 'Props', cell='PaintedGreyMetal') as s:  # three drawers, front at +x
        s.box((-.21, -.15, 0), (.19, .15, .85))
        with s.cell('BrushedAluminium'):
            for z in (.34, .7):
                s.box((.19, -.05, z), (.205, .05, z + .015))
    with M.prop('Jacket', 'Props', cell='FabricBlue') as s:              # hung over a chair back (the chair's -x side)
        s.hull([(-.3, -.17, .7), (-.3, .17, .7), (-.24, -.18, .7), (-.24, .18, .7),
                (-.34, -.2, .38), (-.34, .2, .38), (-.31, -.21, .36), (-.31, .21, .36)])
        for sg in (-1, 1):
            s.beam((-.32, sg * .19, .66), (-.36, sg * .23, .34), .05, .05, up=(1, 0, 0))

    # -- the four desk clusters (mug, pad, pens, sticky notes, photo frame; each a little different) ---------------------
    def mug(s, x, y, cell='Ceramic'):
        r, h = .026, .06
        with s.cell(cell):
            s.revolve([(.001, 0), (r, 0), (r, h), (.001, h - .01)], (x, y, 0), 'Z', 6)
            s.box((x + r - .006, y - .004, .014), (x + r + .014, y + .004, .046))

    def pad(s, x, y, a=0, cell='PrintedPaper', n=1):
        c, sn = math.cos(a), math.sin(a)
        for k in range(n):
            with s.cell(cell, axis=(0, 0, 1)):
                s.obox((x, y + k * .004, .003 + k * .006), (.07 * c, .07 * sn, 0), (-.05 * sn, .05 * c, 0), (0, 0, .003))

    def pen(s, x, y, a, cell='SafetyBlue'):
        with s.cell(cell):
            s.prism([(-.045, 0), (.045, 0), (.04, .006)], (x, y, 0), (math.cos(a), math.sin(a), 0), (0, 0, 1), -.003, .003)

    def notes(s, x, y):
        with s.cell('StickyNotes', axis=(0, 0, 1)):
            s.box((x - .035, y - .035, 0), (x + .035, y + .035, .006))

    def frame(s, x, y, a):
        c, sn = math.cos(a), math.sin(a)
        with s.cell('PhotoFrame', axis=(c, sn, .3)):
            s.hull([(x + px * c - py * sn, y + px * sn + py * c, z) for px, py, z in
                    ((0, -.05, 0), (0, .05, 0), (-.03, -.05, .11), (-.03, .05, .11), (.008, -.05, 0), (.008, .05, 0),
                     (-.022, -.05, .11), (-.022, .05, .11))])
        with s.cell('BlackPlastic'):
            s.beam((x - .02 * c, y - .02 * sn, 0), (x - .045 * c, y - .045 * sn, .08), .015, .006, up=(0, 0, 1))

    with M.prop('DeskClusterA', 'Props') as s:
        mug(s, .1, .3)
        pad(s, -.05, -.1, .2)
        pen(s, -.04, .05, .5)
        notes(s, .22, -.3)
        frame(s, .25, .45, math.radians(200))
    with M.prop('DeskClusterB', 'Props') as s:
        mug(s, -.05, .35, 'MugPrint')
        pad(s, .05, -.25, -.3, 'Paper', n=3)
        pen(s, .1, -.05, 1.2, 'SafetyRed')
        pen(s, .12, -.02, 1.4, 'BlackPlastic')
        frame(s, .22, -.45, math.radians(160))
    with M.prop('DeskClusterC', 'Props') as s:                          # two mugs: one empty, one forgotten
        mug(s, .15, -.35)
        mug(s, .2, -.25, 'MugPrint')
        pad(s, -.02, .1, .05)
        with s.cell('SafetyOrange'):                                    # a little rocket model
            s.cylinder((.24, .5, 0), (.24, .5, .1), .012, 4, r1=.0)
    with M.prop('DeskClusterD', 'Props') as s:
        mug(s, -.1, -.38)
        pad(s, .05, .2, 1.5, 'StickyNotes')
        pen(s, 0, .0, -.3, 'SafetyYellow')
        frame(s, .25, .25, math.radians(185))
        with s.cell('Terracotta'):                                      # a small succulent
            s.cylinder((.24, -.4, 0), (.24, -.4, .05), .03, 6, r1=.035)
        with s.cell('PaintedGreenMetal'):
            s.hull([(.24 + .03 * math.cos(a), -.4 + .03 * math.sin(a), .05) for a in (0, 2.1, 4.2)] + [(.24, -.4, .09)])
