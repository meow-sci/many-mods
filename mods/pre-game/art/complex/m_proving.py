"""Module proving (block-out): the rover proving grounds, west of south (layout.json "proving"). Hills, dips and banked
turns are a terrain decal (proving_terrain.py); this module builds what stands on it. For now only the gate post."""
from kit import Module, layout as lay, L

M = Module('proving', zone='proving')
P = L['proving']
gx, gy = P['gate']
T0 = lay.TERRAIN
with M.piece('Gate', 'GreySteel', interior=False) as s:
    s.box((gx - .1, gy - .1, T0 - .2), (gx + .1, gy + .1, T0 + 1.2))
M.collider_box((gx, gy, T0 + .5), (.2, .2, 1.4))
