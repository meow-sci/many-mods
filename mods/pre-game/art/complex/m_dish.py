"""Module dish, the ground station (block-out): the Parkes dish at full size, 64 m, as three pieces: the concrete tower
(fixed, the only collider), the turret ('dish-turret', turns about the vertical through the tower's centre) and the
tipping part ('dish-bowl', tips about a horizontal axis through the elevation bearings). At rest the dish points
straight up and the turret faces north (azimuth 0), so the tipping axis runs east-west (site x).

Real meshes from The Dish replace these later; keep the pivots."""
import math

from kit import Module, layout as lay, L

M = Module('dish', zone='dish')
D = L['dish']
cx, cy = D['centre']
T0 = lay.TERRAIN
TOWER_TOP = 24.0
ELEV_Z = 31.0                      # elevation (tipping) axis
R, F = 32.0, 26.6                  # bowl radius and focal length

with M.piece('Tower', 'CastConcrete', interior=False) as s:
    s.cylinder((cx, cy, T0 - .3), (cx, cy, TOWER_TOP), D['towerRadius'], 24, r1=D['towerRadius'] - 1.0)
M.collider_cylinder((cx, cy, T0 - .3), (cx, cy, TOWER_TOP), D['towerRadius'])

with M.piece('Turret', 'Dish', interior=False, moves='dish-turret', pivot=(cx, cy, TOWER_TOP), axis=(0, 0, 1)) as s:
    s.cylinder((cx, cy, TOWER_TOP), (cx, cy, TOWER_TOP + 2.0), 7.0, 24)
    for sx in (-1, 1):                         # the two bearing pedestals either side of the tipping axis
        s.box((cx + sx * 9.0 - 1.0, cy - 2.5, TOWER_TOP + 2.0), (cx + sx * 9.0 + 1.0, cy + 2.5, ELEV_Z + 1.0))
    s.box((cx - 10.0, cy - 2.5, TOWER_TOP + 1.0), (cx + 10.0, cy + 2.5, TOWER_TOP + 2.5))

prof = []
for i in range(13):
    r = R * i / 12
    prof.append((r, r * r / (4 * F)))
inner = [(r, z + .5) for r, z in prof]
outer = [(r, z) for r, z in prof]
bowl = outer + inner[::-1]
with M.piece('Bowl', 'Dish', interior=False, moves='dish-bowl', pivot=(cx, cy, ELEV_Z), axis=(1, 0, 0)) as s:
    s.lathe(bowl, (cx, cy, ELEV_Z + 3.5), (0, 0, 1), n=48)
    s.box((cx - 8.0, cy - 4.0, ELEV_Z - 1.0), (cx + 8.0, cy + 4.0, ELEV_Z + 3.5))      # the cone and counterweight block
    s.cylinder((cx, cy, ELEV_Z + 3.5), (cx, cy, ELEV_Z + 3.5 + F), .6, 8)               # focus cabin mast
    s.box((cx - 1.5, cy - 1.5, ELEV_Z + 3.5 + F - 1.0), (cx + 1.5, cy + 1.5, ELEV_Z + 3.5 + F + 2.0))

M.interactable('dish', 'cylinder', (cx, cy, 25.0), (2 * R, 2 * R, 50.0), 0)
M.light('point', (cx, cy, ELEV_Z + 3.5 + F + 2.5), range=4, intensity=60, color=(1, .1, .05), when='night')
M.visit('dish', 'Ground station', (-128.0, -190.0, 0.0), 0)
