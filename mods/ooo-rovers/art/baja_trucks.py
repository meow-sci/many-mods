"""Stage 1 layouts of the Earth and Mars Baja trucks: build, check every pose, save a file to render.

    blender --background --factory-startup --python-exit-code 1 --python baja_trucks.py -- [--truck EarthBajaTruck]
            [--poses] [--save] --work <folder with copies of the wheel, seat, core and Library .blend files>

The saved <work>/<truck>.blend holds the posed truck; the parts inside keep their own names (Corner_UpperArm, Motor_Rotor...).
Clearances are the smallest distance between points 12 mm apart on one piece and the surface of the other."""
import argparse
import math
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import baja_truck_body as body  # noqa: E402
import baja_truck_corner as corner  # noqa: E402
import geo  # noqa: E402
from baja_truck_kit import DEG, T, Kin, load, place, to_object  # noqa: E402
from geo import V  # noqa: E402

TB = geo.TO_PART
KEPT = False                       # True: corners and motors wear their baked textures (baja_truck_bake.py)
PLACES = [(1, 1), (-1, 1), (1, -1), (-1, -1)]
WHERE = {(1, 1): 'front right', (-1, 1): 'front left', (1, -1): 'rear right', (-1, -1): 'rear left'}


def grab(path, coll_name, coll, take=lambda n: True):
    """Bring a kept part's drawn meshes in as one object in Blender space, at its own origin."""
    with bpy.data.libraries.load(str(path)) as (src, dst):
        dst.collections = [c for c in src.collections if c == coll_name]
        if not dst.collections:                                # linked assemblies keep their pieces in the scene itself
            dst.scenes = src.scenes[:1]
    scene = bpy.data.scenes.new('grab') if dst.collections else dst.scenes[0]
    if dst.collections:
        scene.collection.children.link(dst.collections[0])
    for im in bpy.data.images:                                 # the copies stand away from their textures
        rel = im.filepath.replace(chr(92), '/').split('textures/')
        if len(rel) == 2:
            im.filepath = str(Path(__file__).resolve().parent / 'textures' / Path(rel[1]).name)
    was = bpy.context.window.scene
    bpy.context.window.scene = scene
    bpy.context.view_layer.update()
    dg = bpy.context.evaluated_depsgraph_get()
    import bmesh
    bm, mats = bmesh.new(), []
    for i in dg.object_instances:
        o = i.object
        if o.type != 'MESH' or o.name.endswith('_VM') or 'Collision' in o.name or not take(o.name):
            continue
        me = o.data.copy()
        me.transform(i.matrix_world)
        base = len(bm.faces)
        bm.from_mesh(me)
        idx = []
        for m in me.materials:
            if m not in mats:
                mats.append(m)
            idx.append(mats.index(m))
        for f in list(bm.faces)[base:]:
            f.material_index = idx[f.material_index] if idx else 0
    bpy.context.window.scene = was
    bpy.data.scenes.remove(scene)
    me = bpy.data.meshes.new(coll_name + '_joined')
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m.original if m else None)
    ob = bpy.data.objects.new(coll_name, me)
    coll.objects.link(ob)
    return ob


def wear(group, part):
    """Give the sub-parts the textured meshes of art/<part>.blend, when that is there."""
    path = Path(__file__).resolve().parent / f'{part}.blend'
    if not path.exists():
        print('WARN not textured yet:', part)
        return
    with bpy.data.libraries.load(str(path)) as (src, dst):
        dst.meshes = [m for m in src.meshes if m.split('_')[-1] in group]
    for me in dst.meshes:
        group[me.name.split('.')[0].split('_')[-1]].data = me
    for im in bpy.data.images:
        rel = im.filepath.replace(chr(92), '/').split('textures/')
        if len(rel) == 2:
            im.filepath = str(Path(__file__).resolve().parent / 'textures' / Path(rel[1]).name)


