"""The launch complex's single-seat golf cart: a centre bench and steering wheel, utility deck, weather canopy,
and high-clearance chassis with four rubber tyres. Based on the references in
art/reference/complex/golf-cart/.

Frame: metres, front +x, left +y, up +z. The original body and hub origins also fit saved carts. The parked
prop is lifted by the change in tyre radius so it stands on the same ground as the drivable version."""
import math
from contextlib import contextmanager

from mathutils import Vector

from cart_liveries import CHIPS, RING, ROW, SIZE, TREAD, TYRE_SCALE

R_WHEEL, W_WHEEL = .30, .19
HUB_Z = .18
PARKED_LIFT = R_WHEEL - HUB_Z
FRONT_X, REAR_X, TRACK = .56, -.58, .4808
MOUNT_HALF_TRACK = .36
WHEELS = [(FRONT_X, TRACK), (FRONT_X, -TRACK), (REAR_X, TRACK), (REAR_X, -TRACK)]
AXLE = (REAR_X, 0.0, HUB_Z)
# Corner points are expressed in the right-hand art frame (outboard = -y).
# XML gives each movable model its own pivot so the rover pose code articulates the same assembly.
ARM = (0, .18, -.05)
UPPER_EYE = (0, .125, .38)
LOWER_EYE = (0, -.01, -.05)
UPRIGHT = (0, -.05, 0)


@contextmanager
def mapped(s, mapper):
    """Pixel coordinates, origin at top left. Tag just the new faces so that their winding can be corrected later."""
    uv = s.bm.loops.layers.uv.verify()
    start = len(s.bm.faces)
    yield
    s.bm.faces.ensure_lookup_table()
    for i in range(start, len(s.bm.faces)):
        face = s.bm.faces[i]
        face.normal_update()
        points = [loop.vert.co + s.pivot for loop in face.loops]
        cell = mapper(points, face.normal) if callable(mapper) else mapper
        if isinstance(cell, str):
            cell = CHIPS[cell]
        if isinstance(cell, tuple):
            # Solid-colour regions carry roughness and metal too. Keep even these UVs non-degenerate.
            a, b = [(1, 2), (0, 2), (0, 1)][max(range(3), key=lambda j: abs(face.normal[j]))]
            u, v = cell
            cell = [(u + p[a] * 6, v + p[b] * 6) for p in points]
        for loop, (u, v) in zip(face.loops, cell, strict=True):
            assert 0 < u < SIZE and 0 < v < SIZE, (u, v)
            loop[uv].uv = (u / SIZE, 1 - v / SIZE)


