"""Derives the fast walking test's hops from the full walk (tests/game/scenarios/complex-walk-full.json).

A joint is a waypoint where the floor height changes (the foot and the head of every ramp and stair, steps at doors).
Joints closer than 2 m are one hop. Each hop starts 1 m before its first joint on the way in and ends 1.5 m past its
last one. Platform routes are left out (they ride the moving deck). Writes the hops into complex-walk.json's start step.
"""
import json, math, pathlib
here = pathlib.Path(__file__).parent / 'scenarios'
full = json.loads((here / 'complex-walk-full.json').read_text(encoding='utf-8'))
hops = []
for st in full['steps']:
    p = st.get('params', {})
    if st.get('call') != 'complex.walk' or 'route' not in p or p.get('onPlatform'): continue
    r = p['route']
    joints = [i for i in range(len(r)) if (i > 0 and abs(r[i][2] - r[i-1][2]) > 0.05) or (i + 1 < len(r) and abs(r[i+1][2] - r[i][2]) > 0.05)]
    groups = []
    for i in joints:
        if groups and math.dist(r[groups[-1][-1]][:2], r[i][:2]) < 2: groups[-1].append(i)
        else: groups.append([i])
    for g in groups:
        a, b = g[0], g[-1]
        def along(i, j, d):  # d metres from waypoint i toward j, with i's floor
            dx, dy = r[j][0] - r[i][0], r[j][1] - r[i][1]; L = math.hypot(dx, dy) or 1
            return [round(r[i][0] + dx / L * d, 3), round(r[i][1] + dy / L * d, 3), r[i][2]]
        start = along(a, a - 1, 1.0) if a > 0 else r[a]
        end = along(b, b + 1, 1.5) if b + 1 < len(r) else r[b]
        hops.append([start] + [r[i] for i in range(a, b + 1)] + [end])
walk = json.loads((here / 'complex-walk.json').read_text(encoding='utf-8'))
for st in walk['steps']:
    if st.get('call') == 'complex.walk.joints' and 'hops' in st.get('params', {}): st['params']['hops'] = hops
(here / 'complex-walk.json').write_text(json.dumps(walk, indent=2) + '\n', encoding='utf-8')
print(len(hops), 'hops,', sum(len(h) for h in hops), 'points')
