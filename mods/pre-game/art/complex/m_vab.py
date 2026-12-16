"""Module vab (block-out): floor, the railway gallery at deck height on three sides with two stairs, work decks drawn
back clear of the craft, two bridge cranes under the crown, the parked door leaves, shop floor (stages on cradles, an
engine on a stand, tool cribs, hazard lines) and the design station.

Frame: u along the rail axis (8 degrees, toward the opening), v to its left (north), origin at the VAB centre."""
import math

import kit
from kit import Module, layout as lay, L

M = Module('vab')
V = lay.VAB
B = lay.BUBBLES['vab']
G = L['vab']['gallery']
F0, D = lay.FLOOR, lay.DECK
GI, GO, GW = G['inner'], G['outer'], G['west']
U_EAST = 14.0                                        # east end of the side galleries
STAIR_U, STAIR_W = 4.0, 3.0

lay_floor = lay.floor_outline('vab')
M.slab('Floor', lay_floor, F0, .75, 'FloorConcrete')

# Gallery: side strips and the west strip, deck 0.4 m, columns, hand rails on the outer edges.
strips = [((-GO, GI, D - .4), (U_EAST, GO, D)), ((-GO, -GO, D - .4), (U_EAST, -GI, D)), ((-GO, -GI, D - .4), (GW, GI, D))]
with M.piece('Gallery', 'Grating', interior=True) as s:
    for lo, hi in strips:
        kit.lsolid(M, s, V, lo, hi)
with M.piece('GalleryFrame', 'GreySteel', interior=True) as s:
    for u in (-GO + .5, -6.0, 3.0, U_EAST - .5):
        for v in (GI + 1.0, GO - .5, -GI - 1.0, -GO + .5):
            kit.lsolid(M, s, V, (u - .25, v - .25, F0), (u + .25, v + .25, D - .4))
    for v in (-6.0, 6.0):
        kit.lsolid(M, s, V, (-GO + .25, v - .25, F0), (-GO + .75, v + .25, D - .4))
    # rails: outer edges, east ends and the west edge, open where the stairs arrive
    for sgn in (-1, 1):
        a, b = STAIR_U - STAIR_W / 2 - .1, STAIR_U + STAIR_W / 2 + .1
        for u0, u1 in ((-GO, a), (b, U_EAST)):
            kit.rail_line(s, kit.lpath(V, [(u0, sgn * (GO - .05), D), (u1, sgn * (GO - .05), D)]))
            lo, hi = sorted((sgn * (GO - .15), sgn * (GO + .05)))
            kit.lcollider(M, V, (u0, lo, D), (u1, hi, D + 1.0))
        kit.rail_line(s, kit.lpath(V, [(U_EAST - .05, sgn * GI, D), (U_EAST - .05, sgn * GO, D)]))
        lo, hi = sorted((sgn * GI, sgn * GO))
        kit.lcollider(M, V, (U_EAST - .15, lo, D), (U_EAST + .05, hi, D + 1.0))
    kit.rail_line(s, kit.lpath(V, [(-GO + .05, -GO, D), (-GO + .05, GO, D)]))
    kit.lcollider(M, V, (-GO - .05, -GO, D), (-GO + .15, GO, D + 1.0))

# Stairs from the floor to the gallery's outer edges, with a landing half way.
rise = D - F0
run = rise / 2 / math.tan(math.radians(30))
for sgn, name in ((-1, 'StairSouth'), (1, 'StairNorth')):
    v0 = sgn * GO
    path = [(STAIR_U, sgn * (GO + 2 * run + 2.0), F0), (STAIR_U, sgn * (GO + run + 2.0), F0 + rise / 2),
            (STAIR_U, sgn * (GO + run), F0 + rise / 2), (STAIR_U, sgn * (GO - .2), D)]
    M.stair(name, kit.lpath(V, path), STAIR_W)
    lo, hi = sorted((sgn * (GO + run), sgn * (GO + run + 2.0)))
    with M.piece(name, 'GreySteel', interior=True) as s:     # landing posts
        kit.lbox(s, V, (STAIR_U - 1.4, lo, F0), (STAIR_U - 1.1, lo + .3, F0 + rise / 2))
        kit.lbox(s, V, (STAIR_U + 1.1, lo, F0), (STAIR_U + 1.4, lo + .3, F0 + rise / 2))

# Work decks on the side walls, drawn back clear of the craft.
with M.piece('WorkDecks', 'GreySteel', interior=True) as s:
    for z in (24, 44, 64, 84):
        r = B.r_at(z) - 2.0
        vmax = math.sqrt(r * r - 10 * 10)
        for sgn in (-1, 1):
            lo, hi = sorted((sgn * 16.0, sgn * vmax))
            kit.lsolid(M, s, V, (-10, lo, z - .5), (10, hi, z))
            kit.rail_line(s, kit.lpath(V, [(-10, sgn * 16.1, z), (10, sgn * 16.1, z)]))
            kit.lcollider(M, V, (-10, min(sgn * 16.0, sgn * 16.2), z), (10, max(sgn * 16.0, sgn * 16.2), z + 1.0))

