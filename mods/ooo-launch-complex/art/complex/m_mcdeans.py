"""The McDEANS stand on Mission Control plaza. Local +X runs to the customer's right, -Y faces the
cart row and Mission Control. The origin is on the paving, directly below the food well's centre.
"""
import math
from contextlib import contextmanager

from kit import Module, layout
import mcdeans_art as art
from mcdeans_sign import marquee

YAW = 233.130102
SITE = layout.Frame((-253, -75), YAW)
PAVING = .010
TOP, WELL = .650, .610
M = Module('mcdeans', zone='grounds')


def site(x, y, z):
    return SITE.site(x, y, z + PAVING)


def solid(pt, size):
    M.collider_box(site(*pt), size, yaw=YAW)


# Trim strips, or a small sample for the plain finishes. These never overlap the lamp swatch.
SWATCH = {'rim': art.RIM, 'gold': (899, 1002, 76, 72), 'bulb': (1920, 1954, 68, 64),
          'steel': art.STEEL, 'post': art.POST, 'trim': art.TRIM, 'cedar': (206, 590, 1640, 99)}


def fit(pts, normal, rect):
    """Project the long axis along the grain, giving even the return faces a full-rank UV."""
    axes = [0, 1, 2]
    axes.remove(max(axes, key=lambda i: abs(normal[i])))
    lo = [min(p[i] for p in pts) for i in range(3)]
    span = [max(p[i] for p in pts) - lo[i] for i in range(3)]
    u, v = sorted(axes, key=lambda i: -span[i])
    x, y, w, h = rect
    width = min(w-20, max(16, span[u]*850))
    height = min(h-20, max(16, span[v]*850))
    return [(x + w/2 + width*((p[u]-lo[u])/span[u]-.5),
             y + h/2 - height*((p[v]-lo[v])/span[v]-.5)) for p in pts]


@contextmanager
def mapped(s, mapper):
    uv = s.bm.loops.layers.uv.verify()
    start = len(s.bm.faces)
    yield
    s.bm.faces.ensure_lookup_table()
    for i in range(start, len(s.bm.faces)):
        f = s.bm.faces[i]
        f.normal_update()
        pts = [lp.vert.co for lp in f.loops]
        cell = mapper(pts, f.normal) if callable(mapper) else mapper
        if isinstance(cell, str):
            cell = fit(pts, f.normal, SWATCH[cell])
        for lp, (u, v) in zip(f.loops, cell, strict=True):
            assert 0 < u < art.SIZE and 0 < v < art.SIZE
            lp[uv].uv = (u / art.SIZE, 1 - v / art.SIZE)


def boards(s, outline, count, low, high, backing=False):
    """One U-shaped course per row. Align the seams, grain and outside mural with the physical planks."""
    def paint(pts, normal):
        if abs(normal.z) > .9:
            return 'cedar'
        at = pts[0]
        if backing:
            if abs(normal.x) > .9:
                return 'cedar'
            region, axis, sign = art.BACKING, 0, 1
        elif at.y < -.22 and normal.y < -.9:
            region, axis, sign = art.FRONT, 0, 1
        elif at.x*normal.x > 1:
            region, axis, sign = art.SIDE, 1, normal.x
        else:
            # Alternate cuts on the unfinished service side.
            return fit(pts, normal, (70 + 53*j, 480 + 108*(j % 4), 1700, 108))
        x, y, w, h = region
        start, end = min(p[axis] for p in pts), max(p[axis] for p in pts)
        return [(x + w/2 + sign*(w-18)*((p[axis]-start)/(end-start)-.5),
                 y + h/count*(j + .5) - (h/count-5)*((p.z-z0)/(z1-z0)-.5)) for p in pts]

    pitch = (high-low)/count
    for j in range(count):
        z1 = high - j*pitch - .0012
        z0 = z1 - pitch + .0024
        with mapped(s, paint):
            s.prism_z(outline, z0, z1)


def footprint(w, front, back, inside, depth):
    return [(-w,front), (w,front), (w,back), (inside,back),
            (inside,depth), (-inside,depth), (-inside,back), (-w,back)]


def casing(s):
    # Five courses of ship-lap over a plinth. The U stays open from the rear.
    boards(s, footprint(1.047,-.229,1.267,.665,.215), 5, .069, .58)
    with mapped(s, 'trim'):
        s.prism_z(footprint(1.055,-.237,1.275,.657,.223), .014, .071)
    with mapped(s, 'rim'):
        s.prism_z(footprint(1.02,-.215,1.26,.675,.206), 0, .017)
    solid((0,0,TOP/2), (2.2,.56,TOP))
    for side in (-1,1):
        x = .855*side
        with mapped(s, 'post'):
            for y in (-.216, 1.26):
                s.box((side*1.031-.031,y-.033,.009), (side*1.031+.031,y+.033,.58))
            s.box((x-.191,1.263,.07), (x+.191,1.285,.579))
        solid((x,.79,TOP/2), (.49,1.02,TOP))


