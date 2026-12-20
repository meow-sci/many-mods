"""The VAB's face: the deep white portal round the 30 x 124 m opening (stepped, ribbed, on footings), the door leaves
stacked in its head, amber warning lights up both jambs, the PSSPS emblem and Simon's Shed on the egg,
big enough to read from the pad."""
import math

import layout as lay
from layout import add, sub, mul, cross, norm, lerp
import domes
import shed_sign

B = lay.BUBBLES['vab']
H, W = lay.VAB_DOOR['height'], lay.VAB_DOOR['width'] / 2
AX = (*B.frame.vec(1, 0), 0.0)                  # along the axis, toward the pad
D0, D1 = -3.5, 2.4                               # portal depth along the axis (inside, outside the surface)


def frame_at(path, i, out):
    """(tangent, side away from the opening, axis) at arch point i."""
    a, b = path[max(i - 1, 0)], path[min(i + 1, len(path) - 1)]
    tan = norm(sub(b, a))
    side = mul(norm(cross(tan, AX)), out)
    return tan, side, AX


def portal(M):
    """Stepped portal: a 2.6 m band 5.9 m deep with a raised inner frame toward the pad; fins every few metres on its
    back; a footing under each foot; box colliders along it."""
    path = domes.arch_path(120)
    t = norm(sub(path[10], path[8]))
    side = norm(cross(t, AX))
    out = 1 if lay.door_outside('vab', add(path[9], mul(side, 1.0))) > 0 else -1
    w = 2.6
    prof = [(out * .02, D0), (out * w, D0), (out * w, D1 - 1.0), (out * (w - .9), D1 - 1.0), (out * (w - .9), D1),
            (out * .02, D1)]
    with M.piece('VabPortal', 'WhiteSteel', zone='vab', smooth=30) as s:
        s.sweep(path, prof, AX, cap=True)
        for i in range(4, len(path) - 4, 6):                   # fins on the portal's back, every ~6 m round the arch
            tan, sd, ax = frame_at(path, i, out)
            c = add(path[i], add(mul(sd, w + .5), mul(ax, (D0 + D1 - 1.0) / 2 - .3)))
            s.obox(c, mul(tan, .2), mul(sd, .55), mul(ax, (D1 - 1.0 - D0) / 2 - .2))
    with M.piece('VabPortalFooting', 'CastConcrete', zone='vab') as s:
        for p in (path[0], path[-1]):
            c = add(p, mul(norm(sub(p, B.frame.site(0, 0, p[2]))), 0))
            u, v = B.frame.local(p)
            sv = 1 if v > 0 else -1
            fc = B.frame.site(u + (D0 + D1) / 2, v + sv * (w / 2 + .3), -.15 + .5)
            s.obox(fc, mul(AX, (D1 - D0) / 2 + .6), (*B.frame.vec(0, w / 2 + 1.0), 0), (0, 0, .5 + .15))
    for i, (a, b) in enumerate(zip(path, path[1:])):
        tan = norm(sub(b, a))
        sd = mul(norm(cross(tan, AX)), out)
        up = norm(cross(sd, tan))
        c = add(lerp(a, b, .5), add(mul(sd, w / 2), mul(AX, (D0 + D1) / 2)))
        M.collider_box(c, (math.dist(a, b) + .3, w, D1 - D0), rot=(tan, sd, up), building='vab')
    return path, out


def leaves(M):
    """Five door leaves stacked in the head above the arch, inside the egg, as the high bay doors of a VAB park."""
    with M.piece('VabDoorLeaves', 'GreySteel', zone='vab', interior=True) as s:
        for k in range(5):
            z0 = lay.FLOOR + H + 1.5 + k * 3.1
            z1 = z0 + 4.2
            r = B.r_at(z1) - 2.5
            u = r * .72 - k * .6
            hw = math.sqrt(max(r * r - u * u, 1)) - .5
            c = B.frame.site(u, 0, (z0 + z1) / 2)
            ev = (*B.frame.vec(0, hw), 0)
            s.obox(c, mul(AX, .18), ev, (0, 0, (z1 - z0) / 2))
            for j in range(-3, 4):                              # stiffening ribs on the leaf's inner face
                cc = add(add(c, mul(AX, -.35)), mul(norm(ev), j * hw / 3.6))
                s.obox(cc, mul(AX, .18), mul(norm(ev), .12), (0, 0, (z1 - z0) / 2 - .1))
            for zz in (z0 + .2, z1 - .2):                        # guide shoes at both ends, on rails along the head
                for sgn in (-1, 1):
                    q = add(c, add(mul(ev, sgn), (0, 0, zz - (z0 + z1) / 2)))
                    s.obox(q, mul(AX, .3), mul(norm(ev), .3), (0, 0, .2))


