"""Bodies of the Baja trucks, stage 1: frames with every load-carrying member, main boxes and panels, flat colours.

Truck frame: X = height above the ground at ride height, Y outboard, Z forward, origin on the ground under the middle."""
import math

from baja_truck_kit import X, Y, Z, bent, flip, loft, paint, plate, tube
from geo import Shape, V


def both(f, *pts):
    """Call f(points) for the right side and for its mirror."""
    f(*pts)
    f(*[flip(p) for p in pts])


def lamp(s, c, r, d=Z, depth=.07):
    with paint(s, 'Dark'):
        tube(s, V(*c) - d * depth, V(*c), r, 20)
    with paint(s, 'Lamp'):
        tube(s, V(*c), V(*c) + d * .008, r * .86, 20)


def earth(t):
    s, P = Shape(), lambda *a: V(*a)
    ax, M, m = t['wheelbase'] / 2, .0254, .019                 # 2 in main tubes, 1.5 in bracing
    run = lambda r: (lambda *p: bent(s, p, r, 14))
    bar = lambda r: (lambda a, b: tube(s, a, b, r, 12))
    cross = lambda h, y, z, r=m: tube(s, P(h, -y, z), P(h, y, z), r, 12)
    with paint(s, 'Frame'):
        # Rails, both sides: narrow at the axles, wide round the cabin.
        both(run(M), P(.82, .20, 2.60), P(.628, .272, 2.28), P(.628, .272, 1.52), P(.628, .62, 1.02), P(.628, .62, -1.02),
             P(.628, .272, -1.52), P(.628, .272, -2.28), P(.82, .20, -2.60))
        both(run(M), P(1.04, .272, 2.20), P(1.04, .272, 1.55), P(1.22, .68, .98), P(1.22, .68, -.88), P(1.04, .272, -1.55),
             P(1.04, .272, -2.20))
        # Top rail: nose, over both tower mounts, up the windscreen, along the roof, down to the rear towers and the tail.
        both(run(M), P(.82, .20, 2.60), P(1.12, .24, 2.50), P(1.53, .272, 2.20), P(1.53, .272, 1.58), P(1.48, .60, .86),
             P(2.06, .52, .26), P(2.08, .52, -.60), P(1.53, .272, -1.58), P(1.53, .272, -2.20), P(1.12, .24, -2.50), P(.82, .20, -2.60))
        # Main hoop behind the seats.
        bent(s, [P(.628, .62, -.62), P(1.22, .69, -.62), P(2.08, .52, -.62), P(2.08, -.52, -.62), P(1.22, -.69, -.62), P(.628, -.62, -.62)],
             M, 14)
        for e in (-1, 1):                                       # axle bays: posts right behind the corner's posts
            for dz in (-.25, .25):
                z = e * ax + dz
                both(lambda a, b: loft(s, (a, Y * .0225, Z * .030), (b, Y * .0225, Z * .030)), P(.604, .2775, z), P(1.60, .2775, z))
                for h in (.628, 1.04, 1.53):
                    cross(h, .272, z)
            both(bar(m), P(.64, .272, e * ax - .25), P(1.03, .272, e * ax + .25))
            both(bar(m), P(1.05, .272, e * ax + .25), P(1.52, .272, e * ax - .25))
            tube(s, P(1.53, .26, e * ax - .25), P(1.53, -.26, e * ax + .25), m, 12)        # X between the towers
            tube(s, P(1.53, -.26, e * ax - .25), P(1.53, .26, e * ax + .25), m, 12)
            tube(s, P(1.04, .26, e * (ax + .25)), P(.64, -.26, e * (ax + .25)), m, 12)     # end bay diagonal
            both(bar(m), P(1.04, .272, e * (ax + .28)), P(1.12, .24, e * 2.50))
            both(bar(m), P(1.04, .272, e * (ax + .28)), P(.82, .20, e * 2.60))
            cross(1.12, .24, e * 2.50)
            cross(.82, .20, e * 2.60)
        for z in (-.95, 0, .95):
            cross(.628, .62, z)
        cross(1.48, .60, .86, M)
        cross(2.06, .52, .26, M)
        cross(1.46, .60, -.62)
        both(bar(M), P(.628, .62, .95), P(1.48, .60, .86))                                 # cowl posts
        both(bar(m), P(.64, .62, -.60), P(1.21, .68, .30))                                 # side diagonals
        both(bar(m), P(.64, .62, .93), P(1.21, .68, .30))
        both(bar(m), P(1.21, .68, -.86), P(1.53, .272, -1.62))
        both(bar(m), P(1.53, .272, 1.62), P(1.22, .68, .98))
        tube(s, P(2.05, .50, -.60), P(1.24, -.66, -.62), m, 12)                              # hoop diagonal
        tube(s, P(2.07, .50, .26), P(2.07, -.50, -.60), m, 12)
        tube(s, P(2.07, -.50, .26), P(2.07, .50, -.60), m, 12)
        both(bar(m), P(1.50, .16, .86), P(2.05, .16, .27))                                 # windscreen bars
        for e in (-1, 1):                                                                 # bumpers
            bent(s, [P(.66, .272, e * 2.26), P(.84, .56, e * 2.62), P(.84, .40, e * 2.74), P(.84, -.40, e * 2.74),
                     P(.84, -.56, e * 2.62), P(.66, -.272, e * 2.26)], M, 14)
            both(bar(m), P(.82, .20, e * 2.60), P(.84, .20, e * 2.74))
        bent(s, [P(.84, .30, 2.73), P(1.16, .26, 2.66), P(1.16, -.26, 2.66), P(.84, -.30, 2.73)], m, 12)
        both(bar(m), P(1.16, .22, 2.66), P(1.12, .22, 2.50))
        both(bar(.014), P(2.08, .40, .27), P(2.19, .40, .24))                              # lamp bar on the roof
        tube(s, P(2.19, -.44, .24), P(2.19, .44, .24), .014, 10)
        for y in (.13, .53):                                                             # seat rails
            both(bar(.016), P(1.004, y, -.45), P(1.004, y, .28))
    with paint(s, 'Battery'):                                                             # 1.84 x 1.16 x 0.16: 0.35 m3
        s.box(P(.640, -.58, -.92), P(.800, .58, .92))
    with paint(s, 'Skid'):
        s.box(P(.594, -.60, -1.0), P(.602, .60, 1.0))
        for e in (-1, 1):
            plate(s, [P(.598, .60, e * 1.0), P(.598, -.60, e * 1.0), P(.598, -.27, e * 1.50), P(.598, .27, e * 1.50)], .008)
            plate(s, [P(.598, .27, e * 1.50), P(.598, -.27, e * 1.50), P(.598, -.27, e * 2.28), P(.598, .27, e * 2.28)], .008)
            plate(s, [P(.598, .27, e * 2.28), P(.598, -.27, e * 2.28), P(.80, -.21, e * 2.63), P(.80, .21, e * 2.63)], .008)
        s.box(P(.978, -.64, -.94), P(.986, .64, .92))                                       # cabin floor
        plate(s, [P(.98, .62, .92), P(.98, -.62, .92), P(1.44, -.58, .88), P(1.44, .58, .88)], .006)   # firewall
    with paint(s, 'Dark'):
        s.box(P(.802, -.50, -.88), P(.975, .50, -.30))                                      # inverters under the seats
        s.box(P(.802, -.50, .10), P(.975, .50, .60))
        s.box(P(1.26, -.56, .70), P(1.46, .56, .84))                                        # dash
        tube(s, P(1.36, .33, .70), P(1.40, .33, .44), .016)
        s.revolve([(.115 + .013 * math.cos(a), .013 * math.sin(a)) for a in (k * math.tau / 8 for k in range(8))],
                  P(1.41, .33, .40), V(.35, 0, -1), 24)
        tube(s, P(1.402, .33, .42), P(1.41, .33, .395), .045)
        s.box(P(1.08, -.23, -2.20), P(1.36, .23, -1.62))                                     # power distribution in the tail
        # Cooling pack: two cores with fans behind the cabin, in the air over the rear bay.
        d = V(.34, 0, -.94).normalized()
        u = Y.cross(d)
        c = P(1.42, 0, -1.10)
        s.obox(c, u * .24, Y * .345, d * .045)
    with paint(s, 'Radiator'):
        s.obox(c - d * .05, u * .215, Y * .325, d * .008)
    for y in (-.17, .17):
        with paint(s, 'Frame'):
            s.revolve([(.145, .045), (.160, .045), (.160, .085), (.145, .085)], c + Y * y, d, 28)
        with paint(s, 'Machined'):
            tube(s, c + Y * y + d * .045, c + Y * y + d * .08, .05)
            for k in range(6):
                a = k * math.pi / 3
                e_, f_ = u * math.cos(a) + Y * math.sin(a), u * -math.sin(a) + Y * math.cos(a)
                loft(s, (c + Y * y + d * .062 + e_ * .04, f_ * .018, d * .003), (c + Y * y + d * .062 + e_ * .143, f_ * .030 + d * .012, d * .003))
    with paint(s, 'Panel'):
        plate(s, [P(1.505, .575, .88), P(1.505, -.575, .88), P(1.50, -.235, 1.62), P(1.50, .235, 1.62)], .006)     # hood
        plate(s, [P(1.50, .235, 1.62), P(1.50, -.235, 1.62), P(1.40, -.235, 2.18), P(1.40, .235, 2.18)], .006)
        plate(s, [P(1.40, .235, 2.18), P(1.40, -.235, 2.18), P(1.15, -.215, 2.52), P(1.15, .215, 2.52)], .006)
        plate(s, [P(1.15, .215, 2.52), P(1.15, -.215, 2.52), P(.86, -.185, 2.60), P(.86, .185, 2.60)], .006)
        both(lambda *p: plate(s, p, .006), P(.66, .652, .92), P(.66, .652, -.92), P(1.20, .712, -.86), P(1.20, .712, .92))
        plate(s, [P(2.108, .53, .28), P(2.108, -.53, .28), P(2.118, -.53, -.62), P(2.118, .53, -.62)], .006)       # roof
        both(lambda *p: plate(s, p, .006), P(1.24, .715, -.60), P(1.24, .700, -.86), P(1.55, .30, -1.52), P(1.98, .50, -.70))
    for y in (-.33, -.11, .11, .33):
        lamp(s, (2.19, y, .30), .078)
    for y in (-.13, .13):
        lamp(s, (1.00, y, 2.69), .070)
    return s


