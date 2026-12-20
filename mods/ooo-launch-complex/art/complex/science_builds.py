"""The builds in progress of the Science Center and its lab machines, on the module's own baked atlas (`Builds`): each a
function that draws into a kit Mesh in a local frame (x forward, y left, z up, origin on the floor; science_kit.local
places it). Real size: rovers and the probe are spacecraft, not furniture.

Photographs: art/reference/complex/clean-room/ (JPL's Spacecraft Assembly Facility, Perseverance on its work stand,
Juno's antenna lift, Europa Clipper); the rovers follow the mod's own rover parts (docs/rovers/parts.md: Surveyor with
Fine-Tread wheels and rocker-bogies M, a four-wheeled small rover)."""
import math

TAU = math.tau


# -- shared bits -------------------------------------------------------------------------------------------------------------
def wheel(q, c, side, R, W, n=18, grousers=24, skin='BlackPaint', spokes='Aluminium', gh=.01, curved=True):
    """A rover wheel: a thin drum open to the outside, grousers across the skin, a hub and six flexures. side: +1 or -1,
    which way along y the open face looks."""
    x, y, z = c
    d = (0, side, 0)
    t0 = -W / 2
    with q.surface(skin):
        q.revolve([(.07, t0), (R, t0), (R, -t0), (R - .009, -t0), (R - .009, t0 + .012), (.07, t0 + .012)], c, d, n)
        for i in range(grousers):
            a = TAU * i / grousers
            ca, sa = math.cos(a), math.sin(a)
            p0 = (x + R * ca, y - W / 2 * side, z + R * sa)
            p1 = (x + R * ca, y + W / 2 * side, z + R * sa)
            if curved:
                off = .04
                p1 = (x + R * math.cos(a + off), y + W / 2 * side, z + R * math.sin(a + off))
            q.obox(((p0[0] + p1[0]) / 2 + ca * gh / 2, (p0[1] + p1[1]) / 2, (p0[2] + p1[2]) / 2 + sa * gh / 2),
                   ((p1[0] - p0[0]) / 2, (p1[1] - p0[1]) / 2, (p1[2] - p0[2]) / 2),
                   (-sa * .006, 0, ca * .006), (ca * gh / 2, 0, sa * gh / 2))
    with q.surface(spokes):
        hc = (x, y + side * (W / 2 - .06), z)
        q.cylinder((x, y + side * (t0 + .01), z), (x, y + side * (W / 2 - .03), z), .075, 10)
        for i in range(6):
            a = TAU * i / 6
            b = a + .5
            q.beam((x + .07 * math.cos(a), hc[1], z + .07 * math.sin(a)),
                   (x + (R - .012) * math.cos(b), hc[1] + side * .02, z + (R - .012) * math.sin(b)), .018, .012, up=(0, 1, 0))


def tag(q, p, drop=.18):
    """A remove-before-flight tag: a red streamer hanging from p."""
    with q.surface('RedPaint'):
        q.box((p[0] - .02, p[1] - .002, p[2] - drop), (p[0] + .02, p[1] + .002, p[2]))


def cables(q, pts_list, r=.012, surface='Kapton'):
    with q.surface(surface):
        for pts in pts_list:
            q.tube_path(pts, r, 4)


def sag(a, b, s=.15, n=5, side=(0, 0, 0)):
    out = []
    for i in range(n + 1):
        f = i / n
        k = 4 * f * (1 - f)
        out.append((a[0] + (b[0] - a[0]) * f + side[0] * k, a[1] + (b[1] - a[1]) * f + side[1] * k,
                    a[2] + (b[2] - a[2]) * f - s * k + side[2] * k))
    return out


def casters(q, pts, r=.05):
    with q.surface('RubberBlack'):
        for x, y in pts:
            q.box((x - r, y - r * .8, r * 1.6), (x + r, y + r * .8, r * 2))
            q.cylinder((x, y - r * .45, r), (x, y + r * .45, r), r, 8)


def rails(q, pts, h=1.0, w=.04, post=1.1, surface='Aluminium'):
    with q.surface(surface):
        for a, b in zip(pts, pts[1:]):
            q.beam((a[0], a[1], a[2] + h), (b[0], b[1], b[2] + h), w, w, up=(0, 0, 1))
            q.beam((a[0], a[1], a[2] + h * .5), (b[0], b[1], b[2] + h * .5), w * .7, w * .7, up=(0, 0, 1))
            n = max(1, round(math.dist(a[:2], b[:2]) / post))
            for i in range(n + 1):
                f = i / n
                p = (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f, a[2] + (b[2] - a[2]) * f)
                q.box((p[0] - w / 2, p[1] - w / 2, p[2]), (p[0] + w / 2, p[1] + w / 2, p[2] + h))


