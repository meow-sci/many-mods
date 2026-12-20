"""Writes the walking routes of art/complex/check.py (the art side's collision check) as routes.json for the
complex-walk scenario: each route a list of [x, y, z] site metres (x east, y north, z the floor under the point).

    <blender>/5.3/python/bin/python.exe tests/game/complex/dump_routes.py   (needs numpy, as check.py)

Run it again when the art side changes a route or the layout; the scenario reads routes.json.
"""
import json
import math
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
ART = HERE.parents[2] / 'art' / 'complex'
sys.path.insert(0, str(ART))
import check  # noqa: E402

routes = {name: [[round(float(c), 3) for c in p[:3]] for p in pts] for name, pts in check.routes().items()}
(HERE / 'routes.json').write_text(json.dumps(routes, indent=1) + '\n', encoding='utf-8')
print(f'{len(routes)} routes, {sum(len(r) for r in routes.values())} waypoints -> {HERE / "routes.json"}')

# The scenario: each route from its first point, walked by real input, then its outcome and the deepest dip under the
# floor hints. Waiting time from the route's length at a walking kitten's 1.7 m/s, with margin.
KNOWN = {  # routes that stop today, reported to the art side (docs/game-tests.md, "complex-walk")
    'plaza to reception', 'Mission Control to the VAB gallery', 'VAB floor, gallery, platform', 'paths and ramp to the pad'}
steps = [{"call": "bridge.rescan"}, {"call": "time.set", "params": {"speed": 1}}]
for name, pts in routes.items():
    a, b = pts[0], pts[1]
    yaw = round(math.degrees(math.atan2(b[1] - a[1], b[0] - a[0])), 1)
    length = sum(math.dist(p[:2], q[:2]) for p, q in zip(pts, pts[1:]))
    key = ''.join(c for c in name.title() if c.isalnum())
    opt = {"optional": True} if name in KNOWN else {}
    steps += [
        {"log": f"route '{name}': {len(pts)} waypoints, {length:.0f} m"},
        {"call": "complex.visit", "params": {"at": a, "yaw": yaw}},
        {"sleep": 3},
        {"call": "complex.walk", "params": {"route": pts}},
        {"sleep": round(length / 1.4 + 8)},
        {"call": "complex.walk", "params": {"stop": True}, "save": key},
        {"log": f"{name}: ${{{key}.outcome}}, {len(pts)} waypoints, reached ${{{key}.arrivals}}, deepest dip ${{{key}.worstDip}} at ${{{key}.worstDipAt}}"},
        {"expect": {"path": f"{key}.outcome", "equals": "arrived"}, **opt},
        {"expect": {"path": f"{key}.worstDip", "min": -0.35}, **opt},
    ]
scenario = {
    "name": "complex-walk",
    "description": "A kitten walks every route of the art side's collision check (art/complex/check.py routes(), written to "
                   "tests/game/complex/routes.json by dump_routes.py) by real input: forward key held, camera behind it looking at the "
                   "next waypoint. Each route must end 'arrived' with the feet never more than 0.35 m under the floor hints (stairs are "
                   "ramps, so the hints cut corners). The four routes that stop today (docs/game-tests.md) are optional until the "
                   "art side changes them. About 20 minutes.",
    "steps": steps,
}
out = HERE.parent / 'scenarios' / 'complex-walk.json'
out.write_text(json.dumps(scenario, indent=1) + '\n', encoding='utf-8')
print(f'scenario {out}')
