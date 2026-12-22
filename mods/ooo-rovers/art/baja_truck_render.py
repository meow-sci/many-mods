"""Renders of the saved Baja truck layouts in the showcase's 'ksa' light (tools/modeling), with a weak second light.

    blender --background --factory-startup --python-exit-code 1 --python baja_truck_render.py -- --work <folder>
            --output <folder> [--truck EarthBajaTruck] [--views three-quarter side] [--size 1400 1050] [--samples 24] [--fill .22]

Lifted shadows: the 'ksa' profile is one sun and black shade, which hides frames. --fill adds a second, weaker light from the
camera's other side at that share of the sun (0 gives the plain profile). --views both draws the two trucks on one scale."""
import argparse
import sys
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
sys.path.insert(0, str(HERE.parents[2] / 'tools' / 'modeling'))
import showcase  # noqa: E402
from ksa_preview_display import render_hable  # noqa: E402
from ksa_preview_lighting import preview_materials  # noqa: E402

# Direction from the truck to the camera (Blender: x right side, y forward, z up); close views add target and distance.
VIEWS = {'three-quarter': (.85, 1.25, .48), 'side': (1, 0, .04), 'front': (0, 1, .06), 'rear': (.85, -1.25, .55), 'top': (0, .001, 1),
         'both': (.42, 1.35, .50)}
CLOSE = {'corner': ((.95, 1.95, .95), (.42, 1.0, .30), 3.3), 'corner-rear': ((.95, 1.75, .95), (.35, -1.0, .35), 3.3),
         'motor': ((1.25, 1.95, .75), (-.55, .75, .35), 1.9), 'cockpit': ((0, 0, 1.45), (.95, .55, .55), 3.6),
         'unit': ((.95, 1.95, .98), (-.30, 1.0, .42), 3.1), 'unit-inside': ((.95, 1.95, .98), (-1.0, .50, .40), 3.1),
         'tower': ((.55, 1.90, 1.30), (.72, 1.0, .42), 1.75), 'upright': ((1.15, 1.93, .72), (-.95, .62, .32), 1.35),
         'arm': ((.80, 1.95, .66), (-.10, .80, .75), 1.85), 'motor-back': ((1.43, 1.90, .62), (-1.0, .62, .38), 1.25),
         'motor-front': ((1.43, 1.90, .62), (1.0, .55, .30), 1.25)}
# Views of a part of the truck: only objects of the front right corner whose names hold one of these.
ONLY = {'unit': ('',), 'unit-inside': ('',), 'upright': ('',), 'arm': ('',), 'motor-back': ('Stator', 'Rotor'), 'motor-front': ('Stator', 'Rotor')}


def bring(work, name, shift=0.):
    with bpy.data.libraries.load(str(work / f'{name}.blend')) as (src, dst):
        dst.collections = [name.removesuffix('-travel')]
    out = []
    for o in dst.collections[0].objects:
        o.matrix_basis = Matrix.Translation((shift, 0, 0)) @ o.matrix_basis
        out.append(o)
    return out


def ground(size, z=0.):
    me = bpy.data.meshes.new('Ground')
    me.from_pydata([(-size, -size, z), (size, -size, z), (size, size, z), (-size, size, z)], [], [(0, 1, 2, 3)])
    m = bpy.data.materials.new('Ground')
    m.use_nodes = True
    b = m.node_tree.nodes['Principled BSDF']
    b.inputs['Base Color'].default_value = (.022, .021, .02, 1)
    b.inputs['Roughness'].default_value = .95
    me.materials.append(m)
    return bpy.data.objects.new('Ground', me)


