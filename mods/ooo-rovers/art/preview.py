"""Render rover parts from fixed views for the look-and-refine loop; nothing in the .blend is saved.

    blender --background --factory-startup out/<file>.blend --python preview.py -- [--parts A,B] [--views quarter,side]
            [--res 900] [--samples 32] [--ref photo.jpg] [--out DIR] [--sheet NAME]

Each view goes to <out>/<Part>-<view>.png. --ref puts a photograph to the left of each render (<Part>-<view>-vs-ref.png);
--sheet tiles every render of the run into <out>/<NAME>.png. Both need ffmpeg on PATH. Light: low sun from the front
left, as the game's Moon light from 9 o'clock, and a dim sky; back faces are culled as in the game. --light daylight
swaps in a high bright sun and a clear blue sky over pale ground. --light game gives the render the game's own handicap
(docs/rovers/art.md, "Metal in the game's light"): black space all round with nothing to reflect, the sun, and the
planet's weak blue light from below on the far side; that is how a part looks in orbit, and it is what the textures
are judged by.
"""
import argparse
import math
import subprocess
import sys
from pathlib import Path

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import spec  # noqa: E402

# Directions from the part to the camera in Blender space (+X outboard, +Y forward, +Z up), and the lens.
VIEWS = {
    'quarter': ((1.0, .9, .55), 50),
    'side':    ((1.0, 0, .08), 50),
    'front':   ((0, 1.0, .12), 50),
    'inside':  ((-1.0, .55, .35), 50),
    'top':     ((.02, .01, 1.0), 50),
    'low':     ((1.0, .6, -.05), 35),
    'tread':   ((.35, .55, 1.0), 40),
}


def args():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('--parts')
    p.add_argument('--views', default='quarter')
    p.add_argument('--res', type=int, default=900)
    p.add_argument('--samples', type=int, default=32)
    p.add_argument('--ref', type=Path)
    p.add_argument('--out', type=Path, default=spec.OUT / 'previews')
    p.add_argument('--sheet')
    p.add_argument('--zoom', type=float, default=1.0)
    p.add_argument('--light', choices=('studio', 'daylight', 'game'), default='studio')
    return p.parse_args(argv)


def stage(samples):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.eevee.taa_render_samples = samples
    try:
        scene.eevee.use_shadows = True
        scene.eevee.use_raytracing = True
        scene.eevee.ray_tracing_method = 'SCREEN'
        scene.eevee.fast_gi_method = 'AMBIENT_OCCLUSION_ONLY'
        scene.eevee.fast_gi_distance = .3
    except Exception as e:                          # settings move between Blender versions
        print('preview: no ray tracing:', e)
    scene.view_settings.view_transform = 'AgX'
    scene.render.film_transparent = False
    world = bpy.data.worlds.new('PreviewSky')
    world.use_nodes = True
    # A pale overcast sky over dark ground, so bare metal has something to reflect.
    nt = world.node_tree
    up = nt.nodes.new('ShaderNodeSeparateXYZ')
    nt.links.new(nt.nodes.new('ShaderNodeTexCoord').outputs['Generated'], up.inputs[0])
    sky = nt.nodes.new('ShaderNodeMix')
    sky.data_type = 'RGBA'
    nt.links.new(nt.nodes.new('ShaderNodeMapRange').outputs[0], sky.inputs[0])
    rng = sky.inputs[0].links[0].from_node
    rng.inputs['From Min'].default_value, rng.inputs['From Max'].default_value = -.05, .6
    nt.links.new(up.outputs[2], rng.inputs['Value'])
    sky.inputs[6].default_value = (.035, .032, .028, 1)
    sky.inputs[7].default_value = (.30, .32, .36, 1)
    nt.links.new(sky.outputs[2], nt.nodes['Background'].inputs['Color'])
    nt.nodes['Background'].inputs['Strength'].default_value = 1.0
    scene.world = world
    sun = bpy.data.objects.new('PreviewSun', bpy.data.lights.new('PreviewSun', 'SUN'))
    sun.data.energy = 4.5
    sun.data.angle = math.radians(.6)
    scene.collection.objects.link(sun)
    fill = bpy.data.objects.new('PreviewFill', bpy.data.lights.new('PreviewFill', 'SUN'))
    fill.data.energy = .5
    scene.collection.objects.link(fill)
    cam = bpy.data.objects.new('PreviewCam', bpy.data.cameras.new('PreviewCam'))
    cam.data.clip_start = .005
    scene.collection.objects.link(cam)
    scene.camera = cam
    ground_mat = bpy.data.materials.new('PreviewGround')
    ground_mat.use_nodes = True
    b = ground_mat.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = (.16, .15, .135, 1)
    b.inputs['Roughness'].default_value = 1
    for m in bpy.data.materials:
        m.use_backface_culling = m is not ground_mat
    return scene, cam, sun, fill, ground_mat


