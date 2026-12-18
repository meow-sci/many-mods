"""Check the exported redesign against its approved placements and driveable corridors.

Run with Blender's bundled Python after make.ps1 -Module proving -Stage model,export,check.
"""
import json
import math
from pathlib import Path
import sys

import numpy as np

ART = Path(__file__).resolve().parents[2] / 'art' / 'complex'
sys.path.insert(0, str(ART))
import proving_terrain as terrain
from layout import TERRAIN

bands = json.loads((ART / 'proving_bands.json').read_text())
scene = json.loads((ART / 'scene/proving.json').read_text())
check = json.loads((ART / 'out/proving.check.json').read_text())
expected_counts = [17, 16, 11, 13, 14, 13, 10, 6, 4, 4]
assert [len(rows) for rows in bands.values()] == expected_counts
placements = [p for p in scene['placements'] if p['prop'].startswith('Boulder')]
assert len(placements) == 338
approved = [row for rows in bands.values() for row in rows]
assert [(*p['pos'][:2], p['scale'], p['yaw'], p['prop']) for p in placements[230:]] == [tuple(r[:5]) for r in approved]
assert all(len({r[6] for r in rows}) >= 2 for rows in bands.values())
heights = {p['name']: p['height'] for p in scene['props'] if p['name'].startswith('Boulder')}
exposed = [p['pos'][2] + p['scale'] * heights[p['prop']] - TERRAIN - terrain.height(*p['pos'][:2])
           for p in placements[230:]]
assert np.allclose(exposed, [row[5] for row in approved], atol=.001)
new_hulls = check['colliders'][-28 - len(approved):-28]
old_hulls = check['colliders'][:230]


def hull_footprints(instances, hulls):
    footprints = []
    for p, hull in zip(instances, hulls):
        assert hull['type'] == 'hull'
        corners = hull['corners']
        x, y, z = p['pos']
        assert abs(max(v[2] for v in corners) - z - heights[p['prop']] * p['scale']) < .001
        footprints.append((x, y, 2 * max(math.dist(v[:2], (x, y)) for v in corners)))
    return footprints


def top_bottom(corners, normals, xy):
    # Use the actual exported hull corners and plane normals. Recalculate offsets locally to avoid
    # subtracting rounded, site-sized plane constants when sampling centimetre-high rock caps.
    offsets = np.max(corners @ normals.T, axis=0) - xy @ normals[:, :2].T
    upper = normals[:, 2] > .002
    lower = normals[:, 2] < -.002
    side = ~(upper | lower)
    top = np.min(offsets[..., upper] / normals[upper, 2], axis=-1)
    bottom = np.max(offsets[..., lower] / normals[lower, 2], axis=-1)
    inside = (top >= bottom) & np.all(offsets[..., side] >= -.001, axis=-1)
    return top, bottom, inside