# -- the big rover on its work stand (six wheels, one off, electronics box open) ---------------------------------------------
def rover_big(q, rng):
    R, W = .263, .336
    lift = .06
    zc = R + lift
    xs = {'front': 1.12, 'mid': -.06, 'rear': -1.16}
    yw = 1.2
    b0, b1, bz0, bz1, by = -.86, .94, .74, 1.16, .55
    # work stand: base frame on casters, posts and saddles under the body
    with q.surface('WhitePaint'):
        for y in (-.42, .42):
            q.box((-1.05, y - .06, .12), (1.05, y + .06, .24))
        for x in (-.9, .9):
            q.box((x - .06, -.42, .12), (x + .06, .42, .24))
        for x in (-.7, .7):
            for y in (-.32, .32):
                q.box((x - .05, y - .05, .24), (x + .05, y + .05, bz0 - .04))
            q.box((x - .09, -.4, bz0 - .06), (x + .09, .4, bz0 - .02))
            q.beam((x, -.32, .3), (x, .32, bz0 - .1), .05, .04, up=(1, 0, 0))
    with q.surface('HazardPaint'):
        for x in (-1.05, 1.03):
            q.box((x, -.48, .12), (x + .02, .48, .24))
    with q.surface('RubberBlack'):
        for x in (-.7, .7):
            q.box((x - .1, -.42, bz0 - .02), (x + .1, .42, bz0))
    casters(q, [(-.95, -.42), (-.95, .42), (.95, -.42), (.95, .42)], .06)
    # the warm electronics box: floor and walls, the top deck taken off (lying beside the stand)
    t = .025
    with q.surface('PanelPlates'):
        q.box((b0, -by, bz0), (b1, by, bz0 + t))
        q.box((b0, -by, bz0), (b1, -by + t, bz1))
        q.box((b0, by - t, bz0), (b1, by, bz1))
        q.box((b0, -by, bz0), (b0 + t, by, bz1))
        q.box((b1 - t, -by, bz0), (b1, by, bz1))
    with q.surface('WhitePaint'):
        for x in (b0 + .45, b0 + .9, b0 + 1.35):                         # frame ribs on the sides
            for y in (-by - .015, by):
                q.box((x - .02, y, bz0), (x + .02, y + .015, bz1))
        q.box((b0 - .02, -by - .02, bz1 - .02), (b1 + .02, -by + .02, bz1 + .015))   # top flange round the opening
        q.box((b0 - .02, by - .02, bz1 - .02), (b1 + .02, by + .02, bz1 + .015))
        q.box((b0 - .02, -by, bz1 - .02), (b0 + .02, by, bz1 + .015))
        q.box((b1 - .02, -by, bz1 - .02), (b1 + .02, by, bz1 + .015))
    with q.surface('Grille'):
        q.box((-.2, -by - .012, bz0 + .1), (.2, -by, bz0 + .3))
        q.box((-.2, by, bz0 + .1), (.2, by + .012, bz0 + .3))
    # inside: card cages of boards, a battery, harnesses
    with q.surface('FoilGold'):
        q.box((b0 + t, -by + t, bz0 + t), (b1 - t, by - t, bz0 + t + .01))
    for k, (x0, x1) in enumerate(((b0 + .08, b0 + .62), (b0 + .7, b0 + 1.2))):
        for y0, y1 in ((-by + .06, -.05), (.05, by - .06)):
            with q.surface('Aluminium'):
                q.box((x0, y0, bz0 + .035), (x1, y1, bz0 + .06))
                q.box((x0, y0, bz0 + .06), (x0 + .015, y1, bz0 + .3))
                q.box((x1 - .015, y0, bz0 + .06), (x1, y1, bz0 + .3))
            with q.surface('CircuitGreen'):
                nc = 7
                for i in range(nc):
                    x = x0 + .04 + (x1 - x0 - .08) * i / (nc - 1)
                    h = .2 + .05 * ((i + k) % 2)
                    q.box((x - .004, y0 + .01, bz0 + .06), (x + .004, y1 - .01, bz0 + .06 + h))
            with q.surface('Copper'):
                for i in range(0, 7, 2):
                    x = x0 + .04 + (x1 - x0 - .08) * i / 6
                    q.box((x - .01, y0 + .02, bz0 + .27 + .03 * ((i + k) % 2)), (x + .01, y1 - .02, bz0 + .29 + .03 * ((i + k) % 2)))
    with q.surface('BlackPaint'):
        q.box((b1 - .38, -.35, bz0 + .035), (b1 - .06, .35, bz0 + .26))      # battery
    hz = bz0 + .33
    hs = [[(b0 + .1, -.45, hz), (b0 + .6, -.38, hz + .03), (b0 + 1.1, -.42, hz), (b1 - .2, -.3, hz + .02), (b1 - .1, -.1, hz - .05)],
          [(b0 + .1, .45, hz), (b0 + .6, .4, hz + .02), (b0 + 1.1, .44, hz), (b1 - .2, .3, hz + .03), (b1 - .1, .1, hz - .05)],
          [(b0 + .3, -.45, hz), (b0 + .35, 0, hz + .06), (b0 + .3, .45, hz)],
          [(b0 + .95, -.45, hz), (b0 + .9, 0, hz + .05), (b0 + .95, .45, hz)]]
    cables(q, hs, .018, 'Kapton')
    cables(q, [[(b0 + .2, -by + .05, bz1 - .05), (b0 + .1, -by - .05, bz1 + .05), (b0 - .1, -by - .2, bz0 + .2), (b0 - .3, -by - .5, .2),
                (b0 - .6, -by - 1.4, .02), (b0 - .9, -by - 2.6, .02)],
               [(b0 + .3, -by + .05, bz1 - .06), (b0 + .2, -by - .06, bz1 + .03), (b0 + .05, -by - .25, bz0 + .1), (b0 - .1, -by - .6, .15),
                (b0 - .25, -by - 1.5, .02), (b0 - .4, -by - 2.6, .02)]], .014, 'RubberBlack')
    # the top deck, lifted off and lying on foam blocks beside the stand
    with q.surface('RubberBlack'):
        for x in (-.6, .6):
            q.box((x - .08, -2.05, 0), (x + .08, -1.65, .12))
    with q.surface('PanelPlates'):
        q.obox((0, -1.85, .14), (.92, 0, 0), (0, .58, 0), (0, 0, .02))
    with q.surface('StencilWhite'):
        q.obox((0, -1.85, .165), (.5, 0, 0), (0, .3, 0), (0, 0, .005))
    # mast (on its bracket at the front left corner) and the stowed arm
    with q.surface('WhitePaint'):
        q.box((b1 - .18, by - .2, bz1), (b1, by, bz1 + .12))
        q.cylinder((b1 - .09, by - .1, bz1 + .12), (b1 - .09, by - .1, 2.02), .045, 10)
        q.box((b1 - .2, by - .22, 2.02), (b1 + .04, by + .02, 2.08))
        q.box((b1 - .16, by - .32, 2.08), (b1 + .06, by + .12, 2.26))                    # head
    with q.surface('DarkGlass'):
        for y in (by - .26, by - .14, by + .02):
            q.cylinder((b1 + .06, y, 2.17), (b1 + .09, y, 2.17), .03, 8)
    with q.surface('BlackPaint'):
        q.cylinder((b1 + .04, -.25, bz0 + .2), (b1 + .16, -.25, bz0 + .2), .07, 10)           # arm shoulder
        q.beam((b1 + .14, -.25, bz0 + .2), (b1 + .14, .25, bz0 + .3), .07, .07, up=(1, 0, 0))
        q.beam((b1 + .14, .25, bz0 + .3), (b1 + .14, -.1, bz0 + .45), .06, .06, up=(1, 0, 0))
    with q.surface('Aluminium'):
        q.box((b1 + .08, -.28, bz0 + .4), (b1 + .32, .02, bz0 + .62))                      # turret
    with q.surface('FoilGold'):
        q.box((b1 + .1, -.26, bz0 + .45), (b1 + .3, -.02, bz0 + .6))
    with q.surface('DarkGlass'):
        for y in (-.3, -.18, .18, .3):
            q.box((b1, y - .03, bz0 + .05), (b1 + .03, y + .03, bz0 + .1))                  # hazard cameras
    tag(q, (b1 + .3, -.15, bz0 + .4))
    tag(q, (b1 + .06, by - .1, 2.02))
    # rocker-bogies, the hub motors, wheels (rear left one off)
    for side in (-1, 1):
        pv = (.1, side * (by + .07), .97)
        bg = (-.52, side * (by + .38), .66)
        top = {k: (x, side * (yw - .2), zc + .42) for k, x in xs.items()}
        with q.surface('BlackPaint'):
            q.cylinder((pv[0], side * by, pv[2]), (pv[0], side * (by + .14), pv[2]), .075, 10)
            q.tube_path([pv, (.5, side * (by + .25), .9), top['front']], .036, 8)
            q.tube_path([pv, (-.2, side * (by + .25), .83), bg], .036, 8)
            q.cylinder((bg[0], bg[1] - side * .05, bg[2]), (bg[0], bg[1] + side * .07, bg[2]), .06, 10)
            q.tube_path([bg, (-.25, side * (yw - .25), .6), top['mid']], .032, 8)
            q.tube_path([bg, (-.85, side * (yw - .25), .62), top['rear']], .032, 8)
            for k, x in xs.items():
                tp = top[k]
                q.beam(tp, (x, side * (yw - .2), zc + .06), .07, .06, up=(1, 0, 0))
                if k != 'mid':
                    q.cylinder((x, tp[1], tp[2] - .1), (x, tp[1], tp[2] + .08), .065, 10)        # steering actuators
        with q.surface('Aluminium'):
            for k, x in xs.items():
                q.cylinder((x, side * (yw - .23), zc), (x, side * (yw - .14), zc), .1, 10)        # hub motor
        with q.surface('Copper'):
            q.box((xs['front'] - .03, side * (yw - .26), zc + .1), (xs['front'] + .03, side * (yw - .22), zc + .36))
        for k, x in xs.items():
            if side == 1 and k == 'rear':
                with q.surface('Copper'):
                    q.cylinder((x, yw - .14, zc), (x, yw - .1, zc), .06, 8)                      # bare motor flange
                continue
            wheel(q, (x, side * yw, zc), side, R, W)
    # the wheel taken off, lying on a small dolly behind the stand
    with q.surface('WhitePaint'):
        q.box((-2.15, .55, .1), (-1.55, 1.15, .15))
    casters(q, [(-2.1, .6), (-2.1, 1.1), (-1.6, .6), (-1.6, 1.1)], .05)
    _flat_wheel(q, (-1.85, .85, .15), R, W)


