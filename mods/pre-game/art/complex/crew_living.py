"""The upper floor of the Astronaut Hall (module crew): where the astronaut corps lives, in the hall's frame (crew_geo.py).

* A corridor along the balustrade; four bunk rooms behind it (u -26 to -4) with doorways, lockers between them, framed
  crew photographs over the lockers; in the rooms two-tier bunks, each made up differently (blankets, curtains half drawn,
  books, photographs, a toy), a desk, a rug, posters, a lamp.
* The wall of the astronaut corps (facing the dining room): its title, mission patches, crew photographs and a trophy
  shelf.
* Kitchen along the back (counter, sink, hob, fridge, open shelves of mugs, an island with stools) and the long table.
* Common room: sofas round a rug and a low table before a screen, bookshelves, a fish tank, a games table, the telescope
  at the glass and a round cushion in the sun beside it, plants and floor lamps.
"""
import math
import random

from interior_panels import panel
from crew_geo import F0, UZ, Fr, LS, ROOT, C, place, col_box, col_cyl, solid

FRONT = -12.5                       # the bunk rooms' front wall
WALLS = (-22.0, -16.0, -10.0, -4.0)  # their partitions
WALL_H = 2.6
DOORS = (-24.2, -19.0, -13.0, -7.0)
GLASS_R = 29.15                     # the balustrade on the outer curve (keep clear of it)
WARM = (1.0, .82, .62)


def vend(u, margin=0.0):
    return -math.sqrt(max(0.0, (GLASS_R - margin) ** 2 - u * u))


def build(M, kitchen):
    rooms(M)
    corps_wall(M)
    kitchen_and_table(M)
    common_room(M)
    lights(M)