def wheel(s, c):
    """40 radial stations, mirrored pressed rims, a moulded shoulder and 40 staggered, chevron-cut lugs.

    Do not pass through SiteMesh.revolve. Its 25 mm tolerance is for buildings. At this radius it leaves
    just eight stations. Direct rings keep the rolling circle within a millimetre before the tread relief.
    """
    centre = Vector(c)
    n = 40
    shoulder = [(.143, .056), (.164, .084), (.225, W_WHEEL / 2), (.267, .082), (.289, .047)]
    profile = shoulder + [(r, -t) for r, t in reversed(shoulder)]

    def rubber(pts, normal):
        local = [p - centre for p in pts]
        if max(abs(p.y) for p in local) > .083 or len(pts) == n or max(p.length for p in local) < .20:
            side = 1 if local[0].y > 0 else -1
            if abs(normal.y) < .40:
                return 'gunmetal'
            return [(RING[0] - side * p.x * TYRE_SCALE, RING[1] - p.z * TYRE_SCALE) for p in local]
        # Five repeats, split at a complete tread pitch, with a separate UV shell for each sidewall.
        middle = sum(local, Vector())
        offset = round(math.atan2(middle.z, middle.x) * n / math.tau - .5) % 8
        return [(TREAD[0] + 46 * (offset + (p.z * middle.x > p.x * middle.z)),
                 TREAD[1] + 1100 * p.y) for p in local]

    with mapped(s, rubber):
        angles = [math.tau * i / n for i in range(n)]
        s.rings([[centre + Vector((r * math.cos(a), t, r * math.sin(a))) for a in angles] for r, t in profile])

    def lug(pts, normal):
        if abs(normal.dot(out)) < .76:
            return 'rubber'
        return [(1070 + (p - centre).dot(tan) * 1000, 1530 + (p - centre).y * 1000 * side) for p in pts]

    for i, angle in enumerate(angles):
        out = Vector((math.cos(angle), 0, math.sin(angle)))
        tan = Vector((-out.z, 0, out.x))
        side = 1 if i % 2 else -1
        with mapped(s, lug):
            # Each block roots under the crown and inclines with the rounded shoulder.
            s.rings([[centre + out * (r + lift) + tan * t + Vector((0, side * y, 0))
                      for y, r, t in ((.007, R_WHEEL - .001, -.034), (.007, R_WHEEL - .001, .013),
                                      (.074, .283, .034), (.074, .283, -.013))] for lift in (-.024, 0)])
    # Raised alloy spokes are the light-catching part of the wheel. Bolts, channels and polished lips are relief.
    for side in (-1, 1):
        for i in range(5):
            a = math.tau * i / 5 + math.pi / 2
            u, v = Vector((math.cos(a), 0, math.sin(a))), Vector((-math.sin(a), 0, math.cos(a)))
            with mapped(s, rubber):
                s.rings([[centre + u * r + v * tangent + Vector((0, side * (t + rise), 0))
                          for r, tangent, t in ((.034, -.018, .068), (.034, .018, .068),
                                                (.146, .027, .078), (.146, -.027, .078))]
                         for rise in (-.029, 0)])


def running_gear(s, kind, base=(0, 0, 0), side=1, parked=False):
    """Lower wishbone, knuckle and telescoping coilover, also assembled into the parked prop."""
    def point(p):
        return (base[0] + p[0], base[1] + side * p[1], base[2] + p[2])

    # Single static strut in distant fallback props. Driveable hardware articulates as five separate meshes.
    if parked and kind in ('CartUpright', 'CartSpringLower'):
        return
    if parked and kind == 'CartSpringUpper':
        with mapped(s, 'gunmetal'):
            s.cylinder(point(UPPER_EYE), point(LOWER_EYE), .031)
            s.cylinder(point((0, .002, 0)), point((0, -.1, 0)), .038)
        return

    if kind == 'CartArm':
        with mapped(s, 'frame'):
            for x in (-.088, .088):
                s.beam(point((x, ARM[1], ARM[2])), point((0, UPRIGHT[1], ARM[2])), .037, .029, up=(0, 0, 1))
    elif kind == 'CartUpright':
        with mapped(s, 'gunmetal'):
            s.cylinder(point((0, UPRIGHT[1], -.052)), point((0, UPRIGHT[1], .076)), .036, 10)
            s.cylinder(point((0, -.034, 0)), point((0, -.10, 0)), .04, 10)
    else:
        top, bottom = Vector(point(UPPER_EYE)), Vector(point(LOWER_EYE))
        direction = bottom - top
        if kind == 'CartSpringUpper':
            with mapped(s, 'gunmetal'):
                s.cylinder(top, top + direction * .52, .036, 12)
                s.cylinder(top + direction * .10, top + direction * .13, .065, 12)
        elif kind == 'CartSpringLower':
            with mapped(s, 'alloy'):
                s.cylinder(bottom, top + direction * .38, .017, 10)
                s.cylinder(top + direction * .82, top + direction * .85, .065, 12)
        elif kind == 'CartCoil':
            axis = direction.normalized()
            fwd = Vector((1, 0, 0))
            across = axis.cross(fwd)
            with mapped(s, 'spring'):
                helix = []
                steps = 20 if parked else 48
                for i in range(steps + 1):
                    t = i / steps
                    angle = math.tau * 4 * t
                    radial = fwd * math.cos(angle) + across * math.sin(angle)
                    helix.append(tuple(top + direction * (.12 + .72 * t) + radial * .057))
                s.tube_path(helix, .011, n=3 if parked else 6)


