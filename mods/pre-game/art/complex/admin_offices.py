"""Module admin, the offices under the second floor: carpet either side of the corridor to the Astronaut Hall, a cube farm
of 32 cubicles in eight clusters (each desk dressed a little differently: screens, phones, lamps, mugs, photos, jackets on
chairs, a cat toy now and then), a glass meeting room with a whiteboard full of drawings and a smaller one, the
kitchenette, the printer corner with filing; linear pendants on long cables and their lights."""
import math

import kit
from kit import layout as lay
import admin_props as P
from admin_atrium import monitor_screen
from admin_common import A, F0, YAW, RNG, site, place, axes, ybox, local_pt

CLUSTERS = ([(u, v) for u in (-9.6, -14.4, -24.0, -28.8) for v in (9.0, -9.0, 27.0)]
            + [(u, -27.0) for u in (-9.6, -14.4)])                              # 14 clusters of four: 56 desks
NAMES = 4                                                                        # name plates: bands of NamePlates
OFFICE_CELLS = ['CodeEditor', 'CadRover', 'Manifest', 'Checklist', 'TextConsole', 'Spectrum', 'Weather', 'IdleLogo',
                'OrbitMap', 'GroundTrack', 'ScreenDark', 'PowerGrid']


def c_is_north(clip):
    return clip[0][1] < 0


def carpet(M):
    circle = [(41.5 * math.cos(math.tau * i / 72), 41.5 * math.sin(math.tau * i / 72)) for i in range(72)]
    for name, clip, (ua, ub), far in ((f'Carpet{a}{b}{f}', c, us, fv) for a, c in (('N', ((0, -1), -.8)), ('S', ((0, 1), -2.8)))
                                      for b, us in (('Front', (-16.0, -6.0)), ('Mid', (-26.0, -16.0)), ('Back', (-36.0, -26.0)))
                                      for f, fv in (('In', False), ('Out', True))):
        poly = circle
        side = -1 if c_is_north(clip) else 1                 # pieces stay under 40 m: inner and outer halves at |v| 20
        for n, d in (((1, 0), ub), ((-1, 0), -ua), clip, ((0, side), -20.0) if far else ((0, -side), 20.0)):
            poly = lay.clip_halfplane(poly, n, d)
        if len(poly) < 3:
            continue
        site_poly = [A.site(u, v) for u, v in poly]
        if lay.poly_area(site_poly) < 0:
            site_poly = site_poly[::-1]
        with M.piece(name, 'CarpetTile', interior=True) as s:
            s.prism_z(site_poly, F0 - .01, F0 + .012)


def cubicles(M):
    with M.piece('OfficeScreens', 'Screens', interior=True) as scr, M.piece('CubeDecor', 'Props', interior=True, cell='PrintedPaper') as dec, \
            M.piece('CubeArt', 'AdminArt', interior=True) as art:
        k = 0
        for cu, cv in CLUSTERS:
            for dx, dy, yaw in ((-.8, -.8, 0), (-.8, .8, 0), (.8, -.8, 180), (.8, .8, 180)):
                pos = site(cu + dx, cv + dy, F0)
                yw = YAW + yaw
                M.place('Cubicle', pos, yw)

                def lp(x, y, z=P.DESK_Z):
                    return local_pt(pos, yw, (x, y, z))
                mon = lp(.6, -.12 + RNG.uniform(-.06, .06))
                M.place('Monitor', mon, yw + 180 + RNG.uniform(-8, 8))
                monitor_screen(scr, mon, yw + 180, OFFICE_CELLS[(k * 5 + RNG.randrange(3)) % len(OFFICE_CELLS)])
                if RNG.random() < .4:
                    mon2 = lp(.55, .36)
                    M.place('Monitor', mon2, yw + 180 + 25)
                    monitor_screen(scr, mon2, yw + 205, OFFICE_CELLS[(k * 3 + 1) % len(OFFICE_CELLS)])
                M.place('Keyboard', lp(.34, -.12), yw + RNG.uniform(-8, 8))
                M.place('Mouse', lp(.34, .16), yw + RNG.uniform(-30, 30))
                if RNG.random() < .7:
                    M.place('DeskPhone', lp(.55, -.58), yw + 180 + RNG.uniform(-20, 20))
                if RNG.random() < .3:
                    M.place('Lamp', lp(.62, .58), yw + 180 + RNG.uniform(-30, 30))
                M.desk(lp(.42, .35 if RNG.random() < .5 else -.4), yw + 180)
                if RNG.random() < .3:
                    M.place('Binder', lp(-.2, .5), yw + RNG.uniform(-30, 30))
                if RNG.random() < .25:
                    M.place('Plant', lp(.62, .6), RNG.uniform(0, 360), scale=.35, collider=False)
                M.place('Bin', lp(.45, .55, 0), 0)
                chair = lp(-.15 - RNG.uniform(0, .45), -.15 + RNG.uniform(-.2, .2), 0)
                cy = yw + RNG.uniform(-45, 45) + (180 if RNG.random() < .1 else 0)
                M.place('Chair', chair, cy)
                if RNG.random() < .25:
                    M.place('Jacket', chair, cy, collider=False)
                if RNG.random() < .18:
                    M.place('CatToy', lp(-.6, RNG.uniform(-.5, .5), 0), RNG.uniform(0, 360))
                decorate(dec, art, lp, yaw, k)
                if RNG.random() < .3:
                    M.place('Plant', lp(.775, RNG.uniform(-.5, .5), 1.09), RNG.uniform(0, 360), scale=.3, collider=False)
                k += 1