def daylight(scene, sun, fill, ground_mat):
    """Clear-sky daylight: a strong sun, a blue sky brightest at the horizon, pale sunlit ground for the lower half of
    every reflection."""
    nt = scene.world.node_tree
    rng = [n for n in nt.nodes if n.bl_idname == 'ShaderNodeMapRange'][0]
    rng.inputs['From Min'].default_value, rng.inputs['From Max'].default_value = -.02, .9
    sky = [n for n in nt.nodes if n.bl_idname == 'ShaderNodeMix'][0]
    sky.inputs[6].default_value = (.95, .97, 1.0, 1)       # horizon haze
    sky.inputs[7].default_value = (.28, .45, .85, 1)       # zenith blue
    ground = nt.nodes.new('ShaderNodeMix')
    ground.data_type = 'RGBA'
    below = nt.nodes.new('ShaderNodeMath')
    below.operation = 'LESS_THAN'
    up = [n for n in nt.nodes if n.bl_idname == 'ShaderNodeSeparateXYZ'][0]
    nt.links.new(up.outputs[2], below.inputs[0])
    below.inputs[1].default_value = -.0
    nt.links.new(sky.outputs[2], ground.inputs[6])
    nt.links.new(below.outputs[0], ground.inputs[0])
    ground.inputs[7].default_value = (.30, .28, .25, 1)    # sunlit regolith seen in reflections
    nt.links.new(ground.outputs[2], nt.nodes['Background'].inputs['Color'])
    nt.nodes['Background'].inputs['Strength'].default_value = 1.0
    sun.data.energy = 5.0
    sun.data.angle = math.radians(.53)
    fill.data.energy = 0.
    b = ground_mat.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = (.17, .16, .145, 1)


def game(scene, sun, fill, ground_mat):
    """In orbit as the game draws it: no sky to reflect (the game's star light is 0.004), the sun, and the planet's
    light as a second, weaker sun from below on the far side (KSA lights a part with the planet's colour from the
    planet's direction, Program.UpdatePlanetShaderData)."""
    nt = scene.world.node_tree
    nt.nodes['Background'].inputs['Strength'].default_value = 0.
    sun.data.energy = 5.0
    sun.data.angle = math.radians(.53)
    fill.data.energy = 1.1
    fill.data.color = (.62, .74, 1.0)
    fill.data.angle = math.radians(20)


def aim(obj, at, frm):
    obj.location = frm
    obj.rotation_euler = (Vector(at) - Vector(frm)).to_track_quat('-Z', 'Y').to_euler()


def bounds(objs):
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    lo = Vector([min(p[i] for p in pts) for i in range(3)])
    hi = Vector([max(p[i] for p in pts) for i in range(3)])
    return lo, hi


