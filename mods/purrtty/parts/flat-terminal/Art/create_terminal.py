"""Build and export the purrTTY Flat Terminal art in Blender.

Authoring frame: metres, the mounting back at z = 0, +Z out of the screen (away from the
surface the part is mounted on), +Y screen-up, +X screen-right, centred on the screen axis.

Two export frames:
  * Bezel and its _VM picking twin are baked into KSA part space with FRAME, the same
    (x, y, z) -> (-y, -x, -z) bake the Unscience Beverage Cooler uses, so the part's
    surface-mount connector and colliders read the same way.
  * Screen is exported in the *screen frame* (x right, y up, z out of the glass) as a unit
    rectangle. The part XML places the Screen sub-part at the panel plane with the inverse
    of FRAME as its rotation and Scale = the panel's width and height in metres. That
    sub-part's frame is therefore exactly the frame purrTTY's in-world quad uses, so a
    terminal panel bound to it needs no offset or rotation, and its size is the Scale.
  * Marker (the red orientation triangle) and StatusLight are exported in that same screen
    frame, each with its origin where it sits on the bezel's front face. The XML places them
    with the same rotation as Screen, so one sub-part serves the landscape and the portrait
    part: only their positions differ.

Rebuilds only its own collection; unrelated scene content is untouched.
"""
from pathlib import Path
import math
import runpy

import bpy
import bmesh
from mathutils import Matrix

ROOT = Path(__file__).resolve().parents[1]
COLLECTION = 'purrTTY_FlatTerminal'
PREFIX = 'purrTTY_FlatTerminal_'
FRAME = Matrix(((0, -1, 0, 0), (-1, 0, 0, 0), (0, 0, -1, 0), (0, 0, 0, 1)))

# Panel (terminal grid) area and plane. The glass sits 1.5 mm behind the panel plane.
PANEL_W, PANEL_H = .252, .200
PANEL_Z = .0285
GLASS_DZ = -.0015
GLASS_OVERSCAN = 1.01  # the glass edge tucks into the inset slope so no gap shows at an angle

# Bezel shell, back to front: (width, height, corner radius, z). Deliberately low poly: each
# outer corner is a three-segment arc (CORNER_SEGMENTS), the rows' radii concentric where the
# rows are, and the opening is a plain rectangle with square (90 degree) corners whose bottom
# edge is exactly the panel size, so a terminal panel fills it edge to edge with nothing to
# clip. The border is slim: 9.8 mm at the sides and 10.5 mm at top and bottom.
BEZEL = [
    (.2562, .2056, .0015, .000),   # back plate (capped)
    (.2716, .2210, .008, .010),    # back chamfer
    (.2716, .2210, .008, .028),    # side wall
    (.2660, .2154, .0052, .0315),  # front chamfer
    (.2590, .2070, 0, .0315),      # flat front face, square inner edge
    (PANEL_W, PANEL_H, 0, .0265),  # CRT-style inset slope down to the glass
]
OUTER_W, OUTER_H = .2716, .2210
CORNER_SEGMENTS = 3
FRONT_Z = .0315  # the bezel's flat front face

# Red orientation triangle inlaid in the top border, pointing down at the screen: origin on the
# top edge of the side wall. Its base is on the flat face's outer edge, its tip just over the
# inset slope; it stands 1.2 mm proud of the face and is sunk 3.5 mm into the bezel.
MARKER_BASE_Y, MARKER_APEX_Y, MARKER_HALF_W = -.003, -.0085, .004
MARKER_Z0, MARKER_Z1 = -.0035, .0012
MARKER_LANDSCAPE = (0, OUTER_H / 2)  # where the origin sits in the landscape screen frame

# Status light: a 3 mm hexagonal lens centred on the bottom border's flat face, 1.5 mm proud.
LED_R, LED_H, LED_SEGMENTS = .0015, .0015, 6
LED_LANDSCAPE = (.105, -.1056)


