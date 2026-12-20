"""Module API of the launch complex models. One file m_<module>.py per module builds everything of that module through
this API and nothing else; modules never import or edit each other, so they can be replaced in parallel.

    blender --background --factory-startup --python kit.py -- --module vab        -> out/vab.blend

Site frame throughout: metres, x east, y north, z up (layout.py). Every size comes from layout.json via `layout`.

    # m_science.py
    from kit import Module, layout as lay, L
    M = Module('science')                         # zone and building default to the module's name
    B = lay.BUBBLES['science']

    # Pieces: one static object each, one material, drawn and culled as one. Same name again adds to it.
    with M.piece('Benches', 'GreySteel', interior=True) as s:     # s: geo.Shape in site metres (box, obox, cylinder,
        s.box((x0, y0, z0), (x1, y1, z1))                         #    lathe, sweep, hull, prism, tube_path, beam ...)
        s.prism_z(outline, z0, z1)                                #    plus prism_z, ring, cyl_z, plate (kit.Mesh)
    M.slab('Floor', lay.floor_outline('science'), top=lay.FLOOR, thickness=.6, material='FloorConcrete')
    # -> floor tiles of at most 36 m (interior pieces stay under 40 m across) and one hull collider per tile

    # Props: small repeated things, built once by their owner (PROPS below), placed by anyone.
    with M.prop('Rack', 'Props') as s:            # local frame: origin on the floor, front facing +x
        s.box((-.25, -.4, 0), (.25, .4, 1.3))
    M.place('Rack', (x, y, z), yaw=90)            # yaw in degrees counter-clockwise from east; scale optional
    M.desk((x, y, z_top), yaw=0)                  # one of the four desk clusters (mug, pad, pens, notes, frame)
    # Repeated architecture: prop(..., structure='interior' or 'exterior'), then place at scale 1. Each placement
    # becomes a scene piece with its own culling sphere and offscreen shadows, all sharing one mesh and model.

    # Colliders (boxes, cylinders, convex hulls only), grouped per building into collider-only static objects.
    M.collider_box(centre, (sx, sy, sz), yaw=0)   # or rot=((ax), (ay), (az)) for tilted boxes
    M.collider_cylinder(p0, p1, r)
    M.collider_hull(points)
    M.stair('NorthStair', [(x, y, z), ...], width=3, material='GreySteel')   # steps of 0.12 m + one ramp per flight
    M.ramp(bottom, top, width)                    # a ramp collider alone

    M.light('point', (x, y, z), range=14, intensity=400, when='indoor')     # 'indoor', 'night' (outdoors), 'always' (screens)
    M.interactable('design-station', 'box', centre, (sx, sy, sz), yaw=0)    # or 'cylinder', size (diameter, diameter, height)
    M.visit('science', 'Science Center', (x, y, z), yaw=180)                # where a visiting kitten appears

    # Moving pieces: built at rest in site metres; the game turns them about `pivot` (axis optional, default up).
    with M.piece('Arm', 'GreySteel', moves='centrifuge', pivot=(x, y, z)) as s: ...
    M.collider_box(..., moves='platform')         # colliders that ride along

Pieces become PreGameComplex_<Module>_<Piece> (static object and mesh), props PreGameComplex_Prop_<Prop>. Colliders of
module M for building b become PreGameComplex_<M>_<b>_Colliders. export.py writes the glb, the xml and the module's
part of scene.json; check.py holds budgets, shells, clearances and walks.

Prop ownership and budgets (triangles): PROPS. Module budgets: BUDGETS. A module builds only the props it owns; parked
carts are props of `cart` placed by `grounds` at every bay that holds one.
"""
import contextlib
import importlib
import json
import math
import zlib
import random
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.path.append(str(HERE.parents[2] / 'ooo-rovers' / 'art'))  # shared geo.py, after the complex's own art tools

import layout  # noqa: E402
import materials  # noqa: E402

L = layout.L

BUDGETS = {'shells': 220000, 'vab': 90000, 'railway': 70000, 'pad': 120000, 'admin': 90000, 'science': 80000,
           'crew': 70000, 'grounds': 60000, 'dish': 60000, 'cart': 12000,
           'proving': 60000, 'engines': 60000, 'mcdeans': 4000, 'catman': 200, 'roverlab': 3000}
MODULES = list(BUDGETS)