def axle(s):
    """Chassis-mounted rear drive housing, with moving arms modelled on the corners."""
    x, _, z = AXLE
    with mapped(s, 'gunmetal'):
        s.cylinder((x, -.19, z), (x, .19, z), .035, 10)
        s.cylinder((x, -.09, z), (x, .09, z), .085, 10)                      # differential
    with mapped(s, 'frame'):
        s.cylinder((x + .04, 0, z + .02), (x + .21, 0, z + .02), .075, 10)


def arches(s, x):
    """Flared mouldings curve clear of the upper tyre envelope even in bump."""
    for sign in (-1, 1):
        with mapped(s, 'trim'):
            s.rings([[(x + r * math.cos(a), sign * (y - .040 * math.cos(a) ** 2), .265 + r * math.sin(a))
                      for r, y in ((.343, .451), (.343, .55), (.378, .541), (.389, .457))]
                     for a in (math.radians(d) for d in range(15, 166, 15))])


def wings(s, row, front):
    """An indexed cross section runs from the dash over the nose. UV length follows the crown through
    the downward turn above the grille. The arch cutaway is part of this same shell.
    """
    sections = [
        # x, half width, belly, crown
        (.19, .43, .305, .452), (.252, .465, .46, .65), (.325, .498, .546, .786),
        (.397, .511, .579, .81), (.555, .512, .61, .807), (.715, .50, .578, .786),
        (.812, .476, .556, .747), (.858, .444, .548, .717), (.885, .416, .544, .669),
        (.895, .374, .542, .580),
    ] if front else [
        (-.17, .426, .309, .508), (-.19, .477, .317, .619), (-.226, .494, .337, .671),
        (-.32, .51, .517, .684), (-.445, .518, .587, .705), (-.58, .518, .607, .718),
        (-.716, .517, .58, .706), (-.844, .495, .513, .688), (-.907, .471, .423, .676),
        (-.94, .42, .419, .647),
    ]
    loops, run, length = [], {}, 0
    for i, (x, width, low, high) in enumerate(sections):
        lip = min(.079 if front else .034, (high - low) * .65)
        half = [(width - .029, low), (width, high - lip), (width - .042, high - lip * .36),
                (width - .11, high - lip * .13)]
        cross = (half + [(0, high)] + [(-y, z) for y, z in reversed(half)] if front else
                 half + [(.302, high - .006), (.28, high - .041), (.28, low)])
        loops.append([(x, y, z) for y, z in cross])
        if i > 2:
            length += math.hypot(x - sections[i - 1][0], high - sections[i - 1][3])
        run[round(x, 5)] = length

    def coat(points, n):
        mid = sum(points, Vector()) / len(points)
        if len(points) > 4 or (not front and mid.x < -.935):
            if front and mid.x > .888:
                return 'trim'
            if not front and mid.x < -.935:
                return [(1801 - 480 * p.y, row + 228 - 480 * (p.z - .532)) for p in points]
            return 'trim'
        if abs(n.y) > .54 and abs(mid.y) > .341 and mid.x < .836:
            return [(1349 - 459 * ((p.x - .57) if front else (p.x + .55)),
                     row + (158 if front else 334) - 311 * (p.z - .306)) for p in points]
        if mid.z < .61 and (abs(mid.x) < .855 or abs(n.z) > .51):
            return 'trim'
        if front and mid.x > .325 and not (abs(n.z) > .55 and mid.z < .62):
            return [(891 + 426 * p.y, row + 20 + 415 * run[round(p.x, 5)]) for p in points]
        return (1604, row + 365)

    with mapped(s, coat):
        s.rings(loops)
        if not front:
            # Wheel boxes straddle the low central cushion. The full-width hatch starts behind its backrest.
            s.rings([[(x, -y, z) for x, y, z in ring] for ring in loops])
            s.box((-.9395, -.281, .417), (-.78, .281, .651))
    arches(s, FRONT_X if front else REAR_X)


