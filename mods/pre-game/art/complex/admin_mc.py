"""Module admin, Mission Control on the second floor: two curved tiers of consoles round a focus far out toward the pad
(each seat with three screens, keyboard, headset, binder, mug), the flight director in the middle of the second row, the
viewing tier behind with theatre seats and a rail, screen banks hanging high on both sides so the middle stays open to
the pad, clocks, banners of invented missions, mission patches, warm pendants; the gallery arm to the VAB glass.

All rows are arcs about the focus Fc (frame u = FOCUS, v = 0); a point at radius R and angle phi (degrees, + to the
left) lies at u = FOCUS - R cos(phi), v = R sin(phi), and faces the focus with yaw -phi."""
import math

import kit
from kit import layout as lay
import admin_props as P
from admin_common import (A, Z, TR, GA, YAW, RNG, SCREEN_CELLS, site, polar, place, axes, ybox, local_pt, lit_slab,
                          screen_box, ring_hull_colliders)

from admin_atrium import PATCHES, monitor_screen  # noqa: E402

FOCUS = 34.0
R1, R2 = 42.0, 44.6                 # console centres of rows 1 and 2
T1, T2, T3 = 44.2, 50.2, 52.6       # fronts of tier 1, tier 2 (viewing) and its back step
TB = 56.2                           # back of the tiers
PHI_T = 21.0                        # half angle of the tiers
SUB = .36                           # the viewing tier's back step (three risers)
FC = A.site(FOCUS, 0)


def at(R, phi, z):
    a = math.radians(phi)
    return A.site(FOCUS - R * math.cos(a), R * math.sin(a), z)


def uv(R, phi):
    a = math.radians(phi)
    return FOCUS - R * math.cos(a), R * math.sin(a)


def sa(phi):
    """Site angle (radians) of the direction from the focus to angle phi."""
    return A.a + math.pi - math.radians(phi)


def sector(s, r0, r1, z0, z1, phi0=-PHI_T, phi1=PHI_T, n=None):
    a0, a1 = sa(phi1), sa(phi0)
    s.ring(FC, r0, r1, z0, z1, a0, a1, n=n or 120)


def tiers(M):
    for name, p0, p1 in (('TiersR', -PHI_T, 0), ('TiersL', 0, PHI_T)):        # in halves: pieces stay under 40 m
        with M.piece(name, 'AdminCarpet', interior=True) as s:
            sector(s, T1, TB, Z, Z + TR, p0, p1, 60)
            sector(s, T2, TB, Z + TR, Z + 2 * TR, p0, p1, 60)
            sector(s, T3, TB, Z + 2 * TR, Z + 2 * TR + SUB, p0, p1, 60)
    for r0, z1 in ((T1, Z + TR), (T2, Z + 2 * TR), (T3, Z + 2 * TR + SUB)):
        ring_hull_colliders(M, FC, r0, TB, sa(PHI_T), sa(-PHI_T), Z, z1)
    with M.piece('TierNosing', 'Props', interior=True, cell='DarkWood') as s:      # wood nosing, a light strip under it
        for r0, z in ((T1, Z + TR), (T2, Z + 2 * TR), (T3, Z + 2 * TR + SUB)):
            sector(s, r0 - .03, r0 + .06, z - .05, z + .005)
            with s.cell('LampGlow', axis=(0, 0, -1)):
                sector(s, r0 - .02, r0 + .02, z - .09, z - .05)
    # Aisles beside the tiers: solid steps of 0.12 m, ramps, a glass side.
    for sg in (-1, 1):
        phi = sg * (PHI_T + 1.25)
        prof = [(42.4, Z), (T1, Z), (T1 + 1.7, Z + TR), (T2, Z + TR), (T2 + 1.7, Z + 2 * TR), (T3, Z + 2 * TR), (T3 + .8, Z + 2 * TR + SUB), (TB, Z + 2 * TR + SUB)]
        pts = [at(R, phi, z) for R, z in prof]
        w = 2.1
        with M.piece('Aisles', 'AdminCarpet', interior=True) as s:
            for a, b in zip(pts, pts[1:]):
                rise = b[2] - a[2]
                d = lay.norm((b[0] - a[0], b[1] - a[1], 0))
                side = (-d[1], d[0], 0)
                n = max(1, round(abs(rise) / kit.STEP_RISE)) if rise > .01 else 1
                for i in range(n):
                    c0, c1 = lay.lerp(a, b, i / n), lay.lerp(a, b, (i + 1) / n)
                    z = a[2] + rise * (i + 1) / n if rise > .01 else a[2]
                    if z < Z + .01:
                        continue
                    corners = [(c[0] + side[0] * ww, c[1] + side[1] * ww) for c, ww in ((c0, -w / 2), (c1, -w / 2), (c1, w / 2), (c0, w / 2))]
                    s.prism_z(corners, Z, z)
        for a, b in zip(pts, pts[1:]):
            M.ramp(a, b, w)
        with M.piece('AisleGlass', 'Glass', interior=True, smooth=None) as s:
            o = sg * (w / 2 + .05)
            for (Ra, za), (Rb, zb) in zip(prof[1:], prof[2:]):
                ph = phi + math.degrees(o / ((Ra + Rb) / 2))
                kit.glass_wall(M, s, at(Ra, ph, 0), at(Rb, ph, 0), Z, max(za, zb) + .86, t=.02)
    # Rails: in front of the viewing tier (lean on it), along the back, and beside the end consoles of row 2.
    with M.piece('TierRails', 'Props', interior=True, cell='BrushedSteel') as s:
        def rail(R, z, h, phi0, phi1, step=4.0):
            n = max(2, int(abs(phi1 - phi0) / step) + 1)
            pts = [at(R, phi0 + (phi1 - phi0) * i / (n - 1), z + h) for i in range(n)]
            s.tube_path(pts, .03, n=6)
            for p in pts:
                s.cylinder((p[0], p[1], z), (p[0], p[1], z + h), .022, 6)
            for p, q in zip(pts, pts[1:]):
                M.collider_box(lay.lerp(p, q, .5)[:2] + (z + h / 2,), (math.dist(p[:2], q[:2]), .12, h),
                               yaw=math.degrees(math.atan2(q[1] - p[1], q[0] - p[0])))
        rail(T2 + .12, Z + 2 * TR, .72, -PHI_T + .2, -1.4)
        rail(T2 + .12, Z + 2 * TR, .72, 1.4, PHI_T - .2)
        rail(TB - .15, Z + 2 * TR + SUB, .86, -PHI_T, PHI_T, 3.0)
        for sg in (-1, 1):
            rail(T1 + .1, Z + TR, .75, sg * 17.6, sg * (PHI_T - .2), 2.0)


