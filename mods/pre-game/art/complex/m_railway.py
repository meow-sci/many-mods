"""Module railway (block-out): the slab and two tracks from behind the VAB centre to past the pad, buffer stops,
signals, and the platform with its bogies and two locomotives as moving pieces ('platform').

The platform is built at rest in the VAB (rail distance 0). Its pivot is the point on the rail top between its bogie
groups on the centre line, its yaw the heading there (8 degrees); the game moves pivot and yaw along the rail path."""
import math

import kit
from kit import Module, layout as lay, L

M = Module('railway')
R = L['rail']
P = L['platform']
RAIL = lay.RAIL
TOP = R['topZ']
SLAB_TOP = TOP - .17
HALF = R['trackSpacing'] / 2
G = R['gauge'] / 2
VAB_R = lay.BUBBLES['vab'].floor_r


def offset(s, d, z):
    x, y, h = RAIL.at(s)
    return (x - math.sin(h) * d, y + math.cos(h) * d, z)


# Slab: outside the VAB floor, in 40 m pieces; hull colliders every 8 m.
s_out = math.sqrt(VAB_R ** 2) - .5
width = L['pad']['bay']['width'] - .2
chunks = RAIL.samples(40.0, s_out, RAIL.end)
for i, (a, b) in enumerate(zip(chunks, chunks[1:])):
    ss = RAIL.samples(4.0, a, b)
    path = [offset(t, 0, SLAB_TOP) for t in ss]
    with M.piece(f'Slab{i}', 'CastConcrete') as s:
        s.sweep(path, [(-width / 2, -.75), (width / 2, -.75), (width / 2, 0), (-width / 2, 0)], (0, 0, 1))
for a, b in zip(RAIL.samples(8.0, s_out, RAIL.end), RAIL.samples(8.0, s_out, RAIL.end)[1:]):
    M.collider_hull([offset(t, d, z) for t in (a, b) for d in (-width / 2, width / 2) for z in (SLAB_TOP - .75, SLAB_TOP)])

# Rails: four, flush with the VAB floor inside it.
for name, s0, s1, interior in (('RailsVab', RAIL.start, s_out, True), ('Rails', s_out - .5, RAIL.end, False)):
    for k, (a, b) in enumerate(zip(RAIL.samples(60.0, s0, s1), RAIL.samples(60.0, s0, s1)[1:])):
        ss = RAIL.samples(3.0, a, b)
        with M.piece(f'{name}{k}' if not interior else name, 'RailSteel', interior=interior) as s:
            for track in (-HALF, HALF):
                for g in (-G, G):
                    s.sweep([offset(t, track + g, TOP - .15) for t in ss],
                            [(-.035, 0), (.035, 0), (.035, .15), (-.035, .15)], (0, 0, 1))

# Buffer stops and signals.
with M.piece('Buffers', 'GreySteel') as s:
    for st, sgn in ((RAIL.start + .5, -1), (RAIL.end - .5, 1)):
        x, y, h = RAIL.at(st)
        for track in (-HALF, HALF):
            c = offset(st, track, TOP + .6)
            s.obox(c, (math.cos(h) * .4, math.sin(h) * .4, 0), (-math.sin(h) * 1.4, math.cos(h) * 1.4, 0), (0, 0, .6))
    for st in (VAB_R + 6, RAIL.length - 70):
        c = offset(st, HALF + 4.5, 0)
        s.cylinder(c, (c[0], c[1], 4.5), .12, 8)
        s.box((c[0] - .3, c[1] - .3, 4.0), (c[0] + .3, c[1] + .3, 5.2))
        M.collider_cylinder((c[0], c[1], -.1), (c[0], c[1], 5.2), .3, building='railway')

# The platform, at rest in the VAB.
px, py, ph = RAIL.platform(0.0)
pivot = (px, py, TOP)
F = lay.Frame((px, py), math.degrees(ph))
yaw = math.degrees(ph)
hl, hw, hole = P['length'] / 2, P['width'] / 2, P['flameHole'] / 2
D, U = lay.DECK, P['undersideZ']
with M.piece('PlatformDeck', 'GreySteel', moves='platform', pivot=pivot, yaw=yaw, zone='railway') as s:
    for lo, hi in (((-hl, -hw, U), (-hole, hw, D)), ((hole, -hw, U), (hl, hw, D)),
                   ((-hole, hole, U), (hole, hw, D)), ((-hole, -hw, U), (hole, -hole, D))):
        kit.lbox(s, F, lo, hi)
    for bx in P['bogieX']:                                        # legs down to the bogies
        for by in (-HALF, HALF):
            kit.lbox(s, F, (bx - .9, by - .9, TOP + 1.2), (bx + .9, by + .9, U))
    kit.rail_line(s, [F.site(u, v, D) for u, v in ((-hl + .1, hw - .1), (-hl + .1, -hw + .1))], height=1.0)
with M.piece('PlatformGrate', 'Grating', moves='platform', pivot=pivot, yaw=yaw, zone='railway') as s:
    for i in range(6):
        u = -hole + (i + .5) * 2 * hole / 6
        kit.lbox(s, F, (u - .15, -hole, D - .9), (u + .15, hole, D - .02))
    kit.lbox(s, F, (-hole, -hole, D - .12), (hole, hole, D - .05))
with M.piece('PlatformBogies', 'Machines', moves='platform', pivot=pivot, yaw=yaw, zone='railway') as s:
    for bx in P['bogieX']:
        for by in (-HALF, HALF):
            kit.lbox(s, F, (bx - 1.8, by - 1.4, TOP + .05), (bx + 1.8, by + 1.4, TOP + 1.2))
            for wx in (-1.1, 1.1):
                for g in (-G, G):
                    c = F.site(bx + wx, by + g, TOP + .45)
                    d = F.vec(0, .1)
                    s.cylinder((c[0] - d[0], c[1] - d[1], c[2]), (c[0] + d[0], c[1] + d[1], c[2]), .45, 12)
    # Two small diesel locomotives on the south track, under the deck between the bogies and the flame hole.
    for u0, u1 in ((-6.3, -1.2), (1.2, 6.3)):
        kit.lbox(s, F, (u0, -HALF - 1.3, TOP + .1), (u1, -HALF + 1.3, TOP + 3.4))
        kit.lbox(s, F, (u0 + .4, -HALF - 1.0, TOP + 3.4), (u0 + 1.8, -HALF + 1.0, TOP + 4.4))
# Colliders that ride along: the deck (whole, the grate covers the hole) and the running gear.
kit.lcollider(M, F, (-hl, -hw, D - .6), (hl, hw, D), moves='platform')
for bx in P['bogieX']:
    for by in (-HALF, HALF):
        kit.lcollider(M, F, (bx - 1.8, by - 1.4, TOP + .05), (bx + 1.8, by + 1.4, U), moves='platform')
for u0, u1 in ((-6.3, -1.2), (1.2, 6.3)):
    kit.lcollider(M, F, (u0, -HALF - 1.3, TOP + .1), (u1, -HALF + 1.3, TOP + 4.4), moves='platform')
kit.lcollider(M, F, (-hl + .05, -hw + .05, D), (-hl + .15, hw - .05, D + 1.0), moves='platform')
M.interactable('platform', 'box', F.site(0, 0, D + 1.0), (P['length'], P['width'], 2.0), yaw)
for side in (-1, 1):
    M.light('spot', F.site(-hl + .5, side * (hw - .5), D + 1.0), dir=(*F.vec(1, -side * .3), -.25), range=30, outer=50,
            inner=30, intensity=600, when='night')