def canopy(s, row):
    """Crowned canopy, rolled perimeter and a dark lower gutter with the name set directly into its rail."""
    def roof(points, n):
        if min(p.z for p in points) > 1.643:
            return [(318 - (p.x + .19) * 378, row + 236 + p.y * 378) for p in points]
        if min(p.y for p in points) > .576 and max(p.z for p in points) < 1.644:
            return [(1096 - (p.x + .19) * 590, row + 411 - (p.z - 1.598) * 810) for p in points]
        if min(p.z for p in points) > 1.618:
            return (1680, row + 370)
        return 'trim'

    with mapped(s, roof):
        layers = []
        for length, width, r, z in ((.746, .569, .102, 1.556), (.77, .585, .118, 1.57),
                                    (.77, .585, .118, 1.627), (.763, .581, .113, 1.649),
                                    (.746, .563, .102, 1.667), (.64, .46, .11, 1.69)):
            layers.append([(-.19 + sx * (length - r) + r * math.cos(a), sy * (width - r) + r * math.sin(a), z)
                           for j, (sx, sy) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1)))
                           for a in (j * math.pi / 2 + k * math.pi / 6 for k in range(4))])
        s.rings(layers)
    # A continuous folded A-pillar, close-fitting sockets and rails under the roof.
    with mapped(s, 'frame'):
        for sign in (-1, 1):
            y = .45 * sign
            s.sweep([(.415, y, .73), (.289, y, 1.502), (.25, y, 1.55),
                     (-.737, y, 1.55), (-.792, y, 1.492), (-.812, y, .621)],
                    [(-.026, -.019), (.026, -.019), (.026, .019), (-.026, .019)], (0, 1, 0))
            s.beam((.415, y, .725), (.394, y, .863), .062, .057, (0, 1, 0))
            s.beam((-.812, y, .64), (-.809, y, .789), .063, .057, (0, 1, 0))


def mirrors(s):
    # The two stalks bolt to the posts. Mirror faces look back and in, clear of the open screen.
    for side in (-1, 1):
        with mapped(s, 'trim'):
            s.beam((.366, side * .451, 1.036), (.376, side * .554, 1.049), .025, .029, (0, 0, 1))

        def glass(points, n):
            if len(points) == 4 or n.x > 0:
                return 'frame'
            return [(1791 + 1210 * (p.y * side - .55), 1833 - 1150 * (p.z - 1.119)) for p in points]

        with mapped(s, glass):
            s.prism([(-.05, -.057), (-.04, -.07), (.039, -.07), (.05, -.058),
                     (.05, .054), (.036, .067), (-.038, .067), (-.05, .056)],
                    (.37, side * .55, 1.119), (-.268 * side, 1, 0), (0, 0, 1), -.02, .02)


