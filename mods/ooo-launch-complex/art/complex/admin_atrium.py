"""Module admin, the atrium on the ground floor: terrazzo with an inlaid emblem and orbit lines, the grand curved reception
desk in oak and stone (screens, flowers, a bell, visitor badges) before an oak slat wall with the emblem and mission
patches, the waiting lounge, the coffee bar, planting beds full of big leaves as in the Spheres, a probe hanging high in
the crown, a historic capsule on a plinth, direction totems, the countdown board under the deck's edge; their lights."""
import math

import kit
from kit import layout as lay
import admin_props as P
from admin_common import A, F0, RC, INLAY_U, INLAY_RADIUS, YAW, RNG, SCREEN_CELLS, site, place, axes, ybox, local_pt, lit_panel, screen_box

PATCHES = ['PatchWhiskerOne', 'PatchPounce', 'PatchNineLives', 'PatchYarnball', 'PatchTabby', 'PatchCatnip', 'PatchHighJump',
           'PatchMoonbeam']
RCU = RC['u']
RCR = RC['radius']
DESK_A = 65.0                         # half angle of the reception desk's arc
WALL_TOP = F0 + 5.5                   # the oak wall and its white cap carry the reception light


def monitor_screen(scr, pos, yaw_w, cell):
    """A lit picture over a Monitor prop placed at pos with world yaw yaw_w."""
    lit_panel(scr, cell, pos, yaw_w, (.008, 0, P.MON_Z0 + P.MON_H / 2), P.MON_W - .012, (0, 0, P.MON_H / 2 - .006))


def inlay(M):
    """Brass rings, three crossing orbit lines and the PSSPS compass seal, flush in the terrazzo."""
    c = site(INLAY_U, 0.0)
    z0, z1 = F0, F0 + .006
    with M.piece('Inlay', 'Props', interior=True, cell='Brass') as s:
        for r0, r1 in ((INLAY_RADIUS - .15, INLAY_RADIUS), (2.95, 3.05)):
            s.ring(c, r0, r1, z0, z1, n=64)
        for k, tilt in enumerate((0, 60, 120)):
            a = A.a + math.radians(tilt + 15)
            pts = []
            for i in range(48):
                t = math.tau * i / 48
                x, y = 5.0 * math.cos(t), 1.9 * math.sin(t)
                pts.append((c[0] + x * math.cos(a) - y * math.sin(a), c[1] + x * math.sin(a) + y * math.cos(a), z0))
            # The brass passes behind the raised seal, clear of its face.
            s.sweep(pts, [(-.035, 0), (.035, 0), (.035, .008), (-.035, .008)], (0, 0, 1), closed=True)
            p = pts[(k * 17 + 6) % 48]                       # a little planet on each orbit
            s.cylinder((p[0], p[1], z0), (p[0], p[1], z0 + .010), .16, 10)


