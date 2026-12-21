"""Export one built module and merge the scene.

    blender --background --factory-startup out/<module>.blend --python export.py      export that module, then merge
    python export.py --merge                                                          merge only (any Python)

Writes, for module M:
  assets/Meshes/Complex/<M>.glb             every piece and owned prop, in the asset frame (+X up, +Y east, +Z north),
                                            relative to its place in the scene (pieces) or its own origin (props)
  assets/Meshes/Complex/<M>_Collision.glb   closed convex hulls _ColMesh_PreGameComplex_<M>_<n> (host only)
  assets/PreGameComplex_<M>.xml             mesh atlases, one StaticObject per piece and prop, collider-only StaticObjects
  art/complex/scene/<M>.json                the module's part of the scene (pieces, props, colliders, lights, ...)
and merges every part into complex/game/Content/scene.json (schema 1, site frame, yaw in degrees).

Site to asset: (x, y, z) -> (z, x, y). Colliders: Box lengths X (up), Y, Z; Collider2Asmb is XYZ Euler radians
(R = Rz Ry Rx, as QuaternionEx.CreateFromXyzRadians); a cylinder's axis is its local Y.
"""
import json
import math
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import layout  # noqa: E402
import materials  # noqa: E402

KIT_MODULES = ['shells', 'vab', 'railway', 'pad', 'admin', 'science', 'crew', 'grounds', 'dish', 'cart', 'proving', 'engines', 'mcdeans', 'catman', 'roverlab']


def asset(v):
    return (v[2], v[0], v[1])


def rz(v, deg):
    a = math.radians(deg)
    c, s = math.cos(a), math.sin(a)
    return (v[0] * c - v[1] * s, v[0] * s + v[1] * c, v[2])


def r4(x):
    return round(float(x), 4)


def fmt(x):
    s = f'{x:.4f}'.rstrip('0').rstrip('.')
    return '0' if s in ('-0', '') else s


def sphere(points):
    xs, ys, zs = zip(*points)
    c = ((min(xs) + max(xs)) / 2, (min(ys) + max(ys)) / 2, (min(zs) + max(zs)) / 2)
    return [r4(c[0]), r4(c[1]), r4(c[2]), r4(max(math.dist(c, p) for p in points) + .01)]


# -- inside Blender -----------------------------------------------------------------------------------------------------------------
# Only these opaque solids have been checked for matching caps. Panels, foliage, glass and the
# domes' smooth joints need their reverse faces or their original normals.
CAP_MESHES = {
    'Railway_Platform', 'Railway_Locomotives',
    'Pad_Deflector', 'Pad_Kerb', 'Pad_Walls', 'Pad_Trench', 'Pad_Tower', 'Pad_Ramp', 'Pad_RampWalls',
    'Grounds_PlazaRings', 'Grounds_Road0', 'Grounds_Road1', 'Grounds_Road2',
    'Grounds_Kerb0', 'Grounds_Kerb1', 'Grounds_Kerb2', 'Grounds_Kerb3',
    'Proving_TyreWalls', 'Proving_StartLine', 'Prop_TyreStack', 'Prop_SlalomPost', 'Prop_SpareWheel',
}


def remove_internal_caps(me):
    """Drop exact back-to-back contacts between closed solids after unwrap, only on the export copy."""
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(me)
    groups = {}
    for face in bm.faces:
        points = [tuple(v.co) for v in face.verts]
        groups.setdefault(tuple(sorted(points)), []).append((face, points))
    cut = set()
    for group in groups.values():
        if len(group) != 2:
            continue
        (a, p), (b, q) = group
        if len(set(p)) != len(p) or set(a.verts).intersection(b.verts):
            continue
        if not all(e.is_manifold for f in (a, b) for e in f.edges):
            continue
        # Same perimeter, exactly opposite winding and planar even if glTF picks opposite diagonals.
        i = q.index(p[0])
        if any(point != q[i - j] for j, point in enumerate(p)):
            continue
        n = layout.cross(layout.sub(p[1], p[0]), layout.sub(p[2], p[0]))
        if not any(n) or any(layout.dot(n, layout.sub(v, p[0])) for v in p[3:]):
            continue
        cut.update((a, b))
    # Keep the original mesh if a smooth edge on the boundary would change a surviving normal.
    if any(e.smooth and any(g not in cut for g in e.link_faces) for f in cut for e in f.edges):
        print(f'WARN {me.name}: kept internal caps to preserve smooth edges', flush=True)
        bm.free()
        return
    if cut:
        bmesh.ops.delete(bm, geom=list(cut), context='FACES')
        bm.to_mesh(me)
    bm.free()


