"""Helpers of module engines: a liquid rocket engine of any size and direction, the module's props (instrument hut,
camera in its blast box, warning beacon with horn, small engine on its thrust frame) and a few steel things.

Everything here is drawn in the pad's own atlas (`Pad`, cells in pad_util.SURF) through pad_util.surf, so the faces
take worn paint, stainless, soot, frost and lenses from it. Photographs: art/reference/complex/engine-test/."""
import math

from mathutils import Vector

from pad_util import surf


def frame(axis):
    """Two unit vectors square to axis (and to each other)."""
    a = Vector(axis).normalized()
    h = Vector((0, 0, 1)) if abs(a.z) < .9 else Vector((1, 0, 0))
    u = a.cross(h).normalized()
    return a, u, a.cross(u).normalized()


def bell_r(t, rt, re):
    """Radius of a bell nozzle at t (0 throat .. 1 exit): fast opening, nearly straight lip."""
    return rt + (re - rt) * (1 - (1 - t) ** 1.9)


def engine(s, mount, axis, k=1.0, n=16, cut_pumps=False):
    """A pump-fed engine whose thrust mount is at `mount`, exhaust along `axis`; k scales it (1: exit 2.4 m across,
    4.6 m long, a big upper-stage engine). Returns the exit centre."""
    a, u, w = frame(axis)
    m = Vector(mount)

    def at(t, du=0.0, dw=0.0):
        return tuple(m + a * t * k + u * du * k + w * dw * k)
    # thrust mount and gimbal: a square block and a short ball
    with surf(s, 'DarkSteel'):
        c = Vector(at(.15))
        s.obox(tuple(c), tuple(a * .15 * k), tuple(u * .42 * k), tuple(w * .42 * k))
        s.cylinder(at(.3), at(.45), .22 * k, 10)
    # powerhead and the two turbopumps beside it, with their ducts to the chamber
    with surf(s, 'Stainless'):
        s.cylinder(at(.45), at(1.25), .5 * k, n, r1=.44 * k)
        if not cut_pumps:
            for sg in (-1, 1):
                s.cylinder(at(.55, .78 * sg, .1), at(1.55, .78 * sg, .1), .25 * k, 10, r1=.2 * k)
                s.cylinder(at(1.55, .78 * sg, .1), at(1.7, .78 * sg, .1), .14 * k, 8)
                s.tube_path([at(1.6, .78 * sg, .1), at(1.75, .6 * sg, .1), at(1.8, .42 * sg, 0)], .08 * k, 8)
    # main chamber: injector dome, chamber, converging to the throat
    with surf(s, 'Galvanised'):
        s.lathe([(r * k, z * k) for r, z in ((0, 1.25), (.42, 1.25), (.44, 1.35), (.44, 1.85), (.36, 2.02), (.3, 2.12),
                                              (0, 2.12))], tuple(m), a, n)
        s.tube(at(1.5), at(1.58), .5 * k, .43 * k, n)             # flange
    # bell: a shell of soot-darkened steel, 4 cm wall, its lip a little thicker; coolant hat band near the throat
    L, rt, re = 2.5, .3, 1.2
    steps = 5 if cut_pumps else 9                               # small engines: a coarser bell
    ts = [i / steps for i in range(steps + 1)]
    outer = [(bell_r(t, rt, re) + .045, 2.12 + L * t) for t in ts]
    inner = [(bell_r(t, rt, re), 2.12 + L * t) for t in reversed(ts)]
    with surf(s, 'Soot'):
        s.revolve([(r * k, z * k) for r, z in outer + inner], tuple(m), a, n)
    if cut_pumps:
        return at(2.12 + L)
    with surf(s, 'Stainless'):
        z = 2.4
        r = bell_r((z - 2.12) / L, rt, re) + .045
        s.tube(at(z - .06), at(z + .06), (r + .07) * k, (r - .01) * k, n)
        z = 4.45
        r = bell_r((z - 2.12) / L, rt, re) + .045
        s.tube(at(z - .05), at(z + .05), (r + .06) * k, (r - .01) * k, n)
        for sg in (-1, 1):                                          # coolant feed from the powerhead down to the band
            s.tube_path([at(1.2, .5 * sg, -.25), at(1.9, .52 * sg, -.3), at(2.4, .45 * sg, -.38)], .06 * k, 6)
    return at(2.12 + L)


