"""Render review pictures of art/home2.blend and a contact sheet to art/out/ (ignored by git), or to the folder HOME2_RENDER_OUT names.

    blender --background --factory-startup --python-exit-code 1 art/home2.blend --python art/render.py -- [view ...]

Cycles with a sun, weak fill and interior lamps in the places the mod may put its own: this judges form, scale and
texture, it is not the game's lighting. Back faces are transparent, as the game culls them.
"""
import json
import math
import os
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

ART = Path(__file__).resolve().parent
sys.path.insert(0, str(ART.parents[2] / 'tools' / 'modeling'))
from showcase import aim, configure_device  # noqa: E402

OUT = Path(os.environ.get('HOME2_RENDER_OUT') or ART / 'out')
SIZE = (1280, 800)
D = json.loads((ART.parent / 'assets' / 'home2-dims.json').read_text())
F, END, DECK, INNER = D['floorRadiusM'], D['lengthM'] / 2, D['spokeOuterX'], D['spokeInnerX']     # end A is at -END, its deck at -DECK
SPOKE = D['spokePhaseDeg']
LIFT = D['elevators']['innerX'] + D['elevators']['gapM']        # a cabin's wall towards the drum's middle is at -LIFT


def rim(r, deg, x):
    a = math.radians(deg)
    return Vector((r * math.cos(a), r * math.sin(a), x))


def by_spoke(along, across, x, spoke=0):
    """A place beside a spoke: metres along it from the axis and across it towards the growing angle."""
    a = math.radians(SPOKE + 90 * spoke)
    return Vector((along * math.cos(a) - across * math.sin(a), along * math.sin(a) + across * math.cos(a), x))