def console_dressing(M, scr, pos, yaw_w, k, director=False):
    """Lit screens over the console's three, keyboard, mouse, headset, binder, mug, pad, chair."""
    for j, (yc, w) in enumerate(P.CON_SCREENS):
        za, zb = P.CON_SCREEN_Z
        cell = SCREEN_CELLS[(k * 3 + j * 7 + RNG.randrange(5)) % len(SCREEN_CELLS)]
        pts = []
        for y in (yc - w / 2 + .012, yc + w / 2 - .012):
            for z in (za + .012, zb - .012):
                for e in (.008, .011):
                    pts.append((P.hutch_x(z) - e, y, z))
        dz, dx = zb - za, P.hutch_x(zb) - P.hutch_x(za)
        lit_slab(scr, cell, pts, pos, yaw_w, (-dz, 0, dx))
    D = P.DESK_Z
    yaw_d = yaw_w - YAW

    def put(prop, x, y, z=D, dyaw=0.0, **kw):
        p = local_pt(pos, yaw_w, (x, y, z))
        M.place(prop, p, yaw_w + dyaw, **kw)
    put('Keyboard', -.2, RNG.uniform(-.08, .08), dyaw=RNG.uniform(-6, 6))
    put('Mouse', -.2, .27 + RNG.uniform(-.03, .03), dyaw=RNG.uniform(-25, 25))
    if RNG.random() < .75:
        put('Headset', -.12, RNG.choice((-.5, .55)), dyaw=RNG.uniform(-40, 40))
    if RNG.random() < .55:
        put('Binder', -.18, RNG.choice((-.45, .45)), dyaw=RNG.uniform(-20, 20))
    if RNG.random() < .65:
        put('Mug', -.05, RNG.choice((-.66, .64)), dyaw=RNG.uniform(0, 360))
    if RNG.random() < .35:
        put('PaperPad', -.28, RNG.choice((-.35, .35)), dyaw=RNG.uniform(-25, 25))
        put('Pen', -.28, RNG.choice((-.3, .3)), z=D + .006, dyaw=RNG.uniform(-60, 60))
    chair = local_pt(pos, yaw_w, (-.95 - RNG.uniform(0, .3), RNG.uniform(-.15, .15), 0))
    cy = yaw_w + RNG.uniform(-25, 25)
    M.place('Chair', chair, cy)
    if RNG.random() < .12:
        M.place('Jacket', chair, cy, collider=False)