# -- bunk rooms -----------------------------------------------------------------------------------------------------------------------
def rooms(M):
    u_front0 = -math.sqrt(GLASS_R ** 2 - FRONT ** 2) + .3
    with M.piece('RoomWalls', 'PaintedWall', interior=True) as s:
        ls = LS(s)
        # front wall with doorways (1.2 m)
        cuts = [u_front0] + [x for d in DOORS for x in (d - .6, d + .6)] + [WALLS[-1]]
        for a, b in zip(cuts[0::2], cuts[1::2]):
            solid(M, ls, (a, FRONT - .12, UZ), (b, FRONT, UZ + WALL_H))
        for d in DOORS:
            ls.box((d - .6, FRONT - .12, UZ + 1.75), (d + .6, FRONT, UZ + WALL_H))              # over the doorway
        for u in WALLS:
            solid(M, ls, (u - .06, vend(u, .35), UZ), (u + .06, FRONT - .12, UZ + WALL_H))
    with M.piece('RoomTrim', 'WhiteSteel', interior=True) as s:
        ls = LS(s)
        ls.box((u_front0, FRONT - .14, UZ + WALL_H), (WALLS[-1] + .06, FRONT + .02, UZ + WALL_H + .06))
        for u in WALLS:
            ls.box((u - .08, vend(u, .35), UZ + WALL_H), (u + .08, FRONT - .12, UZ + WALL_H + .06))
            ls.box((u - .085, vend(u, .35), UZ), (u + .085, FRONT - .12, UZ + .09))                  # skirting
    with M.piece('RoomRails', 'Props', interior=True, cell='Oak') as s:                            # a timber rail along the walls
        ls = LS(s)
        for u in WALLS:
            ls.box((u - .09, vend(u, .35), UZ + .92), (u + .09, FRONT - .12, UZ + .97))
        for d in DOORS:
            for a in (d - .62, d + .58):
                ls.box((a, FRONT - .15, UZ), (a + .04, FRONT + .03, UZ + 1.79))                 # door frames
            ls.box((d - .62, FRONT - .15, UZ + 1.75), (d + .62, FRONT + .03, UZ + 1.79))
    with M.piece('RoomPlates', 'Signs', interior=True) as s:
        ls = LS(s)
        for d in DOORS:
            with ls.cell('CrewQuarters', axis=(0, 1, 0)):
                ls.box((d - .45, FRONT + .005, UZ + 1.9), (d + .45, FRONT + .02, UZ + 2.12))
    with M.piece('RoomNumbers', 'Props', interior=True, cell='Brass') as s:
        ls = LS(s)
        for k, d in enumerate(DOORS):
            ls.text(str(k + 1), (d + .75, FRONT + .01, UZ + 1.45), (-1, 0, 0), (0, 0, 1), .16, .012)

    # lockers on the corridor side, between the doors; crew photographs over them
    edges = [u_front0 + .2] + [x for d in DOORS for x in (d - .75, d + .75)] + [WALLS[-1] - .2]
    photos = []
    for a, b in zip(edges[0::2], edges[1::2]):
        n = int((b - a) / .38)
        for i in range(n):
            u = a + .19 + i * .38 + ((b - a) - n * .38) / 2
            place(M, 'Locker', ROOT, u, FRONT + .21, UZ, 90)
        if b - a > 1.2:
            photos += [a + (b - a) * (k + .5) / max(1, int((b - a) / .9)) for k in range(max(1, int((b - a) / .9)))]
    with M.piece('Sconces', 'Props', interior=True, cell='PaintedWhiteMetal') as s:              # wall lights over the corridor
        ls = LS(s)
        for u in (-20.5, -15.0, -9.5):
            ls.box((u - .12, FRONT, UZ + 2.15), (u + .12, FRONT + .05, UZ + 2.35))
            with ls.cell('LampGlow', axis=(0, 1, 0)):
                ls.hull([(u + du, FRONT + dv, UZ + z) for du in (-.1, .1) for dv, z in ((.05, 2.17), (.05, 2.33), (.14, 2.2), (.14, 2.3))])
    with M.piece('CorridorPhotos', 'Props', interior=True, cell='DarkWood') as s:
        ls = LS(s)
        for k, u in enumerate(photos):
            z = UZ + 1.62 + (.06 if k % 3 == 1 else 0)
            ls.box((u - .2, FRONT, z), (u + .2, FRONT + .025, z + .3))
            pass
    with M.piece('CorridorPortraits', 'CrewArt', interior=True) as s:
        ls = LS(s)
        for k, u in enumerate(photos):
            z = UZ + 1.62 + (.06 if k % 3 == 1 else 0)
            with ls.cell(f'Portrait{9 + k % 8:02d}' if k % 4 != 3 else f'CrewGroup{1 + k % 6}', axis=(0, 1, 0)):
                ls.box((u - .17, FRONT + .025, z + .03), (u + .17, FRONT + .03, z + .27))
    # a bench and plants along the corridor
    with M.piece('CorridorBench', 'OakSlats', interior=True) as s:
        ls = LS(s)
        for u0 in (-23.0, -11.5):
            ls.box((u0, -9.2, UZ + .27), (u0 + 1.8, -8.85, UZ + .31))
            for u in (u0 + .15, u0 + 1.65):
                ls.box((u - .03, -9.15, UZ), (u + .03, -8.9, UZ + .27))
    for u in (-25.4, -16.0, -4.8):
        place(M, 'Plant', ROOT, u, -9.0, UZ, u * 31)

    rng = random.Random(7)
    blankets = ['FabricBlue', 'FabricRed', 'FabricGreen', 'FabricMustard', 'FabricGrey', 'FabricCharcoal']
    curtains = ['FabricGrey', 'FabricCharcoal', 'FabricBlue']
    # bunks: (u, v, yaw) in the hall frame; x of the prop faces the room
    bunks = [(-22.5, -14.2, 180),
             (-21.5, -14.2, 0), (-21.5, -16.1, 0), (-16.5, -15.0, 180),
             (-15.5, -14.2, 0), (-15.5, -16.1, 0), (-10.5, -14.2, 180),
             (-9.5, -14.2, 0), (-9.5, -16.1, 0), (-4.5, -14.2, 180)]
    with M.piece('BunkLinen', 'Props', interior=True, cell='FabricBlue') as s:
        for k, (u, v, yaw) in enumerate(bunks):
            place(M, 'Bunk', ROOT, u, v, UZ, yaw)
            f = Fr(u, v, yaw)
            ls = LS(s, f)
            for tier, z in enumerate((UZ + .36, UZ + 1.04)):
                with ls.cell(blankets[(k * 2 + tier) % len(blankets)]):
                    y0 = -.38 + rng.uniform(-.06, .1)
                    lump = rng.uniform(.04, .12)
                    ls.hull([(x, y, z + dz) for x in (-.37, .37) for y in (y0, .72) for dz in (0, .04)]
                            + [(rng.uniform(-.2, .2), rng.uniform(.0, .4), z + .04 + lump)]
                            + [(x, y0 - .1, z + .02) for x in (-.36, .36)])
                    ls.box((-.39, y0 - .14, z), (.39, y0 - .04, z + .07))                           # the folded top edge
            # the lower bunk's curtain: drawn on some, open on others
            drawn = rng.choice((0.0, .35, .7, 1.0))
            if drawn > 0:
                with ls.cell(curtains[k % len(curtains)]):
                    n = max(1, int(drawn * 4))
                    for i in range(n):
                        y = -.72 + i * .36 * 1.0
                        ls.box((.42, y, UZ + .3), (.44 + .02 * (i % 2), y + .34, UZ + .82))
            if k % 2 == 0:
                with ls.cell('FabricBlue'):
                    ls.box((.43 + .02, .4, UZ + .3), (.46, .74, UZ + .82))                       # the other curtain, gathered
            # belongings on the head shelf: books, a photograph
            with ls.cell('BookSpines', axis=(1, 0, 0)):
                ls.box((-.38, -.86, UZ + .73), (-.22, -.76, UZ + .86))
            with ls.cell('PhotoFrame', axis=(1, 0, 0), rect=((k * .17) % .3, 0, .7 + (k * .17) % .3, 1)):
                ls.box((-.18, -.84, UZ + .73), (-.16, -.76, UZ + .85))
            # name plate
            with ls.cell('PrintedPaper', axis=(1, 0, 0), rect=(.1, .8, .6, .9)):
                ls.box((.405, -.1, UZ + .67), (.41, .1, UZ + .71))
            if k % 3 == 1:
                place(M, 'CatToy', f, .1, .3, UZ + 1.04 + .06, rng.uniform(0, 360), collider=False)
            if k % 4 == 2:
                place(M, 'Boots', f, .65, -.4, UZ, 90, collider=False)
            if k % 4 == 0:
                place(M, 'Mug', f, -.3, -.86, UZ + .73, collider=False)

    with M.prop('CrewDesk', 'Props', structure='interior', cell='Oak') as s:
        s.box((-.3, -.55, .45), (.3, .55, .48))
        for b in (-.5, .5):
            s.box((-.28, b - .03, 0), (.28, b + .03, .45))
        with s.cell('Corkboard', axis=(-1, 0, 0)):
            s.box((.38, -.5, .9), (.4, .5, 1.5))
        for b, z, name in ((-.3, 1.3, 'PrintedPaper'), (.15, 1.25, 'PhotoFrame'), (.3, 1.05, 'StickyNotes')):
            panel(s, name, (.37, b, z + .01), (0, -.1, 0), (0, 0, .11))

    # in each room: a rug, a desk with a lamp and a chair, a poster, a plant
    for k, (u0, u1) in enumerate(((-26.4, -22.0), (-22.0, -16.0), (-16.0, -10.0), (-10.0, -4.0))):
        uc = (u0 + u1) / 2
        deep = vend(uc, .6)
        with M.piece('RoomRugs', 'Props', interior=True, cell='CarpetEdge') as s:
            ls = LS(s, Fr(uc, (FRONT + deep) / 2 + .5, 0))
            ls.box((-1.0, -1.3, UZ), (1.0, 1.3, UZ + .012))
        if k == 0:
            continue
        dv = max(deep + 1.0, -21.0)
        fr = Fr(u1 - .45, dv, 180)                                   # desk against the room's east wall
        place(M, 'CrewDesk', fr, 0, 0, UZ)
        col_box(M, fr, (-.3, -.55, UZ), (.3, .55, UZ + .48))
        place(M, 'Chair', fr, -.6, .1, UZ, 15 * (k - 2))
        place(M, 'Lamp', fr, .15, -.35, UZ + .48, 160)
        place(M, 'Binder', fr, -.05, .2, UZ + .48, 10 * k)
        place(M, 'Plant', ROOT, u0 + .6, deep + .6, UZ, k * 40)
        # a reading chair by the glass, two wardrobe lockers, a laundry basket, a small rug by each bunk
        place(M, 'Recliner', ROOT, uc - .4, deep + 1.4, UZ, -90 + 25 * (k - 2))
        for i in range(2):
            place(M, 'Locker', ROOT, u0 + .27, -18.6 - .38 * i - k * .4, UZ, 0)
        with M.piece('RoomThings', 'Props', interior=True, cell='Plywood') as s:
            ls = LS(s)
            ls.cyl((u0 + .35, -17.6 - k * .3, UZ), (u0 + .35, -17.6 - k * .3, UZ + .35), .18, 8, r1=.21)    # laundry basket
            with ls.cell(('FabricGreen', 'FabricMustard', 'FabricRed')[k % 3]):
                ls.hull([(u0 + .35 + .15 * math.cos(a), -17.6 - k * .3 + .15 * math.sin(a), UZ + .35 + dz) for a in (0, 1.6, 3.2, 4.7) for dz in (0, .06)])
            with ls.cell('CarpetEdge'):
                for b in (-14.2, -16.1):
                    ls.box((u0 + 1.05, b - .45, UZ), (u0 + 1.55, b + .45, UZ + .01))
        with M.piece('RoomArt', 'CrewArt', interior=True, cell='Portrait01') as s:
            ls = LS(s)
            with ls.cell(('PosterNap', 'PosterTogether', 'PosterHydrate', 'PosterFloat', 'PosterNap')[k], axis=(-1, 0, 0)):
                ls.box((u1 - .075, -15.1, UZ + 1.05), (u1 - .06, -14.5, UZ + 2.25))                   # a poster on the east wall
            with ls.cell(f'Portrait{2 * k + 1:02d}', axis=(-1, 0, 0)):
                ls.box((u1 - .075, -17.85, UZ + 1.45), (u1 - .06, -17.45, UZ + 1.85))                  # the room's two crew
            with ls.cell(f'Portrait{2 * k + 2:02d}', axis=(-1, 0, 0)):
                ls.box((u1 - .075, -17.35, UZ + 1.45), (u1 - .06, -16.95, UZ + 1.85))
            ls2 = LS(s, Fr(u0 + .06, (FRONT + deep) / 2, 0))
            with ls2.cell(f'CrewGroup{k + 1}', axis=(1, 0, 0)):
                ls2.box((0, -.6, UZ + 1.15), (.015, .6, UZ + 1.75))                                   # their crew's picture