# Two bridge cranes under the crown; the stacked door leaves parked inside the opening's head.
with M.piece('Cranes', 'Machines', interior=True) as s:
    zc = 127.0
    r = B.r_at(zc + 2) - 1.5
    for u in (-7.0, 7.0):
        vmax = math.sqrt(r * r - u * u)
        for v0, v1 in ((-vmax, 0.0), (0.0, vmax)):
            kit.lbox(s, V, (u - 1.0, v0, zc), (u + 1.0, v1, zc + 2.0))
        kit.lbox(s, V, (u - 1.5, -2.0, zc - 1.6), (u + 1.5, 2.0, zc))
    kit.lbox(s, V, (16.0, -10.0, 124.8), (19.0, 10.0, 130.0))

# Shop floor: stages on cradles, an engine on a stand, tool cribs, hazard lines round the rails.
with M.piece('Stages', 'Builds', interior=True) as s:
    for sgn in (-1, 1):
        a, b = V.site(-24, sgn * 22, F0 + 3.0), V.site(-14, sgn * 22, F0 + 3.0)
        s.cylinder(a, b, 2.2, 16)
        M.collider_box(V.site(-19, sgn * 22, F0 + 2.6), (10.0, 4.4, 5.2), yaw=math.degrees(V.a))
    s.cylinder(V.site(-24, 0, F0 + 1.2), V.site(-24, 0, F0 + 4.6), 1.4, 16, r1=.6)
    M.collider_box(V.site(-24, 0, F0 + 2.3), (3.0, 3.0, 4.6), yaw=math.degrees(V.a))
with M.piece('Cradles', 'GreySteel', interior=True) as s:
    for sgn in (-1, 1):
        for u in (-22, -16):
            kit.lbox(s, V, (u - .4, sgn * 22 - 2.0, F0), (u + .4, sgn * 22 + 2.0, F0 + 1.2))
    kit.lbox(s, V, (-25.5, -1.5, F0), (-22.5, 1.5, F0 + 1.2))
    for sgn in (-1, 1):
        kit.lsolid(M, s, V, (-31, sgn * 8 - 2, F0), (-27, sgn * 8 + 2, F0 + 2.4))
with M.piece('HazardLines', 'HazardStripe', interior=True, shadow=False) as s:
    for sgn in (-1, 1):
        for u0, u1 in ((-12.3, 11.0), (11.0, 35.0)):
            kit.lbox(s, V, (u0, sgn * 11.15 - .1, F0), (u1, sgn * 11.15 + .1, F0 + .01))

# Design station beside the south stair: desk and big screen; a kitten opens the vehicle editor here.
ds = (STAIR_U + 4.5, -(GO + 2 * run - 1.0))
with M.piece('DesignStation', 'Props', interior=True) as s:
    kit.lsolid(M, s, V, (ds[0] - .5, ds[1] - 1.2, F0), (ds[0] + .5, ds[1] + 1.2, F0 + .5))
    kit.lbox(s, V, (ds[0] - .65, ds[1] - 1.4, F0 + .5), (ds[0] - .5, ds[1] + 1.4, F0 + 2.0))
M.interactable('design-station', 'box', V.site(ds[0], ds[1], F0 + .8), (1.4, 2.8, 1.6), math.degrees(V.a))
M.place('Chair', V.site(ds[0] + 1.0, ds[1], F0), math.degrees(V.a) + 180)

# Props on the shop floor.
for i, (u, v) in enumerate([(-28, 14), (-29, -14), (20, 24), (22, -22), (-10, 26), (24, 18)]):
    M.place('ToolChest', V.site(u, v, F0), math.degrees(V.a) + 30 * i)
for i, (u, v) in enumerate([(16, 12.2), (16, -12.2), (24, 12.2), (24, -12.2), (30, 12.2), (30, -12.2)]):
    M.place('Cone', V.site(u, v, F0), 0)
for i, (u, v) in enumerate([(-27, 4), (-27, 5), (-26, -5), (-20, 27)]):
    M.place('Barrel', V.site(u, v, F0), 20 * i)
for i, (u, v) in enumerate([(-30, 2), (-30, -2), (-29.5, -0.5), (18, 26), (19, 27)]):
    M.place('Crate', V.site(u, v, F0), 15 * i)
for u, v in ((-6, 30), (-6, -30), (10, 31), (10, -31)):
    M.place('Extinguisher', V.site(u, v, F0), math.degrees(V.a))
M.place('Extinguisher', V.site(-6, 16.5, D), math.degrees(V.a))

# Props this module owns.
with M.prop('ToolChest', 'Props') as s:
    s.box((-.3, -.45, 0), (.3, .45, .7))
with M.prop('Cone', 'Props') as s:
    s.cylinder((0, 0, 0), (0, 0, .45), .15, 8, r1=.02)
with M.prop('Barrel', 'Props') as s:
    s.cylinder((0, 0, 0), (0, 0, .58), .25, 10)
with M.prop('Crate', 'Props') as s:
    s.box((-.4, -.4, 0), (.4, .4, .6))
with M.prop('Extinguisher', 'Props') as s:
    s.cylinder((0, 0, 0), (0, 0, .4), .08, 8)

# Light, visit places.
for z, r in ((30, 20), (70, 18), (110, 12)):
    for k in range(4):
        M.light('point', B.point(V.a + math.pi / 4 + k * math.pi / 2, z, -6), range=45, intensity=6000, when='indoor')
for sgn in (-1, 1):
    M.light('point', V.site(0, sgn * 14, D + 4), range=16, intensity=600, when='indoor')
M.visit('vab-floor', 'VAB floor', V.site(-6, -24, F0), math.degrees(V.a) + 90)
M.visit('vab-gallery', 'VAB gallery', V.site(-8, -14, D), math.degrees(V.a) + 90)