def rows(M):
    """Row 1 on the floor of the deck, row 2 on tier 1; the flight director in the middle of row 2; the rail console at
    the right end of row 1."""
    with M.piece('ConsoleScreens', 'Screens', interior=True) as scr:
        k = 0
        for R, z, n in ((R1, Z, 7), (R2, Z + TR, 8)):
            step = math.degrees(1.6 / R)
            for i in range(-n, n + 1):
                phi = i * step
                pos = at(R, phi, z)
                yaw_w = YAW - phi
                M.place('Console', pos, yaw_w)
                console_dressing(M, scr, pos, yaw_w, k, director=(R == R2 and i == 0))
                k += 1
        # flight director: a name plate on the cap, a red phone, a tiny flag
        pos, yaw_w = at(R2, 0, Z + TR), YAW
        with M.piece('DirectorThings', 'Props', interior=True, cell='SafetyRed') as s:
            s.hull([local_pt(pos, yaw_w, (x, y, P.DESK_Z + z)) for x, y, z in
                    ((-.3, .58, 0), (-.18, .58, 0), (-.3, .72, 0), (-.18, .72, 0), (-.29, .6, .05), (-.2, .6, .03), (-.29, .7, .05), (-.2, .7, .03))])
            with s.cell('BlackPlastic'):
                s.hull([local_pt(pos, yaw_w, (x, y, P.DESK_Z + z)) for x in (-.28, -.24) for y in (.6, .7) for z in (.05, .07)])
            with s.cell('Chrome'):
                b = local_pt(pos, yaw_w, (.2, -.7, .89))
                s.cylinder(b, (b[0], b[1], b[2] + .22), .004, 4)
            with s.cell('SafetyBlue'):
                p0 = local_pt(pos, yaw_w, (.2, -.7, 1.05))
                p1 = local_pt(pos, yaw_w, (.2, -.58, 1.11))
                s.hull([p0, (p0[0], p0[1], p0[2] + .06), p1, (p1[0], p1[1], p1[2] - .0)] +
                       [local_pt(pos, yaw_w, (.204, y, z)) for y, z in ((-.7, 1.05), (-.58, 1.11))])
        with M.piece('DirectorSign', 'Signs', interior=True) as s:     # name plate on the desk's front, read from behind
            ex, ey = axes(0)
            c = local_pt(pos, yaw_w, (-.425, 0, .36))
            with s.cell('FlightControl', axis=lay.mul(ex, -1)):
                s.obox(c, lay.mul(ex, .008), lay.mul(ey, .3), (0, 0, .075))
        # rail console: the right end of row 1 carries the platform's controls
        step = math.degrees(1.6 / R1)
        pos, yaw_w = at(R1, -7 * step, Z), YAW + 7 * step
        with M.piece('RailSign', 'Signs', interior=True) as s:
            ex, ey = axes(7 * step)
            c = local_pt(pos, yaw_w, (-.425, 0, .36))
            with s.cell('Railway', axis=lay.mul(ex, -1)):
                s.obox(c, lay.mul(ex, .008), lay.mul(ey, .3), (0, 0, .075))
        M.interactable('rail-console', 'box', (pos[0], pos[1], Z + .5), (1.0, 1.8, 1.2), yaw_w)


def viewing(M):
    for R, z, dz in ((T2 + 1.5, Z + 2 * TR, 0), (T3 + 1.5, Z + 2 * TR + SUB, 0)):
        step = math.degrees(.64 / R)
        for side in (-1, 1):
            i = 0
            while True:
                phi = side * (1.6 + i * step)
                if abs(phi) > 15.5:
                    break
                M.place('TheatreSeat', at(R, phi, z), YAW - phi)
                i += 1


