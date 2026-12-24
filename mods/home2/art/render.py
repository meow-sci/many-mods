"""Render review pictures of art/home2.blend and a contact sheet to art/out/ (ignored by git).

    blender --background --factory-startup --python-exit-code 1 art/home2.blend --python art/render.py -- [view ...]

Cycles with a sun, weak fill and interior lamps in the places the mod may put its own: this judges form, scale and
texture, it is not the game's lighting. Back faces are transparent, as the game culls them.
"""
import json
import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

ART = Path(__file__).resolve().parent
sys.path.insert(0, str(ART.parents[2] / 'tools' / 'modeling'))
from showcase import aim, configure_device  # noqa: E402

OUT = ART / 'out'
SIZE = (1280, 800)
D = json.loads((ART.parent / 'assets' / 'home2-dims.json').read_text())
F, END, SPOKES = D['floorRadiusM'], D['lengthM'] / 2, D['spokeSlabMaxX']     # the open end; the inner face of the spokes


def rim(r, deg, x):
    a = math.radians(deg)
    return Vector((r * math.cos(a), r * math.sin(a), x))


# name: (label, camera, target, up, field of view, sun direction (towards the sun), sun strength)
OUTSIDE, AXIS_UP = Vector((.75, -.45, .55)), Vector((0, 0, 1))
VIEWS = {
    'outside': ('Outside, open end', rim(900, -35, END + 560), Vector((0, 0, 0)), Vector((0, 0, 1)), 54, OUTSIDE, 3.2),
    'through': ('Through the open end', Vector((0, 0, END + 340)), Vector((0, 0, 0)), rim(1, 90, 0), 58, Vector((.25, .2, 1)), 3.0),
    'inside': ('From the open end on the axis', Vector((0, 0, END - 20)), Vector((0, 0, SPOKES)), rim(1, 90, 0), 75, Vector((.25, .2, 1)), 3.0),
    'hub-end': ('Hub end, outside', rim(260, 20, -END - 420), Vector((0, 0, 40 - END)), rim(1, 90, 0), 62, Vector((.5, .35, -.8)), 3.2),
    'hub-outer': ('Hub outer face, 45 m away', Vector((14, 6, -END - 42)), Vector((0, 0, -END)), rim(1, 90, 0), 60, Vector((.5, .45, -.6)), 3.2),
    'hub-inner': ('Hub inner face from the axis', Vector((-10, -8, SPOKES + 44)), Vector((0, 0, SPOKES)), rim(1, 90, 0), 60, Vector((.3, .25, 1)), 1.6),
    'pad': ('Mounting pad, 6 m away', Vector((3, -2, SPOKES + 6.2)), Vector((.3, 0, SPOKES)), rim(1, 90, 0), 60, Vector((.5, .45, 1)), 1.6),
    'eye-road': ('Floor at 1.7 m, looking at the hub end', rim(F - 1.7, 31.2, END - 22), rim(F - 12, 30, SPOKES), -rim(1, 31, 0), 70, Vector((-.55, -.4, 1)), 3.0),
    'eye-land': ('Floor at 1 m, land plates', rim(F - 1., 12, 38), rim(F - .6, 15, 28), -rim(1, 14, 0), 60, Vector((-.55, -.4, 1)), 3.0),
    'border': ('Land and farmland border, 8 m up', rim(F - 8, 56, 60), rim(F - 2, 66, 0), -rim(1, 58, 0), 70, Vector((-.55, -.4, 1)), 3.0),
    'farm-axis': ('Farmland from the axis', Vector((0, 0, 60)), rim(F, 90, -20), AXIS_UP, 62, Vector((.1, .9, .4)), 3.0),
    'farm-above': ('Fields, lane and channel, 30 m up', rim(F - 30, 84, 75), rim(F, 92, 20), -rim(1, 88, 0), 65, Vector((.1, .9, .4)), 3.0),
    'eye-field': ('In a field at 0.6 m, a lane ahead', rim(F - .6, 72.3, 22), rim(F - .2, 73.5, 8), -rim(1, 73, 0), 65, Vector((.3, .9, .4)), 3.0),
    'eye-lane': ('On a farm lane at 1 m', rim(F - 1., 89.2, 38), rim(F - .5, 90, 10), -rim(1, 90, 0), 65, Vector((.3, .9, .4)), 3.0),
    'road-light': ('Road lights, 2.5 m up', rim(F - 2.5, 30.3, 26), rim(F, 30, 19), -rim(1, 30, 0), 60, Vector((-.55, -.4, 1)), 3.0),
    'lip': ('Lip and open ring from inside', rim(F - 6, 18, END - 28), rim(F - 2, 26, END - 1), -rim(1, 20, 0), 65, Vector((-.3, -.55, 1)), 3.0),
    'lip-front': ('Lip from outside', rim(F + 6, 20, END + 32), rim(F - 1, 28, END - 1), -rim(1, 24, 0), 60, Vector((.45, .3, .9)), 3.0),
    'spoke': ('Spoke foot from the floor', rim(F - 2, 9, SPOKES + 36), rim(F - 24, 0, SPOKES - 6), -rim(1, 8, 0), 75, Vector((-.55, -.4, 1)), 3.0),
    'columns': ('Columns at the open end', rim(150, 60, END - 120), rim(120, 15, END - 20), -rim(1, 40, 0), 75, Vector((-.3, -.4, 1)), 3.0),
    'crossing': ('The crossing columns and the inner port', Vector((40, -30, SPOKES + 110)), Vector((0, 0, SPOKES + 8)), rim(1, 90, 0), 65, Vector((.3, .25, 1)), 3.0),
    'column': ('Weight in a column', rim(110, 24, END - 48), rim(134, 15, END - 20), -rim(1, 15, 0), 50, Vector((-.3, -.4, 1)), 3.0),
    'cover': ('Tube along the wall, from standing height', rim(F - 3, 11.2, 34), rim(F - .5, 15, 4), -rim(1, 14, 0), 65, Vector((-.55, -.4, 1)), 3.0),
    'cover-lamps': ('Row of lamps on a tube, 1 m up', rim(F - 2., 16.6, 12), rim(F - 1, 16.0, 4), -rim(1, 16, 0), 60, Vector((-.55, .4, 1)), 3.0),
    'cover-top': ('Weight in the tube along the wall', rim(F - 12, 13, 14), rim(F, 15, 0), -rim(1, 14, 0), 60, Vector((-.55, -.4, 1)), 3.0),
    'foot': ('Foot of a column at the hub end', rim(F - 5, 25, SPOKES + 45), rim(F - 14, 15, SPOKES + 4), -rim(1, 18, 0), 70, Vector((-.55, -.4, 1)), 3.0),
    'hull': ('Hull plating, 25 m away', rim(253, 52, 30), rim(227, 61, 12), rim(1, 55, 0), 65, rim(.8, 30, .45), 3.2),
}