def ring(width, height, radius, z):
    """Rectangle with rounded corners, counter-clockwise seen from +Z: each corner is an arc of
    CORNER_SEGMENTS straight segments, so every ring has the same point count and rings loft
    into each other; a square ring (radius 0) repeats each corner, and make_mesh merges the
    repeats."""
    w, h, r, n = width / 2, height / 2, radius, CORNER_SEGMENTS
    points = []
    for corner, (cx, cy) in enumerate(((w-r, h-r), (-w+r, h-r), (-w+r, -h+r), (w-r, -h+r))):
        for i in range(n + 1):
            t = (corner + i / n) * math.pi / 2
            points.append((cx + r * math.cos(t), cy + r * math.sin(t), z))
    return points


def loft(rows, cap_back=True, cap_front=False):
    """Explicitly wound shell: walls face outward/forward, the back cap faces -Z."""
    loops = [ring(*row) for row in rows]
    n = len(loops[0])
    verts = [p for loop in loops for p in loop]
    faces = [(i*n+j, i*n+(j+1) % n, (i+1)*n+(j+1) % n, (i+1)*n+j)
             for i in range(len(loops)-1) for j in range(n)]
    if cap_back:
        faces.append(tuple(reversed(range(n))))
    if cap_front:
        faces.append(tuple(range((len(loops)-1)*n, len(loops)*n)))
    return verts, faces


def planar_uv(mesh, scale=2.5):
    uv = mesh.uv_layers.new(name='UVMap')
    for poly in mesh.polygons:
        axes = sorted(range(3), key=lambda i: abs(poly.normal[i]))[:2]
        for li in poly.loop_indices:
            p = mesh.vertices[mesh.loops[li].vertex_index].co
            uv.data[li].uv = (p[axes[0]] * scale + .5, p[axes[1]] * scale + .5)


def make_mesh(name, verts, faces, recalc=False, triangulate=True):
    mesh = bpy.data.meshes.get(name)
    if mesh:
        bpy.data.meshes.remove(mesh)
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.update()
    bm = bmesh.new()
    bm.from_mesh(mesh)
    # Square rings repeat their corners: merge them and drop the faces that collapse.
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-6)
    bmesh.ops.dissolve_degenerate(bm, edges=list(bm.edges), dist=1e-6)
    if recalc:
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    if triangulate:
        bmesh.ops.triangulate(bm, faces=list(bm.faces))
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    return mesh