def banks(M):
    """Screen banks high on both sides, hung from the dome steel by cables out over the atrium, ahead of the room's
    ends: the middle stays open to the pad and the left half's view to the VAB passes behind the left bank (admin_rays).
    Clocks of several places above, tickers below."""
    with M.piece('BankScreens', 'Screens', interior=True) as scr, \
            M.piece('BankFrames', 'Props', interior=True, cell='BlackPlastic') as fr:
        for sg in (-1, 1):
            cu, cv = 11.0, sg * 18.0
            yaw = math.degrees(math.atan2(0 - cv, -14 - cu))
            ex, ey = axes(yaw)
            c0 = site(cu, cv)
            cells = (['OrbitMap', 'Countdown', 'PadCamera', 'Trajectory', 'GoNoGo', 'Weather'] if sg > 0 else
                     ['LaunchTelemetry', 'GroundTrack', 'VabCamera', 'Propellant', 'CommsLink', 'KittenMedical'])
            W, H = 3.6, 2.25
            for row, z in enumerate((18.5, 18.5 + H + .1)):
                for j in (-.5, .5):
                    c = lay.add((*c0, z + H / 2), lay.mul(ey, j * (W + .1)))
                    screen_box(scr, cells[row * 3 + int(j + 1.5)], lay.add(c, lay.mul(ex, .03)), W, H, yaw, t=.02)
            back = (*c0, 18.5 + H + .05)
            fr.obox(lay.add(back, lay.mul(ex, -.04)), lay.mul(ex, .04), lay.mul(ey, W + .25), (0, 0, H + .2))     # bezel frame
            with fr.cell('GreyPlastic'):                                                     # the housing behind, seen from the atrium
                fr.obox(lay.add(back, lay.mul(ex, -.26)), lay.mul(ex, .18), lay.mul(ey, W + .1), (0, 0, H + .05))
            with fr.cell('Vents', axis=lay.mul(ex, -1)):
                for j in (-.5, .5):
                    for zz in (-H / 2 - .05, H / 2 + .05):
                        q = lay.add(lay.add(back, lay.mul(ey, j * (W + .1))), (0, 0, zz))
                        fr.obox(lay.add(q, lay.mul(ex, -.45)), lay.mul(ex, .01), lay.mul(ey, W / 2 - .2), (0, 0, H / 2 - .25))
            with fr.cell('PaintedGreyMetal'):                                                # frame: top beam, posts, struts
                top = lay.add(back, (0, 0, H + .25))
                fr.obox(lay.add(top, lay.mul(ex, -.25)), lay.mul(ex, .12), lay.mul(ey, W + .45), (0, 0, .08))
                for j in (-1, 1):
                    p0 = lay.add(lay.add(top, lay.mul(ey, j * (W + .35))), lay.mul(ex, -.25))
                    fr.beam(p0, (p0[0], p0[1], p0[2] - 2 * H - .6), .1, .1)
                    fr.beam(lay.add(p0, lay.mul(ex, -.05)), lay.add(lay.add(back, lay.mul(ey, j * (W * .3))), lay.mul(ex, -.46)), .06, .06)
            with fr.cell('BlackPlastic'):                                                    # cable looms to the steel above
                for j, dz in ((-.35, 0), (0, .2), (.35, .1)):
                    q0 = lay.add(lay.add(back, lay.mul(ey, j * W)), lay.add(lay.mul(ex, -.46), (0, 0, H * .3)))
                    q1 = lay.add(q0, lay.add(lay.mul(ex, -.55), (0, 0, -.6 - dz)))
                    q2 = lay.add(q0, lay.add(lay.mul(ex, -.8), (0, 0, H + 1.2)))
                    q3 = lay.add(q2, (0, 0, 2.5))
                    fr.tube_path([q0, q1, lay.lerp(q1, q2, .5), q2, q3], .045, n=5)
            # a row of clocks (several places) above, tickers below
            for j in range(3):
                c = lay.add((*c0, 18.5 + 2 * H + .55), lay.mul(ey, (j - 1) * 2.5))
                screen_box(scr, 'Clocks' if sg < 0 or j != 1 else 'Countdown',
                           lay.add(c, lay.mul(ex, .03)), 2.4, .62, yaw, t=.02, rect=(0, .25 * (j % 2), 1, .75 + .25 * (j % 2)))
                fr.obox(lay.add(c, lay.mul(ex, -.06)), lay.mul(ex, .06), lay.mul(ey, 1.23), (0, 0, .36))
                ct = lay.add((*c0, 18.2), lay.mul(ey, (j - 1) * 2.5))
                screen_box(scr, ['TickerGo', 'TickerWeather', 'TickerStatus'][j] if sg > 0 else ['TickerStatus', 'TickerWelcome', 'TickerGo'][j],
                           lay.add(ct, lay.mul(ex, .03)), 2.4, .55, yaw, t=.02)
                fr.obox(lay.add(ct, lay.mul(ex, -.06)), lay.mul(ex, .06), lay.mul(ey, 1.23), (0, 0, .3))
            with fr.cell('Chrome'):                                   # cables to the steel above
                for j in (-1, 1):
                    p = lay.add((*c0, 18.5 + 2 * H + .9), lay.mul(ey, j * 3.4))
                    rr = math.dist(p[:2], A.o)
                    zt = 14 + math.sqrt(max(0, 50 ** 2 - rr ** 2)) - 2.5
                    fr.cylinder(p, (p[0], p[1], zt), .02, 4)