def mars(t):
    s, P = Shape(), lambda *a: V(*a)
    ax, R, top = t['wheelbase'] / 2, .0254, t['corner']['springTop'][0]
    run = lambda q: (lambda *p: bent(s, p, q, 14))
    bar = lambda q: (lambda a, b: tube(s, a, b, q, 12))
    beam = lambda w, h: (lambda a, b: loft(s, (a, Y * w, X * h), (b, Y * w, X * h)))
    with paint(s, 'Ti'):
        # Two straight box longerons carry everything from end to end, with a torque box at each axle.
        both(beam(.035, .045), P(.697, .325, -2.45), P(.697, .325, 2.45))
        for e in (-1, 1):
            z = e * ax
            both(beam(.030, .035), P(1.195, .330, z - .44), P(1.195, .330, z + .44))
            for g in (-1, 1):                                    # posts behind the corner's leaning legs, up to the shock pin
                both(lambda a, b, c: loft(s, (a, Y * .028, Z * .034), (b, Y * .028, Z * .030), (c, Y * .028, Z * .026)),
                     P(.655, .332, z + g * .20), P(1.245, .332, z + g * .20), P(top + .07, .332, z + g * .055))
                s.box(P(.66, -.33, z + g * .42 - .02), P(1.22, .33, z + g * .42 + .02))         # bulkheads
            tube(s, P(top + .02, -.33, z), P(top + .02, .33, z), .028, 16)                             # tie bar between the towers
            both(bar(.022), P(top + .02, .325, z), P(1.18, .325, z + e * .42))
            both(bar(.022), P(top + .02, .325, z), P(1.18, .325, z - e * .42))
        for z in (-.90, -.30, .30, .90):                                                  # outriggers under the deck
            both(lambda a, b: loft(s, (a, Z * .022, X * .085), (b, Z * .022, X * .022)), P(.80, .35, z), P(.985, .72, z))
            s.box(P(.965, -.72, z - .022), P(1.005, .72, z + .022))
            s.box(P(.655, -.33, z - .02), P(.68, .33, z + .02))
        both(beam(.020, .028), P(.995, .735, -.98), P(.995, .735, .98))                    # deck edge
        both(beam(.028, .035), P(.99, .72, -.96), P(1.195, .335, -1.58))                   # deck to the torque boxes
        both(beam(.028, .035), P(.99, .72, .96), P(1.195, .335, 1.58))
        # Roll structure: main hoop behind the crew, forward posts, roof rails, braces to the towers.
        bent(s, [P(1.0, .735, -.80), P(1.66, .735, -.84), P(2.20, .60, -.78), P(2.20, -.60, -.78), P(1.66, -.735, -.84), P(1.0, -.735, -.80)],
             R, 16)
        both(run(R), P(1.0, .735, .94), P(1.40, .735, .88), P(2.16, .60, .42), P(2.20, .60, -.78))
        tube(s, P(2.165, -.60, .40), P(2.165, .60, .40), R, 14)
        both(bar(R), P(1.72, .72, -.84), P(top + .02, .335, -1.94))
        both(bar(R), P(1.38, .73, .88), P(top + .02, .335, 1.94))
        tube(s, P(1.62, -.72, -.84), P(1.62, .72, -.84), .020, 12)
        both(bar(.014), P(2.19, .45, -.80), P(2.03, .45, -1.50))
        for e in (-1, 1):                                                                 # light bumpers
            bent(s, [P(.70, .325, e * 2.42), P(.74, .50, e * 2.68), P(.74, -.50, e * 2.68), P(.70, -.325, e * 2.42)], .022, 14)
        tube(s, P(1.16, 0, -2.28), P(2.42, 0, -2.28), .024, 16)                              # mast
        for g in (-1, 1):
            tube(s, P(1.16, g * .16, -2.10), P(1.62, 0, -2.27), .010, 10)
    with paint(s, 'Gold'):                                                                # insulated battery, low in the middle
        s.rbox(P(.668, -.285, -1.05), P(.955, .285, 1.05), .02, 2)
        both(run(.014), P(1.01, .735, .84), P(1.36, .735, .80), P(1.36, .735, .52), P(1.01, .735, .48))
    with paint(s, 'White'):
        s.box(P(1.005, -.74, -.98), P(1.022, .74, .98))                                       # crew deck
        s.box(P(.70, -.283, -2.40), P(1.12, .283, -1.60))                                     # avionics and thermal bays
        s.box(P(1.12, -.293, -2.46), P(1.148, .293, -1.02))                                   # cargo deck
        s.hull([P(h, y, z) for y in (-.285, .285) for h, z in ((.74, 1.58), (1.36, 1.58), (1.25, 2.43), (1.08, 2.60), (.84, 2.60), (.74, 2.46))])
        s.hull([P(h, g * y, z) for g in (-1, 1) for h, y, z in ((1.03, .56, .98), (1.44, .56, .98), (1.03, .285, 1.62), (1.36, .285, 1.62),
                                                               (1.44, .52, 1.10))])
        both(lambda a: s.rbox(V(.74, min(a.y, a.y + math.copysign(.32, a.y)), -.82), V(.96, max(a.y, a.y + math.copysign(.32, a.y)), -.36), .012),
             P(0, .39, 0))
        both(lambda a: s.rbox(V(.74, min(a.y, a.y + math.copysign(.32, a.y)), .36), V(.96, max(a.y, a.y + math.copysign(.32, a.y)), .82), .012),
             P(0, .39, 0))
        s.box(P(2.40, -.17, -2.33), P(2.50, .17, -2.23))                                      # camera head
        s.revolve([(.004, 0), (.13, .035), (.13, .043), (.004, .008)], P(1.98, .11, -2.28), V(.8, .6, 0), 28)   # antenna
    with paint(s, 'Dark'):
        for y in (-.12, .12):
            tube(s, P(2.45, y, -2.23), P(2.45, y, -2.20), .034)
        loft(s, (P(1.02, 0, .50), Y * .09, Z * .11), (P(1.40, 0, .56), Y * .10, Z * .05))       # console
        s.obox(P(1.47, 0, .54), V(.09, 0, .05), Y * .22, V(-.008, 0, .014))
        both(lambda a, b: tube(s, a, b, .016), P(1.02, .02, .02), P(1.33, .03, .10))
        plate(s, [P(1.03, .60, .62), P(1.03, -.60, .62), P(1.24, -.60, .92), P(1.24, .60, .92)], .010)     # toe board
    with paint(s, 'Radiator'):
        plate(s, [P(2.155, .565, .36), P(2.155, -.565, .36), P(2.18, -.565, -.74), P(2.18, .565, -.74)], .022)      # roof radiator
        plate(s, [P(2.185, .52, -.82), P(2.185, -.52, -.82), P(2.02, -.52, -1.56), P(2.02, .52, -1.56)], .022)
        both(lambda *p: plate(s, p, .020), P(1.05, .715, -.99), P(1.60, .715, -.99), P(1.46, .36, -1.50), P(1.17, .36, -1.50))
    for y in (-.46, -.20, .20, .46):
        lamp(s, (2.165, y, .455), .045, depth=.04)
    for y in (-.17, .17):
        lamp(s, (.96, y, 2.605), .062, depth=.03)
    return s


def kitten():
    """Suited stand-in on the seat: eye 0.585 above the seat's mount (parts.md). Origin at the mount, facing +Z."""
    s = Shape()

    def blob(c, a, b, d, n=18):
        import bmesh
        from mathutils import Matrix
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=n, v_segments=10, radius=1)
        s.merge(bm, Matrix.Translation(V(c[1], c[2], c[0])) @ Matrix.Diagonal((b, d, a, 1)))
    with paint(s, 'Kitten'):
        blob((.33, 0, -.02), .20, .175, .155)
        s.rbox(V(.20, -.13, -.235), V(.50, .13, -.13), .02)
        for g in (-1, 1):
            blob((.20, g * .09, .17), .070, .070, .17)
            blob((.14, g * .09, .33), .085, .065, .075)
            tube(s, V(.42, g * .17, .0), V(.33, g * .20, .20), .050)
            blob((.33, g * .20, .22), .055, .055, .055)
        blob((.585, 0, .00), .185, .185, .18)
    with paint(s, 'Visor'):
        blob((.59, 0, .055), .135, .150, .145)
    return s


def build(truck):
    return (earth if truck['name'].startswith('Earth') else mars)(truck)
