"""Module science, Science Center (block-out): floor, the 22 x 16 m glass clean room under a small gantry crane with three
builds, workbenches and tool chests, the instrument lab (racks, fume hoods), the vacuum chamber, the red-sand test yard
with rocks and the wheel rig, a lecture corner and sample cases.

Frame: u toward the entrance (east), v to its left (north). The doorway to Mission Control is to the north-west: the
strip from it to the clean room's west side is kept clear."""
import math

import kit
from kit import Module, layout as lay

M = Module('science')
B = lay.BUBBLES['science']
S = B.frame
F0 = lay.FLOOR
YAW = math.degrees(S.a)
CU, CV, CL, CW = -2.0, 0.0, 22.0, 16.0               # clean room centre, length (u), width (v)

M.slab('Floor', lay.floor_outline('science'), F0, .75, 'FloorConcrete')

# Clean room: glass walls 3.2 m high, door gaps 2 m wide in the east and west walls; frame posts; the gantry crane.
u0, u1, v0, v1 = CU - CL / 2, CU + CL / 2, CV - CW / 2, CV + CW / 2
with M.piece('CleanRoom', 'Glass', interior=True, smooth=None) as s:
    walls = [((u0, v0), (u1, v0)), ((u0, v1), (u1, v1)),
             ((u0, v0), (u0, -1.0)), ((u0, 1.0), (u0, v1)), ((u1, v0), (u1, -1.0)), ((u1, 1.0), (u1, v1))]
    for a, b in walls:
        kit.glass_wall(M, s, S.site(*a), S.site(*b), F0, F0 + 3.2)
with M.piece('CleanRoomFrame', 'WhiteSteel', interior=True) as s:
    for u in (u0, u1):
        for v in (v0, v1):
            kit.lsolid(M, s, S, (u - .15, v - .15, F0), (u + .15, v + .15, F0 + 7.5))
    for v in (v0, v1):
        kit.lbox(s, S, (u0 - .15, v - .2, F0 + 7.0), (u1 + .15, v + .2, F0 + 7.5))
    kit.lbox(s, S, (CU - .3, v0, F0 + 6.6), (CU + .3, v1, F0 + 7.0))
    kit.lbox(s, S, (CU - .6, -.6, F0 + 5.8), (CU + .6, .6, F0 + 6.6))

# Three builds on stands inside: a rover without wheels, a nearly finished rover, an open probe bus with a folded wing.
with M.piece('Builds', 'Builds', interior=True) as s:
    for (u, v), (lo, hi) in (((CU - 6, -3.5), ((-1.6, -1.0, .7), (1.6, 1.0, 1.7))),
                             ((CU, -3.5), ((-1.6, -1.0, .45), (1.6, 1.0, 1.5))),
                             ((CU + 6, -3.5), ((-1.0, -1.0, 0), (1.0, 1.0, 2.0)))):
        kit.lsolid(M, s, S, (u + lo[0], v + lo[1], F0 + lo[2]), (u + hi[0], v + hi[1], F0 + hi[2]))
    kit.lbox(s, S, (CU + 7.0, -4.4, F0 + .6), (CU + 7.1, -2.6, F0 + 1.8))
with M.piece('Stands', 'GreySteel', interior=True) as s:
    for du in (-1.2, 1.2):
        for dv in (-.8, .8):
            kit.lbox(s, S, (CU - 6 + du - .1, -3.5 + dv - .1, F0), (CU - 6 + du + .1, -3.5 + dv + .1, F0 + .7))
for i, v in enumerate((3.0, 5.0)):
    M.place('Workbench', S.site(CU - 4 + 8 * i, v, F0), YAW)

# Around it: workbenches and tool chests along the north side, labs on the south.
for i in range(5):
    u = -14 + 6 * i
    M.place('Workbench', S.site(u, 12.0, F0), YAW + 180)
    kit.lcollider(M, S, (u - 1.0, 11.6, F0), (u + 1.0, 12.4, F0 + .6))
    M.place('ToolChest', S.site(u + 1.6, 12.2, F0), YAW + 180)
with M.piece('Lab', 'Machines', interior=True) as s:
    for i in range(4):                                   # racks
        u = -14 + 2.2 * i
        kit.lsolid(M, s, S, (u - .5, -14.0, F0), (u + .5, -13.2, F0 + 1.4))
    for i in range(2):                                   # fume hoods
        u = -4 + 3 * i
        kit.lsolid(M, s, S, (u - 1.0, -14.6, F0), (u + 1.0, -13.4, F0 + 1.6))
    c = S.site(10.0, -12.0)                              # vacuum chamber
    s.cylinder((c[0], c[1], F0), (c[0], c[1], F0 + 3.6), 1.8, 20)
    M.collider_cylinder((c[0], c[1], F0), (c[0], c[1], F0 + 3.6), 1.8)
for i in range(3):
    M.place('Rack', S.site(-20 + 1.0 * i, -8.0, F0), YAW + 90)

# Test yard of red sand with rocks and the wheel rig, south-east by the entrance.
yard = [S.site(u, v) for u, v in ((12, -6), (24, -6), (24, -18), (12, -18))]
with M.piece('Yard', 'RedSand', interior=True) as s:
    s.prism_z(yard if lay.poly_area(yard) > 0 else yard[::-1], F0, F0 + .15)
    for k, (u, v, r) in enumerate(((15, -10, .5), (20, -14, .7), (22, -8, .4))):
        c = S.site(u, v)
        s.cyl_z(c, r, F0 + .15, F0 + .15 + r, 7)
with M.piece('Kerb', 'Kerb', interior=True) as s:
    for lo, hi in (((12, -6.15, F0), (24, -5.85, F0 + .3)), ((12, -18.15, F0), (24, -17.85, F0 + .3)),
                   ((11.85, -18, F0), (12.15, -6, F0 + .3)), ((23.85, -18, F0), (24.15, -6, F0 + .3))):
        kit.lsolid(M, s, S, lo, hi)
with M.piece('WheelRig', 'GreySteel', interior=True) as s:
    kit.lsolid(M, s, S, (14.0, -17.0, F0), (20.0, -15.6, F0 + 2.4))

# Lecture corner and sample cases by the doorway side (west), clear of the walk.
for i in range(3):
    for j in range(4):
        M.place('TheatreSeat', S.site(-24 + 1.2 * i, -2 + 1.0 * j, F0), YAW + 180)
with M.piece('Cases', 'Glass', interior=True, smooth=None) as s:
    for v in (8.0, 10.0):
        kit.lsolid(M, s, S, (22.0, v - .6, F0), (23.2, v + .6, F0 + 1.3))

# Props this module owns.
with M.prop('Workbench', 'Props') as s:
    s.box((-1.0, -.4, .55), (1.0, .4, .6))
    for x in (-.9, .9):
        s.box((x - .04, -.35, 0), (x + .04, .35, .55))
with M.prop('Rack', 'Props') as s:
    s.box((-.3, -.4, 0), (.3, .4, 1.3))

for u, v in ((CU - 6, 0), (CU + 6, 0), (-14, 10), (10, 10), (-8, -11), (18, -12)):
    M.light('point', S.site(u, v, F0 + 9), range=16, intensity=800, when='indoor')
M.visit('science', 'Science Center', S.site(17.0, 2.0, F0), YAW + 180)