def cabin(s):
    # Rolled edges and raised bolsters on a single ribbed seat. Both pads use the same stitched vinyl.
    for back in (False, True):
        def upholstery(points, n):
            if (abs(n.x) if back else abs(n.z)) < .55:
                return 'vinyl'
            return [(1340 + p.y * 772, 1569 - (p.z - .735 if back else -p.x - .424) * 546) for p in points]

        with mapped(s, upholstery):
            rings = []
            for y, swell, inset in ((-.381, 0, .046), (-.369, .027, .015), (-.312, .029, .005),
                                    (-.26, 0, .0), (.26, 0, .0), (.312, .029, .005),
                                    (.369, .027, .015), (.381, 0, .046)):
                if back:
                    path = [(-.732, .742), (-.637 - inset, .742), (-.615 - inset + swell, .812),
                            (-.668 - inset + swell, 1.055 - inset), (-.694 - inset, 1.092 - inset),
                            (-.766, 1.083 - inset), (-.783, 1.045 - inset)]
                else:
                    path = [(-.65 + inset, .641), (-.212 - inset, .641), (-.186 - inset, .671),
                            (-.204 - inset, .708 + swell), (-.258 - inset, .72 + swell),
                            (-.609 + inset, .72 + swell), (-.65 + inset, .704)]
                rings.append([(x, y * .706, z - .163) for x, z in path])
            s.rings(rings)
    with mapped(s, 'trim'):
        for y in (-.401, .401):
            s.sweep([(-.665, y, .67), (-.657, y, .759), (-.625, y, .788),
                     (-.319, y, .788), (-.288, y, .757), (-.271, y, .658)],
                    [(-.02, -.02), (.02, -.02), (.02, .02), (-.02, .02)], (0, 1, 0))
    with mapped(s, 'frame'):
        for y in (-.207, .207):
            s.beam((-.896, y, .655), (-.721, y, .846), .036, .032, (0, 1, 0))
        s.box((-.969, -.429, .645), (-.922, .429, .752))
        s.box((-.935, -.37, .647), (-.78, .37, .669))
    # Steering wheel and integrated instrument binnacle.
    axis, side = Vector((-.82, 0, .58)).normalized(), Vector((0, 1, 0))
    centre = Vector((-.030, 0, .843))
    up = side.cross(axis)
    with mapped(s, 'frame'):
        s.cylinder(centre - axis * .45, centre, .026, n=7)
        s.cylinder(centre - axis * .084, centre + axis * .014, .057)
        s.tube_path([centre + .147 * (side * math.cos(a) + up * math.sin(a))
                     for a in (i * math.tau / 20 for i in range(20))], .016, n=5, closed=True)
    with mapped(s, 'alloy'):
        s.beam(centre + side * .138, centre - side * .138, .035, .014, up=axis)
        s.beam(centre - up * .132, centre - up * .032, .035, .013, up=axis)
    with mapped(s, 'trim'):
        s.box((.254, -.419, .596), (.39, .419, .765))
        for y in (-.093, .093):
            s.box((.169, y - .044, .304), (.246, y + .044, .409))

    def dash(points, n):
        if n.x > -.4:
            return 'frame'
        return [(1356 - 483 * p.y, 1790 - 483 * (p.z - .709)) for p in points]
    with mapped(s, dash):
        s.prism([(-.402, -.092), (.402, -.092), (.388, .063), (.245, .093), (-.245, .093), (-.39, .067)],
                (.221, 0, .709), (0, -1, 0), (.253, 0, 1), -.079, .0)