PROPS = {   # name: (owner module, triangles)
    'CatmanBadge': ('catman', 4),
    'RoverPlinth': ('roverlab', 240), 'RoverWorkbench': ('roverlab', 60),
    'Mug': ('admin', 60), 'PaperPad': ('admin', 12), 'Pen': ('admin', 12), 'Keyboard': ('admin', 12),
    'Mouse': ('admin', 20), 'Monitor': ('admin', 40), 'DeskPhone': ('admin', 40), 'Lamp': ('admin', 60),
    'Bin': ('admin', 30), 'Chair': ('admin', 220), 'Cubicle': ('admin', 120), 'Console': ('admin', 260),
    'TheatreSeat': ('admin', 160), 'Sofa': ('admin', 200), 'Table': ('admin', 60),
    'DeskClusterA': ('admin', 160), 'DeskClusterB': ('admin', 160), 'DeskClusterC': ('admin', 160),
    'DeskClusterD': ('admin', 160),
    'Headset': ('admin', 60), 'Binder': ('admin', 12), 'Jacket': ('admin', 60), 'CatToy': ('admin', 40),
    'Stool': ('admin', 60), 'FilingCabinet': ('admin', 36),
    'AdminArch': ('admin', 296), 'AdminArchLong': ('admin', 360), 'AdminArchRear': ('admin', 360),
    'AdminArchFoot': ('admin', 56), 'AdminDownlight': ('admin', 40), 'OfficePendant': ('admin', 48),
    'AdminPlanter': ('admin', 112), 'AdminSoil': ('admin', 96),
    'Locker': ('crew', 80), 'Bunk': ('crew', 600), 'Suit': ('crew', 1400), 'Recliner': ('crew', 260),
    'Treadmill': ('crew', 220), 'ExerciseBike': ('crew', 200), 'Helmet': ('crew', 400), 'Boots': ('crew', 80),
    'CrewDesk': ('crew', 84), 'CrewRackFace': ('crew', 48), 'CrewMonitor': ('crew', 64),
    'CrewDeckLight': ('crew', 12), 'CrewCableTray': ('crew', 40), 'CrewShortTray': ('crew', 40), 'CrewTrayHanger': ('crew', 60),
    'ToolChest': ('vab', 60), 'Cone': ('vab', 40), 'Barrel': ('vab', 50), 'Crate': ('vab', 12),
    'Extinguisher': ('vab', 60),
    'Rack': ('science', 40), 'Workbench': ('science', 60),
    'BenchMonitor': ('science', 36), 'RollingMonitor': ('science', 84),
    'ToolTrolley': ('science', 160), 'PartTray': ('science', 40), 'CableReel': ('science', 120), 'CompCase': ('science', 40),
    'CleanSuit': ('science', 160), 'Glassware': ('science', 160), 'Microscope': ('science', 120), 'CamTripod': ('science', 120),
    'GrowRack': ('science', 600), 'Printer3D': ('science', 120), 'Whiteboard': ('science', 80), 'FumeHood': ('science', 160),
    'LabIsland': ('science', 160), 'Rock': ('science', 60),
    'Plant': ('grounds', 150), 'Bollard': ('grounds', 100), 'PathLamp': ('grounds', 120), 'Tree': ('grounds', 1500),
    'TreeFar': ('grounds', 450), 'TreePalmFar': ('grounds', 300),
    'Shrub': ('grounds', 300), 'TreePalm': ('grounds', 900), 'PlantPalm': ('grounds', 150), 'PlantFern': ('grounds', 150),
    'ParkBench': ('grounds', 220), 'BikeRack': ('grounds', 120), 'ChargePost': ('grounds', 140), 'LitterBin': ('grounds', 100),
    'FlagPole': ('grounds', 140),
    'McDeans': ('mcdeans', 4000),
    'StreetLamp': ('grounds', 160), 'PlazaLamp': ('grounds', 260), 'FloodPole': ('grounds', 200), 'Uplight': ('grounds', 40),
    'Cart': ('cart', 9000), 'CartBlue': ('cart', 9000), 'CartOrange': ('cart', 9000),
    'CartBody': ('cart', 2500), 'CartBodyBlue': ('cart', 2500), 'CartBodyPink': ('cart', 2500),
    'CartWheel': ('cart', 1400), 'CartAxle': ('cart', 100),
    'CartArm': ('cart', 100), 'CartUpright': ('cart', 100), 'CartSpringUpper': ('cart', 100),
    'CartSpringLower': ('cart', 100), 'CartCoil': ('cart', 620),
    'Sleeper': ('railway', 160), 'TrackBox': ('railway', 300), 'RailFloodlight': ('railway', 400),
    'Boulder1': ('proving', 700), 'Boulder2': ('proving', 700), 'Boulder3': ('proving', 700), 'Boulder4': ('proving', 700),
    'Boulder5': ('proving', 700), 'MarkerPost': ('proving', 80), 'TyreStack': ('proving', 700), 'SlalomPost': ('proving', 80),
    'SpareWheel': ('proving', 500), 'FloodMast': ('proving', 600),
    'VabLiftFrame': ('vab', 420),
    'VabStairFrameN': ('vab', 600), 'VabStairFrameS': ('vab', 600),
    'VabStairGrateN': ('vab', 240), 'VabStairGrateS': ('vab', 240),
    'PadLightningFrame': ('pad', 2400), 'PadTowerStairs': ('pad', 640), 'PadRainbird': ('pad', 760),
    'EngHut': ('engines', 420), 'EngCamBox': ('engines', 160), 'EngBeacon': ('engines', 260), 'EngSmall': ('engines', 700),
}
# Furniture over 0.4 m gets one box collider wherever it is placed: full sizes (along the prop's x, y, z), centred over
# its origin. Not the cart (a parked cart turns into a vehicle) and not things that stand on other furniture.
PROP_BOX = {
    'Chair': (.6, .6, .7), 'Cubicle': (1.6, 1.6, 1.1), 'Console': (.8, 1.56, .75), 'TheatreSeat': (.6, .64, .72),
    'Sofa': (.9, 2.0, .6), 'Table': (1.0, 1.6, .47), 'Locker': (.4, .36, 1.3), 'Bunk': (.8, 1.5, 1.25), 'Suit': (.5, .6, 1.25),
    'Recliner': (.9, .62, .68), 'Treadmill': (1.2, .55, .9), 'ExerciseBike': (.7, .4, .8),
    'ToolChest': (.6, .9, .7), 'Barrel': (.5, .5, .58), 'Crate': (.8, .8, .6), 'Workbench': (2.0, .8, .6), 'Rack': (.6, .8, 1.3),
    'ToolTrolley': (.5, .8, .62), 'CableReel': (.5, .35, .5), 'CamTripod': (.5, .5, 1.1), 'GrowRack': (.5, 1.4, 1.25),
    'Whiteboard': (.4, 1.6, 1.4), 'FumeHood': (.75, 1.3, 1.5), 'LabIsland': (1.0, 2.2, .62), 'Rock': (.8, .7, .45),
    'Cone': (.3, .3, .45), 'Bollard': (.24, .24, .8), 'PathLamp': (.32, .32, 1.2), 'Shrub': (1.6, 1.6, 1.2),
    'ParkBench': (.55, 1.25, .55), 'ChargePost': (.3, .36, 1.05), 'LitterBin': (.42, .42, .62),
    'StreetLamp': (.34, .34, 6.0), 'PlazaLamp': (.32, .32, 5.0), 'FloodPole': (.4, .4, 9.0),
    'EngHut': (3.2, 3.2, 2.9), 'EngCamBox': (.9, .9, 1.5), 'EngBeacon': (.3, .3, 5.0),
    'TrackBox': (.7, 1.0, 1.5), 'RailFloodlight': (.4, .4, 11.5), 'Stool': (.32, .32, .5), 'FilingCabinet': (.42, .3, .85),
    'TyreStack': (.64, .64, .8), 'FloodMast': (.4, .4, 9.0),
}
SMALL_PROP = .5          # props lower than this (m) are drawn within 45 m and cast no shadow; others within 120 m
STEP_RISE = L['steps']['rise']
DIST_INTERIOR, DIST_EXTERIOR = 900, 20000


def mesh_id(module, piece):
    return f'PreGameComplex_{module.capitalize()}_{piece}'


def prop_id(prop):
    return f'PreGameComplex_Prop_{prop}'


def collider_id(module, building):
    return f'PreGameComplex_{module.capitalize()}_{building.capitalize()}_Colliders'