def beacons(M, path, out):
    """Amber warning lights on the portal's face: at the crown of the arch and three up each jamb."""
    picks = [len(path) // 2] + [int(len(path) * f) for f in (.12, .25, .38, .62, .75, .88)]
    for i in picks:
        tan, sd, ax = frame_at(path, i, out)
        p = add(path[i], add(mul(sd, 1.5), mul(ax, D1 + .15)))
        with M.piece('VabBeaconHousings', 'GreySteel', zone='vab') as s:
            s.obox(p, mul(tan, .3), mul(sd, .3), mul(ax, .15))
        with M.piece('VabBeaconLenses', 'HazardStripe', zone='vab') as s:
            s.cylinder(add(p, mul(ax, .15)), add(p, mul(ax, .6)), .26, 12)
        M.light('point', add(p, mul(ax, .9)), range=14, intensity=260, color=(1, .55, .12), when='night')


def on_egg(v, z, out=0.0):
    """Point on the egg's front at lateral offset v (left of the axis) and height z, `out` metres outside it, with its
    outward normal and the horizontal tangent toward +v."""
    rh = B.r_at(z)
    u = math.sqrt(max(rh * rh - v * v, 0))
    p = B.frame.site(u, v, z)
    n = domes.snormal(B, p)
    tv = norm(cross((0, 0, 1), n))
    return add(p, mul(n, out)), n, tv


def emblem(M):
    """The emblem on the egg right of the portal (seen from the pad), on a white ring held off the glass by struts."""
    v, z, R = 26.0, 66.0, 8.5
    c, n, tv = on_egg(v, z, domes.G['offset'] + 1.6)
    up = norm(cross(n, tv))
    with M.piece('VabEmblem', 'Signs', zone='vab') as s:
        with s.cell('Emblem', axis=n, up=up):
            loops = [[add(add(c, mul(n, t)), add(mul(tv, math.cos(a) * R), mul(up, math.sin(a) * R)))
                      for a in (math.tau * i / 48 for i in range(48))] for t in (-.1, .1)]
            s.rings(loops)
    with M.piece('VabEmblemRing', 'WhiteSteel', zone='vab') as s:
        loops = []
        for i in range(48):
            a = math.tau * i / 48
            d = add(mul(tv, math.cos(a)), mul(up, math.sin(a)))
            loops.append([add(add(c, mul(n, t)), mul(d, rr)) for rr, t in ((R - .1, -.35), (R + .7, -.35), (R + .7, .3), (R - .1, .3))])
        s.rings(loops + loops[:1], cap0=False, cap1=False)
        for a in (math.tau * k / 6 + .3 for k in range(6)):    # struts back to the frame
            d = add(mul(tv, math.cos(a)), mul(up, math.sin(a)))
            p0 = add(c, mul(d, R + .3))
            q = domes.project(B, p0)
            s.cylinder(sub(p0, mul(n, .3)), sub(q, mul(n, .1)), .14, 8)


def lettering(M):
    """Follow the egg round the portal shoulder with two rows of flat-backed channel letters."""
    lift = domes.G['offset'] + .50

    def mount(x, z):
        # Measure x along the parallel at this height. Its tangent and the
        # slope of the egg give each case a square local frame.
        height = 66 + z
        radius = B.r_at(height)
        az = math.radians(-43) + x / (radius + lift)
        p = B.frame.polar(radius, az, height)
        n = B.normal(p)
        right = norm(cross((0, 0, 1), n))
        up = cross(n, right)

        def point(u, h, depth):
            return add(add(p, mul(n, lift + depth)), add(mul(right, u), mul(up, h)))

        return point

    with M.piece('VabLettering', 'Props', zone='vab', cell='PaintedBlueMetal') as s:
        # Curved rails behind the cap strokes and lower baseline. Place each
        # short stay on a white rib where it crosses behind the glazing.
        with s.cell('BrushedSteel'):
            for z, half, steps, mounts in ((5.52, 11.3, 5, (-10.55, -1.05, 5.4)),
                                           (-5.72, 8.7, 4, (-8.4, -1.25, 8.25))):
                rail = []
                for i in range(-steps, steps + 1):
                    point = mount(half * i / steps, z)
                    rail.append([point(0, h, d) for h, d in ((-.09, -.18), (.09, -.18), (.09, 0), (-.09, 0))])
                s.rings(rail)
                for x in mounts:
                    point = mount(x, z)
                    s.beam(point(0, 0, -.12), point(0, 0, -lift - .18), .16, .14, up=(0, 0, 1))
        shed_sign.build(s, mount)


def build(M):
    path, out = portal(M)
    leaves(M)
    beacons(M, path, out)
    emblem(M)
    lettering(M)
