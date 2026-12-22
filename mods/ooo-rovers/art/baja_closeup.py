"""Close-ups of the Baja wheels in the showcase's 'ksa' light: tools/modeling/showcase.py frames whole parts only.

    blender --background --factory-startup --python-exit-code 1 --python baja_closeup.py -- --part WheelEarthBaja
            --output <folder> [--views close hub] [--source file.blend] [--size 1400 1050] [--samples 24]
"""
import argparse
import sys
from pathlib import Path

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parents[2] / 'tools' / 'modeling'))
import showcase  # noqa: E402
from ksa_preview_display import render_hable  # noqa: E402
from ksa_preview_lighting import preview_materials  # noqa: E402

# (target, direction from the target to the camera, distance), metres from the wheel's middle: x outboard, z up.
VIEWS = {
    'WheelEarthBaja': {'close': ((.20, .16, .50), (1., .55, .42), .80), 'hub': ((.05, .06, .10), (1., .30, .28), 1.05),
                       'tread': ((.05, .55, .30), (.30, 1., .55), .75), 'leaf': ((.18, .10, .46), (1., .12, .05), .55),
                       'inside': ((-.20, .12, .42), (-1., .35, .1), .85),
                       'player': ((0., 0., 0.), (1., .62, .5), 2.4), 'far': ((0., 0., 0.), (1., .62, .5), 8.)},
    'WheelMarsBaja': {'close': ((.26, .20, .57), (1., .62, .42), .95), 'hub': ((.05, .06, .10), (1., .30, .28), 1.3),
                      'tread': ((.05, .60, .36), (.30, 1., .60), .85), 'leaf': ((.24, .10, .55), (1., .10, .02), .70),
                      'inside': ((-.28, .12, .50), (-1., .35, .1), 1.0),
                      'player': ((0., 0., 0.), (1., .62, .5), 2.6), 'far': ((0., 0., 0.), (1., .62, .5), 8.)},
}


def main():
    a = argparse.ArgumentParser()
    a.add_argument('--part', required=True)
    a.add_argument('--output', type=Path, required=True)
    a.add_argument('--views', nargs='+', default=['close'])
    a.add_argument('--source', type=Path)
    a.add_argument('--size', nargs=2, type=int, default=(1400, 1050))
    a.add_argument('--samples', type=int, default=24)
    a.add_argument('--device', default='OPTIX')
    a = a.parse_args(sys.argv[sys.argv.index('--') + 1:])
    part = {'id': a.part, 'source': (a.source or HERE / f'{a.part}.blend').resolve()}
    scene, meshes, points, center, span = showcase.snapshot_part(part)
    camera = showcase.add_camera(scene)
    showcase.render_settings(scene, tuple(a.size), a.samples)
    showcase.configure_device(scene, a.device)
    scene.world = bpy.data.worlds.new('sky')
    scene.world.use_nodes = True
    scene.world.node_tree.nodes['Background'].inputs['Color'].default_value = (0, 0, 0, 1)
    scene.cycles.max_bounces = 0
    scene.cycles.use_denoising = False
    scene.render.dither_intensity = 0
    axes = preview_materials(meshes, contact=True, contact_distance=.018)
    a.output.mkdir(parents=True, exist_ok=True)
    for view in a.views:
        target, direction, distance = VIEWS[a.part][view]
        d = Vector(direction).normalized()
        camera.data.type = 'PERSP'
        camera.data.sensor_fit = 'VERTICAL'
        camera.data.sensor_height = 24
        camera.data.lens = 12 / .28674538575880796                    # KSA's studio: 32 degrees high
        camera.data.clip_start, camera.data.clip_end = .01, 20
        camera.location = center + Vector(target) + d * distance
        camera.rotation_mode = 'QUATERNION'
        camera.rotation_quaternion = (-d).to_track_quat('-Z', 'Y')
        for axis in axes:
            for i, v in enumerate(showcase.sun_direction(direction)):
                axis.inputs[i].default_value = v
        stem = a.output.resolve() / f'{a.part}--ksa--{view}'
        scene.render.image_settings.file_format = 'OPEN_EXR'
        scene.render.image_settings.color_depth = '16'
        scene.render.filepath = str(stem.with_suffix('.exr'))
        bpy.context.view_layer.update()
        bpy.ops.render.render(write_still=True)
        render_hable(stem, glow=True, transparent=False)
        stem.with_suffix('.exr').unlink()
        print('CLOSEUP', stem.with_suffix('.png'), flush=True)


if __name__ == '__main__':
    main()
