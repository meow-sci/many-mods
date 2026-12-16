"""The golf cart of the launch complex at kitten size (0.65 of a human cart): a bench for two facing forward and a
rear-facing bench over a footrest, a canopy in Meow Space Center livery on four struts, an acrylic windscreen (its own
prop, Glass), steering wheel and dashboard, head and tail lamps, number plate, seat belts, grab handles, black fender
trims, four wheels and the rear transaxle. Modelled on the photographs in art/reference/complex/golf-cart/ (two-seat
carts with a flip rear seat).

Frame: metres, origin on the ground under the middle of the cart, front +x, left +y, up +z. 1.8 m from the nose to
the rear footrest, 1.1 m wide over the fender trims, roof 1.37 m; wheelbase 1.14 m, track 0.86 m, wheels 0.36 m.
Parts for the drivable cart and their origins: art/complex/cart_parts.md."""
import math

from mathutils import Vector

R_WHEEL, W_WHEEL = .18, .14
FRONT_X, REAR_X, TRACK = .56, -.58, .43
WHEELS = [(FRONT_X, TRACK), (FRONT_X, -TRACK), (REAR_X, TRACK), (REAR_X, -TRACK)]
AXLE = (REAR_X, 0.0, R_WHEEL)


def _sym(pts):
    """Points given for +y, mirrored to -y as well."""
    return pts + [(x, -y, z) for x, y, z in pts]


def wheel(s, c):
    """Tyre with a rounded shoulder and a grey wheel disc, symmetric (it looks right turned either way); axle along y."""
    cx, cy, cz = c
    with s.surface('RubberBlack'):
        s.revolve([(.105, -.07), (.15, -.07), (.171, -.062), (R_WHEEL, -.038), (R_WHEEL, .038), (.171, .062), (.15, .07),
                   (.105, .07)][::-1], (cx, cy, cz), (0, 1, 0), n=16)
    with s.surface('PlasticGrey'):
        s.lathe([(0, -.058), (.07, -.06), (.106, -.05), (.106, .05), (.07, .06), (0, .058)], (cx, cy, cz), (0, 1, 0), n=10)


def axle(s):
    """Rear transaxle: axle tube between the wheels, differential and motor housing, the trailing leaf springs."""
    x, _, z = AXLE
    with s.surface('CastIron'):
        s.cylinder((x, -.36, z), (x, .36, z), .035, 8)
        s.cylinder((x, -.09, z), (x, .09, z), .085, 10)                      # differential
    with s.surface('BlackPaint'):
        s.cylinder((x + .04, .1, z + .02), (x + .25, .1, z + .02), .075, 10)  # motor housing
        for y in (-.26, .26):
            s.box((x - .2, y - .025, z + .02), (x + .25, y + .025, z + .05))  # leaf springs


