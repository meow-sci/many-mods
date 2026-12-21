"""Module dish, the ground station: the Parkes 64 m telescope of our mod The Dish at full size, as scenery, and its yard.

The telescope is The Dish's own meshes and atlases (dish_thin.py, dish_textures.py), thinned for the distance it is seen
from, in three moving groups:
* Tower (fixed, concrete; the collider),
* Turret ('dish-turret': turns about the vertical through the tower's centre, pivot on the azimuth track 10.95 m up),
* Hub, Reflector, BackStructure, FocusCabin ('dish-bowl': tip about the elevation axis, 21.4 m up, along site x).
At rest the dish points at the zenith and the turret faces north (azimuth 0), so the elevation axis runs east-west;
a positive turn about +x tips the dish toward the south. Sizes and pivots: mods/the-dish/art/dims.json.

Around it: a concrete apron, a post-and-rail fence with access openings at the path and on the other three sides, a covered cable trench to a small
control hut with a lit window, an equipment cabinet, a lamp post, and the parking bay (grounds draws bays and carts)."""
import math

import dish_thin as T
import kit
from kit import Module, layout as lay, L

M = Module('dish', zone='dish')
D = L['dish']
cx, cy = D['centre']
T0 = lay.TERRAIN
TOP = 0.0
PIV_TURRET = (cx, cy, T0 + T.TRACK_Z)
PIV_BOWL = (cx, cy, T0 + T.AXIS_Z)
OFF = (cx, cy, T0)

# -- the telescope ---------------------------------------------------------------------------------------------------------------
SRC = T.load()
SETTINGS = {   # mesh: (piece, material, moves, drop (m), decimate ratio)
    'TheDish_Tower': ('Tower', 'DishTower', None, .35, .22),
    'TheDish_Turret': ('Turret', 'DishMachinery', 'dish-turret', .3, .3),
    'TheDish_Hub': ('Hub', 'DishMachinery', 'dish-bowl', .35, .35),
    'TheDish_Reflector': ('Reflector', 'DishReflector', 'dish-bowl', .6, .13),
    'TheDish_BackStructure': ('BackStructure', 'DishSteel', 'dish-bowl', .45, .13),
    'TheDish_FocusCabin': ('FocusCabin', 'DishCabin', 'dish-bowl', .3, .3),
}
for src, (name, mat, moves, drop, ratio) in SETTINGS.items():
    bm, st = T.thin(SRC[src], drop=drop, ratio=ratio)
    kw = {}
    if moves == 'dish-turret':
        kw = dict(moves=moves, pivot=PIV_TURRET, axis=(0, 0, 1))
    elif moves == 'dish-bowl':
        kw = dict(moves=moves, pivot=PIV_BOWL, axis=(1, 0, 0))
    with M.piece(name, mat, interior=False, smooth=40, **kw) as s:
        n = T.into(s, bm, OFF)
    print(f'BUILT dish {name}: {n} triangles ({st["sticks"]} members as sticks, {st["dropped"]} small triangles dropped)',
          flush=True)
    bm.free()

M.collider_cylinder((cx, cy, T0 - .3), (cx, cy, T0 + 10.7), 7.0)
M.interactable('dish', 'cylinder', (cx, cy, 25.0), (64.0, 64.0, 50.0), 0)
M.light('point', (cx, cy, T0 + 58.8), range=6, intensity=80, color=(1, .1, .05), when='night',
        moves='dish-bowl', switch_group='dish')    # aircraft warning lamp on the moving derrick
M.visit('dish', 'Ground station', (-128.0, -190.0, 0.0), 0)

import dish_yard  # noqa: E402
dish_yard.build(M, kit)