def _flat_wheel(q, c, R, W):
    """A Fine-Tread wheel lying on its outer face at c (on a dolly)."""
    x, y, z = c
    with q.surface('BlackPaint'):
        q.revolve([(.07, 0), (R, 0), (R, W), (R - .009, W), (R - .009, .012), (.07, .012)], (x, y, z), (0, 0, 1), 18)
        for i in range(24):
            a = TAU * i / 24
            q.obox((x + (R + .005) * math.cos(a), y + (R + .005) * math.sin(a), z + W / 2), (0, 0, W / 2),
                   (-math.sin(a) * .006, math.cos(a) * .006, 0), (math.cos(a) * .005, math.sin(a) * .005, 0))
    with q.surface('Aluminium'):
        q.cylinder((x, y, z + .01), (x, y, z + W - .06), .075, 10)
        for i in range(6):
            a = TAU * i / 6
            q.beam((x + .07 * math.cos(a), y + .07 * math.sin(a), z + .05),
                   (x + (R - .012) * math.cos(a + .5), y + (R - .012) * math.sin(a + .5), z + .03), .018, .012, up=(0, 0, 1))


# -- the small four-wheeled rover, nearly done -----------------------------------------------------------------------------
def rover_small(q, rng):
    R, W = .25, .22
    with q.surface('RubberBlack'):
        q.box((-1.15, -.85, 0), (1.15, .85, .012))                                   # antistatic mat
    zc = .012 + R
    b0, b1, by, bz0, bz1 = -.5, .55, .32, .44, .72
    with q.surface('FoilGold'):
        q.box((b0, -by, bz0), (b1, by, bz1))
    with q.surface('Kapton'):
        for x in (b0 + .25, b1 - .3):
            q.box((x - .02, -by - .004, bz0 - .004), (x + .02, by + .004, bz1 + .004))
    with q.surface('CarbonFibre'):
        q.box((b0 - .04, -by - .04, bz1), (b1 + .04, by + .04, bz1 + .025))         # deck
    with q.surface('SolarCells'):
        q.box((b0 - .02, -by - .02, bz1 + .07), (b1 - .25, by + .02, bz1 + .085))
    with q.surface('Aluminium'):
        for x in (b0 + .05, b1 - .3):
            for y in (-by + .05, by - .05):
                q.cylinder((x, y, bz1 + .025), (x, y, bz1 + .07), .012, 6)
        q.cylinder((b1 - .1, -.2, bz1 + .025), (b1 - .1, -.2, 1.25), .025, 8)          # mast
        q.box((b1 - .16, -.32, 1.25), (b1 - .02, -.08, 1.34))
    with q.surface('DarkGlass'):
        for y in (-.28, -.12):
            q.cylinder((b1 - .02, y, 1.3), (b1 + .01, y, 1.3), .025, 8)
    with q.surface('WhitePaint'):
        q.cylinder((b1 - .12, .18, bz1 + .025), (b1 - .12, .18, bz1 + .3), .03, 8)    # low gain antenna
        q.cylinder((b1 - .12, .18, bz1 + .3), (b1 - .12, .18, bz1 + .36), .05, 8, r1=.02)
        q.box((b0 + .02, .05, bz1 + .1), (b0 + .3, .3, bz1 + .12))                    # flat high gain antenna
    with q.surface('BlackPaint'):
        q.beam((b0 + .16, .17, bz1 + .025), (b0 + .16, .17, bz1 + .1), .04, .04, up=(1, 0, 0))
    tag(q, (b1 - .09, -.2, 1.25), .2)
    tag(q, (b1 + .04, 0, bz0 + .1), .16)
    for sx in (-1, 1):
        for side in (-1, 1):
            x = sx * .5
            hub = (x, side * (by + .26), zc)
            with q.surface('Aluminium'):
                q.beam((sx * .15, side * by, bz0 + .05), (x, side * (by + .12), zc + .05), .06, .05, up=(0, 0, 1))
                q.cylinder((x, side * (by + .1), zc), (x, side * (by + .16), zc), .06, 10)
            with q.surface('Stainless'):
                q.cylinder((sx * .32, side * (by + .06), bz1 - .02), (x - sx * .05, side * (by + .1), zc + .07), .022, 8)
            with q.surface('BlackPaint'):
                q.cylinder((sx * .32, side * (by + .06), bz1 - .02), (sx * .4, side * (by + .07), (bz1 + zc) / 2), .035, 8)
            wheel(q, hub, side, R, W, n=16, grousers=16, skin='Aluminium', spokes='BareSteel', gh=.008, curved=False)


