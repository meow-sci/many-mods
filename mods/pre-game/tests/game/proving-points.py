"""Generate complex-proving's height samples with Blender's Python (NumPy)."""
import json
import math
import sys
from pathlib import Path

import numpy as np

MOD = Path(__file__).resolve().parents[2]
ART = MOD / 'art' / 'complex'
sys.path.insert(0, str(ART))
import proving_terrain as terrain
from layout import TERRAIN

scene = json.loads((MOD / 'complex' / 'game' / 'Content' / 'scene.json').read_text(encoding='utf-8'))
layout = json.loads((ART / 'proving_heights.json').read_text(encoding='utf-8'))
bands = json.loads((ART / 'proving_bands.json').read_text(encoding='utf-8'))
new_centres = {(round(row[0], 4), round(row[1], 4)) for rows in bands.values() for row in rows}
obstacles = []
for prop in scene['props']:
    name = prop['object'].split('_')[-1]
    if prop['zone'] != 'proving' or not any(kind in name for kind in ('Boulder', 'Post', 'Tyre')):
        continue
    places = prop['places']
    if 'Boulder' in name:
        # Keep the historical ideal-height samples on the original garden. New strip rocks have
        # their own separate R16 samples below; adding instances must not shift the earlier stride.
        places = [coord for i in range(0, len(places), 5) if tuple(places[i:i + 2]) not in new_centres
                  for coord in places[i:i + 5]]
    for i in range(0, len(places), 5 * max(1, len(places) // 15)):
        obstacles.append((name, round(places[i], 2), round(places[i + 1], 2)))

points = obstacles[:20]
for name, track in layout['tracks'].items():
    for i in (0, len(track) // 3, 2 * len(track) // 3, len(track) - 1):
        points.append((f'{name}-{i}', *track[i]))

points.extend((
    ('whoop', -306, -300),
    ('climb', -359, -333),
    ('link-top', -342, -333),
    ('summit', -306, -337.5),
    ('southwest-hill-top', -385, -379),
    ('impact-floor', -237, -380),
    ('impact-east-rim', -221, -380),
    ('impact-northwest-approach', -250, -371),
))
# For each approved strip, sample its largest representative rock and the nearest clear running lane.
fragment = json.loads((ART / 'scene' / 'proving.json').read_text(encoding='utf-8'))
placements = [p for p in fragment['placements'] if p['prop'].startswith('Boulder')]
rocks = [(*p['pos'][:2], p['scale']) for p in placements]
heights = {p['name']: p['height'] for p in fragment['props'] if p['name'].startswith('Boulder')}
exposed = {(p['pos'][0], p['pos'][1]): p['pos'][2] + heights[p['prop']] * p['scale'] - TERRAIN
           - terrain.height(*p['pos'][:2]) for p in placements}
track_points = [tuple(p) for track, _ in terrain.centrelines().values() for p in track]
clear = [p for p in track_points if all(math.hypot(p[0] - a, p[1] - b) > size / 2 + 1.5 for a, b, size in rocks)]
for name, stones in bands.items():
    x, y = max(stones, key=lambda s: exposed[tuple(s[:2])])[:2]
    cx, cy = (-250, -371) if name == 'impact crater' else min(clear, key=lambda p: math.hypot(p[0] - x, p[1] - y))
    points.extend(((f'{name}-rock', x, y), (f'{name}-approach', round(cx, 2), round(cy, 2))))
for side, positions in (('west', (-448, -432, -426, -420, -410, -399)),
                        ('east', (-152, -168, -174, -180, -190, -197))):
    points.extend((f'{side}-stunt-{x}', x, -350.5) for x in positions)
if '--game' in sys.argv:
    # Predict KSA's own R16 texture sample, including the direction/mean-radius float32 quantisation on slopes.
    xs, ys = (np.array([p[i] for p in points]) for i in (1, 2))
    heights, _, _ = terrain.game_height(xs, ys, terrain.texels16(terrain.grid()))
    print(json.dumps([[name, x, y, round(float(h), 4)] for (name, x, y), h in zip(points, heights)]))
else:
    print(json.dumps([[name, x, y, round(terrain.height(x, y), 4)] for name, x, y in points]))