# -- geometry ----------------------------------------------------------------------------------------------------------------
def _shape_base():
    import geo
    return geo.Shape


class _Lazy:
    cls = None


SAG = .025                # metres a round silhouette may stray from the true circle (seen from a walk away)


def sides(n, r):
    """Sides for a round of radius r asked with n: at most n, at least 6 (or n if lower), even, sagitta under SAG."""
    if n <= 6 or r <= 0:
        return n
    need = math.ceil(math.pi / math.acos(max(-1., 1 - SAG / r))) if r > SAG else 6
    need += need % 2
    return max(6, min(n, need))


def Mesh(pivot=(0, 0, 0)):
    """A geo.Shape that works in site metres as given (no part-axis swap)."""
    if _Lazy.cls is None:
        import bmesh
        from mathutils import Vector
        base = _shape_base()

        class SiteMesh(base):
            def vert(self, p):
                return self.bm.verts.new(Vector(p) - self.pivot)

            def merge(self, other, matrix=None):
                if matrix is not None:
                    bmesh.ops.transform(other, matrix=matrix, verts=other.verts[:])
                vmap = {v: self.bm.verts.new(v.co) for v in other.verts}
                for f in other.faces:
                    self.bm.faces.new([vmap[v] for v in f.verts]).smooth = f.smooth
                other.free()

            # Round things get as many sides as their size needs (art.md "Triangles"): no more than the caller asks, never
            # fewer than 6, and enough that the silhouette strays at most SAG metres; smooth normals carry the rest.
            def cylinder(self, p0, p1, r, n=24, r1=None, phase=0.0):
                return super().cylinder(p0, p1, r, sides(n, max(r, r1 or 0)), r1, phase)

            def tube(self, p0, p1, r_out, r_in, n=24):
                return super().tube(p0, p1, r_out, r_in, sides(n, r_out))

            def tube_path(self, path, r, n=10, cap=True, closed=False):
                return super().tube_path(path, r, sides(n, r), cap, closed)

            def revolve(self, loop, centre, axis, n=32, phase=0.0, a0=None, a1=None, uv=None):
                if a0 is not None:
                    n = max(2, round(n * sides(n, max(r for r, _ in loop)) / n))
                else:
                    n = sides(n, max(r for r, _ in loop))
                return super().revolve(loop, centre, axis, n, phase, a0, a1, uv)

            def lathe(self, profile, centre, axis, n=32, phase=0.0):
                return super().lathe(profile, centre, axis, sides(n, max(r for r, _ in profile)), phase)

            def prism_z(self, outline, z0, z1):
                """Vertical prism of a plan polygon [(x, y)] from z0 to z1."""
                loops = [[(x, y, z) for x, y in outline] for z in (z0, z1)]
                return self.rings(loops)

            def cyl_z(self, c, r, z0, z1, n=16):
                return self.cylinder((c[0], c[1], z0), (c[0], c[1], z1), r, n)

            def ring(self, c, r0, r1, z0, z1, a0=None, a1=None, n=48):
                """Annular solid (or sector a0..a1 radians) about a vertical axis through c."""
                n = sides(n, max(r0, r1))
                if a0 is None:
                    return self.revolve([(r0, z0), (r1, z0), (r1, z1), (r0, z1)], (c[0], c[1], 0), 'Z', n)
                steps = max(2, int(math.ceil(abs(a1 - a0) / (math.tau / n))))
                loops = [[(c[0] + r * math.cos(a), c[1] + r * math.sin(a), z) for r, z in ((r0, z0), (r1, z0), (r1, z1), (r0, z1))]
                         for a in (a0 + (a1 - a0) * i / steps for i in range(steps + 1))]
                return self.rings(loops)

            def plate(self, outline, z, t=.05):
                return self.prism_z(outline, z - t, z)

            def cell(self, name, **kw):
                """`with s.cell('Oak'):` puts every face the block adds on that cell of a shared atlas (materials.py, "Cells")."""
                return materials.cell(self, name, **kw)

            def cell_faces(self, faces, name, **kw):
                materials.cell_faces(self.bm, faces, name, **kw)

            def surface(self, name):
                """`with s.surface('YellowPaint'):` names the surface bake.py paints on every face the block adds (module
                atlases; bake.py and surfaces/library.py)."""
                import bake
                return bake.surface(self, name)

            def bent(self, centre, k=.75):
                """`with s.bent((x, y, z)):` foliage: the normals of every face the block adds are bent k of the way to
                the direction away from centre (in the shape's frame), so a crown of leaves shades as one round mass
                (set as custom normals by build)."""
                return _Bent(self, centre, k)

        _Lazy.cls = SiteMesh
    return _Lazy.cls(pivot)


KEEP = 'keep'             # bmesh face int layer: 1 where a face's winding was set by hand (two-sided leaf cards of no volume,
                          # whose outside recalc_face_normals cannot tell); finish leaves those faces as they are
BENT = 'bent'             # bmesh face int layer: 1-based index into the shape's `bents` [(centre, k)], 0 = normals as built


class _Bent:
    def __init__(self, shape, centre, k):
        self.s, self.c, self.k = shape, tuple(centre), k

    def __enter__(self):
        bm = self.s.bm
        if bm.faces.layers.int.get(BENT) is None:
            bm.faces.layers.int.new(BENT)                     # before remembering faces: a new layer makes them stale
        self.before = set(bm.faces)
        return self.s

    def __exit__(self, *exc):
        if exc[0] is None:
            bents = self.s.__dict__.setdefault('bents', [])
            bents.append((self.c, self.k))
            lay = self.s.bm.faces.layers.int[BENT]
            for f in self.s.bm.faces:
                if f not in self.before:
                    f[lay] = len(bents)
        return False


def bend_normals(me, bents):
    """Custom normals for the faces s.bent(...) marked, from the mesh's own corner normals; drops the marker attribute."""
    att = me.attributes.get(BENT)
    if att is None:
        return
    from mathutils import Vector
    marks = [a.value for a in att.data]
    me.attributes.remove(att)
    if not bents or not any(marks):
        return
    normals = [Vector(n.vector) for n in me.corner_normals]
    for poly in me.polygons:
        b = marks[poly.index]
        if b:
            c, k = bents[b - 1]
            for li in poly.loop_indices:
                r = (me.vertices[me.loops[li].vertex_index].co - Vector(c)).normalized()
                normals[li] = normals[li].lerp(r, k).normalized()
    me.normals_split_custom_set([tuple(n) for n in normals])