# -- the deep-space probe on its rotation fixture, its dish being lowered on by the crane -------------------------------------
def probe(q, rng, dish_lift=.55):
    # fixture: H base on levelling feet, pedestal, turntable
    with q.surface('WhitePaint'):
        for y in (-.85, .85):
            q.box((-1.4, y - .1, .08), (1.4, y + .1, .3))
        q.box((-.12, -.85, .08), (.12, .85, .3))
        q.box((-.35, -.35, .3), (.35, .35, .95))
        for k in range(4):
            a = TAU * k / 4 + TAU / 8
            q.beam((.32 * math.cos(a), .32 * math.sin(a), .32), (.75 * math.cos(a) * 1.3, .75 * math.sin(a), .3), .06, .06, up=(0, 0, 1))
    with q.surface('HazardPaint'):
        for x in (-1.4, 1.38):
            for y in (-.85, .85):
                q.box((x, y - .1, .08), (x + .02, y + .1, .3))
    with q.surface('BareSteel'):
        for x in (-1.25, 1.25):
            for y in (-.85, .85):
                q.cylinder((x, y, 0), (x, y, .08), .07, 8)
    with q.surface('GreyPaint'):
        q.cylinder((0, 0, .95), (0, 0, 1.08), .5, 16)
        q.box((.3, -.2, .6), (.55, .2, .9))                                         # drive motor
    with q.surface('Stainless'):
        q.cylinder((0, 0, 1.08), (0, 0, 1.18), 1.05, 24)
        q.bolt_ring((0, 0, 1.18), (0, 0, 1), .95, 24, .02, .015, n=6)
    # bus: hexagonal, panels bare on one half, gold blankets on the other
    z0, z1, Rb = 1.18, 2.78, 1.0
    hexa = [(Rb * math.cos(TAU * i / 6), Rb * math.sin(TAU * i / 6)) for i in range(6)]
    with q.surface('PanelPlates'):
        q.prism_z(hexa, z0 + .05, z1)
    with q.surface('Aluminium'):
        q.prism_z([(x * 1.04, y * 1.04) for x, y in hexa], z0, z0 + .05)               # adapter ring and deck
        q.prism_z([(x * 1.03, y * 1.03) for x, y in hexa], z1, z1 + .05)
    for i in range(6):
        a0, a1 = TAU * i / 6, TAU * (i + 1) / 6
        p0, p1 = hexa[i], hexa[(i + 1) % 6]
        mid = ((p0[0] + p1[0]) / 2, (p0[1] + p1[1]) / 2)
        n = (math.cos((a0 + a1) / 2), math.sin((a0 + a1) / 2))
        along = ((p1[0] - p0[0]) / 2, (p1[1] - p0[1]) / 2)
        if i in (0, 1, 2) or i == 3:
            top = z1 if i != 3 else (z0 + z1) / 2 + .15
            hz = (top - z0 - .05) / 2
            with q.surface('FoilGold'):
                q.obox((mid[0] + n[0] * .025, mid[1] + n[1] * .025, z0 + .05 + hz), (along[0] * .98, along[1] * .98, 0),
                       (n[0] * .02, n[1] * .02, 0), (0, 0, hz))
            with q.surface('Kapton'):
                q.obox((mid[0] + n[0] * .047, mid[1] + n[1] * .047, top - .02), (along[0] * .98, along[1] * .98, 0),
                       (n[0] * .004, n[1] * .004, 0), (0, 0, .02))
            if i == 3:                                                             # the blanket's loose upper edge, folded down
                with q.surface('FoilGold'):
                    q.obox((mid[0] + n[0] * .09, mid[1] + n[1] * .09, top + .02), (along[0] * .7, along[1] * .7, 0),
                           (n[0] * .05, n[1] * .05, 0), (0, 0, .04))
        if i in (3, 4, 5):
            zz = (z0 + z1) / 2 + .4 if i == 3 else (z0 + z1) / 2
            for k, (f, w, h, surf) in enumerate(((-.45, .45, .28, 'RedPaint'), (.35, .5, .35, 'RedPaint'), (0, .7, .18, 'Aluminium'))):
                if i == 3 and k == 0:
                    continue
                c = (mid[0] + along[0] * f + n[0] * .1, mid[1] + along[1] * f + n[1] * .1, zz + (k - 1) * .42)
                ln = math.hypot(*along)
                with q.surface(surf):
                    q.obox(c, (along[0] / ln * w / 2, along[1] / ln * w / 2, 0), (n[0] * .09, n[1] * .09, 0), (0, 0, h / 2))
            with q.surface('Copper'):
                for k in range(3):
                    f = -.6 + .6 * k
                    q.tube_path([(mid[0] + along[0] * f + n[0] * .03, mid[1] + along[1] * f + n[1] * .03, z0 + .15),
                                 (mid[0] + along[0] * (f + .1) + n[0] * .06, mid[1] + along[1] * (f + .1) + n[1] * .06, zz - .2),
                                 (mid[0] + along[0] * (f + .05) + n[0] * .05, mid[1] + along[1] * (f + .05) + n[1] * .05, z1 - .1)],
                                .015, 4)
        if i == 4:                                                                 # folded solar wing, stowed on its face
            ln = math.hypot(*along)
            u = (along[0] / ln, along[1] / ln)
            for k in range(4):
                off = .1 + k * .045
                c = (mid[0] + n[0] * off, mid[1] + n[1] * off, (z0 + z1) / 2)
                with q.surface('CarbonFibre' if k < 3 else 'SolarCells'):
                    q.obox(c, (u[0] * .48, u[1] * .48, 0), (n[0] * .015, n[1] * .015, 0), (0, 0, .7))
            with q.surface('Aluminium'):
                for zz in (z0 + .2, z1 - .2):
                    q.obox((mid[0] + n[0] * .18, mid[1] + n[1] * .18, zz), (u[0] * .05, u[1] * .05, 0), (n[0] * .14, n[1] * .14, 0),
                           (0, 0, .03))
                q.obox((mid[0] + n[0] * .3, mid[1] + n[1] * .3, (z0 + z1) / 2), (u[0] * .04, u[1] * .04, 0),
                       (n[0] * .03, n[1] * .03, 0), (0, 0, .75))                    # yoke
            tag(q, (mid[0] + n[0] * .34, mid[1] + n[1] * .34, z1 - .15), .22)
    # thruster clusters at the lower corners, star trackers and a stowed magnetometer boom
    for i in (0, 2, 4):
        c = (hexa[i][0] * 1.06, hexa[i][1] * 1.06, z0 + .25)
        with q.surface('Aluminium'):
            q.box((c[0] - .07, c[1] - .07, c[2] - .07), (c[0] + .07, c[1] + .07, c[2] + .07))
        with q.surface('BareSteel'):
            for d in ((1, 0), (0, 1), (-1, 0), (0, -1)):
                q.cylinder((c[0] + d[0] * .07, c[1] + d[1] * .07, c[2]), (c[0] + d[0] * .12, c[1] + d[1] * .12, c[2]), .015, 6, r1=.03)
    with q.surface('BlackPaint'):
        for a in (.9, 2.6):
            c = (.6 * math.cos(a), .6 * math.sin(a), z1 + .05)
            q.cylinder(c, (c[0], c[1], c[2] + .18), .06, 8, r1=.09)
    with q.surface('CarbonFibre'):
        q.beam((hexa[5][0] * 1.08, hexa[5][1] * 1.08, z0 + .2), (hexa[5][0] * 1.08, hexa[5][1] * 1.08, z1 - .1), .05, .05, up=(1, 0, 0))
    # dish mount and the high-gain dish hanging just above it on the crane's slings
    with q.surface('Aluminium'):
        q.cylinder((0, 0, z1 + .05), (0, 0, z1 + .25), .4, 12, r1=.22)
        q.cylinder((0, 0, z1 + .25), (0, 0, z1 + .3), .25, 12)
    f, Rd, th = .9, 1.3, .04
    v0 = z1 + .3 + dish_lift
    rs = [.18, .35, .55, .75, .95, 1.12, Rd]
    loop = [(r, v0 + r * r / (4 * f)) for r in rs] + [(r, v0 + r * r / (4 * f) + th) for r in reversed(rs)]
    with q.surface('WhitePaint'):
        q.revolve(loop, (0, 0, 0), (0, 0, 1), 32)
    with q.surface('Aluminium'):
        q.revolve([(.18, v0 - .12), (.24, v0 - .12), (.24, v0 + .02), (.18, v0 + .02)], (0, 0, 0), (0, 0, 1), 12)
        for k in range(8):                                                        # back ribs
            a = TAU * k / 8
            q.beam((.25 * math.cos(a), .25 * math.sin(a), v0 - .08), (1.1 * math.cos(a), 1.1 * math.sin(a), v0 + 1.21 / 3.6 - .02),
                   .03, .05, up=(0, 0, 1))
        rim = v0 + Rd * Rd / (4 * f)
        foc = v0 + f - .05
        for k in range(3):
            a = TAU * k / 3 + .3
            q.beam((1.0 * math.cos(a), 1.0 * math.sin(a), v0 + 1.0 / 3.6 + th), (.12 * math.cos(a), .12 * math.sin(a), foc), .025, .025,
                   up=(0, 0, 1))
        q.cylinder((0, 0, foc), (0, 0, foc + .04), .17, 12)                       # subreflector
        q.cylinder((0, 0, v0 + th), (0, 0, v0 + .4), .1, 10, r1=.05)             # feed horn
    # slings from the four lift points on the rim up to the hook (the crane's hook block hangs at HOOK)
    hook = (0, 0, PROBE_HOOK_Z)
    with q.surface('OrangePaint'):
        for k in range(4):
            a = TAU * k / 4 + TAU / 8
            p = (1.22 * math.cos(a), 1.22 * math.sin(a), rim + th)
            q.beam(p, (hook[0] + .05 * math.cos(a), hook[1] + .05 * math.sin(a), hook[2]), .03, .01, up=(0, 0, 1))
    with q.surface('BareSteel'):
        for k in range(4):
            a = TAU * k / 4 + TAU / 8
            q.box((1.22 * math.cos(a) - .03, 1.22 * math.sin(a) - .03, rim + th - .01), (1.22 * math.cos(a) + .03, 1.22 * math.sin(a) + .03,
                                                                                         rim + th + .05))
    tag(q, (.0, 1.05, z0 + .4))


