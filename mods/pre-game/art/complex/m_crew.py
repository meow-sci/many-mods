"""Module crew, Astronaut Hall (block-out): floor; training below (centrifuge with a 7 m arm that turns, the round pool
with a sunken module, capsule simulator, treadmills and bikes, the suit-up row); the half-moon upper floor on the west
(bunks, lockers, kitchen and long table, sofas, the portrait wall) and its stair.

Frame: u toward the entrance (south), v to its left (east). The doorway to Mission Control is at about (-9, 24); the
walk from it to the entrance is kept clear."""
import math

import kit
from kit import Module, layout as lay

M = Module('crew')
B = lay.BUBBLES['crew']
C = B.frame
F0 = lay.FLOOR
UZ = 5.0                                     # upper floor
YAW = math.degrees(C.a)
CF = (-20.0, 4.0)                            # centrifuge centre
POOL = (2.0, 8.0, 4.0)
STAIR_U = 20.0

M.slab('Floor', lay.floor_outline('crew'), F0, .75, 'FloorConcrete')

# Upper floor: everything west of v = -8 inside r 29.5, columns under it, a rail on its edge but at the stair.
outline = [(29.5 * math.cos(math.radians(a)), 29.5 * math.sin(math.radians(a))) for a in range(180, 361, 6)]
outline = lay.clip_halfplane(outline, (0, 1), -8.0)
site = [C.site(u, v) for u, v in outline]
M.slab('Upper', site if lay.poly_area(site) > 0 else site[::-1], UZ, .4, 'CarpetTile', tile=24)
umax = math.sqrt(29.5 ** 2 - 64)
with M.piece('UpperFrame', 'WhiteSteel', interior=True) as s:
    for u in (-20, -10, 0, 10, 20):
        for v in (-8.6, -18.0):
            if math.hypot(u, v) < 28.5:
                kit.lsolid(M, s, C, (u - .2, v - .2, F0), (u + .2, v + .2, UZ - .4))
    for a, b in ((-umax, STAIR_U - 1.6), (STAIR_U + 1.6, umax)):
        kit.rail_line(s, kit.lpath(C, [(a, -8.1, UZ), (b, -8.1, UZ)]))
        kit.lcollider(M, C, (a, -8.2, UZ), (b, -8.0, UZ + 1.0))
rise = UZ - F0
run = rise / math.tan(math.radians(32))
M.stair('Stair', kit.lpath(C, [(STAIR_U, -8.0 + run + .3, F0), (STAIR_U, -7.9, UZ)]), 3.0)

# Centrifuge: the hub is fixed; the arm (7 m) with its gondola turns about the hub's axis ('centrifuge').
hub = C.site(*CF)
with M.piece('CentrifugeHub', 'Machines', interior=True) as s:
    s.cyl_z(hub, 1.2, F0, F0 + 3.0, 16)
    M.collider_cylinder((hub[0], hub[1], F0), (hub[0], hub[1], F0 + 3.0), 1.2)
    s.ring(hub, 7.8, 8.0, F0, F0 + 1.0, n=48)
with M.piece('CentrifugeArm', 'Machines', interior=True, moves='centrifuge', pivot=(hub[0], hub[1], F0), axis=(0, 0, 1)) as s:
    kit.lbox(s, C, (CF[0] - .4, CF[1], F0 + 1.8), (CF[0] + .4, CF[1] + 7.0, F0 + 2.4))
    kit.lbox(s, C, (CF[0] - 1.0, CF[1] + 5.6, F0 + 1.0), (CF[0] + 1.0, CF[1] + 7.4, F0 + 2.8))
kit.lcollider(M, C, (CF[0] - 1.0, CF[1] + 5.6, F0 + 1.0), (CF[0] + 1.0, CF[1] + 7.4, F0 + 2.8), building='centrifuge', moves='centrifuge')
# The ring wall round the centrifuge keeps kittens out of the arm's sweep (gap on the doorway side is closed too).
for k in range(16):
    a0, a1 = k * math.tau / 16, (k + 1) * math.tau / 16
    pts = [lay.polar(hub, r, a) for a in (a0, a1) for r in (7.8, 8.0)]
    M.collider_hull([(x, y, z) for x, y in pts for z in (F0, F0 + 1.0)])

