"""TheDish_BackStructure: 30 trussed ribs, ring girders, purlin lattice, trussed rim, outer wire mesh, leg trusses."""
import math

import numpy as np

import params as P
from geo import TILE, V, Builder, beam, box, frame, handrail, poly, polytube, rotz, tube, unit

TUBE = 'Steel_Tube'
MESH = 'Steel_Mesh'
N = P.N_RIBS
BAY = 2 * math.pi / N
# radii of the purlin rings / top chord nodes
TOP = [8.5, 13.2, 16.5, 19.8, 22.4, 25.0, 27.15, 29.3, 30.7, 32.0]
D_TOP = -0.34          # rib top chord centre below the reflecting surface
D_PURLIN = -0.20       # purlin lattice layer
R_INNER_RIM = 30.7


def az(i):
    """Azimuth of rib i (halves are the intermediate radials). Legs and the lift leg sit mid-bay."""
    return i * BAY + math.radians(6)


def top(r, i, off=D_TOP):
    return np.array(P.surf(r, az(i), off))


def bot(k, i):
    r, z = P.RIB_BOT[k]
    a = az(i)
    return V(r * math.cos(a), r * math.sin(a), P.VERTEX_Z + z)


def build():
    b = Builder('TheDish_BackStructure', (0, 0, P.AXIS_Z), default_uv=TILE)
    ribs(b)
    ring_girders(b)
    purlins(b)
    rim(b)
    mesh(b)
    leg_trusses(b)
    channel(b)
    rim_platform(b)
    rim_details(b)
    return b


def ribs(b):
    for i in range(N):
        # top chord (hidden inside r < 8.5 by the hub cone)
        pts = [top(r, i) for r in TOP]
        pts[-1] = top(32.0, i, -0.12)
        polytube(b, pts, 0.075, TUBE, 8)
        # bottom chord
        bots = [bot(k, i) for k in range(5)]
        end = top(32.0, i, -0.12)
        polytube(b, bots[:3], 0.095, TUBE, 8)
        polytube(b, bots[2:] + [end], 0.075, TUBE, 8)
        # web: verticals at the ring girders, diagonals between
        for k, r in ((1, 13.2), (2, 19.8), (3, 25.0), (4, 29.3)):
            tube(b, bots[k], top(r, i), 0.055, TUBE, 6)
        zig = [bots[0], top(8.5, i, -0.6), bots[1], top(16.5, i), bots[2], top(22.4, i), bots[3], top(27.15, i),
               bots[4], top(30.7, i)]
        for p0, p1 in zip(zig, zig[1:]):
            tube(b, p0, p1, 0.055, TUBE, 6)
        # second strut from the hub mid-height to the first node (struts converging on the hub)
        a = az(i)
        hubmid = V(P.HUB_R * math.cos(a), P.HUB_R * math.sin(a), P.VERTEX_Z - 3.1)
        tube(b, hubmid, bots[1], 0.05, TUBE, 6)
        # node gussets
        for k in range(1, 5):
            node_plate(b, bots[k], a, 0.42)


def node_plate(b, p, a, s):
    """Small gusset plate in the rib plane at a truss node."""
    er = V(math.cos(a), math.sin(a), 0)
    t = V(-math.sin(a), math.cos(a), 0)
    m = frame(p, er, V(0, 0, 1), -t)
    b.push(m)
    box(b, (0, 0.12, 0), (s, s * 0.9, 0.03), 'Steel_Plate', uv=TILE)
    b.pop()


def ring_girders(b):
    for k, r in ((1, 13.2), (2, 19.8), (3, 25.0), (4, 29.3)):
        for i in range(N):
            b0, b1 = bot(k, i), bot(k, i + 1)
            tm = top(r, i + 0.5, D_TOP)
            tube(b, b0, b1, 0.065, TUBE, 8)
            tube(b, b0, tm, 0.045, TUBE, 6)
            tube(b, tm, b1, 0.045, TUBE, 6)
            # top ring chord through the mid-bay node
            polytube(b, [top(r, i), tm, top(r, i + 1)], 0.06, TUBE, 6)
            # lower horizontal X between ring bottom chords of neighbouring rings (sparse wind bracing)
            if k < 4 and i % 2 == 0:
                tube(b, b0, bot(k + 1, i + 1), 0.04, TUBE, 6)
                tube(b, b1, bot(k + 1, i), 0.04, TUBE, 6)