rocks = hull_footprints(placements[:230], old_hulls) + hull_footprints(placements[230:], new_hulls)
new_rocks = rocks[230:]
gap = lambda a, b: math.dist(a[:2], b[:2]) - (a[2] + b[2]) / 2
old_gap = min(gap(a, b) for a in new_rocks for b in rocks[:230])
new_gap = min(gap(a, b) for i, a in enumerate(new_rocks) for b in new_rocks[:i])
assert old_gap >= .8 and new_gap >= .8
limits = {
    # Minimum/maximum body size, maximum exposed height over the footprint, maximum grade along the
    # chosen approach, and minimum exposed run. Hard obstacles have separate support/height checks.
    'small rounded': (.5, 1.1, .17, .72, .20),
    'low rounded': (1.4, 2.2, .32, .75, .50),
    'flat slab': (2.6, 4.1, .43, .70, 1.40),
    'broad embedded': (2.6, 3.9, .51, .78, 1.25),
    'steep challenge': (1.5, 2.3, .54, .96, .65),
}
visible_footprints = []
profile_summary = {}
for row, p, hull, body in zip(approved, placements[230:], new_hulls, new_rocks):
    x, y, size, yaw, shape, cap, category, heading = row
    origin = np.array(p['pos'])
    corners = np.array(hull['corners']) - origin
    normals = np.array(hull['planes'])[:, :3]
    spacing = .015 if size < 1.25 else .04
    radius = body[2] / 2
    xx, yy = np.meshgrid(np.arange(-radius, radius + spacing, spacing),
                         np.arange(-radius, radius + spacing, spacing))
    xy = np.stack((xx, yy), axis=-1)
    top, bottom, inside = top_bottom(corners, normals, xy)
    ground = TERRAIN + terrain.height(x + xx, y + yy)
    expos = np.where(inside, origin[2] + top - ground, 0)
    visible = (expos > .004) & inside
    assert np.any(visible), row
    visible_radius = np.max(np.hypot(xx[visible], yy[visible])) + spacing * .72
    visible_footprints.append((x, y, float(2 * visible_radius)))
    peak = float(np.max(expos))
    if category in limits:
        lower, upper, max_height, max_grade, min_run = limits[category]
        assert lower <= size <= upper and peak <= max_height, row
        # Even on a slope the drive-over cap sits in soil. Its exposed underside, if sampled, must
        # be buried. Allow for the exported hull's four-place rounding and grid sampling at the edge.
        assert np.max((origin[2] + bottom - ground)[(expos > .025) & inside]) <= .035, row
        direction = np.array([math.sin(math.radians(heading)), math.cos(math.radians(heading))])
        t = np.linspace(-size * .75, size * .75, 61)
        path = t[:, None] * direction
        top, _, inside = top_bottom(corners, normals, path)
        ground_line = TERRAIN + terrain.height(x + path[:, 0], y + path[:, 1])
        surface = np.where(inside, np.maximum(ground_line, origin[2] + top), ground_line)
        contact = np.flatnonzero(surface - ground_line > .02)
        assert len(contact) >= 2, row
        run = float(t[contact[-1]] - t[contact[0]])
        slope = np.diff(surface) / np.diff(t)
        grade = float(np.max(np.abs(slope[max(0, contact[0] - 2):min(len(slope), contact[-1] + 2)])))
        assert run >= min_run and grade <= max_grade, (row, run, grade)
    else:
        assert category in ('large obstacle', 'tall obstacle') and .9 <= cap <= 1.65 and peak <= 1.95, row
        assert (category == 'large obstacle' and shape in ('Boulder1', 'Boulder5') and size >= 2.8) or (
            category == 'tall obstacle' and shape == 'Boulder3' and size >= 1.6), row
        sampled_ground = TERRAIN + terrain.height(origin[0] + corners[:, 0], origin[1] + corners[:, 1])
        assert origin[2] <= np.min(sampled_ground) - .075 * size, row  # full base is planted in soil
        grade, run = 0, 0
    profile_summary.setdefault(category, []).append((cap, peak, grade, run))
assert {name: len(values) for name, values in profile_summary.items()} == {
    'small rounded': 53, 'low rounded': 22, 'flat slab': 10, 'broad embedded': 12,
    'steep challenge': 3, 'large obstacle': 4, 'tall obstacle': 4,
}
visible_gap = min(gap(a, b) for i, a in enumerate(visible_footprints) for b in visible_footprints[:i])
assert visible_gap >= 2.025
tracks = np.vstack([p for p, _ in terrain.centrelines().values()])
lane_edge = min(np.min(np.linalg.norm(tracks - (x, y), axis=1)) - size / 2 - terrain.WR for x, y, size in new_rocks)
assert lane_edge >= .4
crowding = max(sum(math.dist(a[:2], b[:2]) < 3 for b in rocks) for a in rocks)
assert crowding <= 20