def prune_contained_boxes(colliders):
    """Omit boxes fully enclosed by another box in the same collision activation group."""
    import numpy as np

    groups = {}
    for index, collider in enumerate(colliders):
        if collider['type'] == 'box':
            groups.setdefault((collider['building'], collider['moves']), []).append(index)
    removed = set()
    for indices in groups.values():
        centres = np.array([colliders[i]['centre'] for i in indices])
        axes = np.array([colliders[i]['axes'] for i in indices])
        half = np.array([colliders[i]['size'] for i in indices]) / 2
        extent = np.einsum('ijk,ij->ik', np.abs(axes), half)
        lo, hi = centres - extent, centres + extent
        # Keep larger boxes first. The earlier of equal-sized duplicates wins.
        order = np.argsort(-np.prod(half, axis=1), kind='stable')
        keep = np.zeros(len(indices), dtype=bool)
        tolerance = 1e-7
        for i in order:
            candidates = np.flatnonzero(keep & np.all(lo <= lo[i] + tolerance, axis=1)
                                        & np.all(hi >= hi[i] - tolerance, axis=1))
            enclosed = False
            for j in candidates:
                local = axes[j] @ (centres[i] - centres[j])
                support = np.abs(axes[j] @ axes[i].T) @ half[i]
                if np.all(np.abs(local) + support <= half[j] + tolerance):
                    enclosed = True
                    break
            if enclosed:
                removed.add(indices[i])
            else:
                keep[i] = True
    return [c for i, c in enumerate(colliders) if i not in removed]