# -- the wall of the astronaut corps ------------------------------------------------------------------------------------------------
def corps_wall(M):
    u = WALLS[-1] + .10
    f = Fr(u, -19.0, 0)                                   # a out of the wall (+u), b along it (v)
    with M.piece('CorpsWall', 'Props', interior=True, cell='DarkWood') as s:
        ls = LS(s, f)
        ls.box((-.04, -5.6, UZ + .5), (.03, 5.6, UZ + 2.5))                                       # walnut panel
        with ls.cell('Oak'):
            ls.box((0, -5.0, UZ + 1.02), (.26, 5.0, UZ + 1.06))                                # trophy shelf
            for b in (-4.6, 0, 4.6):
                ls.hull([(.03, b - .02, UZ + 1.02), (.03, b + .02, UZ + 1.02), (.03, b, UZ + .85), (.22, b, UZ + 1.02)])
        for i in range(9):                                                                     # crew photographs, framed
            b = -4.6 + 9.2 * i / 8
            z = UZ + .62
            with ls.cell('BlackPlastic'):
                ls.box((.03, b - .18, z), (.05, b + .18, z + .32))

    with M.piece('CorpsPortraits', 'CrewArt', interior=True) as s2:
        l2 = LS(s2, f)
        for i in range(9):
            b = -4.6 + 9.2 * i / 8
            z = UZ + .62
            with l2.cell(f'Portrait{i + 1:02d}' if i < 8 else 'CrewGroup6', axis=(1, 0, 0)):
                l2.box((.05, b - .15, z + .02), (.055, b + .15, z + .3))
    with M.piece('CorpsWall2', 'Props', interior=True, cell='DarkWood') as s:
        ls = LS(s, f)
        # trophies: cups, a model rocket, a globe, a framed certificate
        for i, b in enumerate((-4.4, -3.2, -2.1, 2.3, 3.4, 4.5)):
            h = .16 + .05 * (i % 3)
            with ls.cell('Brass'):
                ls.lathe([(0, 0), (.04, 0), (.04, .02), (.012, .03), (.012, h * .45), (.05, h * .7), (.055, h), (0, h * .92)],
                         (.13, b, UZ + 1.06), n=8)
            with ls.cell('DarkWood'):
                ls.box((.09, b - .04, UZ + 1.06), (.17, b + .04, UZ + 1.09))
        with ls.cell('PaintedWhiteMetal'):
            ls.cyl((.13, -.6, UZ + 1.06), (.13, -.6, UZ + 1.4), .035, 8)                             # model rocket
            with ls.cell('SafetyRed'):
                ls.cyl((.13, -.6, UZ + 1.4), (.13, -.6, UZ + 1.5), .035, 8, r1=.004)
            with ls.cell('SafetyRed'):
                for t_ in range(3):
                    a = math.tau * t_ / 3
                    ls.prism([(0, 0), (.05, 0), (0, .1)], (.13 + .03 * math.cos(a), -.6 + .03 * math.sin(a), UZ + 1.06),
                             (math.cos(a), math.sin(a), 0), (0, 0, 1), -.003, .003)
        with ls.cell('SafetyBlue'):
            ls.hull([(.13 + .07 * math.sin(t) * math.cos(p), .6 + .07 * math.sin(t) * math.sin(p), UZ + 1.2 + .07 * math.cos(t))
                     for t in (0, .8, 1.6, 2.4, math.pi) for p in (0, 1.3, 2.6, 3.9, 5.2)])                # globe
        with ls.cell('Brass'):
            ls.cyl((.13, .6, UZ + 1.06), (.13, .6, UZ + 1.13), .02, 5)
        with ls.cell('PrintedPaper', axis=(1, 0, 0)):
            ls.box((.05, 1.0, UZ + 1.06), (.07, 1.4, UZ + 1.36))                                    # certificate, leaning
    # the mission patches: the centre's own (module admin's picture atlas), one row per year, and the panel of the crews
    patches = ['PatchWhiskerOne', 'PatchPounce', 'PatchNineLives', 'PatchYarnball', 'PatchTabby', 'PatchCatnip',
               'PatchHighJump', 'PatchMoonbeam']
    with M.piece('CorpsPatches', 'AdminArt', interior=True) as s:
        ls = LS(s, f)
        k = 0
        for row, z in enumerate((UZ + 1.42, UZ + 1.73, UZ + 2.04)):
            n = 8 - (row % 2)
            for i in range(n):
                b = -4.9 + 7.0 * (i + .5 * (row % 2)) / 7.5
                with ls.cell(patches[k % 8], axis=(1, 0, 0)):
                    ls.cyl((.03, b, z + .13), (.045, b, z + .13), .14, 12)
                k += 3
        with ls.cell('StoryPanel3', axis=(1, 0, 0)):
            ls.box((.03, 3.4, UZ + 1.3), (.045, 5.3, UZ + 2.45))
    with M.piece('CorpsTitle', 'Props', interior=True, cell='Brass') as s:
        ls = LS(s, f)
        ls.text('PSSPS  ASTRONAUT CORPS', (.031, 0, UZ + 2.35), (0, 1, 0), (0, 0, 1), .09, .01)
    for i, b in enumerate((-4.0, 1.0, 4.0)):
        place(M, 'Plant', f, .5, b + 1.0, UZ, i * 70)


