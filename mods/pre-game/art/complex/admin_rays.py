"""Sight lines from Mission Control, by rays: from the seated eye (1.0 m) of every console seat and theatre seat, and from
standing spots along the gallery, to the pad (its centre at 10 m and a rocket's middle at 30 m), to the launch
platform in the VAB (from the gallery: its deck is under the floor) and a rocket's middle on it (from the left half).
Also measure the glazing on each shell and scan the launch envelope and service tower from the deck cameras.

  blender --background --factory-startup --python-exit-code 1 --python admin_rays.py   (needs out/*.blend from the build)"""
import json
import math
import sys
from collections import Counter
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.geometry import barycentric_transform

sys.path.insert(0, str(Path(__file__).resolve().parent))
import layout as lay  # noqa: E402
import preview  # noqa: E402
import admin_mc as MC  # noqa: E402
from admin_common import A, Z, TR, GA  # noqa: E402

EYE = 1.0


def seats():
    out = []
    for R, z, n, name in ((MC.R1, Z, 7, 'row1'), (MC.R2, Z + TR, 8, 'row2')):
        step = math.degrees(1.6 / R)
        for i in range(-n, n + 1):
            out.append((f'{name}[{i:+d}]', MC.at(R + .55, i * step, z + EYE)))
    for R, z, name in ((MC.T2 + 1.5, Z + 2 * TR, 'view1'), (MC.T3 + 1.5, Z + 2 * TR + MC.SUB, 'view2')):
        step = math.degrees(.64 / R)
        for side in (-1, 1):
            i = 0
            while abs(1.6 + i * step) <= 15.5:
                out.append((f'{name}[{side * (i + 1):+d}]', MC.at(R, side * (1.6 + i * step), z + EYE)))
                i += 1
    rg = (GA['inner'] + GA['outer']) / 2
    for az in range(int(GA['azimuth'][0]) + 2, 100, 6):
        out.append((f'gallery[{az}]', A.polar(rg, math.radians(az), Z + EYE)))
    return out


def pad_targets():
    """One-metre grids on vertical sections through LC-1 and the 10 m wide fixed service tower (m_pad.py)."""
    vab = lay.L['vab']
    tower = lay.L['pad']['serviceTower']
    for (x, y), half, height in ((lay.L['rail']['pad'], vab['craftMaxWidth'] / 2, vab['craftMaxHeight']),
                                 (tower['centre'], 5, tower['height'])):
        for offset in range(-int(half), int(half) + 1):
            for z in range(int(height) + 1):
                yield Vector((x, y + offset, lay.DECK + z))


def check_bay(bvh, owner, verts, panes, uvs):
    # The slim bars and stars are painted on the glass. Sample the alpha master at the first pane's UV,
    # on otherwise clear rays. Count each blocked ray once, even if a rib overlaps a painted bar.
    if not panes:
        raise ValueError('missing Admin glass')
    glass = BVHTree.FromPolygons(verts, panes, all_triangles=True)
    image = bpy.data.images.load(str(lay.TEXTURES / 'Complex_NetGlass_Alpha.png'))
    image.colorspace_settings.name = 'Non-Color'
    w, h = image.size
    pixels = np.empty(w * h * 4, dtype=np.float32)
    image.pixels.foreach_get(pixels)
    alpha = pixels.reshape(h, w, 4)[:, :, 0]
    shots = json.loads((lay.MOD / 'tests/game/shots/complex-mission-dome.json').read_text(encoding='utf-8'))
    eyes = {s['name']: Vector(s['calls'][0]['params']['pos']) for s in shots['shots'] if s['name'].startswith('deck-')}
    if set(eyes) != {'deck-centre', 'deck-left', 'deck-right', 'deck-front', 'deck-director'}:
        raise ValueError('missing Mission Control deck camera')
    targets = list(pad_targets())
    totals = Counter()
    for name, eye in eyes.items():
        _, _, floor, drop = bvh.ray_cast(eye, Vector((0, 0, -1)), EYE + .05)
        if (floor is None or abs(drop - EYE) > .01
                or not owner[floor].startswith(('PreGameComplex_Admin_Tiers', 'PreGameComplex_Admin_Deck'))):
            raise ValueError(f'{name}: camera must stand at eye height on the deck')
        hits = Counter()
        for target in targets:
            d = (target - eye).normalized()
            # Stop just beyond the dome. The target's own pad equipment must not count as a blocker.
            _, _, index, _ = bvh.ray_cast(eye + d * .05, d, 100)
            p, _, i, _ = glass.ray_cast(eye, d, 100)
            if p is None:
                hits['missing-glass'] += 1
            elif index is not None:
                hits[owner[index].split('.')[0]] += 1
            else:
                u, v, _ = barycentric_transform(p, *(verts[j] for j in panes[i]), *uvs[i])
                if alpha[int(v * h) % h, int(u * w) % w] >= .5:
                    hits['painted-bar'] += 1
        print('BAY', name, len(targets), 'rays', dict(hits), flush=True)
        totals.update(hits)
    print('BAY total', len(eyes) * len(targets), 'rays', dict(totals), flush=True)
    if totals:
        raise ValueError('observation bay sightline check failed')


