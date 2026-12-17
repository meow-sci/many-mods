"""Shared frame, sizes and small helpers of module admin (Mission Control). Frame A: u toward the pad, v to its left,
azimuths from u counter-clockwise; every size from layout.json."""
import math
import random

import kit
import materials
from interior_panels import panel
from kit import layout as lay, L

A = lay.ADMIN
F0 = lay.FLOOR
MZ = L['admin']['mezzanine']
GA = L['admin']['gallery']
RC = L['admin']['reception']
INLAY_U, INLAY_RADIUS = 31.0, 5.5           # centre on the reception axis and outside edge of the brass ring
Z = MZ['z']
TR, TD = MZ['tierRise'], MZ['tierDepth']
SR, SW, SA0, SA1 = lay.stair_arc()
YAW = math.degrees(A.a)
EYE = 1.0                                   # a kitten's eye over the floor it sits or stands on
RNG = random.Random(4207)

SCREEN_CELLS = [n for n, c in materials.CELLS['Screens'].items() if not n.startswith('Ticker') and n != 'ScreenDark']


def site(u, v, z=None):
    return A.site(u, v, z)


def polar(r, az_deg, z=None):
    return A.polar(r, math.radians(az_deg), z)


def lbox(s, lo, hi):
    kit.lbox(s, A, lo, hi)


def lsolid(M, s, lo, hi, collider=True):
    kit.lsolid(M, s, A, lo, hi, collider)


def place(M, prop, u, v, z, yaw=0.0, **kw):
    """Place a prop at frame (u, v, z), yaw in degrees from the frame's u axis."""
    M.place(prop, A.site(u, v, z), YAW + yaw, **kw)


def axes(yaw_deg):
    """Site unit vectors of a local x (forward) and y (left) turned yaw degrees from u."""
    a = A.a + math.radians(yaw_deg)
    return (math.cos(a), math.sin(a), 0.0), (-math.sin(a), math.cos(a), 0.0)


def ybox(s, c, size, yaw=0.0, collider=None, M=None):
    """Box of full size (along local x, y, z) centred at site point c, turned yaw degrees from u."""
    ex, ey = axes(yaw)
    sx, sy, sz = size
    s.obox(c, lay.mul(ex, sx / 2), lay.mul(ey, sy / 2), (0, 0, sz / 2))
    if collider:
        M.collider_box(c, size, yaw=YAW + yaw)


def local_pt(origin, yaw_world_deg, p):
    """Site point of a prop-local point p (x forward, y left, z up) for a prop placed at origin with world yaw."""
    a = math.radians(yaw_world_deg)
    c, s_ = math.cos(a), math.sin(a)
    return (origin[0] + p[0] * c - p[1] * s_, origin[1] + p[0] * s_ + p[1] * c, origin[2] + p[2])


def local_vec(yaw_world_deg, d):
    a = math.radians(yaw_world_deg)
    c, s_ = math.cos(a), math.sin(a)
    return (d[0] * c - d[1] * s_, d[0] * s_ + d[1] * c, d[2])


def lit_panel(s, cell, origin, yaw_world, centre, width, half_up):
    """The picture on a monitor or console. The housing and bezel belong to the prop."""
    panel(s, cell, local_pt(origin, yaw_world, centre), local_vec(yaw_world, (0, width / 2, 0)), local_vec(yaw_world, half_up))


def screen_box(s, cell, c, w, h, yaw, t=.04, **kw):
    """Flat screen of w x h centred at site point c, its face toward local +x of yaw (degrees from u)."""
    ex, ey = axes(yaw)
    with s.cell(cell, axis=ex, **kw):
        s.obox(c, lay.mul(ex, t / 2), lay.mul(ey, w / 2), (0, 0, h / 2))


def ring_pts(c_site, r, a0, a1, n, z=None):
    """Points on a circle about site point c_site, site angles a0..a1 (radians)."""
    return [(c_site[0] + r * math.cos(a0 + (a1 - a0) * i / n), c_site[1] + r * math.sin(a0 + (a1 - a0) * i / n)) +
            ((z,) if z is not None else ()) for i in range(n + 1)]


def ring_hull_colliders(M, c_site, r0, r1, a0, a1, z0, z1, step=math.radians(6)):
    """A ring sector (site angles) as convex hull colliders in chunks."""
    n = max(1, math.ceil(abs(a1 - a0) / step))
    for i in range(n):
        b0, b1 = a0 + (a1 - a0) * i / n, a0 + (a1 - a0) * (i + 1) / n
        pts = []
        for b in (b0, (b0 + b1) / 2, b1):
            for r in (r0, r1):
                for z in (z0, z1):
                    pts.append((c_site[0] + r * math.cos(b), c_site[1] + r * math.sin(b), z))
        M.collider_hull(pts)