def main():
    chosen = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    scene = bpy.context.scene
    OUT.mkdir(exist_ok=True)
    scene.render.engine = 'CYCLES'
    configure_device(scene, 'OPTIX')
    scene.cycles.samples = 96
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 4
    scene.render.resolution_x, scene.render.resolution_y = SIZE
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Medium High Contrast'
    for material in bpy.data.materials:                 # Cycles ignores the culling flag, so mix in transparency
        if not material.name.startswith('Home2_'):
            continue
        tree = material.node_tree
        out = next(n for n in tree.nodes if n.type == 'OUTPUT_MATERIAL')
        mix, clear, geo = (tree.nodes.new('ShaderNode' + k) for k in ('MixShader', 'BsdfTransparent', 'NewGeometry'))
        surface = out.inputs['Surface'].links[0].from_socket
        tree.links.new(geo.outputs['Backfacing'], mix.inputs[0])
        tree.links.new(surface, mix.inputs[1])
        tree.links.new(clear.outputs[0], mix.inputs[2])
        tree.links.new(mix.outputs[0], out.inputs['Surface'])
    world = bpy.data.worlds.new('space')
    world.use_nodes = True
    world.node_tree.nodes['Background'].inputs[0].default_value = (.05, .06, .08, 1)
    world.node_tree.nodes['Background'].inputs[1].default_value = .5
    scene.world = world
    sun = bpy.data.objects.new('sun', bpy.data.lights.new('sun', 'SUN'))
    sun.data.angle = math.radians(.53)
    scene.collection.objects.link(sun)
    lamps = [rim(196, 60 * k + 30, END - 12) for k in range(6)] + [Vector((0, 0, x)) for x in range(int(70 - END), int(END) - 60, 70)]
    for i, place in enumerate(lamps):
        light = bpy.data.objects.new(f'lamp{i}', bpy.data.lights.new(f'lamp{i}', 'POINT'))
        light.data.energy, light.data.shadow_soft_size = 1.2e5 if i < 6 else 3e5, 3
        light.location = place
        light.visible_camera = False
        scene.collection.objects.link(light)
    camera = bpy.data.objects.new('camera', bpy.data.cameras.new('camera'))
    camera.data.clip_start, camera.data.clip_end = .05, 5000
    scene.collection.objects.link(camera)
    scene.camera = camera
    for name, (_, place, target, up, fov, towards, strength) in VIEWS.items():
        if chosen and name not in chosen:
            continue
        back = (place - target).normalized()
        right = up.cross(back).normalized()
        camera.matrix_world = Matrix.Translation(place) @ Matrix((right, back.cross(right), back)).transposed().to_4x4()
        camera.data.angle = math.radians(fov)
        sun.rotation_euler = towards.to_track_quat('Z', 'Y').to_euler()
        sun.data.energy = strength
        scene.render.filepath = str(OUT / f'{name}.png')
        bpy.ops.render.render(write_still=True)
        print('RENDERED', name, flush=True)
    sheet([n for n in VIEWS if (OUT / f'{n}.png').is_file()])