def build():
    old = bpy.data.collections.get(COLLECTION)
    if old:
        for obj in list(old.objects):
            bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.collections.remove(old)
    coll = bpy.data.collections.new(COLLECTION)
    bpy.context.scene.collection.children.link(coll)
    mats = runpy.run_path(str(ROOT / 'Art/terminal_textures.py'))['materials']()

    # Authoring objects (authoring frame), kept in the .blend for editing and previews.
    # Everything is flat shaded: chamfers and flat faces need no smoothing.
    verts, faces = loft(BEZEL)
    bezel = make_mesh(PREFIX + 'Bezel_authoring', verts, faces)
    bezel.materials.append(mats['Charcoal'])
    planar_uv(bezel)

    # Unit glass in the screen frame: one quad; the authoring object shows it in place.
    g = GLASS_OVERSCAN / 2
    gv = [(-g, -g, GLASS_DZ), (g, -g, GLASS_DZ), (g, g, GLASS_DZ), (-g, g, GLASS_DZ)]
    glass = make_mesh(PREFIX + 'Screen_authoring', gv, [(0, 1, 2, 3)])
    glass.materials.append(mats['Screen'])
    uv = glass.uv_layers.new(name='UVMap')
    for li, loop in enumerate(glass.loops):
        p = glass.vertices[loop.vertex_index].co
        uv.data[li].uv = (p.x + .5, p.y + .5)

    # Coarse picking twin: the outer envelope as a box.
    pv, pf = loft([(OUTER_W, OUTER_H, 0, .0), (OUTER_W, OUTER_H, 0, .0315)], cap_back=True, cap_front=True)
    picking = make_mesh(PREFIX + 'Bezel_VM_authoring', pv, pf, recalc=True)

    # Orientation marker: a triangular prism, explicitly wound (CCW seen from outside). No
    # bottom face: it is buried in the bezel.
    a, b, c = (0, MARKER_APEX_Y), (MARKER_HALF_W, MARKER_BASE_Y), (-MARKER_HALF_W, MARKER_BASE_Y)
    mv = [(x, y, MARKER_Z0) for x, y in (a, b, c)] + [(x, y, MARKER_Z1) for x, y in (a, b, c)]
    mf = [(3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)]
    marker = make_mesh(PREFIX + 'Marker_authoring', mv, mf)
    marker.materials.append(mats['Red'])
    planar_uv(marker, scale=20)

    # Status light lens: a short hexagonal prism, flat top, open bottom (buried in the bezel).
    n = LED_SEGMENTS
    lv = [(LED_R*math.cos(t), LED_R*math.sin(t), z)
          for z in (-.0005, LED_H) for t in [i*math.tau/n for i in range(n)]]
    lf = [(i, (i+1) % n, n+(i+1) % n, n+i) for i in range(n)]
    lf.append(tuple(range(n, 2*n)))
    led = make_mesh(PREFIX + 'StatusLight_authoring', lv, lf)
    led.materials.append(mats['Led'])
    uv = led.uv_layers.new(name='UVMap')
    for li in range(len(led.loops)):
        uv.data[li].uv = (.5, .5)

    objects = {}
    for key, mesh in (('Bezel', bezel), ('Screen', glass), ('Bezel_VM', picking),
                      ('Marker', marker), ('StatusLight', led)):
        obj = bpy.data.objects.new(PREFIX + key + '_authoring', mesh)
        coll.objects.link(obj)
        objects[key] = obj
    objects['Screen'].matrix_world = (Matrix.Translation((0, 0, PANEL_Z))
                                      @ Matrix.Diagonal((PANEL_W, PANEL_H, 1, 1)))
    objects['Marker'].location = (*MARKER_LANDSCAPE, FRONT_Z)
    objects['StatusLight'].location = (*LED_LANDSCAPE, FRONT_Z)
    objects['Bezel_VM'].hide_set(True)
    objects['Bezel_VM'].hide_render = True
    return objects, coll


def export(objects):
    clones = []
    for key, original in objects.items():
        mesh = original.data.copy()
        if key.startswith('Bezel'):
            mesh.transform(FRAME)
        mesh.name = PREFIX + key
        obj = bpy.data.objects.new(PREFIX + key, mesh)
        bpy.context.scene.collection.objects.link(obj)
        clones.append(obj)
    bpy.context.view_layer.update()
    for candidate in bpy.context.view_layer.objects:
        candidate.select_set(False)
    for obj in clones:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = clones[0]
    (ROOT / 'Meshes').mkdir(exist_ok=True)
    bpy.ops.export_scene.gltf(filepath=str(ROOT / 'Meshes/purrTTY_FlatTerminal.glb'),
        export_format='GLB', use_selection=True, use_active_scene=True, export_yup=False,
        export_animations=False, export_skins=False, export_morph=False,
        export_tangents=True, export_materials='NONE')
    for obj in clones:
        mesh = obj.data
        bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.meshes.remove(mesh)


def save_source(coll):
    """Write only this collection (objects, meshes, materials, images) as the editable source."""
    blocks = {coll, *coll.objects}
    for obj in coll.objects:
        blocks.add(obj.data)
        for mat in obj.data.materials:
            blocks.add(mat)
            for node in mat.node_tree.nodes:
                if node.type == 'TEX_IMAGE' and node.image:
                    node.image.pack()
                    blocks.add(node.image)
    bpy.data.libraries.write(str(ROOT / 'Art/FlatTerminal.blend'), blocks, compress=True)


if __name__ == '__main__':
    objects, collection = build()
    export(objects)
    save_source(collection)
    print('Flat Terminal built:', {k: len(o.data.polygons) for k, o in objects.items()})