shapes = {p['name']: p['triangles'] for p in scene['props'] if p['name'].startswith('Boulder')}
assert len(shapes) == 5 and max(shapes.values()) <= 700
assert len([p for p in scene['pieces'] if 'Stunt' in p['object']]) == 4
triangles = sum(p['triangles'] for p in scene['pieces'] + scene['props'])
assert triangles <= 60000
for lo, hi in ((-455, -394), (-208, -145)):
    intersecting = []
    for collider in check['colliders']:
        xs, ys, zs = zip(*collider['corners'])
        if min(xs) < hi and max(xs) > lo and min(ys) < -347.5 and max(ys) > -353.5 and max(zs) > -.2:
            intersecting.append(collider)
    assert len(intersecting) == 14  # 1 entry wedge, 1 runway box, 12 ramp segments
    assert sum(c['type'] == 'box' for c in intersecting) == 1
    assert sum(c['type'] == 'hull' for c in intersecting) == 13
    for c in intersecting:
        xs, ys, _ = zip(*c['corners'])
        assert min(ys) == -353.5 and max(ys) == -347.5
        assert math.isclose(max(xs) - min(xs), 22 if c['type'] == 'box' else 1, abs_tol=.001)

# Each 24 m opening leaves two nine-metre side passages. Test the entire route from inside the lip to outside
# the entrance, with 10 cm tolerance at the terminal posts and 5 cm beside the ramp itself.
for lo, hi in ((-462, -418), (-182, -138)):
    for near, far in ((-362.4, -353.55), (-347.45, -338.6)):
        for collider in check['colliders']:
            xs, ys, zs = zip(*collider['corners'])
            assert not (min(xs) < hi and max(xs) > lo and min(ys) < far and max(ys) > near and max(zs) > -.2)
    # The driven centre lines have a four-metre envelope and gentle terrain.
    for offset in (-7.5, 7.5):
        xs, ys = np.meshgrid(np.arange(lo, hi + .5, .5), np.arange(-350.5 + offset - 2, -350.5 + offset + 2.5, .5))
        gradient = np.hypot(terrain.height(xs + .5, ys) - terrain.height(xs - .5, ys),
                            terrain.height(xs, ys + .5) - terrain.height(xs, ys - .5))
        assert gradient.max() < .07

openings = []
for fence_x in (-428, -172):
    north, south = [], []
    for collider in check['colliders']:
        xs, ys, zs = zip(*collider['corners'])
        if collider['type'] == 'box' and min(xs) < fence_x + 3 and max(xs) > fence_x - 3 and max(zs) < 1.6:
            if min(ys) > -345:
                north.append(min(ys))
            if max(ys) < -355:
                south.append(max(ys))
    width = min(north) - max(south)
    assert 24 <= width <= 24.2
    openings.append(width)

masts = [p for p in scene['placements'] if p['prop'] == 'FloodMast']
assert len(masts) == 6
assert any(math.dist(p['pos'][:2], (-194.4, -332.57)) < .001 for p in masts)
mast_gap = min(math.dist(p['pos'][:2], r[:2]) - r[2] / 2 for p in masts for r in new_rocks)
assert mast_gap > .9
print(f'{len(rocks)} rocks, {crowding} maximum in a six-metre circle, {old_gap:.3f} m to original rocks, '
      f'{new_gap:.3f} m minimum full-body gap, {visible_gap:.3f} m minimum visible cap gap, '
      f'{lane_edge:.3f} m beyond track edge, {mast_gap:.3f} m to a flood mast')
for kind, values in profile_summary.items():
    summary = (f'{kind}: {len(values)} rocks, centre caps {min(v[0] for v in values):.3f}–{max(v[0] for v in values):.3f} m, '
               f'max exposed {max(v[1] for v in values):.3f} m')
    if kind in limits:
        summary += (f', approach grade {max(v[2] for v in values):.3f}, '
                    f'exposed run {min(v[3] for v in values):.3f}–{max(v[3] for v in values):.3f} m')
    print(summary)
print(f'{shapes}, {triangles} unique triangles, {sum(shapes[p["prop"]] for p in placements)} rock triangles before culling')
print('Both stunt corridors clear of colliders other than the entry wedge, runway and twelve ramp wedges.')
print(f'Fence openings {openings[0]:.3f} m west, {openings[1]:.3f} m east. '
      'All four nine-metre side passages clear of scenery, with near-level driving lines.')