def chassis(s, row):
    # Keep the centre of the vehicle narrow to expose the coilovers and preserve front wheel steering lock.
    with mapped(s, 'frame'):
        for y in (-.158, .158):
            s.box((-.76, y - .025, .205), (.835, y + .025, .268))
        s.cylinder((FRONT_X, -.219, HUB_Z), (FRONT_X, .219, HUB_Z), .028)
        s.box((-.89, -.182, .249), (-.196, .182, .475))
        s.box((.264, -.138, .249), (.853, .138, .624))
        s.box((-.791, -.286, .391), (-.193, .286, .489))
        s.box((-.251, -.286, .307), (-.177, .286, .487))
        for x in (FRONT_X, REAR_X):
            s.box((x - .049, -.271, .509), (x + .049, .271, .551))
        # A straight sill under each door, including the inset rubber step.
        for sign in (-1, 1):
            y = sign * .455
            s.beam((-.239, y, .297), (.229, y, .297), .067, .073, (0, 0, 1))
    with mapped(s, (1680, row + 368)):
        for sign in (-1, 1):
            y = sign * .489
            s.beam((-.2, y, .317), (.185, y, .317), .005, .013, (0, 0, 1))

    def pan(points, n):
        if n.z < .9:
            return 'trim'
        return [(1819 + 446 * p.y, 1604 - 446 * p.x) for p in points]
    with mapped(s, pan):
        s.prism_z([(-.211, -.441), (.209, -.441), (.319, -.217), (.319, .217), (.209, .441), (-.211, .441)], .263, .316)

    # Tubular push bars, a ribbed skid plate and wraparound rear bumper.
    with mapped(s, 'trim'):
        s.sweep([(.854, -.459, .459), (.922, -.401, .442), (.945, -.286, .437),
                 (.945, .286, .437), (.922, .401, .442), (.854, .459, .459)],
                [(-.021, -.039), (.022, -.039), (.022, .039), (-.021, .039)], (0, 0, 1))
        s.sweep([(-.869, -.454, .403), (-.95, -.36, .403), (-.95, .36, .403), (-.869, .454, .403)],
                [(-.023, -.047), (.023, -.047), (.023, .047), (-.023, .047)], (0, 0, 1))
        for y in (-.194, .194):
            s.sweep([(.765, y, .229), (.911, y, .254), (.957, y, .371), (.957, y, .535), (.935, y, .567), (.885, y, .572)],
                    [(-.018, -.026), (.018, -.026), (.018, .026), (-.018, .026)], (0, 1, 0))
        for z in (.302, .362):
            s.beam((.933, -.193, z), (.933, .193, z), .033, .024, (0, 0, 1))
        s.sweep([(.819, -.444, .565), (.888, -.438, .552), (.928, -.344, .549), (.938, -.18, .55),
                 (.938, .18, .55), (.928, .344, .549), (.888, .438, .552), (.819, .444, .565)],
                [(-.015, -.015), (.015, -.015), (.015, .015), (-.015, .015)], (0, 0, 1))
        for sign in (-1, 1):
            s.beam((.864, sign * .455, .451), (.879, sign * .437, .548), .032, .033, (0, 1, 0))
            s.beam((.82, sign * .12, .447), (.929, sign * .12, .447), .062, .064, (0, 1, 0))
    with mapped(s, 'gunmetal'):
        s.beam((.815, 0, .238), (.917, 0, .345), .35, .041, (0, 0, 1))


def lamps(s, row):
    """Bevelled pockets inset into the leading edge, with a separate lens face inside the dark rim."""
    for side in (-1, 1):
        origin = Vector((.895, side * .275, .655))
        across = Vector((-.148, side, .076)).normalized()
        up = Vector((-.341, -.12 * side, 1)).normalized()
        forward = side * across.cross(up)
        shape = [(-.084, -.038), (.061, -.038), (.083, -.021), (.103, .036),
                 (.092, .047), (-.084, .037), (-.104, .021), (-.104, -.022)]
        rings = [[origin + across * (x * scale) + up * (z * scale) + forward * depth for x, z in shape]
                 for scale, depth in ((1, -.047), (1, .002), (.92, .011), (.84, .008))]

        def light(points, n):
            if min((p - origin).dot(forward) for p in points) < -.01:
                return 'trim'
            if len(points) == 4:
                return 'gunmetal' if max((p - origin).dot(forward) for p in points) > .006 else 'trim'
            return [(1799 + 848 * (p - origin).dot(across), row + 76 - 848 * (p - origin).dot(up))
                    for p in points]

        with mapped(s, light):
            s.rings(rings)


def body(s, livery):
    row = ROW[livery]
    chassis(s, row)
    wings(s, row, True)
    wings(s, row, False)
    canopy(s, row)
    cabin(s)
    mirrors(s)
    lamps(s, row)


def cart(s, livery):
    body(s, livery)
    axle(s)
    for x, y in WHEELS:
        wheel(s, (x, y, HUB_Z))
        for kind in CORNER_PIVOTS:
            sign = -1 if y > 0 else 1
            running_gear(s, kind, (x, -sign * MOUNT_HALF_TRACK, HUB_Z), side=sign, parked=True)


CORNER_PIVOTS = {'CartArm': ARM, 'CartUpright': UPRIGHT, 'CartSpringUpper': UPPER_EYE,
                 'CartSpringLower': LOWER_EYE, 'CartCoil': UPPER_EYE}