RINGS = [8.5, 10.07, 11.63, 13.2, 14.85, 16.5, 18.15, 19.8, 21.1, 22.4, 23.7, 25.0, 26.07, 27.15, 28.2, 29.3, 30.7]


def purlins(b):
    """Surface-level lattice: concentric rings, intermediate radials, and the two opposite-hand spirals that draw
    the diamond pattern seen through the back of the dish."""
    for r in RINGS[1:-1]:
        pts = [top(r, i / 2, D_PURLIN) for i in range(2 * N)]
        polytube(b, pts, 0.045, TUBE, 6, closed=True)
    for i in range(N):
        pts = [top(r, i + 0.5, D_PURLIN - 0.03) for r in TOP[1:]]
        pts[-1] = top(32.0, i + 0.5, -0.12)
        polytube(b, pts, 0.05, TUBE, 6)
    # spirals: one hand above the other so the tubes cross without merging
    for r0, r1 in zip(RINGS[:-1], RINGS[1:]):
        step = 1.0 if r1 <= 16.5 else 0.5
        for k in range(int(round(N / step))):
            i0, i1 = k * step, (k + 1) * step
            tube(b, top(r0, i0, D_PURLIN - 0.085), top(r1, i1, D_PURLIN - 0.085), 0.04, TUBE, 5)
            tube(b, top(r0, i1, D_PURLIN - 0.165), top(r1, i0, D_PURLIN - 0.165), 0.04, TUBE, 5)


def rim(b):
    n = 4 * N * 2          # 1.5 degree steps
    da = 2 * math.pi / n
    a0 = math.radians(6)
    outer = [np.array(P.surf(32.0, a0 + j * da, -0.12)) for j in range(n)]
    inner = [np.array(P.surf(R_INNER_RIM, a0 + j * da, -0.12)) for j in range(n)]
    polytube(b, outer, 0.085, TUBE, 8, closed=True)
    polytube(b, inner, 0.06, TUBE, 6, closed=True)
    # zigzag in the surface: 2 triangles per 3 degrees, posts on the radials
    for j in range(0, n, 2):
        tube(b, inner[j], outer[j + 1], 0.036, TUBE, 6)
        tube(b, outer[j + 1], inner[(j + 2) % n], 0.036, TUBE, 6)
        if j % 4 == 0:
            tube(b, inner[j], outer[j], 0.045, TUBE, 6)
    # depth chord under the rim with a V per 6 degrees
    low = [np.array(P.surf(31.2, a0 + (j + 0.5) * 4 * da, -0.7)) for j in range(2 * N)]
    polytube(b, low, 0.055, TUBE, 6, closed=True)
    for j in range(2 * N):
        o0, o1 = outer[(4 * j) % n], outer[(4 * j + 4) % n]
        i0, i1 = inner[(4 * j) % n], inner[(4 * j + 4) % n]
        for p in (o0, o1, i0, i1):
            tube(b, low[j], p, 0.034, TUBE, 6)


def mesh(b):
    """Open galvanised mesh r 27..32: panel edge bars and a sparse wire grid that reads as mesh from afar."""
    nseg = 120
    a0 = math.radians(6)
    # panel edge bars on the 0.75 m ring pitch
    edge_r = [27.02, 27.78, 28.52, 29.26, 30.0]
    for r in edge_r:
        pts = [np.array(P.surf(r, a0 + 2 * math.pi * j / nseg, -0.02)) for j in range(nseg)]
        polytube(b, pts, 0.03, MESH, 6, closed=True)
    # ring wires
    r = 27.02
    wires = []
    while r < 31.9:
        r += 0.247
        if all(abs(r - e) > 0.08 for e in edge_r + [R_INNER_RIM, 32.0]):
            wires.append(r)
    for r in wires:
        pts = [np.array(P.surf(r, a0 + 2 * math.pi * j / nseg, 0.0)) for j in range(nseg)]
        polytube(b, pts, 0.015, MESH, 3, closed=True)
    # radial wires every degree, heavier panel edges every 6 degrees
    for j in range(360):
        a = a0 + math.radians(j)
        heavy = j % 6 == 0
        pts = [np.array(P.surf(rr, a, 0.0 if not heavy else -0.02)) for rr in (27.02, 29.5, 31.95)]
        if heavy:
            polytube(b, pts, 0.03, MESH, 6)
        else:
            polytube(b, pts, 0.015, MESH, 3)