def rot_z(deg):
    a = math.radians(deg)
    c, s = math.cos(a), math.sin(a)
    return ((c, -s, 0), (s, c, 0), (0, 0, 1))


def mat_vec(m, v):
    return tuple(sum(m[i][j] * v[j] for j in range(3)) for i in range(3))


# -- the module ----------------------------------------------------------------------------------------------------------------
class Module:
    def __init__(self, name, zone=None):
        assert name in BUDGETS, f'unknown module {name}'
        self.name, self.zone = name, zone or name
        self.pieces, self.props = {}, {}
        self.placements, self.colliders, self.lights = [], [], []
        self.interactables, self.visits = [], []
        self.rng = random.Random(zlib.crc32(name.encode()) & 0xffff)   # not hash(): Python salts it per run
        REGISTRY.append(self)

    # pieces
    @contextlib.contextmanager
    def piece(self, name, material, zone=None, interior=False, distance=None, shadow=None, moves=None, pivot=None,
              axis=(0, 0, 1), yaw=0.0, smooth=35, cell=None, chunk=None):
        assert material in materials.TABLE, f'{name}: unknown material {material}'
        p = self.pieces.get(name)
        if p is None:
            p = self.pieces[name] = dict(name=name, mesh=Mesh(), material=material, zone=zone or self.zone,
                                         interior=interior, distance=distance or (DIST_INTERIOR if interior else DIST_EXTERIOR),
                                         shadow=(not materials.blended(material)) if shadow is None else shadow,
                                         moves=moves, pivot=pivot, axis=axis, yaw=yaw, smooth=smooth, cell=cell)
            if chunk is not None:
                assert not moves and chunk > 0, 'chunks require stationary geometry and a positive cell size'
                p['chunk'] = chunk
        assert p['material'] == material, f'{name}: one material per piece ({p["material"]} and {material})'
        yield p['mesh']

    @contextlib.contextmanager
    def prop(self, name, material, distance=None, cell=None, smooth=35, structure=None, shadow=None):
        assert name in PROPS, f'{name}: not in kit.PROPS'
        assert PROPS[name][0] == self.name, f'{name} belongs to module {PROPS[name][0]}'
        p = self.props.get(name)
        if p is None:
            p = self.props[name] = dict(name=name, mesh=Mesh(), material=material, distance=distance, cell=cell, smooth=smooth)
            if structure is not None:
                assert structure in ('interior', 'exterior'), f'{name}: unknown structure type {structure}'
                p['interior'] = structure == 'interior'
                p['distance'] = distance or (DIST_INTERIOR if p['interior'] else DIST_EXTERIOR)
                p['shadow'] = not materials.blended(material) if shadow is None else shadow
        yield p['mesh']

    def place(self, prop, pos, yaw=0.0, scale=1.0, zone=None, collider=True, building=None, distance=None):
        """Place a prop; furniture in PROP_BOX gets its box collider too (collider=False to leave it out)."""
        assert prop in PROPS, f'{prop}: not in kit.PROPS'
        self.placements.append(dict(prop=prop, zone=zone or self.zone, pos=list(map(float, pos)), yaw=float(yaw), scale=float(scale)))
        if distance is not None:
            self.placements[-1]['distance'] = float(distance)
        if collider and prop in PROP_BOX:
            sx, sy, sz = (x * scale for x in PROP_BOX[prop])
            self.collider_box((pos[0], pos[1], pos[2] + sz / 2), (sx, sy, sz), yaw=yaw, building=building)

    def desk(self, pos, yaw=0.0, zone=None):
        """Dress a desk top: one of the four clusters, turned and moved a little."""
        r = self.rng
        c = r.choice('ABCD')
        j = (r.uniform(-.06, .06), r.uniform(-.06, .06))
        self.place(f'DeskCluster{c}', (pos[0] + j[0], pos[1] + j[1], pos[2]), yaw + r.uniform(-12, 12), zone=zone)

    # floors
    def slab(self, name, outline, top, thickness, material, tile=26.0, zone=None, interior=True, collider=True,
             building=None):
        """A floor of any convex plan outline, cut into tiles of at most `tile` metres (each its own piece), with one
        convex hull collider per tile (at least 0.3 m thick)."""
        xs, ys = [p[0] for p in outline], [p[1] for p in outline]
        x0, y0 = min(xs), min(ys)
        nx, ny = max(1, math.ceil((max(xs) - x0) / tile)), max(1, math.ceil((max(ys) - y0) / tile))
        wx, wy = (max(xs) - x0) / nx, (max(ys) - y0) / ny
        k = 0
        for i in range(nx):
            for j in range(ny):
                part = layout.clip_box(list(outline), x0 + i * wx, y0 + j * wy, x0 + (i + 1) * wx, y0 + (j + 1) * wy)
                if len(part) < 3 or abs(layout.poly_area(part)) < .01:
                    continue
                if layout.poly_area(part) < 0:
                    part = part[::-1]
                with self.piece(f'{name}{k}' if nx * ny > 1 else name, material, zone=zone, interior=interior) as s:
                    s.prism_z(part, top - thickness, top)
                if collider:
                    self.collider_hull([(x, y, z) for x, y in part for z in (top - max(thickness, .3), top)], building=building)
                k += 1

    # colliders
    def _collider(self, c, building, moves):
        c['building'] = building or (moves if moves else self.zone)
        c['moves'] = moves
        self.colliders.append(c)

    def collider_box(self, centre, size, yaw=0.0, rot=None, building=None, moves=None):
        """Box of full lengths `size` along its axes: rot rows are the box's x, y, z axes in site metres."""
        if rot is None:
            r = rot_z(yaw)
            rot = tuple(tuple(r[i][j] for i in range(3)) for j in range(3))      # columns of R as rows
        self._collider(dict(type='box', centre=list(centre), size=list(size), axes=[list(a) for a in rot]), building, moves)

    def collider_cylinder(self, p0, p1, radius, building=None, moves=None):
        self._collider(dict(type='cylinder', p0=list(p0), p1=list(p1), radius=radius), building, moves)

    def collider_hull(self, points, building=None, moves=None):
        self._collider(dict(type='hull', points=[list(p) for p in points]), building, moves)

    def ramp(self, bottom, top, width, thickness=.4, building=None, moves=None):
        """Wedge collider from bottom to top (centre line points on the walking surface)."""
        d = layout.norm((top[0] - bottom[0], top[1] - bottom[1], 0))
        side = (-d[1] * width / 2, d[0] * width / 2, 0)
        pts = []
        for p in (bottom, top):
            for s in (-1, 1):
                q = (p[0] + side[0] * s, p[1] + side[1] * s, p[2])
                pts += [q, (q[0], q[1], min(bottom[2], top[2]) - thickness)]
        self.collider_hull(pts, building=building, moves=moves)

    def stair(self, name, path, width, material='GreySteel', rail=True, building=None, zone=None, interior=True,
              chunk=3.0):
        """A stair along a centre line of (x, y, z) points on its walking surface (flat runs are landings): solid
        steps of about 0.12 m, hand rails on both sides, and ramp colliders (one per straight run, curves in chunks)."""
        with self.piece(name, material, zone=zone, interior=interior) as s:
            for a, b in zip(path, path[1:]):
                run = math.dist(a[:2], b[:2])
                rise = b[2] - a[2]
                d = layout.norm((b[0] - a[0], b[1] - a[1], 0))
                side = (-d[1], d[0], 0)
                n = max(1, round(abs(rise) / STEP_RISE)) if abs(rise) > .01 else 1
                for i in range(n):
                    t0, t1 = i / n, (i + 1) / n
                    z = a[2] + rise * (t1 if rise > 0 else t0)
                    c0 = layout.lerp(a, b, t0)
                    c1 = layout.lerp(a, b, t1)
                    zb = min(a[2], b[2]) - .35 if abs(rise) > .01 else z - .35
                    corners = [(c[0] + side[0] * w, c[1] + side[1] * w) for c, w in ((c0, -width / 2), (c1, -width / 2), (c1, width / 2), (c0, width / 2))]
                    s.prism_z(corners, zb, z)
                if rail:
                    for w in (-width / 2 + .05, width / 2 - .05):
                        p0 = (a[0] + side[0] * w, a[1] + side[1] * w, a[2] + .75)
                        p1 = (b[0] + side[0] * w, b[1] + side[1] * w, b[2] + .75)
                        s.beam(p0, p1, .05, .08, up=(0, 0, 1))
                        for t in (0.0, 1.0) if run < 2.5 else (0.0, .5, 1.0):
                            q = layout.lerp(p0, p1, t)
                            s.box((q[0] - .025, q[1] - .025, q[2] - .75), (q[0] + .025, q[1] + .025, q[2]))
        for a, b in zip(path, path[1:]):
            n = max(1, math.ceil(math.dist(a[:2], b[:2]) / chunk)) if len(path) > 3 else 1
            for i in range(n):
                self.ramp(layout.lerp(a, b, i / n), layout.lerp(a, b, (i + 1) / n), width, building=building)

    # lights, interactables, visit places
    def light(self, kind, pos, dir=(0, 0, -1), range=12.0, outer=60.0, inner=40.0, color=(1, .95, .85), intensity=300.0,
              when='indoor', switch_group=None, moves=None):
        assert kind in ('point', 'spot') and when in ('always', 'night', 'indoor')
        light = dict(kind=kind, pos=list(pos), dir=list(layout.norm(dir)), range=range, outer=outer, inner=inner,
                     color=list(color), intensity=intensity, when=when)
        if switch_group is not None:
            light['switchGroup'] = switch_group
        if moves is not None:
            light['moves'] = moves
        self.lights.append(light)

    def interactable(self, id, shape, pos, size, yaw=0.0):
        assert shape in ('box', 'cylinder')
        self.interactables.append(dict(id=id, shape=shape, pos=list(pos), size=list(size), yaw=float(yaw)))

    def visit(self, id, title, pos, yaw=0.0):
        self.visits.append(dict(id=id, title=title, pos=list(pos), yaw=float(yaw)))