class Piece:
    """Triangles, dense points and a search tree of one object at rest (part space of its frame)."""
    def __init__(self, objs, step=.012, keep=None):
        tri = []
        for o in objs:
            me = o.data
            me.calc_loop_triangles()
            co = np.empty(len(me.vertices) * 3)
            me.vertices.foreach_get('co', co)
            m = np.array(TB @ o.matrix_basis)
            co = co.reshape(-1, 3) @ m[:3, :3].T + m[:3, 3]
            ix = np.empty(len(me.loop_triangles) * 3, int)
            me.loop_triangles.foreach_get('vertices', ix)
            tri.append(co[ix].reshape(-1, 3, 3))
        self.tri = np.concatenate(tri)
        if keep is not None:
            self.tri = self.tri[keep(self.tri.mean(1))]
        self.tree = BVHTree.FromPolygons([tuple(p) for p in self.tri.reshape(-1, 3)],
                                         [(3 * i, 3 * i + 1, 3 * i + 2) for i in range(len(self.tri))])
        pts = []
        side = np.linalg.norm(self.tri - np.roll(self.tri, 1, 1), axis=2).max(1)
        for n in np.unique(np.minimum(np.ceil(side / step).astype(int), 60)):
            sel = self.tri[np.minimum(np.ceil(side / step).astype(int), 60) == n]
            g = [(i / n, j / n) for i in range(n + 1) for j in range(n + 1 - i)] if n else [(0, 0)]
            for u, v in g:
                pts.append(sel[:, 0] * (1 - u - v) + sel[:, 1] * u + sel[:, 2] * v)
        p = np.concatenate(pts)
        self.pts = p[np.unique((p / (step * .7)).round().astype(int), axis=0, return_index=True)[1]]
        self.box = np.array([self.pts.min(0), self.pts.max(0)])


def gap(a, Ma, b, Mb, skip=(), reach=.12):
    """(smallest distance, where in a's world) between two placed pieces; skip = [(point, radius)] joints left out."""
    best = (reach, None)
    A, B = np.array(Ma), np.array(Mb)
    for p, Mp, q, Mq in ((a, A, b, B), (b, B, a, A)):
        w = p.pts @ Mp[:3, :3].T + Mp[:3, 3]
        for c, r in skip:
            w = w[np.linalg.norm(w - np.array(c), axis=1) > r]
        inv = np.linalg.inv(Mq)
        l = w @ inv[:3, :3].T + inv[:3, 3]
        near = ((l > q.box[0] - best[0]) & (l < q.box[1] + best[0])).all(1)
        for x, xw in zip(l[near], w[near]):
            hit = q.tree.find_nearest(x, best[0])
            if hit[0] is not None and hit[3] < best[0]:
                best = (hit[3], Vector(xw))
    # Surfaces that cross count as clashes even where no sample lies on the other piece.
    rel = Mb.inverted() @ Ma
    if skip and best[0] < .004:                                # round a joint only the samples outside it count
        return -1., best[1]
    if not skip and best[0] < .03:
        moved = BVHTree.FromPolygons([tuple(v) for v in a.tri.reshape(-1, 3) @ np.array(rel)[:3, :3].T + np.array(rel)[:3, 3]],
                                     [(3 * i, 3 * i + 1, 3 * i + 2) for i in range(len(a.tri))])
        for i, _ in moved.overlap(b.tree):
            c = Ma @ Vector(a.tri[i].mean(0))
            return -1., c
    return best


