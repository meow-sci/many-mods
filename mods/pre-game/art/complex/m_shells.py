"""Module shells: the four bubbles' frames and glass (domes.py), plinths, entrance steps and openings, the VAB portal,
the ribs, walls and glass where bubbles meet, and the dome wall colliders."""
from kit import Module, layout as lay
import domes

M = Module('shells', zone='site')
STATS = {}
for name in lay.BUBBLES:
    STATS[name] = domes.build_frame(M, name)
    domes.plinth(M, name)
    if name != 'vab':
        domes.entrance(M, name)
    STATS[name]['wall colliders'] = domes.wall_colliders(M, name)
domes.portal(M)
for a, b in lay.PORTALS:
    domes.portal_wall(M, a, b)
for k, v in STATS.items():
    print('DOME', k, v, flush=True)