BANNERS = [  # (u, v, stripe cells)
    (-11.0, 35.5, ('SafetyBlue', 'PaintedWhiteMetal', 'SafetyBlue')),
    (-19.0, 36.5, ('SafetyRed', 'SafetyYellow', 'SafetyRed')),
    (-27.0, 33.0, ('PaintedGreenMetal', 'PaintedWhiteMetal', 'PaintedGreenMetal')),
    (-11.0, -33.0, ('SafetyOrange', 'PaintedBlueMetal', 'SafetyOrange')),
    (-19.0, -31.0, ('PaintedBlueMetal', 'SafetyYellow', 'PaintedBlueMetal')),
    (-27.0, -29.0, ('FabricMustard', 'DarkWood', 'FabricMustard')),
]


def banners(M):
    """Banners of invented missions: three stripes and the mission patch, on a rod hung from the steel."""
    with M.piece('Banners', 'Props', interior=True, cell='Chrome') as s, M.piece('BannerPatches', 'AdminArt', interior=True) as art:
        for bi, (u, v, stripes) in enumerate(BANNERS):
            yaw = math.degrees(math.atan2(0 - v, -15 - u))
            ex, ey = axes(yaw)
            c = site(u, v)
            z0, z1 = 18.0, 22.0
            for k, cell in enumerate(stripes):
                cc = lay.add((*c, (z0 + z1) / 2), lay.mul(ey, (k - 1) * .5))
                with s.cell(cell):
                    s.obox(cc, lay.mul(ex, .01), lay.mul(ey, .25), (0, 0, (z1 - z0) / 2))
            pc = (*c, z1 - 1.1)
            with art.cell(PATCHES[(bi * 3 + 1) % len(PATCHES)], axis=ex):
                art.cylinder(lay.add(pc, lay.mul(ex, .01)), lay.add(pc, lay.mul(ex, .03)), .55, 16)
            s.cylinder(lay.add((*c, z1 + .05), lay.mul(ey, -.85)), lay.add((*c, z1 + .05), lay.mul(ey, .85)), .03, 5)
            rr = math.hypot(u, v)
            zt = 14 + math.sqrt(max(0, 50 ** 2 - rr ** 2)) - 2.5
            for j in (-.8, .8):
                p = lay.add((*c, z1 + .05), lay.mul(ey, j))
                s.cylinder(p, (p[0], p[1], zt), .015, 4)


def patches(M):
    """Mission patches round the back of the viewing tier, a sign in the middle; the back zone's lounge."""
    zt = Z + 2 * TR + SUB
    with M.piece('Patches', 'Props', interior=True, cell='Brass') as s, M.piece('PatchArt', 'AdminArt', interior=True) as art:
        rims = ['Brass', 'Chrome', 'DarkWood']
        k = 0
        for phi in [x * 2.1 for x in range(-9, 10)]:
            if abs(phi) < 2.5:
                continue
            k += 1
            c = at(TB + .01, phi, Z + 1.1 + (.25 if k % 2 else -.15))
            n = lay.norm((c[0] - FC[0], c[1] - FC[1], 0))
            with art.cell(PATCHES[k % len(PATCHES)], axis=n):
                art.cylinder(lay.add(c, lay.mul(n, .03)), lay.add(c, lay.mul(n, .05)), .26, 14)
            with s.cell(rims[k % len(rims)]):
                s.cylinder(c, lay.add(c, lay.mul(n, .03)), .31, 10)
    with M.piece('BackSign', 'Signs', interior=True) as s:
        c = at(TB + .02, 0, Z + 1.25)
        n = lay.norm((c[0] - FC[0], c[1] - FC[1], 0))
        with s.cell('MissionControl', axis=n):
            s.obox(lay.add(c, lay.mul(n, .02)), lay.mul(n, .02), (-n[1] * 1.6, n[0] * 1.6, 0), (0, 0, .4))
    # back zone: two lounges, a coffee point, a show case with a rocket model
    for u, v, yaw in ((-31.0, 9.0, 0), (-31.0, -9.0, 0)):
        place(M, 'Sofa', u - 1.0, v, Z, 0)
        place(M, 'Sofa', u + 1.4, v, Z, 180)
        place(M, 'Table', u + .2, v, Z, 0, scale=.75)
        place(M, 'Mug', u + .1, v + .3, Z + .47 * .75, RNG.uniform(0, 360))
        place(M, 'PaperPad', u + .3, v - .3, Z + .47 * .75, 20)
    with M.piece('BackCoffee', 'Props', interior=True, cell='Oak') as s:
        ybox(s, site(-33.2, 0.0, Z + .26), (.7, 3.0, .52), 0, collider=True, M=M)
        with s.cell('Laminate'):
            ybox(s, site(-33.2, 0.0, Z + .54), (.78, 3.08, .04), 0)
        with s.cell('BrushedSteel'):
            ybox(s, site(-33.3, -.9, Z + .74), (.4, .32, .36), 0)
        with s.cell('BlackPlastic'):
            ybox(s, site(-33.3, .8, Z + .64), (.3, .3, .16), 0)
    for dv in (-.4, -.2, .35, .5):
        place(M, 'Mug', -33.0, dv, Z + .56, RNG.uniform(0, 360))
    with M.piece('ShowCase', 'Glass', interior=True, smooth=None) as s:
        ybox(s, site(-29.0, 22.0, Z + 1.05), (.8, .8, 1.1), 0)
    with M.piece('ShowCaseBase', 'Props', interior=True, cell='DarkWood') as s:
        ybox(s, site(-29.0, 22.0, Z + .25), (.86, .86, .5), 0, collider=True, M=M)
        with s.cell('PaintedWhiteMetal'):
            c = site(-29.0, 22.0)
            s.cylinder((c[0], c[1], Z + .5), (c[0], c[1], Z + 1.35), .07, 8)
            s.cylinder((c[0], c[1], Z + 1.35), (c[0], c[1], Z + 1.5), .07, 8, r1=.0)
        with s.cell('SafetyOrange'):
            s.cylinder((c[0], c[1], Z + .62), (c[0], c[1], Z + .95), .085, 8)