PROBE_HOOK_Z = 5.4


def hook_block(q, z_hook, z_top):
    """Crane hook block and its ropes up to the trolley at z_top (in the probe's frame: over its axis)."""
    with q.surface('YellowPaint'):
        q.box((-.18, -.08, z_hook + .12), (.18, .08, z_hook + .5))
    with q.surface('BlackPaint'):
        for x in (-.1, .1):
            q.cylinder((x, -.09, z_hook + .38), (x, .09, z_hook + .38), .1, 10)
    with q.surface('BareSteel'):
        q.beam((0, 0, z_hook + .12), (0, 0, z_hook), .05, .05, up=(1, 0, 0))
        q.tube_path([(0, 0, z_hook + .02), (.07, 0, z_hook - .05), (.03, 0, z_hook - .12), (-.05, 0, z_hook - .08)], .025, 6)
        for x in (-.1, .1):
            q.box((x - .007, -.007, z_hook + .48), (x + .007, .007, z_top))
    with q.surface('HazardPaint'):
        q.box((-.185, -.085, z_hook + .22), (.185, .085, z_hook + .3))


def crane_trolley(q, length):
    """Hoist trolley on the bridge girders (in its own frame: across the girders along y, origin on top of the rails)."""
    with q.surface('YellowPaint'):
        q.box((-.6, -.7, 0), (.6, .7, .25))
        q.box((-.35, -.55, .25), (.35, .2, .75))
        q.cylinder((-.4, .35, .5), (.4, .35, .5), .22, 12)                          # rope drum
    with q.surface('StencilYellow'):
        q.box((.6, -.5, .02), (.61, .5, .23))
    with q.surface('BlackPaint'):
        q.box((-.32, .2, .3), (.32, .55, .7))                                       # hoist motor
        for x in (-.5, .5):
            for y in (-.6, .6):
                q.cylinder((x - .06, y, -.04), (x + .06, y, -.04), .08, 8)


# -- solar wing on its gravity-offload test rig ------------------------------------------------------------------------------------
def wing_rig(q, rng, panels=4):
    L, Wp = 1.35, .95
    gap = .05
    z = 1.05
    xs = [.4 + k * (L + gap) for k in range(panels)]
    end = xs[-1] + L
    for k, x0 in enumerate(xs):
        with q.surface('CarbonFibre'):
            q.box((x0, -Wp / 2, z - .03), (x0 + L, Wp / 2, z))
        with q.surface('SolarCells'):
            q.box((x0 + .03, -Wp / 2 + .03, z), (x0 + L - .03, Wp / 2 - .03, z + .004))
        with q.surface('Aluminium'):
            for y in (-Wp / 2 + .1, Wp / 2 - .1):
                q.box((x0 - gap, y - .03, z - .04), (x0 + .02, y + .03, z - .01))   # hinges
    # yoke to the root hinge stand
    with q.surface('CarbonFibre'):
        q.beam((.4, -Wp / 2 + .05, z - .02), (-.15, 0, z - .02), .05, .04, up=(0, 0, 1))
        q.beam((.4, Wp / 2 - .05, z - .02), (-.15, 0, z - .02), .05, .04, up=(0, 0, 1))
    with q.surface('WhitePaint'):
        q.box((-.4, -.3, 0), (.05, .3, .08))
        q.box((-.25, -.08, .08), (-.05, .08, z - .04))
        q.box((-.3, -.12, z - .1), (.0, .12, z - .02))
    # offload rail on two A-frames, trolleys over each panel with lines down to it
    rz = 2.45
    with q.surface('WhitePaint'):
        for x in (-.35, end + .35):
            for y in (-.9, .9):
                q.beam((x, y, 0), (x, y * .1, rz - .1), .08, .08, up=(1, 0, 0))
            q.box((x - .12, -1.0, 0), (x + .12, 1.0, .08))
            q.box((x - .1, -.12, rz - .15), (x + .1, .12, rz))
        q.box((-.45, -.07, rz), (end + .45, .07, rz + .2))
    with q.surface('HazardPaint'):
        for x in (-.35, end + .35):
            q.box((x - .125, -1.0, .08), (x + .125, 1.0, .1))
    with q.surface('Aluminium'):
        for x0 in xs:
            c = x0 + L / 2
            q.box((c - .12, -.1, rz - .1), (c + .12, .1, rz))
            for y in (-.3, .3):
                q.box((c - .004, y - .004, z + .004), (c + .004, y + .004, rz - .1))
                q.beam((c, y, rz - .1), (c, 0, rz - .05), .008, .008, up=(1, 0, 0))
    tag(q, (end, .3, z))
    return end