def counter(s):
    # A single continuous pressed surface from the rolled outer edge down to the flat bottom.
    # The clear rectangle at z=.610 is .820 by .340 m. Stock sardines sit directly on it.
    def rect(a, b, radius, z):
        return [(u*(a-radius)+radius*math.cos(t), v*(b-radius)+radius*math.sin(t), z)
                for j,(u,v) in enumerate(((1,1),(-1,1),(-1,-1),(1,-1)))
                for t in [j*math.pi/2+i*math.pi/4 for i in range(3)]]

    def brushed(pts, normal):
        if all(abs(p.z-TOP) < .005 and abs(p.x) < .46 for p in pts) and normal.z > .7:
            return 'steel' if min(p.z for p in pts) > .653 else 'rim'
        if normal.z > .62:
            return [(600 + p.x*520, 1492 - p.y*537) for p in pts]
        return 'steel'

    with mapped(s, brushed):
        s.rings([rect(*row) for row in (
            (1.089,.269,.029,.576), (1.10,.28,.040,.585), (1.10,.28,.040,.642),
            (1.092,.272,.032,TOP), (.457,.217,.041,TOP), (.452,.212,.036,.654),
            (.435,.195,.027,.654), (.427,.187,.019,.647), (.424,.184,.016,.618),
            (.417,.177,.007,WELL))])
    for side in (-1,1):
        x = .855*side
        with mapped(s, 'steel'):
            s.rings([[(x+u*(.245-d), .79+v*(.51-d), z)
                      for u,v in ((1,1),(-1,1),(-1,-1),(1,-1))]
                     for d,z in ((.009,.576), (0,.585), (0,.642), (.008,TOP))])
            # Mounting shoes, bolted to the work surface.
            s.box((.96*side-.078,.03,TOP), (.96*side+.078,.19,.672))
        with mapped(s, 'rim'):
            s.box((.96*side-.061,.049,.67), (.96*side+.061,.171,.74))
            s.box((.96*side-.047,.404,.649), (.96*side+.047,.501,.667))
            for dx in (-.066, .066):
                for y in (.042, .178):
                    s.cyl_z((.96*side+dx, y), .008, .671, .678, 6)


def arrow(s, region, x, z, slope, direction, length):
    a = math.radians(slope)
    c, t = math.cos(a), math.sin(a)
    def pt(u, v, y):
        return (x + u*c - v*t, y, z + u*t + v*c)

    def paint(pts, normal):
        if normal.y > -.95:
            return 'cedar'
        return [(1624 + 831*((p.x-x)*c+(p.z-z)*t)/length,
                 region[1] + 90 - 164*((p.z-z)*c-(p.x-x)*t)/.165) for p in pts]

    with mapped(s, paint):
        h = length/2
        outline = [(-h,-.0825), (h-.081,-.0825), (h,0), (h-.081,.0825), (-h,.0825)]
        # Winding before kit.finish determines which face gets the lettering.
        s.rings([[pt(u*direction,v,y) for u,v in outline[::direction]] for y in (.065,.027)])
    with mapped(s, 'rim'):
        for v in (-.067,.067):
            u = (.96-x+v*t)/c
            s.cylinder(pt(u,v,.028), pt(u,v,.020), .009, 6)


def sign(s):
    # Backing boards rest on the front of the posts. Narrow return lips keep the rain off the edges.
    boards(s, [(-1.134,-.006), (1.134,-.006), (1.134,.062), (-1.134,.062)], 4, 1.531, 2.079, backing=True)
    with mapped(s, 'steel'):
        s.box((-1.158,-.031,2.078), (1.158,.197,2.101))
        s.box((-1.147,-.024,2.050), (1.147,-.004,2.078))
        s.box((-.28,.013,1.514), (.28,.063,1.532))
    with mapped(s, 'trim'):
        s.box((-1.14,-.016,1.515), (1.14,.079,1.555))
    for side in (-1,1):
        x = .96*side
        with mapped(s, 'post'):
            s.box((x-.052,.058,TOP), (x+.052,.162,2.078))
        with mapped(s, 'cedar'):
            s.beam((x,.15,.99), (x,.472,.65), .061, .063)
        solid((x,.11,1.09), (.115,.115,.88))
    solid((0,.015,1.806), (2.28,.194,.58))
    arrow(s, art.QUALITY, .997, 1.293, 9, 1, .729)
    arrow(s, art.SARDINES, 1.04, 1.018, -5.5, -1, .813)
    marquee(s, mapped)


art.draw(layout.TEXTURES)
with M.prop('McDeans', 'McDeans', structure='exterior', distance=180) as mesh:
    casing(mesh)
    counter(mesh)
    sign(mesh)
M.place('McDeans', site(0,0,0), YAW)
# Two gentle pools on the stand itself. The marquee lamps use the night-only emissive mask.
M.light('spot', site(0,.027,1.47), range=4.7, outer=127, inner=80, color=(1,.72,.43), intensity=32, when='night')
M.light('point', site(0,-1.1,1.72), range=4.5, color=(1,.55,.26), intensity=22, when='night')