def gallery(M):
    """The arm toward the VAB glass: benches by the inner balustrade, two viewers by the outer, a sign."""
    with M.piece('GalleryBenches', 'Props', interior=True, cell='Oak') as s:
        for az in (52, 64, 76, 88):
            c = polar(34.55, az)
            ybox(s, (c[0], c[1], Z + .3), (.42, 1.6, .06), az, collider=False)
            with s.cell('PaintedGreyMetal'):
                for d in (-.6, .6):
                    q = lay.add((c[0], c[1], Z + .135), lay.mul(axes(az)[1], d))
                    ybox(s, q, (.36, .06, .27), az)
            M.collider_box((c[0], c[1], Z + .17), (.42, 1.6, .34), yaw=YAW + az)
        for az in (58, 72):
            c = polar(42.4, az)
            with s.cell('PaintedBlueMetal'):
                s.cylinder((c[0], c[1], Z), (c[0], c[1], Z + .05), .2, 8)
                s.cylinder((c[0], c[1], Z + .05), (c[0], c[1], Z + .62), .05, 6)
                ex, ey = axes(az)
                ybox(s, (c[0], c[1], Z + .72), (.22, .32, .18), az)
            with s.cell('BlackPlastic'):
                for d in (-.07, .07):
                    q = lay.add((c[0], c[1], Z + .74), lay.add(lay.mul(ey, d), lay.mul(ex, .11)))
                    s.cylinder(q, lay.add(q, lay.mul(ex, .08)), .045, 6)
            M.collider_cylinder((c[0], c[1], Z), (c[0], c[1], Z + .8), .2)
    with M.piece('GallerySign', 'Signs', interior=True) as s:
        c = polar(35.0, 125)
        n = lay.norm(lay.sub((*polar(0, 0), 0), (*c, 0)))
        ex = (n[0], n[1], 0)
        with s.cell('ViewingGallery', axis=ex):
            s.obox((c[0], c[1], Z + 1.5), lay.mul(ex, .02), (-ex[1] * .9, ex[0] * .9, 0), (0, 0, .225))
        with s.cell('BlankPlate'):
            s.obox((c[0], c[1], Z + .66), lay.mul(ex, .04), (-ex[1] * .04, ex[0] * .04, 0), (0, 0, .66))


def pendants(M):
    """Warm drum pendants over the tiers and the back, hung from the steel; their lights."""
    spots = [(-24.0, -10.0, 20.5), (-24.0, 10.0, 20.5), (-14.0, -25.0, 19.8), (-14.0, 25.0, 19.8), (-33.0, -5.0, 20.0), (-33.0, 5.0, 20.0)]
    for i, (u, v, z) in enumerate(spots):
        c = site(u, v)
        with M.piece('Pendants' if i < 4 else 'BackPendants', 'Props', interior=True, cell='FabricMustard') as s:   # pieces under 40 m
            s.cylinder((c[0], c[1], z), (c[0], c[1], z + .5), .7, 12)
            with s.cell('LampGlow', axis=(0, 0, -1)):
                s.cylinder((c[0], c[1], z - .02), (c[0], c[1], z), .62, 12)
            with s.cell('Chrome'):
                rr = math.hypot(u, v)
                zt = 14 + math.sqrt(max(0, 50 ** 2 - rr ** 2)) - 2.5
                s.cylinder((c[0], c[1], z + .5), (c[0], c[1], zt), .015, 4)
            M.light('spot', (c[0], c[1], z - .07), outer=142, inner=60, range=13, intensity=360, color=(1, .88, .75))


