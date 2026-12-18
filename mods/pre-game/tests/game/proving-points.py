"""Generate complex-proving's height samples with Blender's Python (NumPy)."""
import json
import sys
from pathlib import Path

MOD = Path(__file__).resolve().parents[2]
ART = MOD / 'art' / 'complex'
sys.path.insert(0, str(ART))
import proving_terrain as terrain

scene = json.loads((MOD / 'complex' / 'game' / 'Content' / 'scene.json').read_text(encoding='utf-8'))
layout = json.loads((ART / 'proving_heights.json').read_text(encoding='utf-8'))
obstacles = []
for prop in scene['props']:
    name = prop['object'].split('_')[-1]
    if prop['zone'] != 'proving' or not any(kind in name for kind in ('Boulder', 'Post', 'Tyre')):
        continue
    places = prop['places']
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
print(json.dumps([[name, x, y, round(terrain.height(x, y), 4)] for name, x, y in points]))
