"""Module shells: the four bubbles' structure and glass (domes.py), crown rings, plinths with ring beams and feet,
entrance steps, ramps, doors, canopies, beds and benches (shells_entrance.py), the VAB portal with its door leaves,
warning lights, emblem and lettering (shells_vab.py), the ribs, walls, doors and glass where bubbles meet, and the dome
wall colliders."""
from kit import Module, layout as lay
import domes
import shells_entrance
import shells_vab

M = Module('shells', zone='site')
STATS = {}
for name in lay.BUBBLES:
    STATS[name] = domes.build_frame(M, name)
    domes.crown_ring(M, name)
    domes.plinth(M, name)
    STATS[name]['beds, benches'] = shells_entrance.build(M, name)
    STATS[name]['wall colliders'] = domes.wall_colliders(M, name)
shells_vab.build(M)
for a, b in lay.PORTALS:
    domes.portal_wall(M, a, b)
for k, v in STATS.items():
    print('DOME', k, v, flush=True)
