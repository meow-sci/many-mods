"""Module proving: Jazzy Proving Grounds (plan task B9), south-west of the plaza inside layout proving's ellipse.

The ground itself is a terrain height decal (proving_terrain.py: hills, banked turns, whoops, a dip, the hill-climb lane,
craters, spoil heaps; the XML for assets/PreGameComplexSite.xml is in proving_terrain.md). This module stands things on
it, each on proving_terrain.height:
  proving_rocks.py   five boulder shapes (props), the boulder field and embedded ramps on the inner spur, gravel
  proving_track.py   delineator posts, the chicane's tyre walls, the start line, station boards, the hill-climb marks,
                     the skills lane on the outer spur (steps, side slope, ramp, slalom, stop box), the summit flag
  proving_entrance.py  the gateway across the final cart spur and the enamel title on the course map
  proving_gate.py    the lane from the grounds' path, the workshop tent, the timing gantry, the stand, the map sign,
                     flood masts, the fence
proving_preview.py renders it with the terrain as a preview-only ground mesh."""
import random

import proving_gate as G
import proving_rocks as R
import proving_stunt as S
import proving_track as T
from kit import Module

M = Module('proving', zone='proving')
LINES = T.lines()

R.build_props(M)
T.build_props(M)
G.build_props(M)

rng = random.Random(9)
R.garden(M, rng, LINES)
T.delineators(M, LINES)
T.chicane(M, LINES)
T.start_line(M, LINES)
T.stations(M, LINES)
T.hill_climb(M)
T.skills_lane(M, LINES)
T.summit_flag(M)
G.build(M, LINES)
R.gravel(M, rng, LINES)
R.bands(M)
S.build(M)

print(f'PROVING boulders {len(R.PLACED)}, most colliders in a 6 m circle {R.count_crowding()}', flush=True)

M.visit('proving', 'Jazzy Proving Grounds', (G.GX - 1.0, G.GY - 3.0, 0.0), 200.0)