def main():
    for module in ('admin', 'shells', 'vab'):
        if not (lay.OUT / f'{module}.blend').exists():
            raise FileNotFoundError(f'Build {module} before checking the observation bay')
    scene = json.loads(lay.SCENE.read_text(encoding='utf-8'))
    preview.load_site(scene)
    dg = bpy.context.evaluated_depsgraph_get()
    verts, polys, owner = [], [], []
    panes, uvs = [], []
    areas = {name: [] for name in lay.BUBBLES}
    centre = Vector((*A.site(0, 0), 0))
    for ob in bpy.context.scene.objects:
        if ob.type != 'MESH':
            continue
        ev = ob.evaluated_get(dg)
        me = ev.to_mesh()
        mw = ob.matrix_world
        mats = [s.material.name if s.material else '' for s in ob.material_slots]
        me.calc_loop_triangles()
        base = len(verts)
        vs = [mw @ v.co for v in me.vertices]
        if not vs or min((v.xy - centre.xy).length for v in vs[::max(1, len(vs) // 64)]) > 420:
            ev.to_mesh_clear()
            continue
        verts.extend(vs)
        dome = next((name for name in areas if ob.name.startswith(f'PreGameComplex_Shells_{name.capitalize()}GlassS')), None)
        for t in me.loop_triangles:
            mname = mats[t.material_index] if t.material_index < len(mats) else ''
            if dome:
                uv = tuple(me.uv_layers.active.data[i].uv.to_3d() for i in t.loops)
                if uv[0] != uv[1]:             # the thin edge seals use one constant texel
                    areas[dome].append(t.area)
                if dome == 'admin':
                    panes.append(tuple(base + i for i in t.vertices))
                    uvs.append(uv)
            if 'Glass' in mname:
                continue
            polys.append(tuple(base + i for i in t.vertices))
            owner.append(ob.name)
        ev.to_mesh_clear()
    for name, faces in areas.items():
        if not faces or len(faces) % 2:
            raise ValueError(f'{name}: missing or unpaired glass faces')
        print(f'GLAZING {name}: {len(faces) // 2} panes, median face {np.median(faces):.2f} m²', flush=True)
    bvh = BVHTree.FromPolygons(verts, polys, all_triangles=True)
    targets = {'pad': Vector((0, 0, 10.0)), 'rocket': Vector((0, 0, 30.0)), 'vab-platform': Vector((*lay.VAB.site(0, 0), lay.DECK + 2.0)),
               'vab-rocket': Vector((*lay.VAB.site(0, 0), lay.DECK + 20.0))}
    blockers = Counter()
    report = []
    for name, eye in seats():
        e = Vector(eye)
        for tname, t in targets.items():
            if tname == 'vab-platform' and not name.startswith('gallery'):
                continue                       # the platform's deck is 4.6 m under the floor: seen from the gallery
            if tname == 'vab-rocket' and not name.startswith(('gallery', 'row1[+', 'row2[+', 'view1[+', 'view2[+')):
                continue                       # the VAB lies to the left: from the left half of the room
            d = t - e
            L = d.length
            hit = bvh.ray_cast(e + d.normalized() * .05, d.normalized(), L - 1.0)
            if hit[0] is not None:
                ob = owner[hit[2]]
                ob = ob.split('.')[0]
                blockers[ob] += 1
                report.append((name, tname, ob, round((hit[0] - e).length, 1)))
    n = len(seats())
    print(f'RAYS {n} eyes; blocked {len(report)}', flush=True)
    for r in report:
        print('BLOCKED', *r, flush=True)
    for ob, c in blockers.most_common():
        print('BLOCKER', ob, c, flush=True)
    check_bay(bvh, owner, verts, panes, uvs)
    if any(target in ('pad', 'rocket') and not seat.startswith('gallery') for seat, target, _, _ in report):
        raise ValueError('a console or theatre seat lost sight of LC-1')


main()