def reception(M):
    C = site(RCU, 0)

    def arc(r0, r1, z0, z1, a0=-DESK_A, a1=DESK_A, n=40, s=None):
        s.ring(C, r0, r1, z0, z1, A.a + math.radians(a0), A.a + math.radians(a1), n=n)
    with M.piece('ReceptionDesk', 'OakSlats', interior=True) as s:
        arc(RCR - .55, RCR, F0 + .08, F0 + .72, s=s)
        arc(RCR - 1.3, RCR - 1.24, F0, F0 + .44, -DESK_A + 4, DESK_A - 4, s=s)
        for sg in (-1, 1):
            p = A.polar(RCR - .27, math.radians(sg * DESK_A))
            p = lay.add(site(RCU, 0), lay.sub(p, A.site(0, 0)))
            s.cylinder((p[0], p[1], F0 + .08), (p[0], p[1], F0 + .72), .3, 12)
    with M.piece('ReceptionStone', 'Terrazzo', interior=True) as s:
        arc(RCR - .62, RCR + .08, F0 + .72, F0 + .77, s=s)
        arc(RCR - 1.32, RCR - .55, F0 + .44, F0 + .48, -DESK_A + 3, DESK_A - 3, s=s)
    with M.piece('ReceptionTrim', 'Props', interior=True, cell='BlackPlastic') as s:
        arc(RCR - .45, RCR - .1, F0, F0 + .08, s=s)
        with s.cell('LampGlow', axis=(0, 0, 1)):
            arc(RCR - .1, RCR - .08, F0 + .02, F0 + .07, s=s)
        with s.cell('BrushedAluminium'):
            for z in (.3, .52):
                arc(RCR - .01, RCR + .008, F0 + z, F0 + z + .016, s=s)
    for k in range(6):
        b0 = -DESK_A + 2 * DESK_A * k / 6
        b1 = -DESK_A + 2 * DESK_A * (k + 1) / 6
        pts = [lay.add(C, lay.sub(A.polar(r, math.radians(b)), A.site(0, 0))) for b in (b0, b1) for r in (RCR - 1.3, RCR + .08)]
        M.collider_hull([(x, y, z) for x, y in pts for z in (F0, F0 + .77)])

    def on_desk(r, phi, z):
        q = lay.add(C, lay.sub(A.polar(r, math.radians(phi)), A.site(0, 0)))
        return (q[0], q[1], z)
    with M.piece('ReceptionScreens', 'Screens', interior=True) as scr:
        for phi, cell in ((-28, 'Manifest'), (0, 'Checklist'), (28, 'IdleLogo')):
            pos = on_desk(RCR - .95, phi, F0 + .48)
            yaw_w = YAW + phi + 180
            M.place('Monitor', pos, yaw_w)
            monitor_screen(scr, pos, yaw_w, cell)
            M.place('Keyboard', on_desk(RCR - 1.15, phi + 1, F0 + .48), yaw_w + 180 + RNG.uniform(-5, 5))
            M.place('Mouse', on_desk(RCR - 1.12, phi - 3.5, F0 + .48), yaw_w + 180)
            M.place('Chair', on_desk(RCR - 1.95, phi + RNG.uniform(-3, 3), F0), YAW + phi + RNG.uniform(-20, 20))
    M.place('DeskPhone', on_desk(RCR - .95, 13, F0 + .48), YAW + 193)
    M.place('Mug', on_desk(RCR - 1.0, -13, F0 + .48), 40)
    M.place('PaperPad', on_desk(RCR - .3, 22, F0 + .77), YAW + 170)
    M.place('Pen', on_desk(RCR - .3, 24, F0 + .776), YAW + 120)
    M.place('Binder', on_desk(RCR - 1.0, -40, F0 + .48), YAW + 150)
    with M.piece('ReceptionThings', 'Props', interior=True, cell='Brass') as s:
        b = on_desk(RCR - .3, -8, F0 + .77)                                  # a bell
        s.revolve([(.001, 0), (.06, 0), (.055, .025), (.03, .05), (.001, .058)], b, 'Z', 8)
        s.cylinder((b[0], b[1], b[2] + .058), (b[0], b[1], b[2] + .075), .008, 5)
        t = on_desk(RCR - .3, 8, F0 + .77)                                   # visitor badges in a tray
        yaw = 8 + 90
        with s.cell('BlackPlastic'):
            ybox(s, (t[0], t[1], t[2] + .01), (.2, .32, .02), yaw)
        ex, ey = axes(yaw)
        for i in range(6):
            q = lay.add(t, lay.add(lay.mul(ex, (i // 3 - .5) * .09), lay.mul(ey, (i % 3 - 1) * .09)))
            with s.cell('EmblemPatch', axis=(0, 0, 1)):
                ybox(s, (q[0], q[1], q[2] + .022), (.07, .08, .004), yaw + RNG.uniform(-8, 8))
        v = on_desk(RCR - .32, 38, F0 + .77)                                 # a vase
        with s.cell('Ceramic'):
            s.cylinder(v, (v[0], v[1], v[2] + .22), .07, 8, r1=.05)
    with M.piece('ReceptionFlowers', 'Foliage', interior=True) as s:
        for k in range(3):
            a = math.radians(60 * k + 10)
            with s.cell('Flowers', axis=(math.cos(a + math.pi / 2), math.sin(a + math.pi / 2), 0)):
                s.obox((v[0], v[1], v[2] + .32), (math.cos(a) * .17, math.sin(a) * .17, 0),
                       (-math.sin(a) * .004, math.cos(a) * .004, 0), (0, 0, .14))


def emblem_wall(M):
    u0, u1, V, H = RCU - RCR - .3, RCU - RCR + .1, 6.5, WALL_TOP - F0
    with M.piece('EmblemWall', 'OakSlats', interior=True) as s:
        ybox(s, site((u0 + u1) / 2, 0, F0 + H / 2), (u1 - u0, 2 * V, H), 0, collider=True, M=M)
        n = int(2 * V / .16)
        for i in range(n + 1):
            v = -V + i * 2 * V / n
            ybox(s, site(u1 + .03, v, F0 + H / 2), (.06, .05, H - .1), 0)
    with M.piece('EmblemWallCap', 'WhiteSteel', interior=True) as s:
        ybox(s, site((u0 + u1) / 2 + .03, 0, F0 + H + .06), (u1 - u0 + .14, 2 * V + .1, .12), 0)
        ybox(s, site((u0 + u1) / 2 + .03, 0, F0 + .05), (u1 - u0 + .14, 2 * V + .1, .1), 0)
    with M.piece('EmblemSigns', 'Signs', interior=True) as s:
        # Reuse the reception Signs mesh and its 1024 px atlas cell. The entire 2.949 m radius
        # face sits above the brass (10 mm maximum), upright on approach from the entrance.
        with s.cell('Emblem', axis=(0, 0, 1), up=axes(180)[0]):
            c = site(INLAY_U, 0)
            outline = [(c[0] + 2.949 * math.cos(a), c[1] + 2.949 * math.sin(a))
                       for a in (math.tau * i / 96 for i in range(96))]
            s.prism_z(outline, F0 + .012, F0 + .016)
        ex, ey = axes(0)
        c = site(u1 + .16, 0, F0 + 3.7)
        with s.cell('Emblem', axis=ex):
            s.cylinder(c, lay.add(c, lay.mul(ex, .08)), 1.25, 32)
        with s.cell('Wordmark', axis=ex):
            s.obox(site(u1 + .12, 0, F0 + 1.85), lay.mul(ex, .03), lay.mul(ey, 2.2), (0, 0, .55))
        with s.cell('Reception', axis=ex):
            s.obox(site(u1 + .1, -4.6, F0 + .95), lay.mul(ex, .02), lay.mul(ey, .8), (0, 0, .2))
    with M.piece('WallPatches', 'Props', interior=True, cell='Brass') as s, M.piece('WallPatchArt', 'AdminArt', interior=True) as art:
        ex, _ = axes(0)
        k = 0
        for sg in (-1, 1):
            for dv, z in ((3.0, 4.6), (4.4, 3.9), (5.6, 4.7), (3.4, 2.9), (4.9, 2.6), (5.8, 3.5)):
                c = site(u1 + .06, sg * dv, F0 + z)
                r = .32 + .06 * (k % 3)
                s.cylinder(c, lay.add(c, lay.mul(ex, .03)), r + .04, 16)
                with art.cell(PATCHES[k % len(PATCHES)], axis=ex):
                    art.cylinder(lay.add(c, lay.mul(ex, .03)), lay.add(c, lay.mul(ex, .045)), r, 16)
                k += 1


def lounge(M):
    """Waiting lounge on a rug, and a second smaller group, magazines, a floor lamp, plants."""
    with M.piece('Rugs', 'Props', interior=True, cell='CarpetEdge') as s:
        ybox(s, site(12.0, 20.0, F0 + .006), (4.6, 5.2, .012), 0)
        ybox(s, site(5.0, 13.0, F0 + .006), (3.4, 3.4, .012), 30)
    for u, v, yaw in ((12.0, 17.6, 90), (12.0, 22.4, -90), (14.4, 20.0, 180)):
        place(M, 'Sofa', u, v, F0, yaw)
    place(M, 'Table', 11.8, 20.0, F0, 90, scale=.62)
    for k, (du, dv, a) in enumerate(((-.2, -.3, 20), (.15, .25, -35), (.05, .4, 80))):
        place(M, 'PaperPad', 11.8 + du, 20.0 + dv, F0 + .47 * .62 + k * .007, a, scale=1.4)
    place(M, 'Mug', 11.6, 19.6, F0 + .47 * .62, 210)
    for u, v, yaw in ((5.0, 11.7, 120), (5.0, 14.3, -60)):
        place(M, 'Sofa', u, v, F0, yaw, scale=.8)
    place(M, 'Table', 5.6, 13.0, F0, 30, scale=.5)
    place(M, 'PaperPad', 5.6, 13.0, F0 + .235, 70, scale=1.4)
    for u, v in ((15.8, 23.2), (8.6, 16.8), (2.8, 10.8)):
        place(M, 'Plant', u, v, F0, RNG.uniform(0, 360), scale=1.6)
    with M.piece('FloorLamp', 'Props', interior=True, cell='BrushedSteel') as s:
        c = site(15.6, 16.6)
        s.cylinder((c[0], c[1], F0), (c[0], c[1], F0 + .03), .2, 8)
        s.cylinder((c[0], c[1], F0 + .03), (c[0], c[1], F0 + 1.35), .02, 5)
        with s.cell('LampGlow', axis=(1, 0, 0)):
            s.cylinder((c[0], c[1], F0 + 1.2), (c[0], c[1], F0 + 1.55), .22, 10, r1=.18)
        M.collider_cylinder((c[0], c[1], F0), (c[0], c[1], F0 + 1.5), .22)
        M.light('spot', (c[0], c[1], F0 + 1.2), range=4.5, outer=145, inner=52, intensity=25, color=(1, .88, .73))


def coffee(M):
    """Coffee bar: oak counter with a stone top, the machine on the back counter, mugs, a pastry case, stools, pendants."""
    with M.piece('CoffeeBar', 'OakSlats', interior=True) as s:
        ybox(s, site(3.0, 24.5, F0 + .32), (.6, 5.0, .64), 0, collider=True, M=M)
        ybox(s, site(.4, 24.5, F0 + .3), (.55, 5.0, .6), 0, collider=True, M=M)
    with M.piece('CoffeeTops', 'Terrazzo', interior=True) as s:
        ybox(s, site(3.05, 24.5, F0 + .665), (.76, 5.1, .05), 0)
        ybox(s, site(.4, 24.5, F0 + .625), (.6, 5.1, .05), 0)
    with M.piece('CoffeeThings', 'Props', interior=True, cell='BrushedSteel') as s:
        ybox(s, site(.42, 23.2, F0 + .86), (.42, .7, .42), 0)                       # the machine
        with s.cell('BlackPlastic'):
            ybox(s, site(.66, 23.2, F0 + .74), (.1, .5, .1), 0)
            ybox(s, site(.4, 24.4, F0 + .78), (.35, .3, .26), 0)                    # grinder
            ybox(s, site(.4, 26.2, F0 + .72), (.4, .5, .14), 0)                     # till
        with s.cell('Chrome'):
            for dv in (-.18, .18):
                c = site(.68, 23.2 + dv)
                s.cylinder((c[0], c[1], F0 + .76), (c[0], c[1], F0 + .8), .03, 6)
        with s.cell('Cardboard'):
            ybox(s, site(.35, 25.4, F0 + .73), (.3, .4, .16), 0)
        with s.cell('Plywood'):
            ybox(s, site(3.1, 26.0, F0 + .7), (.5, 1.2, .02), 0)
        pend = []
        for dv in (-1.6, 0, 1.6):
            c = site(2.4, 24.5 + dv)
            with s.cell('Brass'):
                s.cylinder((c[0], c[1], F0 + 2.2), (c[0], c[1], F0 + 2.45), .22, 8, r1=.08)
            with s.cell('LampGlow', axis=(0, 0, -1)):
                s.cylinder((c[0], c[1], F0 + 2.19), (c[0], c[1], F0 + 2.2), .2, 8)
            with s.cell('BlackPlastic'):
                s.cylinder((c[0], c[1], F0 + 2.45), (c[0], c[1], 13.5), .012, 4)
            pend.append(c)
            M.light('spot', (c[0], c[1], F0 + 2.18), range=5.5, outer=142, inner=55, intensity=35, color=(1, .86, .7))
    with M.piece('PastryCase', 'Glass', interior=True, smooth=None) as s:
        ybox(s, site(3.05, 25.9, F0 + .82), (.5, 1.0, .26), 0)
    for dv in (-1.8, -.9, .2, 1.1):
        place(M, 'Stool', 3.9, 24.5 + dv, F0, RNG.uniform(0, 90))
    for dv in (-.3, -.15, .0, .4):
        place(M, 'Mug', .6, 24.0 + dv, F0 + .65, RNG.uniform(0, 360))
    place(M, 'Mug', 3.15, 23.1, F0 + .69, 70)
    place(M, 'Mug', 3.2, 24.9, F0 + .69, 200)
    with M.piece('CoffeeSign', 'Signs', interior=True) as s:
        ex, ey = axes(0)
        with s.cell('CoffeeCorner', axis=ex):
            s.obox(site(.15, 24.5, F0 + 1.6), lay.mul(ex, .02), lay.mul(ey, 1.0), (0, 0, .25))
        with s.cell('BlankPlate'):
            for dv in (-.9, .9):
                c = site(.15, 24.5 + dv)
                s.obox((c[0], c[1], F0 + 1.3), lay.mul(ex, .015), lay.mul(ey, .015), (0, 0, .7))


BEDS = [(36.0, 22.0, 3.4), (36.0, -22.0, 3.4), (20.0, -34.0, 3.0), (-40.0, 16.0, 3.0), (-40.0, -18.0, 3.0)]
LEAVES = ['Monstera', 'BroadLeaves', 'Fern', 'Bromeliad']


def beds(M):
    """Planting beds: a concrete curb, soil, shrubs and plants, big leaves on stems and a palm, an uplight."""
    with M.piece('Beds', 'CastConcrete', interior=True) as s:
        for u, v, r in BEDS:
            c = site(u, v)
            s.ring(c, r - .22, r, F0, F0 + .48, n=28)
            M.collider_cylinder((c[0], c[1], F0), (c[0], c[1], F0 + .48), r)
    with M.piece('BedSoil', 'Props', interior=True, cell='Soil') as s:
        for u, v, r in BEDS:
            c = site(u, v)
            s.cylinder((c[0], c[1], F0), (c[0], c[1], F0 + .4), r - .21, 20)
    with M.piece('BedLeaves', 'Foliage', interior=True) as s, M.piece('BedStems', 'Props', interior=True, cell='PaintedGreenMetal') as st:
        for bi, (u, v, r) in enumerate(BEDS):
            c = site(u, v)
            top = F0 + .4
            # a palm in the middle
            with st.cell('DarkWood'):
                st.cylinder((c[0], c[1], top), (c[0] + .15, c[1], top + 3.2), .16, 6, r1=.11)
            crown = (c[0] + .15, c[1], top + 3.2)
            for k in range(8):
                a = math.tau * k / 8 + bi
                d = (math.cos(a), math.sin(a), 0)
                tip = lay.add(crown, (d[0] * 1.6, d[1] * 1.6, -.5 - .2 * (k % 2)))
                mid = lay.lerp(crown, tip, .5)
                with s.cell('PalmFrond', axis=(0, 0, 1)):
                    s.obox((mid[0], mid[1], mid[2] + .1), lay.mul(lay.norm(lay.sub(tip, crown)), .85), (-d[1] * .3, d[0] * .3, .0), (0, 0, .006))
            # big leaves on stems round it
            for k in range(9):
                a = math.tau * (k + .5) / 9 + bi * .7
                rr = (r - .7) * (.55 + .45 * ((k * 7) % 3) / 2)
                base = (c[0] + rr * math.cos(a), c[1] + rr * math.sin(a), top)
                h = .7 + .5 * ((k * 5) % 4) / 3
                for j in range(3):
                    b = a + (j - 1) * 1.1
                    out = (math.cos(b), math.sin(b), 0)
                    tip = (base[0] + out[0] * .45, base[1] + out[1] * .45, top + h + .15 * j)
                    st.cylinder(base, tip, .012, 3)
                    cell = LEAVES[(k + j + bi) % len(LEAVES)]
                    ax = lay.norm((out[0] * .5, out[1] * .5, 1))
                    with s.cell(cell, axis=ax):
                        c2 = lay.add(tip, (out[0] * .3, out[1] * .3, .08))
                        s.obox(c2, (out[0] * .38, out[1] * .38, .12), (-out[1] * .28, out[0] * .28, 0), lay.mul(ax, .004))
    for bi, (u, v, r) in enumerate(BEDS):
        for k in range(3):
            a = math.tau * k / 3 + bi
            place(M, 'Shrub', u + (r - 1.0) * math.cos(a), v + (r - 1.0) * math.sin(a), F0 + .4, RNG.uniform(0, 360), scale=.8 + .1 * k, collider=False)
        for k in range(4):
            a = math.tau * (k + .5) / 4 + bi
            place(M, 'Plant', u + (r - .5) * math.cos(a), v + (r - .5) * math.sin(a), F0 + .4, RNG.uniform(0, 360), scale=1.3, collider=False)
    with M.piece('BedLights', 'Props', interior=True, cell='BlackPlastic') as s:
        for u, v, r in BEDS[:3]:
            c = site(u - (r - .6), v)
            ybox(s, (c[0], c[1], F0 + .5), (.18, .18, .2), 0)
            M.light('spot', (c[0], c[1], F0 + .65), dir=(0, 0, 1), range=7, outer=75, inner=25, intensity=30, color=(1, .9, .77))


def satellite(M):
    """A probe hung high in the crown on four cables: gold foil bus, dish, two solar wings."""
    c = site(18.0, 9.0, 33.0)
    yaw = 35
    ex, ey = axes(yaw)
    with M.piece('Satellite', 'Props', interior=True, cell='PaintedWhiteMetal') as s:
        with s.cell('Visor'):
            ybox(s, c, (1.5, 1.5, 1.8), yaw)
        ybox(s, (c[0], c[1], c[2] + .93), (1.6, 1.6, .06), yaw)
        ybox(s, (c[0], c[1], c[2] - .93), (1.6, 1.6, .06), yaw)
        s.revolve([(.06, 0), (1.1, .35), (1.1, .4), (.06, .1)], (c[0], c[1], c[2] + .96), 'Z', 16)
        s.cylinder((c[0], c[1], c[2] + .96), (c[0], c[1], c[2] + 1.6), .04, 5)
        s.cylinder((c[0], c[1], c[2] + 1.6), (c[0], c[1], c[2] + 1.7), .12, 6)
        for sg in (-1, 1):
            with s.cell('Chrome'):
                a = lay.add(c, lay.mul(ey, sg * .75))
                b = lay.add(c, lay.mul(ey, sg * 1.6))
                s.cylinder(a, b, .05, 5)
            for k in range(3):
                pc = lay.add(c, lay.mul(ey, sg * (2.4 + k * 1.45)))
                with s.cell('PaintedBlueMetal'):
                    s.obox(pc, lay.mul(ey, .7), lay.mul(ex, .7), (0, 0, .025))
                with s.cell('Chrome'):
                    s.obox(lay.add(pc, (0, 0, -.035)), lay.mul(ey, .72), lay.mul(ex, .72), (0, 0, .01))
        with s.cell('BlackPlastic'):
            for sx in (-1, 1):
                for sy in (-1, 1):
                    q = lay.add(lay.add(c, lay.mul(ex, sx * .55)), lay.add(lay.mul(ey, sy * .55), (0, 0, -.96)))
                    s.cylinder(q, (q[0], q[1], q[2] - .18), .05, 5, r1=.09)
        with s.cell('Chrome'):
            for sx in (-1, 1):
                for sy in (-1, 1):
                    q = lay.add(lay.add(c, lay.mul(ex, sx * .78)), lay.add(lay.mul(ey, sy * .78), (0, 0, .96)))
                    top = lay.add(c, (sx * .3, sy * .3, 58.0 - c[2]))
                    s.cylinder(q, top, .015, 4)


def capsule(M):
    """A historic capsule on a plinth near the entrance, with a plaque."""
    c = site(31.0, -14.0)
    zp = F0 + .5
    with M.piece('CapsulePlinth', 'Props', interior=True, cell='PropConcrete') as s:
        s.cylinder((c[0], c[1], F0), (c[0], c[1], zp), 1.6, 8, phase=math.pi / 8)
        M.collider_cylinder((c[0], c[1], F0), (c[0], c[1], zp + 2.3), 1.6)
        p = site(33.0, -14.0)
        with s.cell('DarkWood'):
            s.cylinder((p[0], p[1], F0), (p[0], p[1], F0 + .75), .04, 5)
    with M.piece('PlaqueSign', 'Signs', interior=True) as s:
        ex, ey = axes(0)
        with s.cell('BlankPlate', axis=lay.norm((ex[0], ex[1], .8))):
            s.hull([lay.add((p[0], p[1], F0 + .75), lay.add(lay.mul(ey, y), (ex[0] * x, ex[1] * x, z))) for y in (-.25, .25) for x, z in ((-.1, .08), (.1, -.06), (-.11, .065), (.09, -.075))])
    with M.piece('Capsule', 'Props', interior=True, cell='PaintedGreyMetal') as s:
        s.revolve([(.001, .12), (.98, .12), (.5, 1.65), (.44, 1.9), (.3, 2.1), (.001, 2.12)], (c[0], c[1], zp), 'Z', 20)
        with s.cell('Brass'):
            s.revolve([(.001, 0), (1.04, .04), (1.02, .14), (.001, .16)], (c[0], c[1], zp), 'Z', 20)
        ex, ey = axes(-20)
        with s.cell('PaintedWhiteMetal'):
            q = lay.add((c[0], c[1], zp + .85), lay.mul(ex, .73))
            n = lay.norm((ex[0], ex[1], .33))
            s.obox(q, lay.mul(n, .03), lay.mul(ey, .3), lay.mul(lay.norm(lay.cross(n, ey)), .42))
        with s.cell('Visor', axis=(ey[0], ey[1], 0)):
            q = lay.add((c[0], c[1], zp + 1.25), lay.mul(ey, .55))
            n = lay.norm((ey[0], ey[1], .33))
            s.obox(q, lay.mul(n, .03), lay.mul(ex, .14), lay.mul(lay.norm(lay.cross(n, ex)), .14))


def totems(M):
    """Direction totems: blue steel slabs carrying sign plates on both faces."""
    T = [((36.0, -5.6), 0, ['ToMissionControlL', 'Reception', 'ToVabR', 'ToScienceL', 'AstronautHall']),
         ((15.5, -30.5), 40, ['MissionControl', 'ViewingGallery', 'FlightControl', 'CoffeeCorner']),
         ((-2.8, 3.0), 0, ['Offices', 'MeetingRoom', 'AstronautHall', 'ToVabL'])]
    with M.piece('Totems', 'Props', interior=True, cell='PaintedBlueMetal') as s, M.piece('TotemSigns', 'Signs', interior=True) as sg:
        for (u, v), yaw, plates in T:
            c = site(u, v)
            ybox(s, (c[0], c[1], F0 + 1.1), (.16, .68, 2.2), yaw, collider=True, M=M)
            ex, ey = axes(yaw)
            for side in (1, -1):
                n = lay.mul(ex, side)
                with sg.cell('Emblem', axis=n):
                    q = lay.add((c[0], c[1], F0 + 1.95), lay.mul(n, .085))
                    sg.cylinder(q, lay.add(q, lay.mul(n, .01)), .2, 12)
                for k, plate in enumerate(plates):
                    q = lay.add((c[0], c[1], F0 + 1.6 - k * .2), lay.mul(n, .085))
                    with sg.cell(plate, axis=n):
                        sg.obox(q, lay.mul(n, .006), lay.mul(ey, .3), (0, 0, .075))


def countdown(M):
    """Under the deck's front edge, facing the entrance: the countdown board, tickers either side, the room's name."""
    with M.piece('Countdown', 'Screens', interior=True) as scr, M.piece('CountdownFrame', 'Props', interior=True, cell='BlackPlastic') as fr:
        u = -3.85
        screen_box(scr, 'Countdown', site(u + .07, 0, 12.25), 3.6, 2.25, 0, t=.02)
        ybox(fr, site(u, 0, 12.25), (.12, 3.8, 2.45), 0)
        for sg in (-1, 1):
            screen_box(scr, 'TickerWelcome' if sg > 0 else 'TickerGo', site(u + .07, sg * 4.4, 12.6), 3.2, .8, 0, t=.02)
            ybox(fr, site(u, sg * 4.4, 12.6), (.1, 3.3, .9), 0)
        with fr.cell('Chrome'):
            for dv in (-1.5, 1.5, -5.6, -3.2, 3.2, 5.6):
                ybox(fr, site(u, dv, 13.4 + .0), (.03, .03, 1.0 if abs(dv) < 2 else .9), 0)
    with M.piece('MissionSign', 'Signs', interior=True) as s:
        ex, ey = axes(0)
        with s.cell('MissionControl', axis=ex):
            s.obox(site(-3.83, 0, 13.85), lay.mul(ex, .02), lay.mul(ey, 1.6), (0, 0, .4))


def lights(M):
    """A ring over the reception desk, supported below Mission Control's view of the pad."""
    c = site(RCU - .5, 0)
    z, radius = 7.5, 2.6
    with M.piece('RingPendant', 'Props', interior=True, cell='BrushedAluminium') as s:
        pts = [(c[0] + radius * math.cos(math.tau * i / 32), c[1] + radius * math.sin(math.tau * i / 32), z) for i in range(32)]
        s.tube_path(pts, .07, n=6, closed=True)
        with s.cell('LampGlow', axis=(0, 0, -1)):
            s.tube_path([(p[0], p[1], p[2] - .06) for p in pts], .03, n=4, closed=True)
        # Tapered arms off the white wall cap replace the three wires through the launch view.
        offset = radius / math.sqrt(2)
        for side in (-1, 1):
            foot = site(RCU - RCR - .15, side * 3.8, WALL_TOP + .03)
            s.cylinder(foot, site(RCU - .5 - offset, side * offset, z), .12, 5, r1=.055)
    for p in pts[::8]:
        M.light('spot', (p[0], p[1], z - .1), range=15, outer=145, inner=65, intensity=150, color=(1, .91, .79))


def visitors(M):
    """Seats round the capsule, a second lounge by the stair's island, the information kiosk by the entrance, and a
    small exhibition: rocket models in glass cases and the story of the center on four panels."""
    c = site(31.0, -14.0)
    with M.piece('CapsuleSeatBase', 'CastConcrete', interior=True) as s, M.piece('CapsuleSeats', 'OakSlats', interior=True) as o:
        kit.materials.ensure_layers(o.bm)
        for k in range(4):
            a0 = A.a + math.radians(k * 90 + 20)
            a1 = a0 + math.radians(60)
            s.ring(c, 2.6, 3.05, F0, F0 + .25, a0, a1, n=12)
            cuts = o.ring(c, 2.57, 3.08, F0 + .25, F0 + .3, a0, a1, n=12)
            kit.oak_boards(o, cuts, board=5 * k)
            for j in range(4):
                b0 = a0 + (a1 - a0) * j / 4
                b1 = a0 + (a1 - a0) * (j + 1) / 4
                M.collider_hull([(c[0] + r * math.cos(b), c[1] + r * math.sin(b), z) for b in (b0, b1) for r in (2.6, 3.05) for z in (F0, F0 + .3)])
    # the second lounge
    with M.piece('Rugs2', 'Props', interior=True, cell='CarpetEdge') as s:
        ybox(s, site(8.5, -15.5, F0 + .006), (3.4, 4.4, .012), 0)
    place(M, 'Sofa', 8.5, -17.5, F0, 90, scale=.85)
    place(M, 'Sofa', 8.5, -13.5, F0, -90, scale=.85)
    place(M, 'Table', 8.5, -15.5, F0, 90, scale=.5)
    place(M, 'PaperPad', 8.4, -15.4, F0 + .235, 40, scale=1.4)
    place(M, 'Mug', 8.7, -15.7, F0 + .235, 120)
    # the information kiosk
    k = site(36.0, 6.2)
    yaw = 180
    ex, ey = axes(yaw)
    with M.piece('Kiosk', 'Props', interior=True, cell='WhitePlastic') as s:
        s.hull([lay.add((k[0], k[1], F0), lay.add(lay.mul(ex, x), lay.mul(ey, y))) for x in (-.25, .25) for y in (-.3, .3)]
               + [lay.add((k[0], k[1], F0 + .75), lay.add(lay.mul(ex, x), lay.mul(ey, y))) for x in (-.2, .1) for y in (-.28, .28)]
               + [lay.add((k[0], k[1], F0 + .95), lay.add(lay.mul(ex, x), lay.mul(ey, y))) for x in (-.05, .1) for y in (-.28, .28)])
        with s.cell('PaintedBlueMetal'):
            ybox(s, (k[0], k[1], F0 + .03), (.62, .72, .06), yaw)
        M.collider_box((k[0], k[1], F0 + .5), (.5, .6, 1.0), yaw=YAW + yaw)
    with M.piece('KioskScreen', 'AdminArt', interior=True) as s:
        n = lay.norm((ex[0] * .7, ex[1] * .7, .7))
        up = lay.norm(lay.cross(ey, n))
        mid = lay.add((k[0], k[1], F0 + .85), lay.mul(ex, -.08))
        with s.cell('KioskScreen', axis=n):
            s.obox(lay.add(mid, lay.mul(n, .01)), lay.mul(n, .005), lay.mul(ey, .26), lay.mul(up, .13))
    # the exhibition: three cases with rocket models, four story panels behind them
    cases = [(17.6, 10.6, 'SafetyRed', 1.0), (20.2, 10.0, 'SafetyOrange', 1.25), (22.6, 10.9, 'SafetyBlue', .8)]
    with M.piece('CaseGlass', 'Glass', interior=True, smooth=None) as g, M.piece('CaseBases', 'Props', interior=True, cell='DarkWood') as s:
        for u, v, fin, h in cases:
            c = site(u, v)
            ybox(s, (c[0], c[1], F0 + .3), (.7, .7, .6), 0, collider=True, M=M)
            ybox(g, (c[0], c[1], F0 + .6 + .45 * h + .05), (.62, .62, .9 * h + .1), 0)
            with s.cell('PaintedWhiteMetal'):
                b = (c[0], c[1], F0 + .62)
                s.revolve([(.001, 0), (.06, 0), (.06, .62 * h), (.045, .72 * h), (.001, .82 * h)], b, 'Z', 8)
            with s.cell(fin):
                for kf in range(3):
                    a = kf * math.tau / 3
                    d = (math.cos(a), math.sin(a), 0)
                    s.hull([(b[0] + d[0] * r, b[1] + d[1] * r, b[2] + z) for r in (.05, .14) for z in (0, .14 * h)]
                           + [(b[0] + d[0] * .05 + dx, b[1] + d[1] * .05 + dy, b[2] + .26 * h) for dx, dy in ((-d[1] * .005, d[0] * .005), (d[1] * .005, -d[0] * .005))])
                s.cylinder((b[0], b[1], b[2] + .45 * h), (b[0], b[1], b[2] + .5 * h), .062, 8)
    with M.piece('StoryStands', 'Props', interior=True, cell='BrushedAluminium') as s, M.piece('StoryPanels', 'AdminArt', interior=True) as art:
        for i, (u, v) in enumerate(((16.6, 14.6), (19.1, 14.9), (21.6, 14.9), (24.1, 14.6))):
            yaw = -90 + (i - 1.5) * 6
            ex, ey = axes(yaw)
            c = site(u, v)
            for dy in (-.52, .52):
                q = lay.add(c, lay.mul(ey, dy))
                s.cylinder((q[0], q[1], F0), (q[0], q[1], F0 + 1.45), .02, 5)
            ybox(s, (c[0], c[1], F0 + .03), (.3, 1.1, .06), yaw)
            ybox(s, (c[0], c[1], F0 + .9), (.03, 1.04, 1.04), yaw)
            with art.cell(f'StoryPanel{i + 1}', axis=ex):
                art.obox(lay.add((c[0], c[1], F0 + .9), lay.mul(ex, .02)), lay.mul(ex, .003), lay.mul(ey, .5), (0, 0, .5))
            M.collider_box((c[0], c[1], F0 + .7), (.3, 1.1, 1.4), yaw=YAW + yaw)


def build(M):
    inlay(M)
    reception(M)
    emblem_wall(M)
    lounge(M)
    coffee(M)
    satellite(M)
    capsule(M)
    totems(M)
    countdown(M)
    lights(M)
    visitors(M)