def leg_trusses(b):
    """Under each tripod foot: a short radial truss between the 19.8 and 25.0 rings plus struts to the four
    neighbouring rib nodes."""
    for a in P.LEG_AZ:
        i = (a - math.radians(6)) / BAY          # half-integer: mid-bay
        i0, i1 = math.floor(i), math.floor(i) + 1
        foot = top(P.FOOT_R, i, -0.42)
        tin, tout = top(19.8, i, D_TOP), top(25.0, i, D_TOP)
        bin_, bout = (bot(2, i0) + bot(2, i1)) / 2, (bot(3, i0) + bot(3, i1)) / 2
        polytube(b, [tin, foot, tout], 0.09, TUBE, 8)
        tube(b, bin_, bout, 0.08, TUBE, 8)
        for p in (bin_, bout):
            tube(b, p, foot, 0.07, TUBE, 8)
        tube(b, bin_, tin, 0.055, TUBE, 6)
        tube(b, bout, tout, 0.055, TUBE, 6)
        for k in (2, 3):
            for ii in (i0, i1):
                tube(b, bot(k, ii), foot, 0.065, TUBE, 8)
        for ii in (i0, i1):
            tube(b, top(22.4, ii), foot, 0.055, TUBE, 6)
        # bearing plate under the shoe
        nrm = unit(np.array(P.surf(P.FOOT_R, a, 1.0)) - np.array(P.surf(P.FOOT_R, a, 0.0)))
        er = V(math.cos(a), math.sin(a), 0)
        t = V(-math.sin(a), math.cos(a), 0)
        m = frame(top(P.FOOT_R, i, -0.2), t, np.cross(nrm, t), nrm)
        box(b, (0, 0, 0), (1.1, 1.3, 0.12), 'Steel_Plate', m)


def channel(b):
    """The straight cable and access channel on the back of the dish (high-rim side), ending in a frame near r 24."""
    a = P.LEG_AZ[2]
    i = (a - math.radians(6)) / BAY
    er = V(math.cos(a), math.sin(a), 0)
    t = V(-math.sin(a), math.cos(a), 0)
    p0 = er * (P.HUB_R + 0.1) + V(0, 0, P.VERTEX_Z - 4.4)
    p1 = top(22.6, i, -0.9)
    w = 0.55
    for s in (-1, 1):
        beam(b, p0 + t * w * s, p1 + t * w * s, 0.08, 0.22, 'Steel_Plate')
    L = np.linalg.norm(p1 - p0)
    d = unit(p1 - p0)
    n = int(L / 0.9)
    for k in range(1, n):
        c = p0 + d * (L * k / n)
        tube(b, c - t * w, c + t * w, 0.03, TUBE, 5)
    # dark cable bundle in the channel
    beam(b, p0 + V(0, 0, 0.1), p1 + V(0, 0, 0.1), 0.9, 0.1, 'Steel_WhiteTray')
    beam(b, p0 + V(0, 0, 0.02), p1 + V(0, 0, 0.02), 0.3, 0.08, 'Steel_DarkCable')
    # hangers up to the purlins
    for k in range(2, n, 3):
        c = p0 + d * (L * k / n)
        r = math.hypot(c[0], c[1])
        if r > 8.6:
            for s in (-1, 1):
                tube(b, c + t * w * s, top(r, i, D_PURLIN) + t * w * s, 0.028, TUBE, 5)
    # end frame
    f0, f1 = top(22.6, i, -0.75), top(25.2, i, -0.75)
    hw = 1.5
    loop = [f0 - t * hw, f0 + t * hw, f1 + t * hw, f1 - t * hw]
    polytube(b, loop, 0.07, 'Steel_Plate', 6, closed=True)
    polytube(b, [(f0 + f1) / 2 - t * hw, (f0 + f1) / 2 + t * hw], 0.05, 'Steel_Plate', 6)
    for q in loop:
        r = math.hypot(q[0], q[1])
        aa = math.atan2(q[1], q[0])
        tube(b, q, np.array(P.surf(r, aa, D_PURLIN)), 0.04, TUBE, 6)