def sheet(names, columns=3, width=800):
    """Contact sheet with labels, drawn by Blender itself (no image library needed)."""
    scene = bpy.data.scenes.new('sheet')
    bpy.context.window.scene = scene
    high = width * SIZE[1] // SIZE[0]
    rows = math.ceil(len(names) / columns)
    scene.render.resolution_x, scene.render.resolution_y = columns * width, rows * (high + 40)
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 4
    scene.cycles.max_bounces = 0
    scene.view_settings.view_transform = 'Standard'
    camera = bpy.data.objects.new('sheet camera', bpy.data.cameras.new('sheet camera'))
    camera.data.type, camera.data.ortho_scale = 'ORTHO', max(columns * width, rows * (high + 40)) / 100
    camera.location = (columns * width / 200, -rows * (high + 40) / 200, 10)
    scene.collection.objects.link(camera)
    scene.camera = camera

    def glow(image=None):
        m = bpy.data.materials.new('sheet')
        m.use_nodes = True
        tree = m.node_tree
        tree.nodes.clear()
        emit, out = tree.nodes.new('ShaderNodeEmission'), tree.nodes.new('ShaderNodeOutputMaterial')
        if image:
            picture = tree.nodes.new('ShaderNodeTexImage')
            picture.image = image
            tree.links.new(picture.outputs[0], emit.inputs[0])
        tree.links.new(emit.outputs[0], out.inputs[0])
        return m
    white = glow()
    for i, name in enumerate(names):
        x, y = i % columns * width / 100, -(i // columns) * (high + 40) / 100
        mesh = bpy.data.meshes.new(name)
        w, h = width / 100 - .06, high / 100
        mesh.from_pydata([(x, y - h, 0), (x + w, y - h, 0), (x + w, y, 0), (x, y, 0)], [], [(0, 1, 2, 3)])
        mesh.uv_layers.new().uv.foreach_set('vector', [0, 0, 1, 0, 1, 1, 0, 1])
        mesh.materials.append(glow(bpy.data.images.load(str(OUT / f'{name}.png'), check_existing=False)))
        scene.collection.objects.link(bpy.data.objects.new(name, mesh))
        text = bpy.data.curves.new(name, 'FONT')
        text.body, text.size = VIEWS[name][0], .26
        text.materials.append(white)
        label = bpy.data.objects.new(name + ' label', text)
        label.location = (x + .08, y - h - .28, 0)
        scene.collection.objects.link(label)
    scene.render.filepath = str(OUT / 'contact-sheet.png')
    bpy.ops.render.render(write_still=True)
    print('SHEET', scene.render.filepath)


main()