def main():
    a = args()
    a.out.mkdir(parents=True, exist_ok=True)
    data = spec.load()
    scene, cam, sun, fill, ground_mat = stage(a.samples)
    if a.light == 'daylight':
        daylight(scene, sun, fill, ground_mat)
    elif a.light == 'game':
        game(scene, sun, fill, ground_mat)
    present = [c.name for c in bpy.data.collections if c.name in data['parts']]
    parts = a.parts.split(',') if a.parts else present
    made = []
    for name in parts:
        side = data['parts'][name]['side']
        objs = [o for o in bpy.data.collections[name].all_objects if o.type == 'MESH' and not o.name.endswith('_VM')]
        for o in bpy.data.objects:
            if o.type == 'MESH':
                o.hide_render = o not in objs
        lo, hi = bounds(objs)
        centre, radius = (lo + hi) / 2, (hi - lo).length / 2
        bpy.ops.mesh.primitive_plane_add(size=radius * 40, location=(centre.x, centre.y, lo.z - .0005))
        ground = bpy.context.object
        ground.data.materials.append(ground_mat)
        ground.hide_render = a.light == 'game'                 # in orbit: nothing under the part
        for view in a.views.split(','):
            d, lens = VIEWS[view]
            d = Vector((d[0] * side, d[1], d[2])).normalized()
            cam.data.lens = lens
            dist = radius / math.tan(math.atan(18 / lens)) * 1.15 / a.zoom
            aim(cam, centre, centre + d * dist)
            # Low sun from 9 o'clock seen from the camera, plus a weak opposite fill.
            to_sun = (d.cross(Vector((0, 0, 1))).normalized() * -1 + d * .4 + Vector((0, 0, .55))).normalized()
            if a.light == 'daylight':                # mid-morning sun, behind the camera's left shoulder
                to_sun = (d.cross(Vector((0, 0, 1))).normalized() * -.8 + d * .9 + Vector((0, 0, 1.1))).normalized()
            aim(sun, centre, centre + to_sun)
            aim(fill, centre, centre - to_sun + Vector((0, 0, 1)))
            if a.light == 'game':                    # the planet below, on the side away from the sun
                to_planet = Vector((-to_sun.x, -to_sun.y, 0)).normalized() * .45 + Vector((0, 0, -1))
                aim(fill, centre, centre + to_planet.normalized())
            scene.render.resolution_x = scene.render.resolution_y = a.res
            out = a.out / f'{name}-{view}.png'
            scene.render.filepath = str(out)
            bpy.ops.render.render(write_still=True)
            print('VIEW', out, flush=True)
            made.append(out)
            if a.ref and a.ref.exists():
                sheet = a.out / f'{name}-{view}-vs-ref.png'
                subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', str(a.ref), '-i', str(out), '-filter_complex',
                                f'[0]scale=-2:{a.res}[r];[1]scale=-2:{a.res}[m];[r][m]hstack', str(sheet)], check=True)
                print('SHEET', sheet)
        bpy.data.objects.remove(ground)
    if a.sheet and made:
        cols = min(5, len(made))
        rows = -(-len(made) // cols)
        inputs = sum((['-i', str(m)] for m in made), [])
        tiles = len(made)
        pad = cols * rows - tiles
        filt = ''.join(f'[{i}]scale=400:400[t{i}];' for i in range(tiles))
        filt += ''.join(f'color=c=black:s=400x400:d=1[p{i}];' for i in range(pad))
        names = ''.join(f'[t{i}]' for i in range(tiles)) + ''.join(f'[p{i}]' for i in range(pad))
        layout = '|'.join(f'{(i % cols) * 400}_{(i // cols) * 400}' for i in range(cols * rows))
        filt += f'{names}xstack=inputs={cols * rows}:layout={layout}'
        out = a.out / f'{a.sheet}.png'
        subprocess.run(['ffmpeg', '-v', 'error', '-y', *inputs, '-filter_complex', filt, '-frames:v', '1', str(out)], check=True)
        print('SHEET', out)


main()