def rim_platform(b):
    """Access gangway hung under the low rim at the lift leg, with steps up the mesh to the solid surface."""
    a = P.LEG_AZ[0]
    er = V(math.cos(a), math.sin(a), 0)
    t = V(-math.sin(a), math.cos(a), 0)
    nrm = unit(np.array(P.surf(31.0, a, 1.0)) - np.array(P.surf(31.0, a, 0.0)))
    along = np.cross(t, nrm)          # up the dish slope, outward
    if np.dot(along, er) < 0:
        along = -along
    c = np.array(P.surf(29.7, a, -1.25))
    m = frame(c, t, along, nrm)
    b.push(m)
    W, L = 3.2, 2.6
    box(b, (0, 0, 0), (W, L, 0.05), 'Steel_Grating')
    for x in (-W / 2, 0, W / 2):
        beam(b, (x, -L / 2, -0.12), (x, L / 2, -0.12), 0.08, 0.18, 'Steel_Plate', up=(0, 0, 1))
    for y in (-L / 2, 0, L / 2):
        beam(b, (-W / 2, y, -0.12), (W / 2, y, -0.12), 0.08, 0.18, 'Steel_Plate', up=(0, 0, 1))
    handrail(b, [(-W / 2, -L / 2, 0), (-W / 2, L / 2, 0), (W / 2, L / 2, 0), (W / 2, -L / 2, 0)], TUBE, h=1.1,
             r=0.028, n=5, up=(0, 0, 1))
    # hangers to the rim truss
    for x in (-W / 2, W / 2):
        for y in (-L / 2, L / 2):
            tube(b, (x, y, 0), (x * 0.9, y * 0.55 + 0.3, 1.1), 0.04, TUBE, 6)
        tube(b, (x, -L / 2, 0), (x, L / 2 * 0.6, 1.1), 0.035, TUBE, 6)
    b.pop()
    # steps on the mesh from the rim to the edge of the solid surface, with handrails
    w = 0.9
    rs = np.arange(31.6, 26.6, -0.42)
    for r in rs:
        p = np.array(P.surf(r, a, 0.06))
        mm = frame(p, t, er, V(0, 0, 1))
        box(b, (0, 0, 0), (w, 0.26, 0.035), 'Steel_Grating', mm)
    for s in (-1, 1):
        pts = [np.array(P.surf(r, a, 0.04)) + t * (w / 2 + 0.03) * s for r in (31.7, 30.0, 28.3, 26.7)]
        polytube(b, pts, 0.035, 'Steel_Plate', 5)
        handrail(b, pts, TUBE, h=1.0, r=0.026, n=5, post_every=1.4)


def rim_details(b):
    """Rim lights on the leg azimuths and the anemometer mast."""
    for a in (math.radians(90), math.radians(-30), math.radians(210), math.radians(-90), math.radians(30), math.radians(150)):
        p = np.array(P.surf(32.0, a, 0.0))
        tube(b, p, p + V(0, 0, 0.55), 0.03, TUBE, 5)
        box(b, tuple(p + V(0, 0, 0.62)), (0.16, 0.16, 0.16), 'Steel_Lamp')
    a = math.radians(48)
    p = np.array(P.surf(32.0, a, 0.0))
    tube(b, p, p + V(0, 0, 2.4), 0.035, TUBE, 6, caps=(False, True))
    er = V(math.cos(a), math.sin(a), 0)
    t = V(-math.sin(a), math.cos(a), 0)
    tube(b, p + V(0, 0, 2.2) - t * 0.5, p + V(0, 0, 2.2) + t * 0.5, 0.025, TUBE, 5, caps=(True, True))
    for s in (-1, 1):
        tube(b, p + V(0, 0, 2.2) + t * 0.5 * s, p + V(0, 0, 2.55) + t * 0.5 * s, 0.025, TUBE, 5, caps=(False, True))
        tube(b, p + V(0, 0, 2.55) + t * 0.5 * s, p + V(0, 0, 2.6) + t * 0.5 * s, 0.09, TUBE, 6, caps=(True, True))
    box(b, tuple(p + V(0, 0, 0.9) + er * 0.12), (0.3, 0.3, 0.4), 'Steel_Plate')