REGISTRY = []


# -- building-frame helpers (layout.Frame: u along the building's axis, v to its left) --------------------------------------
def lbox(s, frame, lo, hi):
    """A box given by (u, v, z) corners in a building frame."""
    c = frame.site((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2)
    eu, ev = frame.vec((hi[0] - lo[0]) / 2, 0), frame.vec(0, (hi[1] - lo[1]) / 2)
    s.obox(c, (*eu, 0), (*ev, 0), (0, 0, (hi[2] - lo[2]) / 2))


def lcollider(M, frame, lo, hi, building=None, moves=None):
    c = frame.site((lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, (lo[2] + hi[2]) / 2)
    M.collider_box(c, (hi[0] - lo[0], hi[1] - lo[1], hi[2] - lo[2]), yaw=math.degrees(frame.a), building=building, moves=moves)


def lsolid(M, s, frame, lo, hi, collider=True, building=None, moves=None):
    """Box in the mesh and, if collider, the same box as a collider."""
    lbox(s, frame, lo, hi)
    if collider:
        lcollider(M, frame, lo, hi, building, moves)


def lpath(frame, pts):
    """(u, v, z) points to site points."""
    return [frame.site(u, v, z) for u, v, z in pts]


def rail_line(s, pts, height=1.0, post=2.0, w=.05):
    """A hand rail along site points at `height` over them: top bar (in bars of at most 8 m) and posts."""
    for a, b in zip(pts, pts[1:]):
        p0, p1 = (a[0], a[1], a[2] + height), (b[0], b[1], b[2] + height)
        nb = max(1, math.ceil(math.dist(p0, p1) / 8.0))
        for i in range(nb):
            s.beam(layout.lerp(p0, p1, i / nb), layout.lerp(p0, p1, (i + 1) / nb), w, w * 1.6, up=(0, 0, 1))
        n = max(1, int(math.dist(a[:2], b[:2]) / post))
        for i in range(n + 1):
            q = layout.lerp(p0, p1, i / n)
            s.box((q[0] - w / 2, q[1] - w / 2, q[2] - height), (q[0] + w / 2, q[1] + w / 2, q[2]))


def glass_wall(M, s, a, b, z0, z1, t=.04, collider=True, building=None, pane=10.0):
    """A straight glass wall (balustrade or partition) from plan point a to b, in panes of at most `pane` metres; its
    collider is 0.2 m thick."""
    n = max(1, math.ceil(math.dist(a[:2], b[:2]) / pane))
    for i in range(n):
        p = layout.lerp((a[0], a[1], 0), (b[0], b[1], 0), i / n)
        q = layout.lerp((a[0], a[1], 0), (b[0], b[1], 0), (i + 1) / n)
        d = layout.norm((q[0] - p[0], q[1] - p[1], 0))
        nn = (-d[1] * t / 2, d[0] * t / 2, 0)
        c = ((p[0] + q[0]) / 2, (p[1] + q[1]) / 2, (z0 + z1) / 2)
        L_ = math.dist(p[:2], q[:2])
        s.obox(c, (d[0] * L_ / 2, d[1] * L_ / 2, 0), nn, (0, 0, (z1 - z0) / 2))
        if collider:
            M.collider_box(c, (L_, .2, z1 - z0), yaw=math.degrees(math.atan2(d[1], d[0])), building=building)


def blender_material(name):
    import bpy
    mid = materials.mat_id(name)
    m = bpy.data.materials.get(mid)
    if m is None:
        kind, size, t, colour, rough, metal, extra = materials.TABLE[name]
        m = bpy.data.materials.new(mid)
        m.use_nodes = True
        b = m.node_tree.nodes['Principled BSDF']
        b.inputs['Base Color'].default_value = (*materials.linear(colour), 1)
        b.inputs['Roughness'].default_value = rough
        b.inputs['Metallic'].default_value = metal
        if 'alpha' in extra:
            b.inputs['Alpha'].default_value = .3 if name == 'Glass' else 1
            try:
                m.surface_render_method = 'BLENDED'
            except AttributeError:
                m.blend_method = 'BLEND'
        m.use_backface_culling = True
        if name == 'NetGlass':
            net_glass_preview(m)
        elif name not in materials.STOCK:
            textured_preview(m, name)
    return m


def textured_preview(m, name):
    """Wire the material's own or shared maps into the preview shader when the masters are ready:
    diffuse (sRGB), normal (OpenGL, as Blender), ORM (rough in G, metal in B), emissive and alpha (.r).
    Images load lazily, so a build that never renders pays nothing."""
    import bpy
    nt = m.node_tree
    b = nt.nodes['Principled BSDF']
    images, shared = {}, materials.shared()
    maps = materials.MAPS if name in materials.EXTERNAL else materials.maps(name)
    directory = layout.OOO_ROVERS_TEXTURES if name in materials.EXTERNAL else layout.TEXTURES
    for which in maps:
        path = directory / f'{materials.tex_name(name, which)}.png'
        if not path.exists():                             # a freshly drawn master wins until compact.py runs again
            path = directory / f'{materials.tex_file(name, which, shared)}.png'
        if not path.exists():
            return
        with open(path, 'rb') as f:                       # width from the PNG header: img.size would decode the file
            width = int.from_bytes(f.read(24)[16:20], 'big')
        if width == materials.PLACEHOLDER and not path.stem.startswith('Complex_Flat_'):
            return
        img = bpy.data.images.load(str(path), check_existing=True)
        img.colorspace_settings.name = 'sRGB' if which in ('Diffuse', 'Emissive') else 'Non-Color'
        images[which] = img

    def tex(which):
        t = nt.nodes.new('ShaderNodeTexImage')
        t.image = images[which]
        return t
    nt.links.new(tex('Diffuse').outputs['Color'], b.inputs['Base Color'])
    if 'ORM' in images:
        sep = nt.nodes.new('ShaderNodeSeparateColor')
        nt.links.new(tex('ORM').outputs['Color'], sep.inputs[0])
        nt.links.new(sep.outputs[1], b.inputs['Roughness'])
        nt.links.new(sep.outputs[2], b.inputs['Metallic'])
    if 'Normal' in images:
        nm = nt.nodes.new('ShaderNodeNormalMap')
        nt.links.new(tex('Normal').outputs['Color'], nm.inputs['Color'])
        nt.links.new(nm.outputs[0], b.inputs['Normal'])
    if 'Emissive' in images:
        nt.links.new(tex('Emissive').outputs['Color'], b.inputs['Emission Color'])
        b.inputs['Emission Strength'].default_value = 1.0
    if 'Alpha' in images:
        nt.links.new(tex('Alpha').outputs['Color'], b.inputs['Alpha'])


def net_glass_preview(m):
    """Preview shader of the net glass as the game draws it (integration.md, "Glass and glow"): the map's alpha lets the
    background through, a Fresnel curve over it reflects the sky at full strength. The texture is the surfaces' own once it
    is larger than a placeholder, else a drawn stand-in (grey bars along the three edges of materials.NET_UV, faint glass)."""
    import bpy
    import numpy as np
    nt = m.node_tree
    nodes, links = nt.nodes, nt.links
    b = nodes['Principled BSDF']
    out = nodes['Material Output']
    diff = layout.TEXTURES / f'{materials.tex_name("NetGlass", "Diffuse")}.png'
    alpha = layout.TEXTURES / f'{materials.tex_name("NetGlass", "Alpha")}.png'
    img = None
    if diff.exists() and alpha.exists():
        d, a = bpy.data.images.load(str(diff)), bpy.data.images.load(str(alpha))
        if d.size[0] > materials.PLACEHOLDER and a.size[0] == d.size[0]:
            px = np.array(d.pixels[:], np.float32).reshape(-1, 4)
            px[:, 3] = np.array(a.pixels[:], np.float32).reshape(-1, 4)[:, 0]
            img = bpy.data.images.new('NetGlassPreview', d.size[0], d.size[1], alpha=True)
            img.pixels = px.ravel()
    if img is None:
        n = 512
        v, u = np.mgrid[0:n, 0:n].astype(np.float32) / (n - 1)
        (ax, ay), (bx, by), (cx, cy) = materials.NET_UV
        dist = []
        for (px_, py_), (qx, qy) in (((ax, ay), (bx, by)), ((bx, by), (cx, cy)), ((cx, cy), (ax, ay))):
            ex, ey = qx - px_, qy - py_
            ln = (ex * ex + ey * ey) ** .5
            dist.append(np.abs((u - px_) * ey - (v - py_) * ex) / ln)
        dmin = np.minimum(np.minimum(dist[0], dist[1]), dist[2])
        corner = np.minimum.reduce([np.hypot(u - x, v - y) for x, y in materials.NET_UV])
        bar = (dmin < .026) | (corner < .06)
        px = np.empty((n, n, 4), np.float32)
        px[...] = (.75, .86, .88, .05)
        px[bar] = (.55, .57, .58, 1.0)
        img = bpy.data.images.new('NetGlassPreview', n, n, alpha=True)
        img.pixels = px.ravel()
    img.pack()
    tex = nodes.new('ShaderNodeTexImage')
    tex.image = img
    links.new(tex.outputs['Color'], b.inputs['Base Color'])
    b.inputs['Alpha'].default_value = 1
    b.inputs['Roughness'].default_value = .4
    transp = nodes.new('ShaderNodeBsdfTransparent')
    body = nodes.new('ShaderNodeMixShader')
    links.new(tex.outputs['Alpha'], body.inputs[0])
    links.new(transp.outputs[0], body.inputs[1])
    links.new(b.outputs[0], body.inputs[2])
    fres = nodes.new('ShaderNodeFresnel')
    fres.inputs['IOR'].default_value = 1.5
    clear = nodes.new('ShaderNodeMath')
    clear.operation = 'SUBTRACT'
    clear.inputs[0].default_value = 1.0
    links.new(tex.outputs['Alpha'], clear.inputs[1])
    weight = nodes.new('ShaderNodeMath')
    weight.operation = 'MULTIPLY'
    links.new(fres.outputs[0], weight.inputs[0])
    links.new(clear.outputs[0], weight.inputs[1])
    gloss = nodes.new('ShaderNodeBsdfGlossy')
    gloss.inputs['Roughness'].default_value = .03
    mix = nodes.new('ShaderNodeMixShader')
    links.new(weight.outputs[0], mix.inputs[0])
    links.new(body.outputs[0], mix.inputs[1])
    links.new(gloss.outputs[0], mix.inputs[2])
    links.new(mix.outputs[0], out.inputs['Surface'])


def finish(bm, material, smooth, cell=None):
    """Normals out, smoothing, UVs: tiling materials in site metres, atlases on one texel."""
    import bmesh
    import geo
    keep = bm.faces.layers.int.get(KEEP)
    bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces if keep is None or not f[keep]])
    if smooth == 'all':
        for f in bm.faces:
            f.smooth = True
    elif isinstance(smooth, (int, float)):
        geo.smooth_by_angle(bm, smooth)
    if materials.fill_unmapped(bm, material, cell):
        return                                      # a shared atlas piece: faces on cells, the rest on its default cell
    if not materials.is_tiling(material) and bm.loops.layers.uv.active is not None:
        return                                      # an atlas piece that brings its own UVs keeps them
    project_tiles(bm, material)