class Truck:
    def __init__(self, name, work):
        self.t = t = load(name)
        self.kin = Kin(t)
        self.coll = geo.collection(name)
        self.parts = geo.collection(name + '_parts')
        k = self.kin
        self.sub = {n: to_object(f'{name}_Corner_{n}', s, self.parts) for n, s in corner.build(t, k).items()}
        self.motor = {n: to_object(f'{name}_Motor_{n}', s, self.parts) for n, s in corner.motor(t).items()}
        if KEPT:
            earth = 'Earth' if name.startswith('Earth') else 'Mars'
            for group, kind in ((self.sub, 'Corner'), (self.motor, 'Motor')):
                wear(group, f'{kind}{earth}Baja')
        self.body = to_object(f'{name}_Body', body.build(t), self.coll)
        if KEPT:                                                # the detailed body, X from the pads' height, in place of the layout's
            wear({'Body': self.body}, f"Body{'Earth' if name.startswith('Earth') else 'Mars'}Baja")
            self.body.data.transform(Matrix.Translation((0, 0, t['padHeight'])) @ self.body.matrix_world.inverted())
        self.wheel = grab(work / f"{t['wheel']}.blend", t['wheel'], self.parts)
        seat = grab(work / 'SeatBucket.blend', 'SeatBucket', self.parts)
        core = grab(work / 'CoreM.blend', 'CoreM', self.parts)
        kit = to_object(f'{name}_Kitten', body.kitten(), self.parts)
        st = t['seats']
        self.extra = []
        lo = min(v.co.z for v in seat.data.vertices)
        self.seat_flip = self.back_is_forward(seat)
        for g in (-1, 1):
            at = V(st['h'], g * st['y'], st['z'])
            o = bpy.data.objects.new(f'{name}_Seat', seat.data)
            o.matrix_world = Matrix.Translation(geo.P(at) - Vector((0, 0, lo))) @ (Matrix.Rotation(math.pi, 4, 'Z') if self.seat_flip else Matrix())
            o2 = bpy.data.objects.new(f'{name}_Kitten', kit.data)
            o2.matrix_world = Matrix.Translation(geo.P(at))
            self.extra += [o, o2]
        o = bpy.data.objects.new(f'{name}_CoreM', core.data)
        o.matrix_world = Matrix.Translation(geo.P(V(*t['core'])))
        self.extra.append(o)
        if KEPT:                                                # seats, crew and core stand on the layout's body only
            self.extra = []
        for o in self.extra:
            self.coll.objects.link(o)
        self.placed = {}
        for pl in PLACES:
            for n, src in list(self.sub.items()) + list(self.motor.items()) + [('Wheel', self.wheel)]:
                o = bpy.data.objects.new(f'{name}_{WHERE[pl].replace(" ", "")}_{n}', src.data)
                self.coll.objects.link(o)
                self.placed[pl, n] = o
        self.parts.hide_render = True
        bpy.context.view_layer.update()
        for n, group in (('Corner', self.sub), ('Motor', self.motor), ('Body', {'': self.body})):
            print('TRIS', name, n, {k_: sum(len(f.vertices) - 2 for f in o.data.polygons) for k_, o in group.items()})

    @staticmethod
    def back_is_forward(seat):
        top = [v.co.y for v in seat.data.vertices if v.co.z > .3]
        return sum(top) / len(top) > 0

    def local(self, n, M, k=None):
        """Matrix of a sub-part's geometry (built in the corner frame) for corner matrices M."""
        hub = Matrix.Translation(self.kin.hub)
        if n in self.sub:
            return M[n]
        return M['Upright'] @ hub @ (Matrix.Translation(Y_(self.t['motor']['length'])) if n == 'Wheel' else Matrix())

    def show_travel(self, steer):
        """For a picture only: right wheels at full bump, left ones at full droop, all steered."""
        up, down = self.t['travel']
        for (pl, n), o in self.placed.items():
            M, _ = self.kin.pose(up if pl[0] > 0 else -down, steer)
            src = self.sub.get(n)
            o.data = o.data.copy()                             # stretched pieces shear, so the mesh itself is moved
            o.data.transform(T @ place(self.t, *pl) @ self.local(n, M) @ TB @ (src.matrix_basis if src else Matrix()))
            o.matrix_world = Matrix()

    def pose(self, dx=0., steer=0.):
        M, info = self.kin.pose(dx, steer)
        for (pl, n), o in self.placed.items():
            src = self.sub.get(n)
            rest = src.matrix_basis if src else Matrix()
            o.matrix_world = T @ place(self.t, *pl) @ self.local(n, M) @ TB @ rest
        return info

    def check(self):
        t, k, name = self.t, self.kin, self.t['name']
        up, down, st = t['travel'][0], t['travel'][1], t['steerDeg'] * DEG
        P = {n: Piece([o]) for n, o in self.sub.items()}
        P['Spring'] = Piece([self.sub['SpringUpper']])
        P['Motor'] = Piece(list(self.motor.values()))
        P['Wheel'] = Piece([self.wheel], .02)
        P['Rim'] = Piece([self.wheel], .02, keep=lambda c: c[:, 1] < -.03)
        P['Can'] = Piece(list(self.motor.values()), keep=lambda c: c[:, 1] < t['motor']['length'] - .03)
        whole = Piece([self.body] + self.extra, .015)
        lowest = Piece([self.body], .03).box[0][0]
        c = t['corner']['shock']
        print(f"SHOCK {name} bump {k.lengths[0]:.3f} ride {k.lengths[1]:.3f} droop {k.lengths[2]:.3f} stroke {k.lengths[2] - k.lengths[0]:.3f} "
              f"unit {c['compressed']}..{c['extended']} margins {k.lengths[0] - c['compressed']:.3f} {c['extended'] - k.lengths[2]:.3f}")
        base_low = P['Base'].box[0][0] + t['padHeight']
        print(f"GROUND {name} body lowest {lowest:.3f}, corner bracket lowest {base_low:.3f}; at full bump {lowest - up:.3f}, {base_low - up:.3f}")
        q = k.q
        pairs = [(a, b) for a in ('Wheel',) for b in ('Base', 'UpperArm', 'LowerArm', 'SpringUpper', 'SpringLower', 'Coil', 'TieRod')]
        pairs += [('Can', 'Rim'), ('Upright', 'Rim')]
        pairs += [('Motor', b) for b in ('Base', 'UpperArm', 'LowerArm', 'SpringUpper', 'SpringLower', 'Coil', 'TieRod')]
        pairs += [('Upright', b) for b in ('Base', 'UpperArm', 'LowerArm', 'SpringUpper', 'SpringLower', 'Coil', 'TieRod')]
        pairs += [(a, b) for a in ('SpringUpper', 'SpringLower', 'Coil') for b in ('UpperArm', 'LowerArm', 'TieRod', 'Base')]
        pairs += [('TieRod', 'UpperArm'), ('TieRod', 'LowerArm'), ('UpperArm', 'LowerArm'), ('TieRod', 'Base')]
        pairs += [('UpperArm', 'Base'), ('LowerArm', 'Base')]
        worst = {}
        for label, dx in (('ride', 0.), ('bump', up), ('droop', -down)):
            for sl, sa in (('left', -st), ('straight', 0.), ('right', st)):
                M, info = k.pose(dx, sa)
                ends = {'upperBall': M['Upright'] @ q['upperBall'], 'lowerBall': M['Upright'] @ q['lowerBall']}
                sb, to = M['LowerArm'] @ q['springBottom'], M['Upright'] @ q['tieOuter']
                along = lambda p, h, n=9: [(p + V(0, 0, h * (i / (n - 1) * 2 - 1)), .062) for i in range(n)]
                leg = .29 if name.startswith('Earth') else .25
                skips = {frozenset(('Upright', 'UpperArm')): [(ends['upperBall'], .075), (M['Upright'] @ (q['upperBall'] + V(.068, 0, 0)), .075)],
                         frozenset(('Upright', 'LowerArm')): [(ends['lowerBall'], .075)],
                         frozenset(('Upright', 'TieRod')): [(to, .07)], frozenset(('TieRod', 'Base')): [(q['tieInner'], .085), (q['tieInner'] + V(.070, -.03, -.015), .075)],
                         frozenset(('SpringLower', 'LowerArm')): along(sb, .2), frozenset(('SpringUpper', 'Base')): along(q['springTop'], .24, 13),
                         frozenset(('UpperArm', 'Base')): along(q['upperHinge'], leg + .02, 15),
                         frozenset(('LowerArm', 'Base')): along(q['lowerHinge'], leg + .02, 15)}
                row = []
                for a, b in pairs:
                    d, at = gap(P[a], self.local('Wheel' if a in ('Wheel', 'Rim') else a, M),
                                P[b], self.local('Wheel' if b in ('Wheel', 'Rim') else b, M), skips.get(frozenset((a, b)), ()))
                    row.append((d, f'{a}-{b}', at))
                for pl in PLACES:
                    W = place(t, *pl)
                    for n in ('Wheel', 'Motor', 'Upright', 'UpperArm', 'LowerArm', 'SpringUpper', 'SpringLower', 'Coil', 'TieRod'):
                        d, at = gap(P[n], W @ self.local(n, M), whole, Matrix())
                        row.append((d, f'{n}-Body', at))
                for d, n, at in row:
                    if d < worst.get(n, (9,))[0]:
                        worst[n] = (d, f'{label} {sl}', at)
                hit = sorted({n for d, n, _ in row if d < 0})
                print(f"POSE {name} {label:5} {sl:8} spring {info['spring']:.3f} coil x{info['coil']:.2f} tie {info['tieLength']:.3f} x{info['tie']:.2f} "
                      f"arm {info['armDeg']:+.1f} deg, wheel in {info['inward']:.3f}, ball gap {info['ballGap'] * 1000:.1f} mm; clashes: {', '.join(hit) or 'none'}", flush=True)
        for n, (d, where, at) in sorted(worst.items(), key=lambda kv: kv[1][0]):
            if d < .075:
                print(f"CLEAR {name} {n:24} {'CLASH' if d < 0 else f'{d * 1000:5.0f} mm'}  {where:15} at " +
                      (', '.join(f'{v:.2f}' for v in at) if at else ''))
        area = {}
        for f in self.body.data.polygons:
            n = self.body.data.materials[f.material_index].name[5:]
            area[n] = area.get(n, 0) + f.area
        print(f"AREA {name} body m2 " + ', '.join(f'{n} {v:.2f}' for n, v in sorted(area.items())))
        w = P['Wheel'].box
        L, Wd = t['wheelbase'] + 2 * w[1][0], t['track'] + (w[1][1] - w[0][1])
        b = Piece([self.body], .03).box
        print(f"SIZE {name} body length {b[1][2] - b[0][2]:.2f} width {b[1][1] - b[0][1]:.2f} height {b[1][0]:.2f}; over the wheels {L:.2f} x {Wd:.2f}")
        hs = [max((o.matrix_world @ v.co).z for v in o.data.vertices) for o in self.extra]
        print(f'SEATS {name} tops {[round(h, 3) for h in hs]}, seat turned {self.seat_flip}')
        only = Piece([self.body], .015)
        for o in self.extra:
            p = Piece([o], .015)
            d, at = gap(p, Matrix(), only, Matrix())
            print(f"FIT {name} {o.name} to body {'touches/crosses' if d < 0 else f'{d * 1000:.0f} mm'} at {tuple(round(v, 2) for v in at) if at else None}")


def Y_(v):
    return V(0, v, 0)


def main():
    a = argparse.ArgumentParser()
    a.add_argument('--truck', nargs='+', default=['EarthBajaTruck', 'MarsBajaTruck'])
    a.add_argument('--work', type=Path, required=True)
    a.add_argument('--poses', action='store_true')
    a.add_argument('--save', action='store_true')
    a.add_argument('--kept', action='store_true')
    a = a.parse_args(sys.argv[sys.argv.index('--') + 1:])
    global KEPT
    KEPT = a.kept
    for name in a.truck:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        tr = Truck(name, a.work.resolve())
        tr.pose()
        bpy.context.view_layer.update()
        if a.poses:
            tr.check()
        if a.save:
            bpy.ops.wm.save_as_mainfile(filepath=str(a.work.resolve() / f'{name}.blend'), compress=True)
            print('SAVED', a.work / f'{name}.blend')
            tr.show_travel(20 * DEG)
            bpy.ops.wm.save_as_mainfile(filepath=str(a.work.resolve() / f'{name}-travel.blend'), compress=True, copy=True)


if __name__ == '__main__':
    main()