def body(s, paint):
    """Everything that does not turn: frame, cowl, floor, rear body, seats, canopy, struts, dash, lamps."""
    with s.surface('BlackPaint'):                                             # frame rails and front axle
        for y in (-.25, .25):
            s.box((-.86, y - .03, .15), (.7, y + .03, .21))
        s.cylinder((FRONT_X, -.36, R_WHEEL), (FRONT_X, .36, R_WHEEL), .03, 8)
        for y in (-.26, .26):
            s.box((FRONT_X - .2, y - .025, .2), (FRONT_X + .18, y + .025, .23))
    with s.surface(paint):
        # nose cowl: wide upper part over the front wheels, narrow lower part between them
        s.hull(_sym([(.3, .5, .4), (.3, .5, .6), (.44, .5, .63), (.6, .49, .6), (.71, .45, .54), (.77, .4, .46),
                     (.78, .36, .4), (.6, .5, .4), (.5, .44, .64)]))
        s.hull(_sym([(.36, .33, .2), (.36, .33, .41), (.74, .3, .22), (.77, .3, .41)]))
        # rear body: seat pedestal and rear fenders, the same way
        s.hull(_sym([(-.22, .5, .4), (-.22, .5, .55), (-.82, .5, .55), (-.86, .47, .53), (-.88, .42, .46), (-.88, .4, .4),
                     (-.84, .5, .4), (-.22, .48, .56), (-.8, .48, .56)]))
        s.hull(_sym([(-.25, .33, .2), (-.25, .33, .41), (-.84, .33, .2), (-.86, .31, .41)]))
        s.box((.36, -.46, .25), (.42, .46, .6))                               # firewall at the front of the footwell
    with s.surface('PlasticBlack'):
        s.box((-.22, .42, .17), (.4, .5, .26))                                # sills
        s.box((-.22, -.5, .17), (.4, -.42, .26))
        s.hull(_sym([(.3, .47, .6), (.48, .47, .6), (.48, .44, .66), (.3, .45, .67)]))   # dash shelf
        for sx, x in ((1, FRONT_X), (-1, REAR_X)):                            # fender trims round the wheels
            for y in (-.505, .505):
                path = [(x + .225 * math.cos(a), y, R_WHEEL + .225 * math.sin(a))
                        for a in (math.radians(d) for d in range(15, 170, 25))]
                if sx < 0:
                    path = [p for p in path if p[0] > -.88]
                s.sweep(path, [(-.015, -.025), (.015, -.025), (.015, .025), (-.015, .025)], (0, 1, 0))
        s.hull(_sym([(.77, .4, .22), (.84, .38, .24), (.84, .38, .3), (.77, .4, .31)]))   # front bumper
        s.box((-.92, -.38, .2), (-.87, .38, .28))                             # rear bumper
        # hip restraints at the ends of both benches
        for y in (-.48, .48):
            s.tube_path([(-.5, y, .58), (-.48, y, .7), (-.3, y, .7), (-.26, y, .58)], .016, n=5)
    with s.surface('CartMat'):
        s.box((-.22, -.42, .2), (.36, .42, .255))                             # floor mat
        s.box((.28, .1, .25), (.34, .16, .3))                                  # pedals
        s.box((.28, .2, .25), (.34, .27, .32))
    with s.surface('VinylSeat'):
        s.hull(_sym([(-.56, .46, .55), (-.22, .46, .55), (-.2, .45, .61), (-.24, .44, .64), (-.55, .45, .64)]))   # front bench
        s.hull(_sym([(-.62, .45, .64), (-.54, .45, .64), (-.58, .44, .98), (-.66, .44, .98), (-.68, .45, .9)]))     # its back
        s.hull(_sym([(-.97, .44, .55), (-.72, .44, .55), (-.72, .43, .63), (-.96, .43, .63), (-.98, .44, .6)]))    # rear bench
        s.hull(_sym([(-.7, .44, .63), (-.67, .44, .63), (-.68, .43, .9), (-.71, .43, .9)]))                        # its back
    with s.surface('BlackPaint'):
        for y in (-.38, -.1, .1, .38):                                         # seat belts, shoulder to hip
            s.beam((-.575, y, .93), (-.53, y + (.12 if y > 0 else -.12) * (1 if abs(y) < .2 else -1), .66), .04, .006,
                   up=(1, 0, 0))
        for y in (-.25, .25):
            s.box((-.53, y - .03, .64), (-.5, y + .03, .67))                   # buckles
        # rear grab handles and the footrest brackets
        for y in (-.47, .47):
            s.tube_path([(-.72, y, .55), (-.72, y, .78), (-.94, y, .78), (-.97, y, .66)], .016, n=5)
        for y in (-.3, .3):
            s.box((-.95, y - .02, .2), (-.86, y + .02, .23))
        # canopy struts: rear pair behind the bench, front pair from the dash, leaning back a little
        for y in (-.47, .47):
            s.tube_path([(-.69, y, .55), (-.69, y, 1.31)], .02, n=6)
            s.tube_path([(.43, y, .62), (.4, y, 1.0), (.34, y, 1.31)], .02, n=6)
        # steering column and wheel (driver on the left)
        s.tube_path([(.38, .22, .52), (.26, .22, .82)], .018, n=6)
        col = Vector((.26 - .38, 0, .82 - .52)).normalized()
        c = Vector((.25, .22, .845))
        u = Vector((0, 1, 0))
        w = col.cross(u).normalized()
        ring = [tuple(c + (u * math.cos(a) + w * math.sin(a)) * .11) for a in (math.tau * i / 12 for i in range(12))]
        with s.surface('WornGrip'):                                            # the rim, shiny where paws hold it
            s.tube_path(ring, .014, n=5, closed=True)
        s.beam(tuple(c - u * .1), tuple(c + u * .1), .025, .012, up=tuple(col))
    with s.surface('TreadPlate'):
        s.box((-1.04, -.44, .2), (-.9, .44, .235))                             # rear footrest
    with s.surface('LampLens'):                                                # head lamps
        for y in (-.27, .27):
            s.cylinder((.755, y, .47), (.79, y, .47), .042, 8)
    with s.surface('RedPaint'):                                                # tail lamps
        for y in (-.38, .38):
            s.box((-.895, y - .045, .44), (-.875, y + .045, .5))
    with s.surface('NumberPlate'):
        s.box((-.885, -.1, .33), (-.87, .1, .42))
    with s.surface('ScreenGlow'):                                              # charge gauge on the dash
        s.box((.33, .12, .655), (.4, .2, .675))
    # canopy: a white moulded roof with a slight crown, the livery round its edge
    with s.surface('PlasticWhite'):
        s.hull(_sym([(-1.0, .54, 1.31), (.5, .54, 1.31), (.52, .5, 1.36), (-1.02, .5, 1.36), (-.9, .4, 1.39), (.4, .4, 1.39)]))
    with s.surface('CartLivery'):
        s.box((.5, -.5, 1.29), (.53, .5, 1.345))
        s.box((-1.03, -.5, 1.29), (-1.0, .5, 1.345))
        for y in (-1, 1):
            s.box((-1.0, y * .54 - .015, 1.29), (.5, y * .54 + .015, 1.345))


def screen(s):
    """The acrylic windscreen between the front struts (prop CartScreen, Glass), with its two halves' fold line."""
    s.obox((.385, 0, .98), (-.02, 0, .27), (0, .45, 0), (.004, 0, 0))


def cart(s, paint):
    body(s, paint)
    axle(s)
    for x, y in WHEELS:
        wheel(s, (x, y, R_WHEEL))