# -- lander with two of its three legs on, the third on a cart -------------------------------------------------------------------
def lander(q, rng):
    zd0, zd1 = 1.0, 1.25
    oct_ = [(.9 * math.cos(TAU * (i + .5) / 8), .9 * math.sin(TAU * (i + .5) / 8)) for i in range(8)]
    with q.surface('FoilSilver'):
        q.prism_z(oct_, zd0, zd0 + .06)
    with q.surface('Aluminium'):
        q.prism_z(oct_, zd0 + .06, zd1)
    with q.surface('StencilGrey'):
        q.prism_z([(x * .6, y * .6) for x, y in oct_], zd1, zd1 + .006)
    with q.surface('WhitePaint'):
        for k in range(4):
            a = TAU * k / 4 + TAU / 8
            c = (.45 * math.cos(a), .45 * math.sin(a))
            q.box((c[0] - .07, c[1] - .07, 0), (c[0] + .07, c[1] + .07, zd0))
            q.box((c[0] - .16, c[1] - .16, 0), (c[0] + .16, c[1] + .16, .06))
    with q.surface('Stainless'):
        for c in ((-.35, 0), (.35, 0)):
            q.lathe([(0, -.3)] + [(.3 * math.sin(math.pi * i / 6), -.3 * math.cos(math.pi * i / 6)) for i in range(1, 6)] + [(0, .3)],
                    (c[0], c[1], zd1 + .32), (0, 0, 1), 12)
            q.cylinder((c[0], c[1], zd1), (c[0], c[1], zd1 + .05), .12, 8)
    with q.surface('BareSteel'):
        for k in range(3):
            a = TAU * k / 3
            c = (.4 * math.cos(a), .4 * math.sin(a))
            q.cylinder((c[0], c[1], zd0), (c[0], c[1], zd0 - .35), .06, 10, r1=.15)   # descent engines
    with q.surface('FoilGold'):
        q.box((-.25, -.65, zd1), (.25, -.35, zd1 + .3))
    for k in range(3):
        a = TAU * k / 3 + math.pi / 6
        ca, sa = math.cos(a), math.sin(a)
        if k == 2:
            with q.surface('Aluminium'):
                q.box((.82 * ca - .08, .82 * sa - .08, zd0 - .02), (.82 * ca + .08, .82 * sa + .08, zd1))     # empty bracket
            continue
        foot = (1.55 * ca, 1.55 * sa, .03)
        _leg(q, (.85 * ca, .85 * sa, zd0 + .1), foot, a)
    # the third leg lying on a cart beside it
    with q.surface('WhitePaint'):
        q.box((-2.3, -1.1, .25), (-1.1, -.6, .3))
        for x in (-2.25, -1.15):
            q.box((x - .02, -1.08, .05), (x + .02, -.62, .25))
    casters(q, [(-2.2, -1.05), (-2.2, -.65), (-1.2, -1.05), (-1.2, -.65)], .045)
    _leg(q, (-1.2, -.85, .42), (-2.2, -.85, .36), math.pi, lying=True)


def _leg(q, top, foot, a, lying=False):
    ca, sa = math.cos(a), math.sin(a)
    with q.surface('Aluminium'):
        q.cylinder(top, (top[0] + (foot[0] - top[0]) * .55, top[1] + (foot[1] - top[1]) * .55, top[2] + (foot[2] - top[2]) * .55), .045, 8)
    with q.surface('Stainless'):
        q.cylinder((top[0] + (foot[0] - top[0]) * .5, top[1] + (foot[1] - top[1]) * .5, top[2] + (foot[2] - top[2]) * .5),
                   (top[0] + (foot[0] - top[0]) * .92, top[1] + (foot[1] - top[1]) * .92, top[2] + (foot[2] - top[2]) * .92), .03, 8)
    knee = (top[0] + (foot[0] - top[0]) * .75, top[1] + (foot[1] - top[1]) * .75, top[2] + (foot[2] - top[2]) * .75)
    with q.surface('Aluminium'):
        if not lying:
            for s in (-1, 1):
                b = a + s * .45
                q.beam(knee, (.85 * math.cos(b), .85 * math.sin(b), top[2] - .08), .035, .035, up=(0, 0, 1))
    with q.surface('FoilGold'):
        if lying:
            q.cylinder((foot[0] - .03, foot[1], foot[2]), (foot[0] + .03, foot[1], foot[2]), .17, 12)
        else:
            q.cylinder((foot[0], foot[1], 0), (foot[0], foot[1], .07), .19, 12, r1=.15)