def decorate(dec, art, lp, yaw, k):
    """A cubicle's own things: papers and notes pinned to the back panel, a calendar or a poster on a side panel, a
    photo on the desk, a name plate outside by the opening."""
    for i in range(RNG.randint(1, 4)):
        y, z = RNG.uniform(-.65, .65), RNG.uniform(.62, .98)
        cell = RNG.choice(['PrintedPaper', 'PrintedPaper', 'StickyNotes', 'PhotoFrame', 'Paper'])
        w = .05 if cell == 'StickyNotes' else (.1 if cell == 'PhotoFrame' else .15)
        with dec.cell(cell, axis=axes(yaw + 180)[0]):
            ybox(dec, lp(.743, y, z), (.004, w, w * 1.35), yaw)
    side = 1 if k % 2 else -1
    if RNG.random() < .55:
        cell = 'WallCalendar' if RNG.random() < .7 else 'SafetyPoster'
        with art.cell(cell, axis=axes(yaw - 90 * side)[0]):
            ybox(art, lp(RNG.uniform(-.2, .3), side * .744, .8), (.004, .26, .3), yaw + 90)
    if RNG.random() < .6:
        with dec.cell('PhotoFrame', axis=axes(yaw + 180)[0]):
            ybox(dec, lp(.62, RNG.uniform(-.6, -.35), P.DESK_Z + .07), (.015, .1, .13), yaw + RNG.uniform(-25, 25))
    with art.cell('NamePlates', axis=axes(yaw + 90 * side)[0], sub=(k % NAMES, NAMES)):
        ybox(art, lp(-.5, side * .806, .95), (.004, .28, .07), yaw + 90)


def string_lights(M):
    """Strings of little lights along the top of a few clusters' panels."""
    with M.piece('StringLights', 'Props', interior=True, cell='BlackPlastic') as s:
        for cu, cv in CLUSTERS[1::4]:
            a, b = site(cu, cv - 1.6, F0 + 1.1), site(cu, cv + 1.6, F0 + 1.1)
            pts = [lay.lerp(a, b, i / 10) for i in range(11)]
            pts = [(p[0], p[1], p[2] - .12 * math.sin(math.pi * i / 10)) for i, p in enumerate(pts)]
            s.tube_path(pts, .006, n=3)
            with s.cell('LampGlow', axis=(0, 0, -1)):
                for p in pts[1:-1]:
                    s.cylinder((p[0], p[1], p[2] - .035), (p[0], p[1], p[2] - .005), .014, 4)


