"""The VAB's face: the deep white portal round the 30 x 124 m opening (stepped, ribbed, on footings), the door leaves
stacked in its head, amber warning lights up both jambs, and the Meow Space Center emblem and lettering on the egg,
big enough to read from the pad."""
import math

import layout as lay
from layout import add, sub, mul, dot, cross, norm, lerp
import domes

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
        with s.cell('Emblem'):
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


WIDE = {'M': 1.3, 'W': 1.3, 'I': .55}


def lettering(M):
    """MEOW SPACE CENTER in navy enamel letters on the egg left of the portal, each letter square to the surface where it
    stands, held off the glass."""
    import geo

    def site_to_part(p):
        return (p[2], p[0], p[1])                       # geo.Shape.text works in part axes (P: part -> Blender)

    lines = [('MEOW', 70.0, 7.0, 5.4), ('SPACE', 62.5, 3.8, 3.1), ('CENTER', 57.0, 3.8, 3.1)]
    centre = -26.0
    with M.piece('VabLettering', 'Props', zone='vab') as s:
        with s.cell('PaintedBlueMetal'):
            for text, z, h, adv in lines:
                ws = [adv * WIDE.get(ch, 1.0) for ch in text]
                vax = (*B.frame.vec(0, 1), 0.0)

                def walk(v, d):                  # lateral offset d metres further along the surface from v
                    for _ in range(8):
                        _, _, tv = on_egg(v, z)
                        v += d / 8 * max(abs(dot(tv, vax)), .2)
                    return v
                v = walk(centre, -sum(ws) / 2)
                for ch, w_ in zip(text, ws):     # seen from the pad, +v is to the right: read along +tv
                    p, n, tv = on_egg(walk(v, w_ / 2), z, domes.G['offset'] + .5)
                    s.text(ch, site_to_part(p), site_to_part(tv), site_to_part((0, 0, 1)), h, .35)
                    v = walk(v, w_)


def build(M):
    path, out = portal(M)
    leaves(M)
    beacons(M, path, out)
    emblem(M)
    lettering(M)