# name: (label, camera, target, up, field of view, sun direction (towards the sun), sun strength)
OUTSIDE, AXIS_UP, OUT_A = Vector((.75, -.45, .55)), Vector((0, 0, 1)), Vector((0, 0, -1))
INSIDE, FROM_A = Vector((-.55, -.4, 1)), Vector((.5, .35, -.8))
VIEWS = {
    'outside': ('Outside, end B', rim(900, -35, END + 560), Vector((0, 0, 0)), Vector((0, 0, 1)), 54, OUTSIDE, 3.2),
    'end-a': ('End A from outside', rim(190, 40, -END - 330), Vector((0, 0, -END)), rim(1, 90, 0), 66, FROM_A, 3.2),
    'end-b': ('End B from outside', rim(190, 40, END + 330), Vector((0, 0, END)), rim(1, 90, 0), 66, Vector((.5, .35, .8)), 3.2),
    'inside-a': ('Inside, from end A to end B', rim(70, 60, -300), rim(10, 60, 320), rim(1, 60, 0), 78, Vector((.25, .2, 1)), 3.0),
    'inside-b': ('Inside, from end B to end A', rim(110, 150, 290), rim(0, 0, -330), rim(1, 150, 0), 78, Vector((.25, .2, -1)), 3.0),
    'hub-a': ('Hub of end A: turntable, sleds, cabin slots', by_spoke(26, -30, -DECK - 62), Vector((0, 0, -DECK)), rim(1, 90, 0), 60, FROM_A, 3.2),
    'turntable': ('Turntable and a sled, 25 m away', by_spoke(-12, -16, -DECK - 14), by_spoke(2, 0, -DECK), OUT_A, 62, FROM_A, 3.2),
    'sled': ('Sled 2A on spoke 2', by_spoke(88, -9, -DECK - 8, 1), by_spoke(74.667, 0, -DECK - .3, 1), OUT_A, 60, FROM_A, 3.2),
    'sled-name': ('Sled 1A on the turntable, from above', by_spoke(-3, -1.5, -DECK - 13), by_spoke(0, 0, -DECK), by_spoke(1, 0, 0), 62, FROM_A, 3.2),
    'sled-side': ('Sled 2A from its side, 9 m away', by_spoke(76, -9.5, -DECK - 1.6, 1), by_spoke(74.667, -3, -DECK - .3, 1), OUT_A, 45, FROM_A, 3.2),
    'letter-a': ('The letter\'s board on a spoke of end A, 85 m away', by_spoke(170, -30, -DECK - 80), by_spoke(190, 0, -DECK), by_spoke(1, 0, 0), 50, FROM_A, 3.2),
    'letters-inside': ('From the floor at end A: the letters on the spokes\' inner faces', rim(F - 1.7, SPOKE + 187, -215), rim(105, SPOKE + 180, -INNER),
                       -rim(1, SPOKE + 180, 0), 75, Vector((.25, .2, 1)), 3.0),
    'letters-inside-far': ('From the middle of the floor towards end A', rim(F - 1.7, SPOKE + 180, 0), rim(60, SPOKE + 180, -INNER),
                           -rim(1, SPOKE + 180, 0), 50, Vector((.25, .2, 1)), 3.0),
    'front-a': ('End A from a ship 900 m in front', rim(40, 40, -END - 900), Vector((0, 0, -END)), rim(1, 90, 0), 32, FROM_A, 3.2),
    'side': ('The drum from the side, 2.2 km away', rim(2400, 30, 0), Vector((0, 0, 0)), AXIS_UP, 32, rim(.8, 10, .3), 3.2),
    'hull-letter': ('The letter on the hull at end B, 300 m away', rim(520, 22, END - 110), rim(F, 30, END - 40), AXIS_UP, 40, rim(.8, 10, .3), 3.2),
    'track': ('Along a spoke of end A: rails, clamps, cabin guide', by_spoke(60, -13, -DECK - 9), by_spoke(140, 0, -DECK), OUT_A, 65, FROM_A, 3.2),
    'cabin-hub': ('Cabin 2 at the hub: sunk deck, ramp, guide cables', by_spoke(30, 24, -DECK - 14), by_spoke(18.5, 8, -INNER - 6), OUT_A, 55, FROM_A, 3.2),
    'cabin-floor': ('Cabin 1 on the floor beside a spoke', by_spoke(F - 7, -24, -DECK - 5), by_spoke(F - 1.6, -8, -INNER - 6), -by_spoke(1, 0, 0), 55,
                    Vector((-.3, -.5, -.8)), 3.2),
    'cabin-number': ('Cabin 2 from outside: its number, 11 m away', by_spoke(19.5, 12, -DECK - 6), by_spoke(18.5, 8, -INNER - 7), -by_spoke(1, 0, 0), 55, FROM_A, 3.2),
    'cabin-number-in': ('Into cabin 2: its number inside, the ladders', by_spoke(18.4, 13.2, -INNER - 6.6), by_spoke(18.5, 7, -INNER - 5.2), -by_spoke(1, 0, 0), 75,
                        by_spoke(-.2, .9, -.5), 3.2),
    'ladder': ('Ladders on a cabin wall, 3 m away', by_spoke(F - 1.7, -10.6, -INNER - 6.3), by_spoke(F - 1.7, -6, -INNER - 5.8), -by_spoke(1, 0, 0), 62,
               Vector((-.3, -.5, -.8)), 3.2),
    'cabin-sign': ('Into cabin 2 from its open side: sign, number, ladders', by_spoke(18.5, 15.5, -LIFT - 1.25), by_spoke(18.5, 6, -LIFT - 1.25), -by_spoke(1, 0, 0), 48,
                   by_spoke(-.2, .9, -.3), 3.2),
    'cabin-sign-end': ('Cabin 2: the sign on the wall towards the end', by_spoke(18.6, 11.6, -LIFT - .5), by_spoke(18.5, 7.6, -LIFT - 2.45), -by_spoke(1, 0, 0), 62,
                       by_spoke(-.2, .9, -.5), 3.2),
    'cabin-sign-mid': ('Cabin 2: the sign on the wall towards the middle', by_spoke(18.6, 11.6, -LIFT - 2.0), by_spoke(18.5, 7.6, -LIFT - .05), -by_spoke(1, 0, 0), 62,
                       by_spoke(-.2, .9, .5), 3.2),
    'cabin1-sign': ('Into cabin 1 on the floor from its open side', by_spoke(F - 1.8, -15.5, -LIFT - 1.25), by_spoke(F - 1.8, -6, -LIFT - 1.25), -by_spoke(1, 0, 0), 48,
                    by_spoke(-.15, -.45, -.85), 4.0),
    'cabin1-sign-end': ('Cabin 1: the sign on the wall towards the end', by_spoke(F - 1.7, -11.6, -LIFT - .5), by_spoke(F - 1.8, -7.6, -LIFT - 2.45), -by_spoke(1, 0, 0), 62,
                        by_spoke(-.15, -.45, -.85), 4.0),
    'cabin1-sign-mid': ('Cabin 1: the sign on the wall towards the middle', by_spoke(F - 1.7, -11.6, -LIFT - 2.0), by_spoke(F - 1.8, -7.6, -LIFT - .05), -by_spoke(1, 0, 0), 62,
                        by_spoke(-.15, -.45, -.85), 4.0),
    'hub-ladder': ('Hub ladder, the cable arm and cabin 2 at the hub', by_spoke(9.5, 14, -DECK - 3.5), by_spoke(16.6, 6.4, -DECK + 3.2), OUT_A, 55, FROM_A, 3.2),
    'hub-ladder-top': ('Hub ladder: over the edge of the spoke', by_spoke(19.8, 2.2, -DECK - 3.2), by_spoke(16.25, 5.6, -DECK + .3), OUT_A, 55, FROM_A, 3.2),
    'shade-side': ('Floodlights with their shades, from the side', by_spoke(F - 5, -11, -END - 17), by_spoke(F, 0, -END - 10.4), OUT_A, 45, FROM_A, 3.2),
    'shade-hub': ('The shades and their masks, seen from the hub side', by_spoke(F - 16, 1.5, -END - 9.4), by_spoke(F - .5, 0, -END - 10.4), OUT_A, 30,
                  by_spoke(-1, .25, -.25), 3.2),
    'hub-inner': ('Hub and spine from inside, end A', rim(46, 60, -INNER + 52), Vector((0, 0, -INNER)), rim(1, 60, 0), 62, Vector((.3, .25, 1)), 2.0),
    'spine': ('Spine, light bar and a searchlight station', rim(30, 38, -262), rim(5, 0, -300), rim(1, 20, 0), 55, Vector((.6, .5, .6)), 3.0),
    'head': ('Searchlight head, 6 m away', rim(12.5, 18, -296.2), rim(8.0, 0, -300), rim(1, 0, 0), 55, Vector((.6, .5, .6)), 3.0),
    'weight-end': ('End weight on its cable', rim(128, 22.5, -296), rim(125, SPOKE, -325), -rim(1, SPOKE, 0), 55, INSIDE, 3.0),
    'cable-foot': ('Foot of a cable on a tube', rim(F - 4, 11.4, -308), rim(F - 2, SPOKE, -326), -rim(1, 13, 0), 62, INSIDE, 3.0),
    'spoke-foot': ('Spoke foot of end B from the floor', rim(F - 2, 23, 300), rim(F - 22, SPOKE, 339), -rim(1, 20, 0), 75, INSIDE, 3.0),
    'apron': ('Road end, apron and lip at end A', rim(F - 7, 34, -306), rim(F, 29, -349), -rim(1, 32, 0), 68, Vector((-.55, -.4, -1)), 3.0),
    'eye-road': ('Floor at 1.7 m, looking at end A', rim(F - 1.7, 31.2, -260), rim(F - 12, 30, -INNER), -rim(1, 31, 0), 70, INSIDE, 3.0),
    'eye-land': ('Floor at 1 m, land plates', rim(F - 1., 42, 38), rim(F - .6, 45, 28), -rim(1, 44, 0), 60, INSIDE, 3.0),
    'border': ('Land and farmland border, 8 m up', rim(F - 8, 56, 60), rim(F - 2, 66, 0), -rim(1, 58, 0), 70, INSIDE, 3.0),
    'farm-axis': ('Farmland from near the axis', rim(12, 90, 60), rim(F, 90, -20), AXIS_UP, 62, Vector((.1, .9, .4)), 3.0),
    'farm-above': ('Fields, lane and channel, 30 m up', rim(F - 30, 84, 125), rim(F, 92, 70), -rim(1, 88, 0), 65, Vector((.1, .9, .4)), 3.0),
    'eye-field': ('In a field at 0.6 m, a lane ahead', rim(F - .6, 72.3, 92), rim(F - .2, 73.5, 78), -rim(1, 73, 0), 65, Vector((.3, .9, .4)), 3.0),
    'eye-lane': ('On a farm lane at 1 m', rim(F - 1., 89.2, 38), rim(F - .5, 90, 10), -rim(1, 90, 0), 65, Vector((.3, .9, .4)), 3.0),
    'road-light': ('Road lights, 2.5 m up', rim(F - 2.5, 30.3, 26), rim(F, 30, 19), -rim(1, 30, 0), 60, INSIDE, 3.0),
    'lip-front': ('Lip of end B from outside', rim(F + 6, 20, END + 32), rim(F - 1, 28, END - 1), -rim(1, 24, 0), 60, Vector((.45, .3, .9)), 3.0),
    'cover': ('Tube along the wall, from standing height', rim(F - 3, 11.2, 34), rim(F - .5, 15, 4), -rim(1, 14, 0), 65, INSIDE, 3.0),
    'cover-lamps': ('Row of lamps on a tube, 1 m up', rim(F - 2., 16.6, 12), rim(F - 1, 16.0, 4), -rim(1, 16, 0), 60, Vector((-.55, .4, 1)), 3.0),
    'cover-top': ('Weight in the tube along the wall', rim(F - 12, 13, 14), rim(F, 15, 0), -rim(1, 14, 0), 60, INSIDE, 3.0),
    'beam': ('End beam and its floodlights, 25 m away', by_spoke(F - 14, -13, -END - 22), by_spoke(F + 1.5, 0, -END - 7), OUT_A, 50, FROM_A, 3.2),
    'beam-b': ('End beam of end B from the hub side', by_spoke(F - 20, 9, END + 16), by_spoke(F + 1.5, 0, END + 7), -OUT_A, 50, Vector((.5, .35, .8)), 3.2),
    'end-beams': ('End A with its four beams', rim(120, 40, -END - 780), Vector((0, 0, -END)), rim(1, 90, 0), 62, FROM_A, 3.2),
    'hull': ('Hull plating, 25 m away', rim(253, 52, 30), rim(227, 61, 12), rim(1, 55, 0), 65, rim(.8, 30, .45), 3.2),
}