def extras(M):
    """Lockers, a library shelf, a phone booth and a nap corner with cat baskets, at the back."""
    for i in range(6):
        place(M, 'Locker', -35.6, 9.4 + i * .42, F0, 0)
    with M.piece('Library', 'Props', interior=True, cell='Oak') as s:
        u, v0, v1 = -35.6, -11.6, -6.2
        ybox(s, site(u, (v0 + v1) / 2, F0 + .85), (.36, v1 - v0, .04), 0)
        for z in (.02, .45, .88, 1.31, 1.7):
            ybox(s, site(u, (v0 + v1) / 2, F0 + z), (.36, v1 - v0, .03), 0)
        for v in (v0, (v0 + v1) / 2, v1):
            ybox(s, site(u, v, F0 + .87), (.36, .03, 1.74), 0)
        with s.cell('BookSpines', axis=axes(0)[0]):
            for z in (.04, .47, .9, 1.33):
                for v in (v0 + .03, (v0 + v1) / 2 + .02):
                    ybox(s, site(u + .02, v + (v1 - v0) / 4 - .02, F0 + z + .16), (.28, (v1 - v0) / 2 - .1, .3), 0)
        M.collider_box(site(u, (v0 + v1) / 2, F0 + .87), (.4, v1 - v0, 1.74), yaw=YAW)
    place(M, 'Chair', -34.0, -9.0, F0, 200)
    place(M, 'Lamp', -34.5, -7.0, F0, 0, scale=1.6, collider=False)
    # the phone booth: felt-lined glass box, a stool and a shelf
    bu, bv = -31.0, 3.6
    with M.piece('BoothGlass', 'Glass', interior=True, smooth=None) as g:
        kit.glass_wall(M, g, site(bu + .55, bv - .55), site(bu + .55, bv + .55), F0, F0 + 1.8, t=.02, pane=1.2)
    with M.piece('Booth', 'Props', interior=True, cell='FabricGreen') as s:
        for dv in (-.55, .55):
            ybox(s, site(bu, bv + dv, F0 + .9), (1.1, .05, 1.8), 0, collider=True, M=M)
        ybox(s, site(bu - .55, bv, F0 + .9), (.05, 1.1, 1.8), 0, collider=True, M=M)
        with s.cell('PaintedWhiteMetal'):
            ybox(s, site(bu, bv, F0 + 1.83), (1.16, 1.16, .06), 0)
        with s.cell('LampGlow', axis=(0, 0, -1)):
            ybox(s, site(bu, bv, F0 + 1.795), (.5, .5, .01), 0)
        with s.cell('Oak'):
            ybox(s, site(bu - .4, bv, F0 + .7), (.25, .8, .03), 0)
    place(M, 'Stool', bu - .05, bv + .1, F0, 30)
    place(M, 'DeskPhone', bu - .42, bv - .15, F0 + .715, 90)
    # nap corner: a rug, cat baskets with cushions, a blanket, a low lamp
    nu, nv = -33.0, 18.0
    with M.piece('NapRug', 'Props', interior=True, cell='CarpetEdge') as s:
        s.cylinder(site(nu, nv, F0), site(nu, nv, F0 + .012), 1.9, 20)
    with M.piece('Baskets', 'Props', interior=True, cell='Plywood') as s:
        for k, (du, dv) in enumerate(((-.9, -.8), (.6, -.9), (-.2, .9), (1.0, .5))):
            c = site(nu + du, nv + dv, F0 + .012)
            s.revolve([(.30, 0), (.36, .02), (.4, .2), (.34, .22), (.3, .06), (.001, .06), (.001, 0)], c, 'Z', 12)
            with s.cell(['FabricMustard', 'FabricRed', 'FabricBlue', 'FabricGreen'][k]):
                s.revolve([(.001, .06), (.29, .06), (.27, .12), (.001, .14)], c, 'Z', 10)
            M.collider_cylinder((c[0], c[1], F0), (c[0], c[1], F0 + .22), .4)
        with s.cell('FabricGrey'):
            ybox(s, site(nu + .3, nv + .1, F0 + .03), (.8, .6, .03), 25)
    place(M, 'Lamp', nu - 1.4, nv + .2, F0, 0, scale=1.3, collider=False)
    place(M, 'CatToy', nu + .1, nv - .2, F0 + .012, 40)
    M.light('point', site(nu - 1.2, nv + .2, F0 + .9), range=6, intensity=150, color=(1, .78, .55))


def lights(M):
    """Linear pendants over each cluster on cables to the oak ceiling; four lights."""
    with M.piece('OfficePendants', 'Props', interior=True, cell='BrushedAluminium') as s:
        for cu, cv in CLUSTERS:
            c = site(cu, cv, F0 + 3.0)
            ybox(s, c, (2.8, .12, .07), 0)
            with s.cell('LampGlow', axis=(0, 0, -1)):
                ybox(s, (c[0], c[1], c[2] - .04), (2.7, .09, .01), 0)
            with s.cell('Chrome'):
                ex, _ = axes(0)
                for d in (-1.1, 1.1):
                    p = lay.add(c, lay.mul(ex, d))
                    s.cylinder((p[0], p[1], c[2] + .035), (p[0], p[1], 13.95), .01, 4)
    for u, v in ((-12.0, 9.0), (-12.0, -9.0), (-26.4, 9.0), (-26.4, -9.0), (-19.2, 27.0), (-12.0, -27.0)):
        M.light('spot', site(u, v, F0 + 2.75), dir=(0, 0, -1), outer=150, inner=90, range=14, intensity=1300, color=(1, .92, .8))


