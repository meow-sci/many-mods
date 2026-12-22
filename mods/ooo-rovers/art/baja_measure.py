"""Checks a built Baja wheel (out/<Name>.blend) against its brief: sizes, free radial travel, triangles, closed shells,
pieces that touch nothing, overlapping UVs. Called by baja_wheels.py --stage measure."""
import math

import bmesh
import bpy
import numpy as np
from mathutils.bvhtree import BVHTree

import spec

TOUCH = .0006        # pieces closer than this count as attached


def parts(name, p):
    for s in p['subparts']:
        yield s['name'], bpy.data.objects[spec.mesh_name(name, s['name'])]


def solids(kit):
    """The kit's pieces with their buried faces, as pieces() returns them: joints are judged on whole solids."""
    bm = bmesh.new()
    vs = [bm.verts.new(v) for v in kit.v]
    names = sorted({f[1] for f in kit.f})
    for f in kit.f:
        bm.faces.new([vs[i] for i in f[0]]).material_index = names.index(f[1])
    return shells_of(bm, names)[0]


def pieces(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    return shells_of(bm, [s.name.split('_', 1)[1] for s in obj.material_slots])


def shells_of(bm, names):
    """Connected shells: (vertices Nx3, polygons, slot name) and the number of open edges."""
    open_edges = sum(1 for e in bm.edges if len(e.link_faces) != 2)
    bm.verts.index_update()
    seen, out = set(), []
    for f0 in bm.faces:
        if f0 in seen:
            continue
        stack, faces = [f0], []
        seen.add(f0)
        while stack:
            f = stack.pop()
            faces.append(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g not in seen:
                        seen.add(g)
                        stack.append(g)
        ids = {}
        co, polys = [], []
        for f in faces:
            row = []
            for v in f.verts:
                if v.index not in ids:
                    ids[v.index] = len(co)
                    co.append(v.co[:])
                row.append(ids[v.index])
            polys.append(row)
        out.append((np.array(co), polys, names[faces[0].material_index]))
    bm.free()
    return out, open_edges


def floating(shells):
    """Indices of shells not joined, through touching or intersecting shells, to the largest one of the hub."""
    n = len(shells)
    lo = np.array([s[0].min(0) for s in shells]) - TOUCH
    hi = np.array([s[0].max(0) for s in shells]) + TOUCH
    trees = [BVHTree.FromPolygons([tuple(c) for c in s[0]], s[1]) for s in shells]
    link = [[] for _ in range(n)]
    for i in range(n):
        near = np.nonzero(((lo[i] <= hi) & (hi[i] >= lo)).all(1))[0]
        for j in near:
            if j <= i:
                continue
            touch = bool(trees[i].overlap(trees[j]))
            if not touch:
                a, b = (i, j) if len(shells[i][0]) < len(shells[j][0]) else (j, i)
                touch = any((hit := trees[b].find_nearest(tuple(c)))[0] is not None and hit[3] < TOUCH for c in shells[a][0])
            if touch:
                link[i].append(j)
                link[j].append(i)
    start = max((i for i in range(n) if shells[i][2] == 'Centre'), key=lambda i: len(shells[i][1]))
    seen, stack = {start}, [start]
    while stack:
        for j in link[stack.pop()]:
            if j not in seen:
                seen.add(j)
                stack.append(j)
    return [i for i in range(n) if i not in seen]


def uv_overlap(objs, size=2048):
    """Share of the covered texels that more than one triangle claims (at texel centres)."""
    count = np.zeros((size, size), np.uint8)
    for o in objs:
        me = o.data
        me.calc_loop_triangles()
        uv = np.empty(len(me.loops) * 2, np.float32)
        me.uv_layers[0].uv.foreach_get('vector', uv)
        uv = uv.reshape(-1, 2) * size - .5
        for t in me.loop_triangles:
            a, b, c = uv[list(t.loops)]
            x0, y0 = np.ceil(np.minimum(np.minimum(a, b), c)).astype(int)
            x1, y1 = np.floor(np.maximum(np.maximum(a, b), c)).astype(int)
            if x1 < x0 or y1 < y0:
                continue
            X, Y = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
            e = lambda p, q: (q[0] - p[0]) * (Y - p[1]) - (q[1] - p[1]) * (X - p[0])
            s0, s1, s2 = e(a, b), e(b, c), e(c, a)
            inside = ((s0 > 1e-3) & (s1 > 1e-3) & (s2 > 1e-3)) | ((s0 < -1e-3) & (s1 < -1e-3) & (s2 < -1e-3))
            count[y0:y1 + 1, x0:x1 + 1][inside] += 1
    return (count > 1).sum() / max((count > 0).sum(), 1)


def run(name, p, W):
    if name not in bpy.data.collections:
        bpy.ops.wm.open_mainfile(filepath=str(spec.OUT / f'{name}.blend'))
    good = True

    def say(ok, text):
        nonlocal good
        good = good and ok
        print('MEASURE', 'OK  ' if ok else 'MISS', name, text, flush=True)

    shells, tris, bad = [], 0, 0
    for sub, o in parts(name, p):
        s, open_edges = pieces(o)
        shells += s
        bad += open_edges
        tris += sum(len(f.vertices) - 2 for f in o.data.polygons)
    co = np.concatenate([s[0] for s in shells])
    r = np.hypot(co[:, 1], co[:, 2])
    R, W_, h = p['diameter'] / 2, p['width'], p['grousers'][1]
    say(abs(r.max() - (R + h)) < .002, f'overall diameter {2 * r.max():.4f} m (skin {2 * R:.2f} + 2 x {h * 1000:.0f} mm tread)')
    width = co[:, 0].max() - co[:, 0].min()
    say(W_ - .012 < width <= W_ + .0005, f'width {width:.4f} m of {W_:.2f}')
    say(abs(co[:, 0].max() + co[:, 0].min()) < .004, 'centred on its middle plane')

    belt = min(np.hypot(s[0][:, 1], s[0][:, 2]).min() for s in shells if s[2] in W.BELT and abs(s[0][:, 0]).max() > 0
               and np.hypot(s[0][:, 1], s[0][:, 2]).min() > R * .8)
    stop = {}
    for s in shells:
        q = np.hypot(s[0][:, 1], s[0][:, 2]).max()
        if s[2] in W.STOP and q < R * .8:
            stop[s[2]] = max(stop.get(s[2], 0), q)
    top = max(stop, key=stop.get)
    # a faceted ring's flats lie inside its corners: the belt counts at its flats
    say(belt - stop[top] >= p['travel'], f'free travel {(belt - stop[top]) * 1000:.0f} mm of {p["travel"] * 1000:.0f} '
        f'(belt inside {belt:.3f} m, {top} up to {stop[top]:.3f} m)')
    env, y = p['envelope'], co[:, 0] + p['centreY']                          # the interface the motors are built to
    for y0, y1, clear in env['clearRadius']:
        inner = r[(y > y0) & (y < y1 - .0005)]
        say(not len(inner) or inner.min() >= clear, f'clear radius {clear:.3f} m from Y {y0:.3f} to {y1:.3f}')
    face = r[(abs(y) < .0004) & (r < .2)]
    say(abs(face.min() - env['hubFace']['innerRadius']) < .001 and abs(face.max() - env['hubFace']['outerRadius']) < .001 and y[r < .2].min() > -.0004,
        f'flat hub face from radius {face.min():.4f} to {face.max():.4f} m')
    say(tris <= p['budget'], f'{tris} triangles of {p["budget"]}')
    bad = bpy.data.collections[name].get('open_edges', bad)
    say(bad == 0, f'{bad} open edges in {len(shells)} pieces (counted before their buried faces were left out)')
    whole = [s for kit in W(p).light().values() for s in solids(kit)]
    lost = floating(whole)
    say(not lost, f'{len(lost)} floating pieces ' + ', '.join(f'{whole[i][2]}@{whole[i][0].mean(0).round(3).tolist()}' for i in lost[:6]))
    share = uv_overlap([o for _, o in parts(name, p)])
    say(share < .001, f'{share:.3%} of the covered texels overlap')
    return good