# -- kitchen and the long table -------------------------------------------------------------------------------------------------------
def kitchen_and_table(M, ):
    v = -25.4                                            # counter front
    u0, u1 = -3.8, 8.4
    with M.piece('KitchenUnits', 'Props', interior=True, cell='Oak') as s:
        ls = LS(s)
        ls.box((u0, v - .42, UZ + .05), (u1 - .8, v, UZ + .55))                                 # base units
        with ls.cell('BlackPlastic'):
            ls.box((u0, v - .4, UZ), (u1 - .8, v - .03, UZ + .05))                              # kick plate
        for k in range(int((u1 - .8 - u0) / .5)):
            a = u0 + .05 + k * .5
            with ls.cell('BrushedSteel'):
                ls.box((a + .2, v, UZ + .45), (a + .28, v + .02, UZ + .47))                       # handles
        with ls.cell('Laminate'):
            ls.box((u0 - .02, v - .44, UZ + .55), (u1 - .78, v + .03, UZ + .59))                  # worktop
        with ls.cell('PaintedWhiteMetal'):
            ls.box((u0, v - .52, UZ), (u1 + .1, v - .42, UZ + 2.1))                              # the back wall
        with ls.cell('Ceramic'):
            ls.box((u0, v - .42, UZ + .59), (u1 - .8, v - .41, UZ + 1.0))                         # tiled splash back
        # open shelves of mugs and jars, wall cupboards
        for z in (UZ + 1.15, UZ + 1.45):
            ls.box((u0 + .2, v - .42, z - .03), (2.4, v - .22, z))
        ls.box((2.6, v - .42, UZ + 1.1), (u1 - .9, v - .12, UZ + 1.65))
        with ls.cell('BrushedSteel'):
            ls.box((3.0, v - .42, UZ + .59), (3.6, v - .05, UZ + .6))                              # sink
            ls.box((3.05, v - .4, UZ + .5), (3.55, v - .07, UZ + .595))
            ls.beam((3.3, v - .38, UZ + .6), (3.3, v - .3, UZ + .78), .025, .025)
            ls.beam((3.3, v - .3, UZ + .78), (3.3, v - .2, UZ + .74), .02, .02)
            ls.box((u1 - .78, v - .42, UZ), (u1 + .05, v + .05, UZ + 1.3))                          # fridge
        with ls.cell('BlackPlastic'):
            ls.box((u1 - .8, v + .05, UZ + .05), (u1 + .03, v + .06, UZ + 1.25))                  # its door seal shadow
            ls.box((5.2, v - .4, UZ + .59), (5.9, v - .04, UZ + .605))                            # hob
            for a in (5.35, 5.75):
                for b in (v - .3, v - .14):
                    with ls.cell('Rubber'):
                        ls.cyl((a, b, UZ + .605), (a, b, UZ + .615), .07, 8)
        with ls.cell('PaintedGreyMetal'):
            ls.hull([(a, b, UZ + 1.4) for a in (5.15, 5.95) for b in (v - .42, v - .1)] + [(a, b, UZ + 1.7) for a in (5.4, 5.7) for b in (v - .42, v - .3)])   # hood
        with ls.cell('BlackPlastic'):
            ls.box((1.2, v - .38, UZ + .59), (1.45, v - .15, UZ + .86))                            # coffee machine
            with ls.cell('Chrome'):
                ls.cyl((.8, v - .25, UZ + .59), (.8, v - .25, UZ + .74), .06, 8)                    # kettle
        with ls.cell('WhitePlastic'):
            ls.box((-1.0, v - .38, UZ + .59), (-.65, v - .12, UZ + .79))                            # microwave
        with ls.cell('Paper'):
            ls.cyl((-1.6, v - .2, UZ + .59), (-1.6, v - .2, UZ + .74), .05, 8)                      # kitchen roll
        with ls.cell('Terracotta'):
            ls.cyl((2.0, v - .22, UZ + .59), (2.0, v - .22, UZ + .65), .12, 8, r1=.15)               # fruit bowl
        with ls.cell('SafetyOrange'):
            for i in range(4):
                ls.hull([(2.0 + .05 * math.cos(i * 1.6) + dx, v - .22 + .05 * math.sin(i * 1.6) + dy, UZ + .67 + dz)
                         for dx, dy, dz in ((-.03, 0, 0), (.03, 0, 0), (0, -.03, 0), (0, .03, 0), (0, 0, -.03), (0, 0, .03))])
        with ls.cell('Ceramic'):
            for i in range(6):
                ls.cyl((-3.4 + i * .18, v - .32, UZ + 1.45), (-3.4 + i * .18, v - .32, UZ + 1.6 + .03 * (i % 2)), .05, 6)   # jars
        # island
        ls.box((0.0, -23.2, UZ), (5.0, -22.6, UZ + .55))
        with ls.cell('Laminate'):
            ls.box((-.1, -23.25, UZ + .55), (5.1, -22.35, UZ + .59))
    for lo, hi in (((u0, v - .52, UZ), (u1 + .1, v + .05, UZ + 1.3)), ((0.0, -23.25, UZ), (5.1, -22.35, UZ + .59))):
        col_box(M, ROOT, lo, hi)
    for i in range(16):                                                                            # the mugs
        z = UZ + 1.15 if i < 9 else UZ + 1.45
        u = u0 + .35 + (i % 9) * .26 + (.1 if i >= 9 else 0)
        place(M, 'Mug', ROOT, u, v - .32, z, 90 + (i * 47) % 60 - 30)
    for (u, b) in ((1.6, -.28), (2.2, -.2), (4.4, -.25)):
        place(M, 'Mug', ROOT, u, v + b, UZ + .59, u * 50)
    for k in range(5):
        place(M, 'Stool', ROOT, .5 + k * 1.0, -21.95, UZ, k * 25)
    place(M, 'Mug', ROOT, 1.0, -22.8, UZ + .59, 20)
    place(M, 'PaperPad', ROOT, 3.3, -22.7, UZ + .59, 80)
    place(M, 'Bin', ROOT, 8.9, -24.4, UZ)
    with M.piece('KitchenSigns', 'Signs', interior=True) as s:
        ls = LS(s)
        with ls.cell('Kitchen', axis=(0, 1, 0)):
            ls.box((-.6, v - .41, UZ + 1.75), (1.6, v - .4, UZ + 2.05))

    # the long table, oak, with twelve chairs; a light gantry over it with three pendants
    tf = Fr(2.2, -18.0, 90)                  # a along v... the table runs along v
    with M.piece('LongTable', 'Props', interior=True, cell='Oak') as s:
        ls = LS(s, tf)
        ls.box((-3.4, -.6, UZ + .44), (3.4, .6, UZ + .48))
        with ls.cell('PaintedWhiteMetal'):
            for a in (-2.9, 0.0, 2.9):
                ls.box((a - .05, -.45, UZ), (a + .05, .45, UZ + .05))
                ls.box((a - .04, -.04, UZ + .05), (a + .04, .04, UZ + .44))
        # what is on it: a laid place, papers, a vase of flowers, a game left half way
        with ls.cell('Ceramic'):
            for a, b in ((-2.4, .3), (-1.0, -.3), (1.8, .32)):
                ls.cyl((a, b, UZ + .48), (a, b, UZ + .49), .1, 10)
            ls.cyl((.4, 0, UZ + .48), (.4, 0, UZ + .66), .05, 8, r1=.035)
        with ls.cell('PrintedPaper', axis=(0, 0, 1)):
            ls.box((-.4, -.35, UZ + .48), (-.1, -.15, UZ + .484))
            ls.box((2.6, .05, UZ + .48), (2.9, .3, UZ + .484))
    col_box(M, tf, (-3.4, -.6, UZ), (3.4, .6, UZ + .48))
    for a in (-2.7, -1.6, -.5, .6, 1.7, 2.8):
        for sg in (-1, 1):
            place(M, 'Chair', tf, a + (.08 if sg > 0 else -.05), sg * .95, UZ, (-90 if sg > 0 else 90) + (a * 37 % 16 - 8))
    place(M, 'Plant', tf, .4, 0, UZ + .66, 0, collider=False, scale=.35)
    with M.piece('TableGantry', 'WhiteSteel', interior=True) as s:
        ls = LS(s, tf)
        for a in (-3.9, 3.9):
            ls.box((a - .05, -.05, UZ), (a + .05, .05, UZ + 2.2))
            ls.box((a - .25, -.25, UZ), (a + .25, .25, UZ + .03))
        ls.box((-3.95, -.05, UZ + 2.15), (3.95, .05, UZ + 2.25))
    for a in (-3.9, 3.9):
        col_box(M, tf, (a - .1, -.1, UZ), (a + .1, .1, UZ + 2.2))
    with M.piece('TablePendants', 'Props', interior=True, cell='PaintedWhiteMetal') as s:
        ls = LS(s, tf)
        for a in (-2.2, 0.0, 2.2):
            with ls.cell('BlackPlastic'):
                ls.cyl((a, 0, UZ + 2.15), (a, 0, UZ + 1.6), .008, 4)
            ls.cyl((a, 0, UZ + 1.6), (a, 0, UZ + 1.42), .06, 10, r1=.22)
            with ls.cell('LampGlow', axis=(0, 0, -1)):
                ls.cyl((a, 0, UZ + 1.43), (a, 0, UZ + 1.42), .2, 10)