# -- thermal vacuum chamber: shell in a tiling white steel (shell), door ring, shroud and pumps in Builds (parts) -------------------
def chamber(shell, parts, rng, R=2.0, L=5.6, door_open=105):
    """Horizontal chamber along x, door at +x swung open about a hinge at +y. Origin on the floor under the door's centre."""
    zc = R + .55
    t = .06
    # shell: a closed solid of revolution (open at the door end, domed back)
    loop = [(.2, -L - .35), (R * .55, -L - .3), (R * .85, -L - .18), (R + t, -L), (R + t, 0), (R - .01, 0), (R - .01, -L + .02),
            (R * .84 - t, -L - .14), (R * .55 - t, -L - .25), (.2, -L - .29)]
    shell.revolve(loop, (0, 0, zc), (1, 0, 0), 48)        # 48 sides: round at arm's length
    # door: dished, swung open about the hinge
    h = (0, R + .35)
    a = math.radians(door_open)

    def door_pt(x, y, z):
        """Door built closed (centre at x=+.15), then turned about the hinge axis (vertical through h)."""
        dx, dy = x - h[0], y - h[1]
        return (h[0] + dx * math.cos(a) - dy * math.sin(a), h[1] + dx * math.sin(a) + dy * math.cos(a), z)

    dloop = [(.2, .12), (R + .12, .12), (R + .12, .3), (R * .7, .55), (R * .35, .66), (.2, .68)]
    from mathutils import Matrix
    import kit
    d = kit.Mesh()
    d.revolve(dloop, (0, 0, zc), (1, 0, 0), 48)
    m = Matrix.Translation((h[0], h[1], 0)) @ Matrix.Rotation(a, 4, 'Z') @ Matrix.Translation((-h[0], -h[1], 0))
    shell.merge(d.bm.copy(), m)
    d.bm.free()
    with parts.surface('Stainless'):
        parts.revolve([(R - .02, -.02), (R + .2, -.02), (R + .2, .1), (R - .02, .1)], (0, 0, zc), (1, 0, 0), 48)   # flange
        ring = kit.Mesh()
        ring.revolve([(R - .05, .1), (R + .18, .1), (R + .18, .14), (R - .05, .14)], (0, 0, zc), (1, 0, 0), 48)
        parts.merge(ring.bm.copy(), m)
        ring.bm.free()
    with parts.surface('BlackPaint'):                                             # thermal shroud and its tubes, inside
        parts.revolve([(R - .2, -L + .1), (R - .12, -L + .1), (R - .12, -.15), (R - .2, -.15)], (0, 0, zc), (1, 0, 0), 32)
    with parts.surface('Copper'):
        for k in range(10):
            ang = TAU * k / 10
            y, z = (R - .23) * math.cos(ang), zc + (R - .23) * math.sin(ang)
            parts.box((-L + .2, y - .02, z - .02), (-.2, y + .02, z + .02))
    with parts.surface('Stainless'):
        parts.box((-L + .3, -1.2, zc - 1.05), (-.3, 1.2, zc - .95))                  # platen
        for x in (-L + .6, -1.0):
            parts.box((x - .05, -1.0, zc - 1.6), (x + .05, 1.0, zc - 1.05))
    with parts.surface('FoilGold'):
        parts.box((-2.6, -.4, zc - .95), (-1.8, .4, zc - .45))                     # an instrument under test on the platen
    with parts.surface('LampAlways'):
        for x in (-L + 1, -L + 2.5, -L + 4):
            parts.box((x - .3, -.06, zc + R - .26), (x + .3, .06, zc + R - .22))
    # cradle, pumps, gauges, a work step, the hinge
    with parts.surface('GreyPaint'):
        for x in (-L + .8, -.9):
            parts.prism([(-1.4, 0), (1.4, 0), (1.0, zc - R * .55), (-1.0, zc - R * .55)], (x - .15, 0, 0), (0, 1, 0), (0, 0, 1), 0, .3)
            parts.box((x - .3, -1.6, 0), (x + .3, 1.6, .12))
        parts.box((-.1, h[1] - .12, .1), (.25, h[1] + .12, zc + R + .2))           # hinge post
        parts.beam((.05, h[1], zc + .5), door_pt(.3, 0, zc + .5), .12, .12, up=(0, 0, 1))
        parts.beam((.05, h[1], zc - .5), door_pt(.3, 0, zc - .5), .12, .12, up=(0, 0, 1))
    with parts.surface('Stainless'):
        for x in (-L + 1.2, -2.6):
            parts.cylinder((x, 0, zc + R - .05), (x, 0, zc + R + .5), .32, 16)      # cryopumps
            parts.cylinder((x, 0, zc + R + .5), (x, 0, zc + R + .58), .38, 16)
        parts.cylinder((-L + 2, -R + .1, zc - .2), (-L + 2, -R - .6, zc - .2), .2, 12)   # roughing line port
        parts.tube_path([(-L + 2, -R - .6, zc - .2), (-L + 2, -R - .8, zc - .8), (-L + 2.6, -R - .9, .5), (-L + 3.6, -R - 1.0, .45)], .09, 8)
    with parts.surface('BluePaint'):
        parts.box((-L + 3.2, -R - 1.5, 0), (-L + 4.4, -R - .7, 1.0))                 # roughing pump
    with parts.surface('WhitePaint'):
        for x in (-L + 2.2, -1.6):
            parts.cylinder((x, R - .1, zc + .8), (x, R + .2, zc + .8), .1, 10)       # view ports
    with parts.surface('DarkGlass'):
        for x in (-L + 2.2, -1.6):
            parts.cylinder((x, R + .2, zc + .8), (x, R + .23, zc + .8), .075, 10)
    with parts.surface('TreadPlate'):
        parts.box((.05, -1.0, 0), (.85, 1.0, .3))                                  # step to the door
    with parts.surface('HazardPaint'):
        parts.box((.84, -1.0, 0), (.86, 1.0, .3))
    return zc


# -- vibration table with a box under test ----------------------------------------------------------------------------------
def shaker(q, rng):
    with q.surface('Concrete'):
        q.box((-1.0, -.9, 0), (1.0, .9, .2))
    with q.surface('GreyPaint'):
        for y in (-.75, .75):
            q.box((-.3, y - .1, .2), (.3, y + .1, .95))
            q.cylinder((0, y * .82, .75), (0, y, .75), .2, 10)
    with q.surface('BluePaint'):
        q.cylinder((0, -.62, .75), (0, .62, .75), .55, 20)                        # body on its trunnions
    with q.surface('StencilWhite'):
        q.cylinder((0, -.625, .75), (0, -.6, .75), .4, 20)
    with q.surface('Aluminium'):
        q.cylinder((0, 0, 1.25), (0, 0, 1.35), .3, 16)                              # armature
        q.box((-.5, -.5, 1.35), (.5, .5, 1.42))                                     # head expander
        for i in range(5):
            for j in range(5):
                q.cylinder((-.4 + .2 * i, -.4 + .2 * j, 1.42), (-.4 + .2 * i, -.4 + .2 * j, 1.44), .018, 6)
    with q.surface('FoilGold'):
        q.box((-.25, -.2, 1.42), (.25, .2, 1.8))
    with q.surface('Aluminium'):
        q.box((-.28, -.23, 1.42), (.28, .23, 1.46))
    with q.surface('BlackPaint'):
        q.cylinder((-.5, .3, 1.0), (-1.6, .5, .3), .12, 10)                         # blower duct
    cables(q, [[(.2, -.2, 1.8), (.3, -.5, 1.9), (.8, -1.0, 1.0), (1.0, -1.2, .02), (1.8, -1.4, .02)],
               [(-.25, .15, 1.6), (-.5, .4, 1.6), (-.9, .9, .8), (-1.0, 1.1, .02), (-1.6, 1.4, .02)]], .01, 'OrangePaint')


# -- engine test model on its stand -----------------------------------------------------------------------------------------------
def engine(q, rng):
    with q.surface('Concrete'):
        q.box((-.9, -.9, 0), (.9, .9, .15))
    top = 2.3
    with q.surface('BluePaint'):
        for x in (-.75, .75):
            for y in (-.75, .75):
                q.box((x - .06, y - .06, .15), (x + .06, y + .06, top))
        for z in (.9, top - .1):
            for y in (-.75, .75):
                q.box((-.75, y - .05, z), (.75, y + .05, z + .1))
            for x in (-.75, .75):
                q.box((x - .05, -.75, z), (x + .05, .75, z + .1))
        q.box((-.75, -.12, top - .1), (.75, .12, top))
    with q.surface('BareSteel'):
        q.cylinder((0, 0, top - .1), (0, 0, top - .3), .15, 10)                     # gimbal block
        q.cylinder((0, 0, top - .3), (0, 0, top - .45), .24, 14, r1=.2)            # injector dome
        q.cylinder((0, 0, top - .45), (0, 0, top - .8), .2, 14)                     # chamber
    # bell nozzle: thin shell
    zt = top - .9
    prof = [(.14, 0), (.11, -.1), (.16, -.3), (.26, -.6), (.38, -.95), (.46, -1.25)]
    loop = [(r, zt + z) for r, z in prof] + [(r + .015, zt + z) for r, z in reversed(prof)]
    with q.surface('Copper'):
        q.revolve(loop, (0, 0, 0), (0, 0, 1), 24)
    with q.surface('BareSteel'):
        q.revolve([(.2, top - .82), (.22, top - .82), (.22, top - .78), (.2, top - .78)], (0, 0, 0), (0, 0, 1), 14)
        q.cylinder((.32, 0, top - .25), (.32, 0, top - .75), .11, 12)                # turbopump
        q.cylinder((.32, 0, top - .75), (.32, 0, top - .82), .06, 8)
    with q.surface('Stainless'):
        for pts in ([(.32, .05, top - .3), (.2, .25, top - .3), (0, .3, top - .35), (-.15, .2, top - .4)],
                    [(.32, -.05, top - .4), (.25, -.3, top - .5), (.05, -.3, top - .6), (-.12, -.18, top - .7)],
                    [(.4, 0, top - .5), (.6, 0, top - .45), (.7, 0, top - .1)],
                    [(-.2, 0, top - .65), (-.3, 0, zt - .3), (-.4, 0, zt - .8)]):
            q.tube_path(pts, .03, 6)
    with q.surface('StencilYellow'):
        q.box((.76, -.4, .95), (.8, .4, 1.15))