def main():
    a = argparse.ArgumentParser()
    a.add_argument('--work', type=Path, required=True)
    a.add_argument('--output', type=Path, required=True)
    a.add_argument('--truck', nargs='+', default=['EarthBajaTruck', 'MarsBajaTruck'])
    a.add_argument('--views', nargs='+', default=['three-quarter', 'side', 'front', 'rear', 'corner'])
    a.add_argument('--size', nargs=2, type=int, default=(1400, 1050))
    a.add_argument('--samples', type=int, default=24)
    a.add_argument('--fill', type=float, default=.22)
    a.add_argument('--device', default='OPTIX')
    a = a.parse_args(sys.argv[sys.argv.index('--') + 1:])
    a.output.mkdir(parents=True, exist_ok=True)
    jobs = [([t], [v for v in a.views if v != 'both']) for t in a.truck] + ([(['EarthBajaTruck', 'MarsBajaTruck'], ['both'])] if 'both' in a.views else [])
    for trucks, views in jobs:
        if not views:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        scene = bpy.context.scene
        objs = []
        for i, t in enumerate(trucks):
            objs += bring(a.work.resolve(), t, 0 if len(trucks) == 1 else (2.7, -2.7)[i])
        points = []
        for o in objs:
            scene.collection.objects.link(o)
            points += [o.matrix_basis @ Vector(c) for c in o.bound_box]
        g = ground(40)
        if not trucks[0].endswith('-travel'):
            scene.collection.objects.link(g)
        lo, hi = Vector(map(min, zip(*points))), Vector(map(max, zip(*points)))
        centre, span = (lo + hi) / 2, max(hi - lo)
        cam = showcase.add_camera(scene)
        showcase.render_settings(scene, tuple(a.size), a.samples)
        showcase.configure_device(scene, a.device)
        scene.world = bpy.data.worlds.new('sky')
        scene.world.use_nodes = True
        scene.world.node_tree.nodes['Background'].inputs['Color'].default_value = (0, 0, 0, 1)
        scene.cycles.max_bounces = 0
        scene.cycles.use_denoising = False
        scene.render.dither_intensity = 0
        meshes = list({o.data.name: o.data for o in objs + [g]}.values())
        axes = preview_materials(meshes, contact=True, contact_distance=.20)
        for v in views:
            for o in objs:
                o.hide_render = v in ONLY and not any(f'frontright_{n}' in o.name for n in ONLY[v])
            g.hide_render = v.startswith('motor-')
            if v in CLOSE:
                target, d, dist = CLOSE[v]
                if v.startswith('unit') and trucks[0].startswith('Mars'):          # the bigger wheel under its fender
                    target, dist = (1.22, 1.95, .95), 3.8
                if v.startswith('motor') and trucks[0].startswith('Mars'):
                    target, dist = (1.52, 2.00, .70), 1.05
                d = Vector(d).normalized()
                cam.data.type, cam.data.sensor_fit, cam.data.sensor_height = 'PERSP', 'VERTICAL', 24
                cam.data.lens = 12 / .28674538575880796
                cam.location = Vector(target) + d * dist
                cam.rotation_mode, cam.rotation_quaternion = 'QUATERNION', (-d).to_track_quat('-Z', 'Y')
            elif v == 'both':                                      # no perspective: both trucks on one scale
                d = Vector(VIEWS[v])
                showcase.frame_camera(cam, points, centre, span, d, a.size, 1.04)
            else:
                d = Vector(VIEWS[v])
                showcase.frame_perspective(cam, points, centre, span, d, a.size, 1.02)
            cam.data.clip_start, cam.data.clip_end = .05, 80
            stem = a.output.resolve() / ('BothTrucks--ksa--side-by-side' if v == 'both' else f'{trucks[0]}--ksa--{v}')
            sun = showcase.sun_direction(d)
            low = Vector((d.x, d.y, 0)).normalized()
            across = Vector((-low.y, low.x, 0))
            other = (low * .75 + across * (-.55 if across.dot(sun) > 0 else .55) + Vector((0, 0, .22))).normalized()
            frames = []
            for light in (sun, other) if a.fill else (sun,):
                for axis in axes:
                    for i in range(3):
                        axis.inputs[i].default_value = light[i]
                scene.render.image_settings.file_format = 'OPEN_EXR'
                scene.render.image_settings.color_depth = '16'
                scene.render.filepath = str(stem.with_suffix('.exr'))
                bpy.context.view_layer.update()
                bpy.ops.render.render(write_still=True)
                frames.append(read(stem.with_suffix('.exr')))
            if len(frames) == 2:
                write(stem.with_suffix('.exr'), frames[0] + a.fill * frames[1])
            render_hable(stem, glow=True, transparent=False)
            stem.with_suffix('.exr').unlink()
            print('RENDER', stem.with_suffix('.png'), flush=True)


def read(path):
    import OpenImageIO as oiio
    f = oiio.ImageInput.open(str(path))
    px = f.read_image(format=oiio.FLOAT)[..., :3]
    f.close()
    return np.array(px)


def write(path, px):
    import OpenImageIO as oiio
    path.unlink()
    f = oiio.ImageOutput.create(str(path))
    f.open(str(path), oiio.ImageSpec(px.shape[1], px.shape[0], 3, oiio.HALF))
    f.write_image(px.astype(np.float32))
    f.close()


if __name__ == '__main__':
    main()