# -- props (local frame: origin on the floor, front facing +x) --------------------------------------------------------------
def props(M):
    with M.prop('EngHut', 'Pad') as s, surf(s, 'Concrete'):
        # a cast concrete instrument hut (Edwards' observation bunkers): thick roof slab, rusted door, slit, conduit
        s.box((-1.5, -1.5, -.2), (1.5, 1.5, 2.45))
        s.box((-1.6, -1.6, 2.45), (1.6, 1.6, 2.7))
        with surf(s, 'RustSteel'):
            s.box((1.5, -.95, 0.0), (1.54, -.1, 2.0))               # steel door
        with surf(s, 'DarkSteel'):
            s.box((1.5, -1.02, 2.0), (1.56, -.03, 2.08))            # door head
            s.box((1.5, .45, .9), (1.6, 1.05, 1.55))                # junction box
            s.box((1.5, .2, 1.85), (1.53, .55, 2.1))                # louvre frame
        with surf(s, 'Glass'):
            s.box((-.6, -1.53, 1.45), (.6, -1.49, 1.75))            # slit window
        with surf(s, 'GreyPaint'):                                   # conduit up the wall and round the corner
            for y in (.25, .4):
                s.box((1.5, y - .025, .3), (1.55, y + .025, 2.3))
                s.box((-1.5, y - .025, 2.3), (1.55, y + .025, 2.35))
            s.box((-1.55, .2, .3), (-1.5, .45, 2.35))
        with surf(s, 'WhitePaint'):                                  # camera on its post and a searchlight on the roof
            s.cylinder((.6, .9, 2.7), (.6, .9, 3.3), .06, 6)
            s.box((.4, .78, 3.3), (.95, 1.02, 3.55))
            s.cylinder((-.6, -.6, 2.7), (-.6, -.6, 3.05), .05, 6)
            s.cylinder((-.6, -.6, 3.25), (-.2, -.6, 3.25), .25, 10, r1=.28)
        with surf(s, 'Lamp'):
            s.cylinder((-.2, -.6, 3.25), (-.18, -.6, 3.25), .25, 10)
        with surf(s, 'Glass'):
            s.box((.95, .82, 3.35), (.97, .98, 3.5))

    with M.prop('EngCamBox', 'Pad') as s, surf(s, 'GreyPaint'):
        # a camera in a plate box on a splayed trestle, a low plinth (HAER CA-236-D-7)
        with surf(s, 'Concrete'):
            s.box((-.45, -.45, -.15), (.45, .45, .12))
        for sx in (-1, 1):
            for sy in (-1, 1):
                s.beam((.34 * sx, .34 * sy, .12), (.08 * sx, .08 * sy, .95), .05, .05, up=(0, 0, 1))
        s.box((-.18, -.18, .95), (.18, .18, 1.0))
        s.box((-.3, -.22, 1.0), (.32, .22, 1.38))                    # the box
        s.box((-.33, -.25, 1.38), (.36, .25, 1.42))                  # lid
        with surf(s, 'Glass'):
            s.box((.32, -.12, 1.1), (.34, .12, 1.3))

    with M.prop('EngBeacon', 'Pad') as s, surf(s, 'DarkSteel'):
        # warning beacon: red light, amber light and a pair of horns on a pole, its switch box at the foot
        with surf(s, 'Concrete'):
            s.cylinder((0, 0, -.2), (0, 0, .15), .3, 8)
        with surf(s, 'GreyPaint'):
            s.cylinder((0, 0, .15), (0, 0, 4.4), .07, 8, r1=.06)
            s.box((.07, -.15, .9), (.22, .15, 1.3))
            s.box((-.3, -.04, 4.1), (.3, .04, 4.18))                 # cross arm
        with surf(s, 'RedLamp'):
            s.cylinder((0, 0, 4.4), (0, 0, 4.72), .14, 10, r1=.1)
        with surf(s, 'DarkSteel'):
            s.cylinder((0, 0, 4.36), (0, 0, 4.42), .16, 10)
        with surf(s, 'OrangePaint'):
            s.cylinder((.24, 0, 4.18), (.24, 0, 4.36), .09, 8, r1=.07)
        for sg in (-1, 1):                                           # horns
            s.cylinder((-.22, .03 * sg, 4.0), (-.26 + .1, .32 * sg, 3.86), .05, 8, r1=.17)
        with surf(s, 'YellowPaint'):
            s.box((-.1, -.1, .15), (.1, .1, .5))

    with M.prop('EngSmall', 'Pad') as s, surf(s, 'BlueSteel'):
        # small engine firing along +x from a thrust frame (Glenn's test cell): base plate, a stiff table, a
        # tripod of tubes to the thrust ring, the engine on it, feed lines with valves
        with surf(s, 'DarkSteel'):
            s.box((-.55, -.5, 0), (.75, .5, .06))
        s.box((-.5, -.12, .06), (-.3, .12, .95))                       # thrust post
        s.box((-.55, -.4, .95), (-.25, .4, 1.55))                      # thrust plate
        for sy in (-1, 1):
            s.beam((-.45, .42 * sy, .06), (-.3, .3 * sy, 1.3), .07, .07, up=(1, 0, 0))
            s.beam((.6, .4 * sy, .06), (-.2, .25 * sy, 1.15), .06, .06, up=(1, 0, 0))
        with surf(s, 'Plate'):
            s.tube((-.25, 0, 1.25), (-.2, 0, 1.25), .33, .2, 8)       # thrust ring
        engine(s, (-.25, 0, 1.25), (1, 0, 0), k=.22, n=8, cut_pumps=True)
        with surf(s, 'Stainless'):
            for sy, z in ((-1, 1.45), (1, 1.4)):
                s.tube_path([(-.4, .55 * sy, .06), (-.4, .55 * sy, z), (-.1, .3 * sy, z), (.05, .1 * sy, 1.32)], .025, 4)
        with surf(s, 'RedPaint'):
            for sy in (-1, 1):
                s.box((-.46, .5 * sy - .06, .75), (-.34, .5 * sy + .06, .87))
                s.cylinder((-.4, .5 * sy, .87), (-.4, .5 * sy, .95), .07, 8)


def bridge_portal(s, p, d, width, height):
    """Two posts and a cross beam carrying a tray across d (unit plan vector), centre p on the ground."""
    side = (-d[1], d[0])
    for sg in (-1, 1):
        q = (p[0] + side[0] * width / 2 * sg, p[1] + side[1] * width / 2 * sg)
        s.box((q[0] - .12, q[1] - .12, p[2]), (q[0] + .12, q[1] + .12, p[2] + height + .3))
    a = (p[0] - side[0] * (width / 2 + .15), p[1] - side[1] * (width / 2 + .15), p[2] + height)
    b = (p[0] + side[0] * (width / 2 + .15), p[1] + side[1] * (width / 2 + .15), p[2] + height)
    s.beam(a, b, .2, .25, up=(0, 0, 1))