# -- the test rover in the yard -------------------------------------------------------------------------------------------------------
def yard_rover(q, rng):
    R, W = .26, .2
    zc = R
    with q.surface('Aluminium'):
        for y in (-.4, .4):
            q.beam((-.75, y, .62), (.75, y, .62), .04, .04, up=(0, 0, 1))
        for x in (-.75, 0, .75):
            q.beam((x, -.4, .62), (x, .4, .62), .04, .04, up=(0, 0, 1))
        for y in (-.4, .4):
            q.beam((-.75, y, .62), (0, y, .82), .03, .03, up=(1, 0, 0))
            q.beam((.75, y, .62), (0, y, .82), .03, .03, up=(1, 0, 0))
    with q.surface('BlackPaint'):
        q.box((-.45, -.3, .5), (.3, .3, .64))                                       # battery box
    with q.surface('OrangePaint'):
        q.box((.32, -.25, .64), (.7, .25, .78))                                     # computer box
    with q.surface('Aluminium'):
        q.cylinder((.6, .3, .64), (.6, .3, 1.5), .02, 6)
        q.box((.52, .2, 1.5), (.68, .42, 1.58))
        q.cylinder((-.6, -.3, .64), (-.6, -.3, 1.3), .006, 4)                       # whip antenna
    with q.surface('DarkGlass'):
        q.box((.68, .24, 1.52), (.7, .38, 1.56))
    for side in (-1, 1):
        pv = (.05, side * .5, .62)
        with q.surface('Aluminium'):
            q.tube_path([pv, (.7, side * .62, zc + .3), (.7, side * .62, zc)], .025, 6)
            q.tube_path([pv, (-.35, side * .62, .45), (-.1, side * .62, zc)], .022, 6)
            q.tube_path([(-.35, side * .62, .45), (-.8, side * .62, zc)], .022, 6)
        for x in (.7, -.1, -.8):
            wheel(q, (x, side * .74, zc), side, R, W, n=14, grousers=14, skin='Aluminium', spokes='BareSteel', gh=.012, curved=False)


# -- optical bench with an instrument under test -------------------------------------------------------------------------------------
def optical_bench(q, rng):
    with q.surface('GreyPaint'):
        for x in (-.7, .7):
            for y in (-.35, .35):
                q.box((x - .08, y - .08, 0), (x + .08, y + .08, .55))
    with q.surface('Perforated'):
        q.box((-.85, -.45, .55), (.85, .45, .62))
    with q.surface('BlackPaint'):
        q.box((-.8, -.12, .62), (-.45, .12, .78))                                  # laser
        for x in (-.25, 0, .2):
            q.cylinder((x, 0, .62), (x, 0, .72), .012, 6)
            q.cylinder((x - .01, 0, .74), (x + .01, 0, .74), .05, 12)
    with q.surface('Aluminium'):
        for x in (-.25, 0, .2):
            q.cylinder((x - .012, 0, .74), (x + .012, 0, .74), .04, 12)
    with q.surface('FoilGold'):
        q.box((.4, -.15, .62), (.75, .15, .88))                                     # camera under test
    with q.surface('DarkGlass'):
        q.cylinder((.4, 0, .75), (.36, 0, .75), .07, 12)


# -- rolling access platform with steps ---------------------------------------------------------------------------------------------
def access_platform(q, rng, deck=1.08, w=.8, L=1.2, steps=7):
    run = .22
    with q.surface('TreadPlate'):
        q.box((0, -w / 2, deck - .05), (L, w / 2, deck))
        for i in range(steps):
            z = deck * (i + 1) / (steps + 1)
            x = -run * (steps - i)
            q.box((x, -w / 2 + .04, z - .03), (x + run, w / 2 - .04, z))
    with q.surface('Aluminium'):
        for x in (.03, L - .03):
            for y in (-w / 2 + .03, w / 2 - .03):
                q.box((x - .03, y - .03, .12), (x + .03, y + .03, deck))
        for y in (-w / 2, w / 2 - .03):
            q.beam((-run * steps, y + .015, .12), (0, y + .015, deck), .03, .05, up=(0, 0, 1))
        q.box((0, -w / 2, .12), (L, w / 2, .16))
    rails(q, [(0, -w / 2, deck), (L, -w / 2, deck), (L, w / 2, deck), (0, w / 2, deck)], h=.8, post=.6)
    rails(q, [(-run * steps, -w / 2, .12), (0, -w / 2, deck)], h=.8, post=.8)
    rails(q, [(-run * steps, w / 2, .12), (0, w / 2, deck)], h=.8, post=.8)
    casters(q, [(.05, -w / 2 + .05), (.05, w / 2 - .05), (L - .05, -w / 2 + .05), (L - .05, w / 2 - .05)], .06)


# -- visitor models -------------------------------------------------------------------------------------------------------------
def planet(q, c, r):
    prof = [(0, -r)] + [(r * math.sin(math.pi * i / 12), -r * math.cos(math.pi * i / 12)) for i in range(1, 12)] + [(0, r)]
    with q.surface('OrangePaint'):
        q.lathe(prof, c, (0, 0, 1), 24)
    with q.surface('WhitePaint'):
        q.lathe([(0, r * .93), (r * .3, r * .955), (0, r * 1.01)], c, (0, 0, 1), 12)


def probe_model(q, c, s=.3):
    x, y, z = c
    hexa = [(x + s * math.cos(TAU * i / 6), y + s * math.sin(TAU * i / 6)) for i in range(6)]
    with q.surface('FoilGold'):
        q.prism_z(hexa, z, z + s * 1.3)
    with q.surface('WhitePaint'):
        loop = [(r, z + s * 1.5 + r * r / (2.5 * s)) for r in (s * .1, s * .5, s * 1.1)]
        loop += [(r, zz + s * .06) for r, zz in reversed(loop)]
        q.revolve(loop, (x, y, 0), (0, 0, 1), 16)
        q.cylinder((x, y, z + s * 1.3), (x, y, z + s * 1.52), s * .2, 8)
    with q.surface('SolarCells'):
        for sgn in (-1, 1):
            q.box((x - s * .25, y + sgn * s * .9, z + s * .6), (x + s * .25, y + sgn * s * 3.2, z + s * .63))