def oak_boards(s, sections, board=0):
    """Run OakSlats along each straight span, keeping the 10 cm pitch at mitred joins.

    Sections are the four corners of a vertical cut, lower near/far then upper far/near.
    Make the UV layers before building them, since adding a layer invalidates BMesh handles.
    """
    uv = s.bm.loops.layers.uv.active
    mark = s.bm.faces.layers.int[materials.MAPPED]
    tile = materials.tile('OakSlats')
    start = (board % 20) * .1 + .02                    # cut into the 8 cm board, clear of its 2 cm gap
    run = 0.
    for a, b in zip(sections, sections[1:]):
        along = (b[0].co - a[0].co).normalized()
        across = (a[1].co - a[0].co)
        across = (across - across.dot(along) * along).normalized()
        verts = set(a + b)
        for f in {face for v in verts for face in v.link_faces}:
            if f[mark] or not all(v in verts for v in f.verts):
                continue
            # A long edge shows a single board, grain still lengthwise. At either
            # cross-cut the grooves continue down from the top.
            end = all(v in a for v in f.verts) or all(v in b for v in f.verts)
            edge = not end and any(all(v in side for v in f.verts) for side in
                                   ((a[0], a[3], b[0], b[3]), (a[1], a[2], b[1], b[2])))
            for loop in f.loops:
                p = loop.vert.co
                u = start + (p - a[0].co).dot(across)
                v = run + (p - a[0].co).dot(along)
                if edge:
                    u = math.floor(u / .1) * .1 + .04 + p.z - (a[0].co.z + a[3].co.z) / 2
                if end:
                    cut = a if loop.vert in a else b
                    u = start + (cut[1].co - cut[0].co).length if loop.vert in cut[1:3] else start
                    v = p.z
                loop[uv].uv = (u / tile, v / tile)
            f[mark] = 1
        run += (b[0].co - a[0].co).length