# End B: the same pictures as of end A, turned with it.
TURN = Matrix.Rotation(math.radians(2 * SPOKE), 4, 'Z') @ Matrix.Rotation(math.pi, 4, 'X')
for _name, _label in (('hub-a', 'Hub of end B: turntable, sleds, cabin slots'), ('turntable', 'End B: turntable and sled 1B'), ('sled-name', 'Sled 1B on the turntable, from above'),
                      ('sled', 'Sled 2B on spoke 2 of end B'), ('cabin-number', 'Cabin 2B from outside: its name, 11 m away'), ('cabin-number-in', 'Into cabin 2B: its name inside'),
                      ('cabin-floor', 'Cabin 1B on the floor beside a spoke'), ('letter-a', 'The letter\'s board on a spoke of end B, 85 m away'),
                      ('letters-inside', 'From the floor at end B: the letters on the spokes\' inner faces'), ('front-a', 'End B from a ship 900 m in front'),
                      ('track', 'Along a spoke of end B')):
    _, _place, _target, _up, _fov, _sun, _strength = VIEWS[_name]
    VIEWS[_name.replace('-a', '') + '-b'] = (_label, TURN @ _place, TURN @ _target, TURN.to_3x3() @ _up, _fov, TURN.to_3x3() @ _sun, _strength)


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
    lamps = [rim(196, 60 * k + 30, END - 12) for k in range(6)] + [rim(16, 90 + 180 * i, x) for i, x in enumerate(range(int(70 - END), int(END) - 60, 70))]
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