def ends(M):
    """The deck's two ends beside the tiers. Left (toward the VAB): the flight director's glass office, a plotting
    table with a globe, standing desks. Right (by the stair's arrival): the back room's two rows of consoles."""
    # the flight director's office
    u0, u1, v0, v1 = -27.0, -20.0, 24.0, 30.0
    H = 2.3
    door = -21.2
    with M.piece('FdGlass', 'Glass', interior=True, smooth=None) as g:
        kit.glass_wall(M, g, site(u1, v0), site(u1, v1), Z, Z + H, t=.02, pane=2.0)
        kit.glass_wall(M, g, site(u0, v1), site(u1, v1), Z, Z + H, t=.02, pane=2.0)
        kit.glass_wall(M, g, site(u0, v0), site(door - .55, v0), Z, Z + H, t=.02, pane=2.0)
        kit.glass_wall(M, g, site(door + .55, v0), site(u1, v0), Z, Z + H, t=.02, pane=2.0)
    with M.piece('FdWall', 'PaintedWall', interior=True) as s:
        ybox(s, site(u0 - .06, (v0 + v1) / 2, Z + H / 2), (.12, v1 - v0, H), 0, collider=True, M=M)
    with M.piece('FdFrame', 'Props', interior=True, cell='BrushedAluminium') as s:
        for (a_, b_) in (((u0, v0), (u1, v0)), ((u1, v0), (u1, v1)), ((u1, v1), (u0, v1))):
            n = max(1, int(math.dist(a_, b_) / 2.0))
            for i in range(n + 1):
                q = (a_[0] + (b_[0] - a_[0]) * i / n, a_[1] + (b_[1] - a_[1]) * i / n)
                if abs(q[1] - v0) < .01 and abs(q[0] - door) < .5:
                    continue
                ybox(s, site(q[0], q[1], Z + H / 2), (.05, .05, H), 0)
        ybox(s, site(door, v0, Z + 2.0), (1.16, .06, .06), 0)
        with s.cell('PaintedWhiteMetal'):
            ybox(s, site((u0 + u1) / 2, (v0 + v1) / 2, Z + H + .04), (u1 - u0 + .06, v1 - v0 + .06, .08), 0)
        with s.cell('LampGlow', axis=(0, 0, -1)):
            ybox(s, site((u0 + u1) / 2, (v0 + v1) / 2, Z + H - .005), (3.0, .5, .01), 0)
        with s.cell('Corkboard'):
            ybox(s, site(u0 + .02, 27.0, Z + 1.2), (.03, 1.8, .9), 0)
    with M.piece('FdPatches', 'AdminArt', interior=True) as art:
        ex, _ = axes(0)
        for i in range(4):
            c = site(u0 + .03, 25.0 + i * .5 + (1.3 if i > 1 else 0), Z + 1.75)
            with art.cell(PATCHES[(i * 2 + 1) % len(PATCHES)], axis=ex):
                art.cylinder(c, lay.add(c, lay.mul(ex, .015)), .2, 14)
    place(M, 'Table', -25.6, 27.0, Z, 0)
    place(M, 'Chair', -26.5, 27.0, Z, 0)
    place(M, 'Monitor', -25.4, 26.8, Z + .47, 180)
    place(M, 'Monitor', -25.4, 27.25, Z + .47, 195)
    place(M, 'DeskPhone', -25.3, 27.65, Z + .47, 190)
    place(M, 'Mug', -25.8, 26.5, Z + .47, 30)
    place(M, 'Binder', -25.9, 27.5, Z + .47, 80)
    place(M, 'Sofa', -21.2, 28.9, Z, -90, scale=.8)
    place(M, 'Plant', -26.4, 29.4, Z, 0, scale=1.4)
    # a plotting table with a globe
    c = site(-11.5, 28.0)
    with M.piece('PlotTable', 'Props', interior=True, cell='DarkWood') as s:
        s.cylinder((c[0], c[1], Z), (c[0], c[1], Z + .05), .45, 10)
        s.cylinder((c[0], c[1], Z + .05), (c[0], c[1], Z + .5), .1, 8)
        s.cylinder((c[0], c[1], Z + .5), (c[0], c[1], Z + .56), 1.0, 20)
        with s.cell('PrintedPaper', axis=(0, 0, 1)):
            for i in range(3):
                q = site(-11.5 + (i - 1) * .45, 28.0 + (i % 2) * .3 - .15)
                ybox(s, (q[0], q[1], Z + .563), (.42, .3, .004), 15 * i - 10)
        with s.cell('Brass'):
            s.cylinder((c[0] + .3, c[1] - .3, Z + .56), (c[0] + .3, c[1] - .3, Z + .6), .12, 8)
            s.revolve([(.001, 0), (.04, .0), (.015, .02), (.015, .14), (.001, .14)], (c[0] + .3, c[1] - .3, Z + .6), 'Z', 6)
        with s.cell('PaintedBlueMetal'):
            g0 = (c[0] + .3, c[1] - .3, Z + .99)
            s.revolve([(math.sin(a) * .25 + .001, .25 - math.cos(a) * .25) for a in [i * math.pi / 8 for i in range(9)]], (g0[0], g0[1], g0[2] - .25), 'Z', 14)
        M.collider_cylinder((c[0], c[1], Z), (c[0], c[1], Z + .56), 1.0)
    for a in (40, 160, 280):
        q = A.local(c)
        place(M, 'Stool', q[0] + 1.35 * math.cos(math.radians(a)), q[1] + 1.35 * math.sin(math.radians(a)), Z, a)
    # standing desks along the gallery side
    with M.piece('StandDesks', 'Props', interior=True, cell='Laminate') as s:
        for i in range(3):
            u = -13.0 - i * 2.0
            q = site(u, 33.0)
            ybox(s, (q[0], q[1], Z + .74), (1.4, .7, .04), 0)
            with s.cell('PaintedGreyMetal'):
                for dv in (-.55, .55):
                    ybox(s, site(u + dv, 33.0, Z + .37), (.06, .5, .72), 0)
            M.collider_box(site(u, 33.0, Z + .38), (1.4, .7, .76), yaw=YAW)
    with M.piece('StandScreens', 'Screens', interior=True) as scr:
        for i in range(3):
            u = -13.0 - i * 2.0
            pos = site(u, 33.25, Z + .76)
            M.place('Monitor', pos, YAW - 90)
            monitor_screen(scr, pos, YAW - 90, ['Weather', 'GroundTrack', 'CommsLink'][i])
            M.place('Keyboard', site(u, 32.9, Z + .76), YAW + 90)
    # the back room: two rows of consoles facing the pad, by the stair's arrival
    with M.piece('BackScreens', 'Screens', interior=True) as scr:
        k = 100
        for u in (-11.5, -15.0):
            for i in range(4):
                v = -27.6 - i * 1.6
                pos = site(u, v, Z)
                M.place('Console', pos, YAW)
                console_dressing(M, scr, pos, YAW, k)
                k += 1
    with M.piece('BackRoomSign', 'Signs', interior=True) as s:
        ex, ey = axes(0)
        with s.cell('FlightControl', axis=lay.mul(ex, -1)):
            s.obox(site(-11.5 + .43, -30.0, Z + .66), lay.mul(ex, .01), lay.mul(ey, .7), (0, 0, .17))