def project_tiles(bm, material, local=False):
    """Project in site metres, or before placement for pieces with their own tile axes."""
    if local:
        bm.normal_update()
        uv, mark = materials.ensure_layers(bm)
    else:
        uv = bm.loops.layers.uv.verify()
        mark = bm.faces.layers.int.get(materials.MAPPED)
    t = materials.tile(material) if materials.is_tiling(material) else None
    for f in bm.faces:
        if mark is not None and f[mark]:
            continue
        k = max(range(3), key=lambda i: abs(f.normal[i]))
        a, b = [(1, 2), (0, 2), (0, 1)][k]
        for lp in f.loops:
            lp[uv].uv = (lp.vert.co[a] / t, lp.vert.co[b] / t) if t else (.5, .5)
        if local:
            f[mark] = 1


MAX_INDOOR, SPLIT_CELL = 40.0, 22.0


def split_components(name, bm, cell=SPLIT_CELL, max_extent=MAX_INDOOR, keep_edges=False):
    """Group a large piece's connected islands into spatial cells to give each group a cullable bounding sphere."""
    import bmesh
    from mathutils import Vector
    co = [v.co for v in bm.verts]
    lo = Vector((min(c.x for c in co), min(c.y for c in co), min(c.z for c in co)))
    hi = Vector((max(c.x for c in co), max(c.y for c in co), max(c.z for c in co)))
    if (hi - lo).length <= max_extent:
        return [(name, bm)]
    bm.faces.index_update()
    seen, islands = set(), []
    for f in bm.faces:
        if f.index in seen:
            continue
        stack, isl = [f], []
        seen.add(f.index)
        while stack:
            g = stack.pop()
            isl.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.index not in seen:
                        seen.add(h.index)
                        stack.append(h)
        islands.append(isl)
    cells = {}
    for isl in islands:
        vs = {v for f in isl for v in f.verts}
        c = sum((v.co for v in vs), Vector()) / len(vs)
        key = (math.floor(c.x / cell), math.floor(c.y / cell), math.floor(c.z / cell))
        cells.setdefault(key, []).append(isl)
    out = []
    uv_src = bm.loops.layers.uv.active
    for k, key in enumerate(sorted(cells)):
        nb = bmesh.new()
        uv_dst = nb.loops.layers.uv.new('UVMap') if uv_src else None
        for lay in bm.faces.layers.int.keys():                         # layers first: a new layer makes faces stale
            nb.faces.layers.int.new(lay)
        vmap = {}
        for isl in cells[key]:
            for f in isl:
                vs = []
                for v in f.verts:
                    if v not in vmap:
                        vmap[v] = nb.verts.new(v.co)
                    vs.append(vmap[v])
                nf = nb.faces.new(vs)
                nf.smooth = f.smooth
                for lay in bm.faces.layers.int.keys():             # cells, surfaces
                    nf[nb.faces.layers.int[lay]] = f[bm.faces.layers.int[lay]]
                for la, lb in zip(f.loops, nf.loops):
                    if uv_src:
                        lb[uv_dst].uv = la[uv_src].uv
                    if keep_edges:
                        lb.edge.smooth = la.edge.smooth
                        lb.edge.seam = la.edge.seam
        out.append((name if k == 0 else f'{name}_{k + 1}', nb))
    return out