# -- common room ----------------------------------------------------------------------------------------------------------------------
def common_room(M):
    cr = Fr(14.0, -15.2, 0)
    with M.piece('CommonRug', 'Props', interior=True, cell='CarpetEdge') as s:
        LS(s, cr).box((-2.2, -2.8, UZ), (2.2, 2.6, UZ + .015))
    place(M, 'Sofa', cr, 0.0, 2.2, UZ, -90)
    place(M, 'Sofa', cr, -2.4, -.2, UZ, 0)
    place(M, 'Sofa', cr, 2.4, -.2, UZ, 180)
    with M.piece('CommonFurniture', 'Props', interior=True, cell='Oak') as s:
        ls = LS(s, cr)
        ls.box((-.7, -.9, UZ + .26), (.7, .5, UZ + .3))                                           # low table
        for a in (-.62, .62):
            for b in (-.82, .42):
                ls.box((a - .03, b - .03, UZ), (a + .03, b + .03, UZ + .26))
        with ls.cell('PrintedPaper', axis=(0, 0, 1)):
            ls.box((-.4, -.3, UZ + .3), (-.1, -.1, UZ + .31))                                     # magazines
            ls.box((.1, -.6, UZ + .3), (.32, -.38, UZ + .305))
        with ls.cell('Ceramic'):
            ls.cyl((.3, .2, UZ + .3), (.3, .2, UZ + .36), .03, 6)
        # media unit and the screen, toward the glass
        with ls.cell('DarkWood'):
            ls.box((-1.6, -4.1, UZ), (1.6, -3.7, UZ + .35))
        with ls.cell('BlackPlastic'):
            ls.box((-1.25, -4.0, UZ + .35), (1.25, -3.92, UZ + 1.25))
            ls.box((-.1, -3.98, UZ + .35), (.1, -3.88, UZ + .42))
        with ls.cell('BookSpines', axis=(0, 1, 0)):
            ls.box((-1.5, -3.69, UZ + .05), (-.4, -3.68, UZ + .3))
    col_box(M, cr, (-1.6, -4.1, UZ), (1.6, -3.7, UZ + 1.25))
    with M.piece('CommonScreen', 'Screens', interior=True) as s:
        with LS(s, cr).cell('OrbitMap', axis=(0, 1, 0)):
            LS(s, cr).box((-1.2, -3.92, UZ + .4), (1.2, -3.91, UZ + 1.2))

    # bookshelves against the dining side
    bf = Fr(9.6, -20.5, 0)                     # a into the room (+u), b along v
    with M.piece('Bookshelves', 'Props', interior=True, cell='Oak') as s:
        ls = LS(s, bf)
        ls.box((-.3, -2.4, UZ), (-.27, 2.4, UZ + 1.7))
        for b in (-2.4, -.8, .8, 2.4):
            ls.box((-.3, b - .02, UZ), (.02, b + .02, UZ + 1.7))
        for z in (0.0, .42, .84, 1.26, 1.66):
            ls.box((-.3, -2.4, UZ + z), (.02, 2.4, UZ + z + .03))
        rng = random.Random(11)
        for z in (.03, .45, .87, 1.29):
            for k in range(3):
                b0 = -2.36 + k * 1.6
                fill = rng.uniform(.55, .95)
                with ls.cell('BookSpines', axis=(1, 0, 0), rect=(0, 0, 1, 1)):
                    ls.box((-.25, b0, UZ + z), (-.02, b0 + 1.5 * fill, UZ + z + .3))
                if rng.random() < .4:
                    with ls.cell(rng.choice(('SafetyBlue', 'Ceramic', 'Brass', 'Terracotta'))):
                        ls.cyl((-.12, b0 + 1.52 * fill + .07, UZ + z), (-.12, b0 + 1.52 * fill + .07, UZ + z + .14), .05, 6)
    col_box(M, bf, (-.3, -2.4, UZ), (.02, 2.4, UZ + 1.7))

    # fish tank on its stand, by the balustrade east of the stair
    ft = Fr(24.2, -11.6, 90)                   # a along v (toward -v is the room), long side along u... a = +v
    with M.piece('FishTankStand', 'Props', interior=True, cell='DarkWood') as s:
        ls = LS(s, ft)
        ls.box((-.3, -.75, UZ), (.3, .75, UZ + .55))
        with ls.cell('BlackPlastic'):
            ls.box((-.31, -.76, UZ + .55), (.31, .76, UZ + .58))
            ls.box((-.31, -.76, UZ + 1.12), (.31, .76, UZ + 1.16))                                  # lid
        with ls.cell('Cardboard'):
            ls.box((-.27, -.72, UZ + .58), (.27, .72, UZ + .66))                                    # gravel
        with ls.cell('FabricGreen'):
            for b, h in ((-.5, .4), (-.35, .3), (.45, .45), (.55, .28), (.1, .2)):
                ls.hull([(-.1, b - .04, UZ + .66), (.1, b + .04, UZ + .66), (0, b + .02, UZ + .66 + h), (.05, b - .03, UZ + .66 + h * .8)])   # water plants
        with ls.cell('SafetyOrange'):
            for b, z, a in ((-.2, .85, .05), (.25, .95, -.08), (.0, .78, .1), (.4, .82, 0)):
                ls.hull([(a - .01, b - .05, UZ + z), (a + .01, b - .05, UZ + z), (a, b + .03, UZ + z + .025), (a, b + .03, UZ + z - .025), (a, b + .06, UZ + z)])   # fish
        with ls.cell('LampGlow', axis=(0, 0, -1)):
            ls.box((-.2, -.6, UZ + 1.11), (.2, .6, UZ + 1.12))
    with M.piece('FishTankGlass', 'Glass', interior=True, smooth=None) as s:
        ls = LS(s, ft)
        ls.box((-.28, -.73, UZ + .58), (.28, .73, UZ + 1.12))
    col_box(M, ft, (-.31, -.76, UZ), (.31, .76, UZ + 1.16))

    # games table: a board game under way, four chairs
    gt = Fr(20.2, -16.4, 15)
    with M.piece('GamesTable', 'Props', interior=True, cell='Oak') as s:
        ls = LS(s, gt)
        ls.cyl((0, 0, UZ + .44), (0, 0, UZ + .48), .55, 12)
        ls.cyl((0, 0, UZ), (0, 0, UZ + .44), .05, 6)
        ls.cyl((0, 0, UZ), (0, 0, UZ + .03), .3, 8)
        with ls.cell('DarkWood'):
            ls.box((-.22, -.22, UZ + .48), (.22, .22, UZ + .49))
        with ls.cell('Oak'):
            for i in range(4):
                for j in range(4):
                    if (i + j) % 2 == 0:
                        ls.box((-.22 + i * .11, -.22 + j * .11, UZ + .49), (-.11 + i * .11, -.11 + j * .11, UZ + .492))
        for k, (a, b) in enumerate(((-.16, -.05), (-.05, .16), (.06, -.16), (.16, .06), (-.27, .3), (.3, -.32))):
            with ls.cell('SafetyRed' if k % 2 else 'WhitePlastic'):
                ls.cyl((a, b, UZ + .492), (a, b, UZ + .53), .025, 6)
    col_box(M, gt, (-.55, -.55, UZ), (.55, .55, UZ + .48))
    for k in range(4):
        place(M, 'Chair', gt, .9 * math.cos(k * math.pi / 2 + .2), .9 * math.sin(k * math.pi / 2 + .2), UZ, k * 90 + 180 + 12 * (k % 2))

    # table tennis between the rug and the balustrade, paddles and a ball left on it
    tt = Fr(13.2, -10.4, 0)
    with M.piece('PingPong', 'Props', interior=True, cell='SafetyBlue') as s:
        ls = LS(s, tt)
        ls.box((-.9, -.5, UZ + .46), (.9, .5, UZ + .49))
        with ls.cell('WhitePlastic'):
            ls.box((-.9, -.01, UZ + .49), (.9, .01, UZ + .4905))                                  # centre line
            ls.box((-.9, -.5, UZ + .49), (-.88, .5, UZ + .4905))
            ls.box((.88, -.5, UZ + .49), (.9, .5, UZ + .4905))
        with ls.cell('NetMesh'):
            ls.box((-.006, -.55, UZ + .49), (.006, .55, UZ + .58))
        with ls.cell('PaintedGreyMetal'):
            for a in (-.7, .7):
                for b in (-.4, .4):
                    ls.box((a - .025, b - .025, UZ), (a + .025, b + .025, UZ + .46))
        with ls.cell('SafetyRed'):
            ls.cyl((-.5, .2, UZ + .49), (-.5, .2, UZ + .5), .06, 8)
            ls.cyl((.55, -.25, UZ + .49), (.55, -.25, UZ + .5), .06, 8)
        with ls.cell('DarkWood'):
            ls.box((-.5, .26, UZ + .49), (-.48, .36, UZ + .5))
            ls.box((.53, -.42, UZ + .49), (.57, -.31, UZ + .5))
        with ls.cell('SafetyOrange'):
            ls.cyl((.1, .3, UZ + .49), (.1, .3, UZ + .515), .012, 5)
    col_box(M, tt, (-.9, -.55, UZ), (.9, .55, UZ + .58))
    # reading corner: two recliners turned to the glass, a side table, a lamp, a stack of books
    for (u, v, yaw) in ((21.6, -12.9, -100), (23.3, -13.6, -80)):
        place(M, 'Recliner', ROOT, u, v, UZ, yaw)
    with M.piece('ReadingCorner', 'Props', interior=True, cell='Oak') as s:
        ls = LS(s, Fr(22.45, -12.7, 0))
        ls.cyl((0, 0, UZ + .36), (0, 0, UZ + .39), .2, 10)
        ls.cyl((0, 0, UZ), (0, 0, UZ + .36), .03, 5)
        with ls.cell('BookSpines', axis=(1, 0, 0)):
            ls.box((-.08, -.1, UZ + .39), (.08, .1, UZ + .47))
        with ls.cell('Ceramic'):
            ls.cyl((.1, .08, UZ + .39), (.1, .08, UZ + .45), .03, 6)
    place(M, 'Lamp', Fr(22.45, -12.7, 0), -.12, .05, UZ + .39, 200, collider=False)
    # the telescope at the glass, and the round cushion in the sun next to it
    tp = Fr(17.2, -22.3, -120)                 # a toward the glass
    with M.piece('Telescope', 'Props', interior=True, cell='PaintedWhiteMetal') as s:
        ls = LS(s, tp)
        with ls.cell('BlackPlastic'):
            for k in range(3):
                a = math.tau * k / 3
                ls.beam((.35 * math.cos(a), .35 * math.sin(a), UZ), (0, 0, UZ + .85), .025, .025)
            ls.box((-.06, -.06, UZ + .82), (.06, .06, UZ + .92))
        ls.cyl((-.35, 0, UZ + .78), (.45, 0, UZ + 1.25), .07, 10)
        ls.cyl((.43, 0, UZ + 1.24), (.52, 0, UZ + 1.3), .085, 10)
        with ls.cell('BlackPlastic'):
            ls.cyl((-.2, .06, UZ + .9), (-.2, .14, UZ + 1.0), .015, 5)                                # eyepiece
        with ls.cell('Brass'):
            ls.cyl((-.05, 0, UZ + .93), (.08, 0, UZ + 1.0), .075, 10)                                 # tube ring
    with M.piece('SunCushion', 'Props', interior=True, cell='FabricMustard') as s:
        ls = LS(s, Fr(22.0, -17.6, 0))
        ls.ring((0, 0), .32, .5, UZ, UZ + .16, n=12)
        with ls.cell('FabricRed'):
            ls.cyl((0, 0, UZ), (0, 0, UZ + .08), .34, 12)
        with ls.cell('Towel'):
            ls.hull([(.1 + .12 * math.cos(t), -.05 + .1 * math.sin(t), UZ + .08 + dz) for t in (0, 1.2, 2.4, 3.6, 4.8) for dz in (0, .03)])
    place(M, 'CatToy', Fr(22.0, -17.6, 0), .45, .55, UZ, 70, collider=False)
    for (u, v) in ((10.2, -11.0), (26.2, -10.0), (12.0, -22.4), (19.4, -21.4)):
        place(M, 'Plant', ROOT, u, v, UZ, u * 13)
    # floor lamps, arcing over the sofas
    with M.piece('FloorLamps', 'Props', interior=True, cell='BrushedSteel') as s:
        for (u, v, ang) in ((11.0, -12.2, -45), (17.6, -18.6, 135)):
            ls = LS(s, Fr(u, v, ang))
            with ls.cell('PropConcrete'):
                ls.cyl((0, 0, UZ), (0, 0, UZ + .06), .15, 8)
            ls.tube([(0, 0, UZ + .06), (0, 0, UZ + 1.2), (.4, 0, UZ + 1.75), (1.1, 0, UZ + 1.8), (1.5, 0, UZ + 1.55)], .015, 5)
            ls.cyl((1.5, 0, UZ + 1.6), (1.5, 0, UZ + 1.4), .05, 8, r1=.17)
            with ls.cell('LampGlow', axis=(0, 0, -1)):
                ls.cyl((1.5, 0, UZ + 1.405), (1.5, 0, UZ + 1.4), .16, 8)