def glass_room(M, name, u0, u1, v0, v1, door_u, wall_side, tables):
    """A glass room: aluminium posts, glass walls 2.3 high with a door gap on the corridor side (v nearest 0), one solid
    wall (wall_side: 'v1' or 'v0') with a whiteboard full of drawings, a ceiling panel with a light, a table and chairs."""
    H = 2.3
    vc = v0 if abs(v0) < abs(v1) else v1                    # the corridor side
    vw = v1 if wall_side == 'v1' else v0
    corners = [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]
    with M.piece(f'{name}Glass', 'Glass', interior=True, smooth=None) as s:
        for (a, b) in zip(corners, corners[1:] + corners[:1]):
            if a[1] == b[1] == vw:
                continue
            if a[1] == b[1] == vc:                           # door gap
                lo, hi = sorted((a[0], b[0]))
                for p, q in (((lo, vc), (door_u - .55, vc)), ((door_u + .55, vc), (hi, vc))):
                    kit.glass_wall(M, s, site(*p), site(*q), F0, F0 + H, t=.02, pane=2.0)
            else:
                kit.glass_wall(M, s, site(*a), site(*b), F0, F0 + H, t=.02, pane=2.0)
    with M.piece(f'{name}Frame', 'Props', interior=True, cell='BrushedAluminium') as s:
        for (a, b) in zip(corners, corners[1:] + corners[:1]):
            n = max(1, int(math.dist(a, b) / 2.0))
            for i in range(n + 1):
                u, v = a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n
                if abs(v - vc) < .01 and abs(u - door_u) < .5:
                    continue
                ybox(s, site(u, v, F0 + H / 2), (.05, .05, H), 0)
        for du in (-.55, .55):
            ybox(s, site(door_u + du, vc, F0 + H / 2), (.06, .06, H), 0)
        ybox(s, site(door_u, vc, F0 + 2.0), (1.16, .06, .06), 0)
        with s.cell('PaintedWhiteMetal'):
            ybox(s, site((u0 + u1) / 2, (v0 + v1) / 2, F0 + H + .04), (abs(u1 - u0) + .06, abs(v1 - v0) + .06, .08), 0)
        with s.cell('LampGlow', axis=(0, 0, -1)):
            ybox(s, site((u0 + u1) / 2, (v0 + v1) / 2, F0 + H - .005), (abs(u1 - u0) * .5, .6, .01), 0)
    sgn = 1 if vw > vc else -1
    with M.piece(f'{name}Wall', 'PaintedWall', interior=True) as s:
        ybox(s, site((u0 + u1) / 2, vw + sgn * .06, F0 + H / 2), (abs(u1 - u0), .12, H), 0, collider=True, M=M)
    with M.piece(f'{name}Board', 'Props', interior=True, cell='BrushedAluminium') as s:
        ex, ey = axes(0)
        nv = lay.mul(ey, -sgn)
        c = site((u0 + u1) / 2 + .3, vw - sgn * .02, F0 + 1.2)
        s.obox(c, lay.mul(ex, 1.05), lay.mul(nv, .015), (0, 0, .55))
        with s.cell('Whiteboard', axis=nv):
            s.obox(lay.add(c, lay.mul(nv, .016)), lay.mul(ex, 1.0), lay.mul(nv, .004), (0, 0, .5))
        for i in range(7):                                    # notes and printouts stuck to it
            q = lay.add(c, lay.add(lay.mul(ex, -.9 + i * .3 + RNG.uniform(-.05, .05)), (0, 0, RNG.uniform(-.4, .4))))
            with s.cell('StickyNotes' if i % 3 else 'PrintedPaper', axis=nv):
                w = .05 if i % 3 else .12
                s.obox(lay.add(q, lay.mul(nv, .022)), lay.mul(ex, w), lay.mul(nv, .002), (0, 0, w * (1 if i % 3 else 1.4)))
        with s.cell('BrushedAluminium'):
            s.obox(lay.add(c, lay.add(lay.mul(nv, .05), (0, 0, -.52))), lay.mul(ex, .9), lay.mul(nv, .04), (0, 0, .01))
    for (tu, tv, tyaw, chairs) in tables:
        place(M, 'Table', tu, tv, F0, tyaw)
        for du, dv, cy in chairs:
            place(M, 'Chair', tu + du, tv + dv, F0, cy + RNG.uniform(-15, 15))
        place(M, 'PaperPad', tu + .2, tv - .2, F0 + .47, RNG.uniform(0, 90))
        place(M, 'Mug', tu - .2, tv + .3, F0 + .47, RNG.uniform(0, 360))