def chunk_baked_pieces(module, pieces, collection):
    """Separate widely spread static detail after atlas packing, keeping its original UVs and material."""
    import bmesh
    import bpy
    result = []
    for entry in pieces:
        cell = entry.pop('chunk', None)
        if cell is None:
            result.append(entry)
            continue
        source = collection.objects[entry['object']]
        bm = bmesh.new()
        bm.from_mesh(source.data)
        parts = split_components(entry['name'], bm, cell, 2 * cell, keep_edges=True)
        if len(parts) == 1:
            bm.free()
            result.append(entry)
            continue
        material = source.data.materials[0]
        old_mesh = source.data
        bpy.data.objects.remove(source, do_unlink=True)
        bpy.data.meshes.remove(old_mesh)
        for name, part in parts:
            key = mesh_id(module, name)
            mesh = bpy.data.meshes.new(key)
            part.to_mesh(mesh)
            part.free()
            mesh.materials.append(material)
            collection.objects.link(bpy.data.objects.new(key, mesh))
            result.append(entry | dict(name=name, object=key))
        bm.free()
    return result


def build(module):
    """Run m_<module>.py and turn its pieces and props into Blender objects; the rest goes into the text block
    'complex_meta'. Returns the Module."""
    import bpy
    REGISTRY.clear()
    importlib.import_module(f'm_{module}')
    mods = [m for m in REGISTRY if m.name == module]
    assert len(mods) == 1, f'm_{module}.py must make exactly one Module("{module}")'
    M = mods[0]
    for c in list(bpy.data.collections):
        bpy.data.collections.remove(c)
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    top = bpy.data.collections.new(module)
    bpy.context.scene.collection.children.link(top)
    cp, cr, cl = (bpy.data.collections.new(n) for n in ('Pieces', 'Props', 'Placed'))
    for c in (cp, cr, cl):
        top.children.link(c)
    meta = dict(module=module, pieces=[], props=[], placements=M.placements, colliders=M.colliders, lights=M.lights,
                interactables=M.interactables, places=M.visits)

    for p in M.pieces.values():
        bm = p['mesh'].bm
        if not bm.faces:
            continue
        finish(bm, p['material'], p['smooth'], p.get('cell'))
        parts = [(p['name'], bm)]
        if p['interior'] and not p['moves'] and module != 'shells':
            parts = split_components(p['name'], bm)
        for pname, pbm in parts:
            name = mesh_id(module, pname)
            me = bpy.data.meshes.new(name)
            pbm.to_mesh(me)
            bend_normals(me, p['mesh'].__dict__.get('bents'))
            me.materials.append(blender_material(p['material']))
            ob = bpy.data.objects.new(name, me)
            cp.objects.link(ob)
            meta['pieces'].append({k: v for k, v in p.items() if k != 'mesh'} | dict(name=pname, object=name))
    for p in M.props.values():
        bm = p['mesh'].bm
        name = prop_id(p['name'])
        finish(bm, p['material'], p['smooth'], p.get('cell'))
        me = bpy.data.meshes.new(name)
        bm.to_mesh(me)
        bend_normals(me, p['mesh'].__dict__.get('bents'))
        me.materials.append(blender_material(p['material']))
        ob = bpy.data.objects.new(name, me)
        cr.objects.link(ob)
        h = max((v.co.z for v in me.vertices), default=0)
        rad = max((v.co.length for v in me.vertices), default=.1)
        prop = dict(name=p['name'], object=name, material=p['material'], height=h, sphere=rad,
                    distance=p['distance'] or (45 if h < SMALL_PROP else 120))
        if 'interior' in p:
            prop.update(interior=p['interior'], shadow=p['shadow'])
        meta['props'].append(prop)
    # Module atlas pieces with named surfaces (s.surface) get packed UVs over their whole atlas; bake.py paints them.
    if any('surface' in o.data.attributes for c in (cp, cr) for o in c.objects):
        import bake
        bake.unwrap([o for c in (cp, cr) for o in c.objects])
    meta['pieces'] = chunk_baked_pieces(module, meta['pieces'], cp)
    # Placed props of this module's own props, linked, so the .blend shows them in place.
    for pl in M.placements:
        src = bpy.data.objects.get(prop_id(pl['prop']))
        if src is None:
            continue
        ob = bpy.data.objects.new(f'{pl["prop"]}.placed', src.data)
        ob.location = pl['pos']
        ob.rotation_euler = (0, 0, math.radians(pl['yaw']))
        ob.scale = (pl['scale'],) * 3
        cl.objects.link(ob)
    txt = bpy.data.texts.get('complex_meta') or bpy.data.texts.new('complex_meta')
    txt.from_string(json.dumps(meta))
    return M


def main():
    import bpy
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    module = argv[argv.index('--module') + 1]
    out = Path(argv[argv.index('--out') + 1]) if '--out' in argv else layout.OUT / f'{module}.blend'
    out.parent.mkdir(parents=True, exist_ok=True)
    M = build(module)
    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.collections['Pieces'].objects)
    print(f'BUILT {module}: {len(M.pieces)} pieces, {tris} triangles, {len(M.props)} props, {len(M.placements)} placed, '
          f'{len(M.colliders)} colliders', flush=True)
    bpy.ops.wm.save_as_mainfile(filepath=str(out), compress=True)
    print('SAVED', out, flush=True)


if __name__ == '__main__':
    import kit
    kit.main()