# Pool with a sunken module mock-up: a raised rim 1 m high, water level just under it.
pc = C.site(POOL[0], POOL[1])
with M.piece('Pool', 'PaintedWall', interior=True) as s:
    s.ring(pc, POOL[2], POOL[2] + .4, F0, F0 + 1.0, n=40)
    s.cyl_z(pc, POOL[2], F0, F0 + .1, 40)
for k in range(20):
    a0, a1 = k * math.tau / 20, (k + 1) * math.tau / 20
    pts = [lay.polar(pc, r, a) for a in (a0, a1) for r in (POOL[2], POOL[2] + .4)]
    M.collider_hull([(x, y, z) for x, y in pts for z in (F0, F0 + 1.0)])
M.collider_cylinder((pc[0], pc[1], F0), (pc[0], pc[1], F0 + .85), POOL[2])
with M.piece('PoolWater', 'Glass', interior=True, smooth=None) as s:
    s.cyl_z(pc, POOL[2], F0 + .85, F0 + .88, 40)
with M.piece('PoolModule', 'Builds', interior=True) as s:
    s.cylinder((pc[0] - 1.5, pc[1], F0 + .9), (pc[0] + 1.5, pc[1], F0 + .9), .7, 12)

# Capsule simulator, treadmills and bikes, suit-up row under the upper floor.
with M.piece('Simulator', 'Machines', interior=True) as s:
    c = C.site(6.0, -3.0)
    s.cylinder((c[0], c[1], F0), (c[0], c[1], F0 + 2.6), 2.0, 16, r1=1.0)
    M.collider_cylinder((c[0], c[1], F0), (c[0], c[1], F0 + 2.6), 2.0)
with M.piece('Gym', 'Props', interior=True) as s:
    for i in range(4):
        u = -6 + 2.2 * i
        kit.lsolid(M, s, C, (u - .4, -15.0, F0), (u + .4, -13.6, F0 + 1.0))
for i in range(6):
    M.place('Suit', C.site(12 + 1.2 * i, -26.0 + .6 * i, F0), YAW + 90)
for i in range(8):
    M.place('Locker', C.site(-4 + .7 * i, -24.5, F0), YAW + 90)

# Upstairs: bunks, lockers, kitchen and long table, sofas, the portrait wall.
for i in range(6):
    M.place('Bunk', C.site(-22 + 3.2 * (i % 3), -14.0 - 4.0 * (i // 3), UZ), YAW + 90)
for i in range(6):
    M.place('Locker', C.site(-10 + .7 * i, -26.0, UZ), YAW + 90)
with M.piece('Kitchen', 'OakSlats', interior=True) as s:
    kit.lsolid(M, s, C, (4.0, -24.0, UZ), (12.0, -23.2, UZ + .9))
    kit.lsolid(M, s, C, (4.0, -18.0, UZ), (14.0, -17.0, UZ + .75))
for i in range(5):
    for sgn in (-1, 1):
        M.place('Chair', C.site(5 + 2 * i, -17.5 + sgn * 1.0, UZ), YAW - 90 * sgn)
for i, (u, v, yaw) in enumerate(((18, -16, 90), (21, -14, 180), (18, -12, -90))):
    M.place('Sofa', C.site(u, v, UZ), YAW + yaw)
with M.piece('Portraits', 'Signs', interior=True) as s:
    kit.lsolid(M, s, C, (-4.0, -27.4, UZ), (4.0, -27.2, UZ + 2.4))

# Props this module owns.
with M.prop('Locker', 'Props') as s:
    s.box((-.25, -.3, 0), (.25, .3, 1.3))
with M.prop('Bunk', 'Props') as s:
    s.box((-1.4, -.6, 0), (1.4, .6, .3))
    s.box((-1.4, -.6, 1.0), (1.4, .6, 1.3))
with M.prop('Suit', 'Props') as s:
    s.cylinder((0, 0, 0), (0, 0, .7), .22, 10)
    s.cylinder((0, 0, .7), (0, 0, 1.05), .18, 10)

for u, v, z in ((-20, 4, 10), (2, 8, 10), (12, 8, 10), (-10, -16, UZ + 3), (10, -18, UZ + 3), (0, -12, UZ - .6)):
    M.light('point', C.site(u, v, z), range=16, intensity=700, when='indoor')
M.visit('astronaut-hall', 'Astronaut Hall', C.site(20.0, 8.0, F0), YAW + 180)