def rooms(M):
    glass_room(M, 'Meeting', -16.0, -8.4, 15.4, 20.8, -9.6, 'v1',
               [(-12.2, 18.1, 90, [(-.9 + .9 * i, sg * .8, -90 * sg) for i in range(3) for sg in (-1, 1)] + [(-1.6, 0, 0), (1.6, 0, 180)])])
    glass_room(M, 'Huddle', -29.0, -22.6, -20.4, -15.8, -23.8, 'v0',
               [(-25.8, -18.1, 0, [(-.85, 0, 0), (.85, 0, 180), (0, -1.0, 90), (0, 1.0, -90)])])
    with M.piece('MeetingScreen', 'Screens', interior=True) as s:
        ex, ey = axes(0)
        with s.cell('OrbitMap', axis=ex):
            s.obox(site(-16.0 + .12, 18.1, F0 + 1.25), lay.mul(ex, .02), lay.mul(ey, .9), (0, 0, .56))
    with M.piece('MeetingScreenBack', 'Props', interior=True, cell='BlackPlastic') as s:
        ex, ey = axes(0)
        s.obox(site(-16.0 + .07, 18.1, F0 + 1.25), lay.mul(ex, .03), lay.mul(ey, .95), (0, 0, .6))
        with s.cell('BrushedAluminium'):
            s.obox(site(-16.0 + .03, 18.1, F0 + .65), lay.mul(ex, .03), lay.mul(ey, .05), (0, 0, .65))


def kitchen(M):
    """Kitchenette along a short wall: cupboards, worktop, sink, fridge, microwave, kettle, mugs; a table with stools."""
    u0, u1, vw = -29.5, -21.8, 20.9
    with M.piece('KitchenWall', 'PaintedWall', interior=True) as s:
        ybox(s, site((u0 + u1) / 2, vw + .06, F0 + 1.1), (u1 - u0, .12, 2.2), 0, collider=True, M=M)
    with M.piece('Kitchen', 'Props', interior=True, cell='Oak') as s:
        ybox(s, site((u0 + u1) / 2 + .4, vw - .32, F0 + .27), (u1 - u0 - .8, .6, .54), 0, collider=True, M=M)
        ybox(s, site((u0 + u1) / 2 + .4, vw - .2, F0 + 1.35), (u1 - u0 - .8, .36, .5), 0)
        with s.cell('Laminate'):
            ybox(s, site((u0 + u1) / 2 + .4, vw - .32, F0 + .565), (u1 - u0 - .76, .64, .04), 0)
        with s.cell('BrushedSteel'):
            ybox(s, site(-24.0, vw - .32, F0 + .57), (.6, .4, .03), 0)                    # sink
            c = site(-24.0, vw - .05)
            s.cylinder((c[0], c[1], F0 + .58), (c[0], c[1], F0 + .78), .015, 5)
            ybox(s, site(-24.0, vw - .17, F0 + .78), (.03, .25, .03), 0)
            ybox(s, site(u0 + .36, vw - .34, F0 + .65), (.66, .62, 1.3), 0, collider=True, M=M)     # fridge
        with s.cell('BlackPlastic'):
            ybox(s, site(-27.4, vw - .35, F0 + .71), (.42, .3, .25), 0)                    # microwave
            c = site(-26.2, vw - .3)
            s.cylinder((c[0], c[1], F0 + .585), (c[0], c[1], F0 + .74), .06, 7, r1=.05)    # kettle
        with s.cell('WhitePlastic'):                                                       # water cooler
            ybox(s, site(-21.2, vw - .3, F0 + .45), (.3, .3, .9), 0, collider=True, M=M)
        with s.cell('SafetyBlue'):
            c = site(-21.2, vw - .3)
            s.cylinder((c[0], c[1], F0 + .9), (c[0], c[1], F0 + 1.25), .12, 8)
    for i, du in enumerate((-.3, -.18, .1, .25, .4)):
        place(M, 'Mug', -25.5 + du, vw - .3 + (i % 2) * .08, F0 + .585, RNG.uniform(0, 360))
    place(M, 'Table', -25.6, 18.0, F0, 0, scale=.7)
    for dv, du in ((-.9, 0), (.9, 0), (0, .8)):
        place(M, 'Stool', -25.6 + du, 18.0 + dv, F0, RNG.uniform(0, 90), scale=.8)
    place(M, 'Mug', -25.5, 18.1, F0 + .33, 30)
    with M.piece('KitchenSign', 'Signs', interior=True) as s:
        ex, ey = axes(0)
        nv = lay.mul(ey, -1)
        with s.cell('Kitchen', axis=nv):
            s.obox(site(-25.6, vw - .01, F0 + 1.85), lay.mul(nv, .01), lay.mul(ex, .7), (0, 0, .175))