def lights(M):
    with M.piece('RoomLamps', 'Props', interior=True, cell='BrushedSteel') as s:                   # a floor lamp under each room's light
        ls = LS(s)
        for (u, v) in ((-19.0, -18.0), (-13.0, -20.0), (-7.0, -21.0), (-25.0, -16.0)):
            with ls.cell('PropConcrete'):
                ls.cyl((u, v, UZ), (u, v, UZ + .05), .14, 8)
            ls.cyl((u, v, UZ + .05), (u, v, UZ + 1.72), .015, 5)
            with ls.cell('Paper'):
                ls.cyl((u, v, UZ + 1.72), (u, v, UZ + 1.98), .2, 10, r1=.15)
            with ls.cell('LampGlow', axis=(0, 0, -1)):
                ls.cyl((u, v, UZ + 1.715), (u, v, UZ + 1.72), .19, 10)
        for (u, v) in ((-19.0, -18.0), (-13.0, -20.0), (-7.0, -21.0), (-25.0, -16.0)):
            col_cyl(M, ROOT, (u, v, UZ), (u, v, UZ + 1.98), .16)
    # Use soft overhead fills and low-powered local downlights. Near-eye point lights
    # saturate the terrazzo and cause large bloom halos with KSA's exposure at night.
    M.light('point', C.site(14.0, -15.0, UZ + 3.0), range=10, color=WARM, intensity=32)
    for pos, rng_, inten in (((2.2, -18.0, UZ + 1.41), 6, 22), ((2.2, -24.5, UZ + 2.2), 7, 24),
                             ((-15.0, -12.2, UZ + 2.3), 9, 28), ((-19.0, -18.0, UZ + 1.70), 6, 14),
                             ((-13.0, -20.0, UZ + 1.70), 6, 14), ((-7.0, -21.0, UZ + 1.70), 6, 14),
                             ((22.45, -12.7, UZ + .75), 4, 7), ((-25.0, -16.0, UZ + 1.70), 6, 14),
                             ((12.06, -13.26, UZ + 1.39), 6, 12), ((16.54, -17.54, UZ + 1.39), 6, 12)):
        M.light('spot', C.site(*pos), dir=(0, 0, -1), outer=145, inner=65, range=rng_, color=WARM, intensity=inten)