def export_module():
    import bmesh
    import bpy
    from mathutils import Matrix, Vector

    meta = json.loads(bpy.data.texts['complex_meta'].as_string())
    module = meta['module']
    Mod = module.capitalize()
    layout.MESHES.mkdir(parents=True, exist_ok=True)
    layout.FRAGMENTS.mkdir(parents=True, exist_ok=True)
    coll = bpy.data.collections.new('Export')
    bpy.context.scene.collection.children.link(coll)
    TO = Matrix(((0, 0, 1, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1)))

    def game_copy(src, pos, yaw):
        me = src.data.copy()
        name = src.name
        src.name = f'src_{name}'
        src.data.name = f'src_{name}'
        me.name = name
        me.materials.clear()
        if name.removeprefix('PreGameComplex_') in CAP_MESHES:
            remove_internal_caps(me)
        if name == 'PreGameComplex_Proving_MapSign':
            import proving_entrance
            proving_entrance.remove_covered_letters(me)
        m = TO @ Matrix.Rotation(math.radians(-yaw), 4, 'Z') @ Matrix.Translation((-pos[0], -pos[1], -pos[2]))
        me.transform(m)
        if m.determinant() < 0:
            me.flip_normals()
        ob = bpy.data.objects.new(name, me)
        coll.objects.link(ob)
        return ob

    pieces, objs = [], []
    for p in meta['pieces']:
        src = bpy.data.objects[p['object']]
        verts = [tuple(v.co) for v in src.data.vertices]
        if p.get('moves'):
            pos, yaw = tuple(p['pivot']), float(p.get('yaw', 0.0))
        else:
            xs, ys, zs = zip(*verts)
            pos, yaw = (round((min(xs) + max(xs)) / 2, 2), round((min(ys) + max(ys)) / 2, 2), round(min(zs), 2)), 0.0
        ob = game_copy(src, pos, yaw)
        objs.append(ob)
        entry = dict(object=p['object'], zone=p['zone'], pos=[r4(x) for x in pos], yaw=yaw, sphere=sphere(verts),
                     distance=p['distance'], shadow=p['shadow'], interior=p['interior'], material=p['material'],
                     triangles=sum(len(f.vertices) - 2 for f in ob.data.polygons))
        if p.get('moves'):
            entry.update(moves=p['moves'], pivot=[r4(x) for x in p['pivot']], axis=list(p.get('axis') or (0, 0, 1)))
        pieces.append(entry)
    props, gear = [], []
    cart_gear = {'CartArm', 'CartUpright', 'CartSpringUpper', 'CartSpringLower', 'CartCoil', 'CartWheel'}
    for p in meta['props']:
        src = bpy.data.objects[p['object']]
        if 'interior' in p:   # repeated architecture has a tight, possibly off-centre sphere
            p['bounds'] = sphere([tuple(v.co) for v in src.data.vertices])
        ob = game_copy(src, (0, 0, 0), 0.0)
        if module == 'cart' and p['name'] in cart_gear:
            ob.name = ob.data.name = 'OutOfOptions_Rover_CartGear_' + p['name'].removeprefix('Cart')
            gear.append(ob)
            continue
        objs.append(ob)
        props.append(dict(p, triangles=sum(len(f.vertices) - 2 for f in ob.data.polygons)))

    def write(objects, path):
        bpy.ops.object.select_all(action='DESELECT')
        for o in objects:
            o.select_set(True)
        bpy.context.view_layer.objects.active = objects[0]
        bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', use_selection=True, export_yup=False,
                                  export_animations=False, export_skins=False, export_morph=False, export_tangents=False,
                                  export_materials='NONE', export_apply=False)
        print('EXPORT', path.name, path.stat().st_size // 1024, 'KB', flush=True)

    glb = layout.MESHES / f'{Mod}.glb'
    if objs:
        write(objs, glb)
        if module == 'proving':
            import proving_rocks
            proving_rocks.order_indices(glb)
    elif glb.exists():
        glb.unlink()
    if gear:
        write(gear, layout.OOO_ROVERS / 'assets/Meshes/OutOfOptions_Rover_CartGear.glb')

    # Colliders: one static object per building (or moving thing), boxes and cylinders as shapes, hulls as meshes.
    original_count = len(meta['colliders'])
    meta['colliders'] = prune_contained_boxes(meta['colliders'])
    if original_count != len(meta['colliders']):
        print('COLLIDERS', original_count - len(meta['colliders']), 'contained boxes omitted', flush=True)
    groups = {}
    for c in meta['colliders']:
        key = c['moves'] or c['building']
        groups.setdefault(key, []).append(c)
    hulls, col_objects, xml_cols = [], [], []
    moving = {p['moves']: p for p in meta['pieces'] if p.get('moves')}

    def centre_of(c):
        if c['type'] == 'box':
            return c['centre']
        if c['type'] == 'cylinder':
            return layout.lerp(c['p0'], c['p1'], .5)
        n = len(c['points'])
        return [sum(p[i] for p in c['points']) / n for i in range(3)]

    # Fixed groups spread over more than CELL metres are cut into CELL x CELL cells, so each object's sphere stays small.
    CELL = 120.0
    split = {}
    for key, cs in groups.items():
        cxy = [centre_of(c) for c in cs]
        xs, ys = [p[0] for p in cxy], [p[1] for p in cxy]
        if cs[0]['moves'] or max(max(xs) - min(xs), max(ys) - min(ys)) <= CELL:
            split[key] = cs
            continue
        cells = {}
        for c, p in zip(cs, cxy):
            cells.setdefault((math.floor(p[0] / CELL), math.floor(p[1] / CELL)), []).append(c)
        for i, ck in enumerate(sorted(cells)):
            split[f'{key}{i}'] = cells[ck]
            for c in cells[ck]:
                c['zone_key'] = key
    groups = split
    for key, cs in groups.items():
        pts = []
        for c in cs:
            if c['type'] == 'box':
                for sx in (-1, 1):
                    for sy in (-1, 1):
                        for sz in (-1, 1):
                            pts.append(tuple(c['centre'][i] + sum(s * c['size'][k] / 2 * c['axes'][k][i]
                                                                  for k, s in enumerate((sx, sy, sz))) for i in range(3)))
            elif c['type'] == 'cylinder':
                pts += [tuple(c['p0']), tuple(c['p1'])]
            else:
                pts += [tuple(p) for p in c['points']]
        sph = sphere(pts)
        mv = cs[0]['moves']
        if mv and mv in moving:
            pos, yaw = tuple(moving[mv]['pivot']), float(moving[mv].get('yaw', 0.0))
        else:
            pos, yaw = (round(sph[0], 2), round(sph[1], 2), 0.0), 0.0
        oid = f'PreGameComplex_{Mod}_{key[0].upper() + key[1:]}_Colliders'

        def loc(p):
            return asset(rz((p[0] - pos[0], p[1] - pos[1], p[2] - pos[2]), -yaw))

        def vec(v):
            return asset(rz(tuple(v), -yaw))

        shapes = []
        for c in cs:
            if c['type'] == 'box':
                ax = [vec(a) for a in c['axes']]
                ln = list(c['size'])
                cols = [ax[2], ax[0], ax[1]]                 # box X = site-local up (z), Y = x, Z = y
                lens = [ln[2], ln[0], ln[1]]
                R = Matrix(((cols[0][0], cols[1][0], cols[2][0]), (cols[0][1], cols[1][1], cols[2][1]), (cols[0][2], cols[1][2], cols[2][2])))
                if R.determinant() < 0:
                    R.col[2] *= -1
                e = R.to_euler('XYZ')
                shapes.append(('Box', loc(c['centre']), (e.x, e.y, e.z), dict(LengthX=lens[0], LengthY=lens[1], LengthZ=lens[2])))
            elif c['type'] == 'cylinder':
                a = layout.norm(vec(layout.sub(c['p1'], c['p0'])))
                ref = (1, 0, 0) if abs(a[0]) < .9 else (0, 0, 1)
                x = layout.norm(layout.cross(a, ref))
                z = layout.cross(x, a)
                R = Matrix(((x[0], a[0], z[0]), (x[1], a[1], z[1]), (x[2], a[2], z[2])))
                e = R.to_euler('XYZ')
                h = math.dist(c['p0'], c['p1'])
                shapes.append(('Cylinder', loc(layout.lerp(c['p0'], c['p1'], .5)), (e.x, e.y, e.z), dict(LengthY=h, Radius=c['radius'])))
            else:
                name = f'_ColMesh_PreGameComplex_{Mod}_{len(hulls) + 1}'
                bm = bmesh.new()
                for p in c['points']:
                    bm.verts.new(loc(p))
                res = bmesh.ops.convex_hull(bm, input=bm.verts[:])
                bmesh.ops.delete(bm, geom=[g for g in set(res['geom_interior'] + res['geom_unused'])
                                           if isinstance(g, bmesh.types.BMVert)], context='VERTS')
                bmesh.ops.triangulate(bm, faces=bm.faces[:])
                ctr = sum((v.co for v in bm.verts), Vector()) / len(bm.verts)
                bm.normal_update()
                for f in bm.faces:                            # outward, by the centre (recalc can fail on flat hulls)
                    if f.normal.dot(f.calc_center_median() - ctr) < 0:
                        f.normal_flip()
                bm.loops.layers.uv.new('UVMap')
                me = bpy.data.meshes.new(name)
                bm.to_mesh(me)
                bm.free()
                ob = bpy.data.objects.new(name, me)
                coll.objects.link(ob)
                hulls.append(ob)
                shapes.append(('ConvexHull', (0, 0, 0), (0, 0, 0), dict(Mesh=name)))
        xml_cols.append((oid, shapes))
        entry = dict(object=oid, zone=cs[0].get('zone_key', key) if not mv else moving.get(mv, {}).get('zone', key), pos=[r4(x) for x in pos], yaw=yaw,
                     sphere=sph, count=len(shapes))
        if mv:
            entry.update(moves=mv, pivot=[r4(x) for x in pos])
        col_objects.append(entry)
    cglb = layout.MESHES / f'{Mod}_Collision.glb'
    if hulls:
        write(hulls, cglb)
    elif cglb.exists():
        cglb.unlink()

    # XML
    out = ['<Assets>', f'  <!-- ooo-launch-complex launch complex, module {module}: written by art/complex/export.py from m_{module}.py.',
           '       Asset frame +X up, +Y east, +Z north. Drawn and collided by the launch-complex system from scene.json. -->']
    if objs:
        out.append(f'  <MeshAtlas Id="PreGameComplex_{Mod}_Atlas" Path="Meshes/Complex/{Mod}.glb" />')
    if hulls:
        out.append(f'  <MeshAtlas Id="PreGameComplex_{Mod}_CollisionAtlas" Path="Meshes/Complex/{Mod}_Collision.glb" HostOnly="true" />')
    for p in list(meta['pieces']) + props:
        mat = materials.mat_id(p['material'])
        out += [f'  <StaticObject Id="{p["object"]}">', '    <PartModels>', f'      <PartModel Key="{p["object"]}_Model">',
                f'        <Mesh Ref="{p["object"]}" />', f'        <Material Ref="{mat}" />']
        if materials.terrain(p['material']):
            out.append('        <Terrain>true</Terrain>')
        shadow = p.get('shadow', not materials.blended(p['material']) and p.get('height', 1) >= .5)
        if not shadow:
            out.append('        <ShadowCaster>false</ShadowCaster>')
        out += ['      </PartModel>', '    </PartModels>', '  </StaticObject>']
    for oid, shapes in xml_cols:
        out += [f'  <StaticObject Id="{oid}">', '    <Colliders>', '      <Collider Key="Shapes">', '        <Colliders>']
        for i, (kind, l, e, extra) in enumerate(shapes):
            out.append(f'          <{kind} Key="{kind[0]}{i + 1}">')
            out.append(f'            <LocationAsmb X="{fmt(l[0])}" Y="{fmt(l[1])}" Z="{fmt(l[2])}" />')
            out.append(f'            <Collider2Asmb X="{e[0]:.5f}" Y="{e[1]:.5f}" Z="{e[2]:.5f}" />')
            for k, v in extra.items():
                out.append(f'            <Mesh Ref="{v}" />' if k == 'Mesh' else f'            <{k} M="{fmt(v)}" />')
            out.append(f'          </{kind}>')
        out += ['        </Colliders>', '      </Collider>', '    </Colliders>', '  </StaticObject>']
    out.append('</Assets>')
    (layout.ASSETS / f'PreGameComplex_{Mod}.xml').write_text('\n'.join(out) + '\n', encoding='utf-8')
    print('XML', f'PreGameComplex_{Mod}.xml', flush=True)

    # Collider shapes as convex polytopes in site metres (planes n.x <= d, and corners), for check.py.
    def polytope(c):
        if c['type'] == 'box':
            planes, corners = [], []
            for k in range(3):
                a = c['axes'][k]
                d = layout.dot(a, c['centre'])
                planes += [list(a) + [d + c['size'][k] / 2], [-a[0], -a[1], -a[2], -d + c['size'][k] / 2]]
            for sx in (-1, 1):
                for sy in (-1, 1):
                    for sz in (-1, 1):
                        corners.append([c['centre'][i] + sum(s_ * c['size'][k] / 2 * c['axes'][k][i]
                                                             for k, s_ in enumerate((sx, sy, sz))) for i in range(3)])
            return planes, corners
        if c['type'] == 'cylinder':
            p0, p1, r = c['p0'], c['p1'], c['radius']
            ax = layout.norm(layout.sub(p1, p0))
            ref = (1, 0, 0) if abs(ax[0]) < .9 else (0, 1, 0)
            u = layout.norm(layout.cross(ax, ref))
            w = layout.cross(ax, u)
            planes = [list(ax) + [layout.dot(ax, p1)], [-ax[0], -ax[1], -ax[2], -layout.dot(ax, p0)]]
            corners = []
            for i in range(16):
                t = math.tau * i / 16
                n = tuple(u[j] * math.cos(t) + w[j] * math.sin(t) for j in range(3))
                planes.append(list(n) + [layout.dot(n, p0) + r])
                corners += [[p[j] + n[j] * r for j in range(3)] for p in (p0, p1)]
            return planes, corners
        bm = bmesh.new()
        for q in c['points']:
            bm.verts.new(q)
        res = bmesh.ops.convex_hull(bm, input=bm.verts[:])
        bmesh.ops.delete(bm, geom=[g for g in set(res['geom_interior'] + res['geom_unused']) if isinstance(g, bmesh.types.BMVert)],
                         context='VERTS')
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        bm.normal_update()
        corners = [list(v.co) for v in bm.verts]
        ctr = sum((v.co for v in bm.verts), Vector()) / len(bm.verts)
        planes = []
        for f in bm.faces:
            n = f.normal.copy()
            if n.length < .5:
                continue
            d = n.dot(f.verts[0].co)
            if n.dot(ctr) > d:                     # orient away from the centre (recalc can fail on flat hulls)
                n, d = -n, -d
            planes.append(list(n) + [d])
        bm.free()
        return planes, corners

    shapes_out = []
    for c in meta['colliders']:
        planes, corners = polytope(c)
        shapes_out.append(dict(type=c['type'], building=c['building'], moves=c['moves'],
                               planes=[[r4(x) for x in pl] for pl in planes], corners=[[r4(x) for x in q] for q in corners]))
    pieces_out = [dict(object=p['object'], moves=p.get('moves'), interior=p['interior']) for p in meta['pieces']]
    (layout.OUT / f'{module}.check.json').write_text(json.dumps(dict(module=module, colliders=shapes_out, pieces=pieces_out)),
                                                    encoding='utf-8')

    frag = dict(module=module, pieces=pieces, props=props, placements=meta['placements'], colliders=col_objects,
                lights=meta['lights'], interactables=meta['interactables'], places=meta['places'])
    (layout.FRAGMENTS / f'{module}.json').write_text(json.dumps(frag, indent=1), encoding='utf-8')
    print('FRAGMENT', module, len(pieces), 'pieces', len(col_objects), 'collider objects', flush=True)


# -- merge (any Python) ---------------------------------------------------------------------------------------------------------------
def merge():
    frags = {}
    for m in KIT_MODULES:
        f = layout.FRAGMENTS / f'{m}.json'
        if f.exists():
            frags[m] = json.loads(f.read_text(encoding='utf-8'))
    owned = {p['name']: p for fr in frags.values() for p in fr['props']}
    scene = dict(schema=1, about='Written by art/complex/export.py from the module fragments in art/complex/scene/. Site frame: '
                 'metres, x east, y north, z up; yaw in degrees counter-clockwise from east. Pieces and props are static objects '
                 'of assets/PreGameComplex_*.xml placed at pos turned by yaw; colliders are collider-only static objects, one per '
                 'building and module; moving pieces turn about pivot (axis) and carry their colliders.',
                 pieces=[], props=[], lights=[], interactables=[], places=[], colliders=[])
    grouped = {}
    for m, fr in frags.items():
        for p in fr['pieces']:
            scene['pieces'].append({k: p[k] for k in p if k != 'triangles'})
        for pl in fr['placements']:
            model = owned.get(pl['prop'])
            if model and 'bounds' in model:
                if pl['scale'] != 1:
                    raise ValueError(f'{pl["prop"]}: a structural piece must be placed at scale 1')
                pos, yaw = [r4(x) for x in pl['pos']], r4(pl['yaw'])
                centre = layout.add(pos, rz(model['bounds'][:3], yaw))
                scene['pieces'].append(dict(object=model['object'], zone=pl['zone'], pos=pos, yaw=yaw,
                                            sphere=[r4(x) for x in centre] + [model['bounds'][3]],
                                            distance=pl.get('distance', model['distance']), shadow=model['shadow'],
                                            interior=model['interior'], material=model['material']))
                continue
            distance = pl.get('distance', model['distance'] if model else 0)
            grouped.setdefault((pl['prop'], pl['zone'], distance), []).extend(
                [r4(pl['pos'][0]), r4(pl['pos'][1]), r4(pl['pos'][2]), r4(pl['yaw']), r4(pl['scale'])])
        scene['lights'] += fr['lights']
        scene['interactables'] += fr['interactables']
        scene['places'] += fr['places']
        scene['colliders'] += fr['colliders']
    missing = set()
    for (prop, zone, distance), places in sorted(grouped.items()):
        o = owned.get(prop)
        if o is None:
            missing.add(prop)
            continue
        scene['props'].append(dict(object=o['object'], zone=zone, distance=distance, material=o['material'],
                                   height=r4(o['height']), sphere=r4(max(o.get('sphere', 1.0), .05)), places=places))
    if missing:
        print('WARN props placed but not built yet:', ', '.join(sorted(missing)))
    text = json.dumps(scene, separators=(',', ':'))
    # one entry per line: readable diffs, small file
    for k in ('pieces', 'props', 'lights', 'interactables', 'places', 'colliders'):
        text = text.replace(f'"{k}":[{{', f'"{k}":[\n{{')
    text = text.replace('},{"object"', '},\n{"object"').replace('},{"kind"', '},\n{"kind"').replace('},{"id"', '},\n{"id"')
    layout.SCENE.write_text(text + '\n', encoding='utf-8')
    print('SCENE', len(scene['pieces']), 'pieces', len(scene['props']), 'prop lists', len(scene['colliders']), 'collider objects',
          len(scene['lights']), 'lights', len(scene['interactables']), 'interactables', len(scene['places']), 'places')


if __name__ == '__main__':
    try:
        import bpy  # noqa: F401
        export_module()
    except ImportError:
        pass
    merge()