def printing(M):
    """Printer corner: a big printer, a shelf of paper and boxes, a row of filing cabinets."""
    with M.piece('Printing', 'Props', interior=True, cell='GreyPlastic') as s:
        ybox(s, site(-10.0, -16.2, F0 + .4), (.8, .62, .8), 90, collider=True, M=M)
        with s.cell('Paper'):
            ybox(s, site(-10.0, -15.75, F0 + .7), (.4, .3, .04), 90)
            ybox(s, site(-10.0, -16.2, F0 + .81), (.36, .4, .02), 90)
        with s.cell('Buttons', axis=(0, 0, 1)):
            ybox(s, site(-10.3, -15.95, F0 + .81), (.12, .2, .02), 90)
        with s.cell('PaintedGreyMetal'):                                                  # shelf
            for z in (.02, .45, .9, 1.35):
                ybox(s, site(-12.6, -17.6, F0 + z), (1.6, .42, .03), 0)
            for du in (-.78, .78):
                for dv in (-.19, .19):
                    ybox(s, site(-12.6 + du, -17.6 + dv, F0 + .7), (.03, .03, 1.4), 0)
            M.collider_box(site(-12.6, -17.6, F0 + .7), (1.6, .42, 1.4), yaw=YAW)
        with s.cell('Cardboard'):
            for du, z in ((-.5, .04), (.1, .04), (.55, .47), (-.4, .92)):
                ybox(s, site(-12.6 + du, -17.6, F0 + z + .15), (.4, .36, .3), RNG.uniform(-6, 6))
        with s.cell('Paper'):
            for du in (-.5, -.25, 0.0):
                ybox(s, site(-12.6 + du, -17.6, F0 + .47 + .06), (.2, .29, .11), 0)
        with s.cell('BookSpines', axis=axes(0)[1]):
            ybox(s, site(-12.3, -17.6, F0 + .92 + .14), (1.0, .3, .26), 0)
    for i in range(5):
        place(M, 'FilingCabinet', -15.2 - i * .45, -19.2, F0, 90)
    place(M, 'Bin', -11.0, -15.5, F0, 0)
    place(M, 'PaperPad', -15.8, -19.2, F0 + .85, 15)


def back(M):
    """Behind the deck, on the way to the Astronaut Hall: benches and a cork board of notices."""
    with M.piece('BackBenches', 'Props', interior=True, cell='Oak') as s:
        for u, v, yaw in ((-38.5, 7.0, 90), (-38.5, -10.0, -90)):
            c = site(u, v, F0 + .29)
            ybox(s, c, (1.8, .45, .06), yaw)
            with s.cell('PaintedGreyMetal'):
                ex, ey = axes(yaw)
                for d in (-.7, .7):
                    q = lay.add(site(u, v, F0 + .13), lay.mul(ex, d))
                    ybox(s, q, (.06, .4, .26), yaw)
            M.collider_box((c[0], c[1], F0 + .17), (1.8, .45, .34), yaw=YAW + yaw)
        with s.cell('Corkboard'):
            ybox(s, site(-37.2, 7.0, F0 + 1.3), (.05, 2.0, 1.1), 0)
        with s.cell('PaintedGreyMetal'):
            for dv in (-.95, .95):
                ybox(s, site(-37.2, 7.0 + dv, F0 + .9), (.05, .05, 1.8), 0)
            M.collider_box(site(-37.2, 7.0, F0 + .9), (.1, 2.0, 1.8), yaw=YAW)
        for i in range(8):
            with s.cell(['PrintedPaper', 'StickyNotes', 'PhotoFrame', 'PrintedPaper'][i % 4], axis=axes(0)[0]):
                ybox(s, site(-37.17, 6.2 + i * .23, F0 + 1.1 + (i % 3) * .25), (.004, .18, .22), RNG.uniform(-8, 8))


def build(M):
    carpet(M)
    cubicles(M)
    lights(M)
    rooms(M)
    kitchen(M)
    printing(M)
    back(M)
    string_lights(M)
    extras(M)