def tier_lamps(M):
    """Soft lamps along the tiers: short brass posts with a frosted globe at the ends of each tier and the aisles' tops,
    and low light from them, aimed at the floor, so the room is lit at night without glare on the dome."""
    spots = []
    for R, z in ((T1 - .35, Z + TR), (T2 - .35, Z + 2 * TR), (TB - .4, Z + 2 * TR + SUB)):
        for phi in (-PHI_T + .8, PHI_T - .8):
            spots.append(at(R, phi, z))
    with M.piece('TierLamps', 'Props', interior=True, cell='Brass') as s:
        for p in spots:
            s.cylinder(p, (p[0], p[1], p[2] + .03), .08, 8)
            s.cylinder((p[0], p[1], p[2] + .03), (p[0], p[1], p[2] + .55), .018, 5)
            with s.cell('LampGlow', axis=(0, 0, 1)):
                s.revolve([(.001, 0), (.07, .02), (.09, .1), (.06, .18), (.001, .2)], (p[0], p[1], p[2] + .55), 'Z', 8)
            M.collider_cylinder(p, (p[0], p[1], p[2] + .75), .1)
    for k in (0, 1, 4, 5):
        p = spots[k]
        M.light('spot', (p[0], p[1], p[2] + .63), outer=145, inner=48, range=3.5, intensity=8, color=(1, .87, .71))


def build(M):
    tiers(M)
    rows(M)
    viewing(M)
    banks(M)
    banners(M)
    patches(M)
    gallery(M)
    pendants(M)
    ends(M)
    tier_lamps(M)
