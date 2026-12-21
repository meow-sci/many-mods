"""Render Blender-only previews of the linked rover cores in disposable scenes.

From mods/ooo-rovers/art, use Blender 5.3:
    blender -b --factory-startup --python-exit-code 1 --python core_preview.py -- --parts CoreS --views front-quarter

See docs/rovers/art.md for the matched studio settings and limitations.
"""

import argparse
import math
from pathlib import Path
import sys

import bpy
from mathutils import Matrix, Vector

ART = Path(__file__).resolve().parent
sys.path.insert(0, str(ART.parents[2] / 'tools/modeling'))
import showcase  # noqa: E402
from ksa_preview_display import render_hable  # noqa: E402
from ksa_preview_lighting import preview_materials  # noqa: E402


# KSA isolated studio presets. Camera azimuth/elevation, then sun azimuth/elevation in degrees.
VIEWS = {
    'front-quarter': (39, 31, 39, 59),
    'rear-quarter': (144, 30, 130, 59),
    'front': (0, 10, 25, 55),
    'rear': (180, 10, 155, 55),
    'right': (90, 10, 65, 45),
    'left': (-90, 10, -65, 45),
    'top': (180, 90, 145, 55),
    'underside': (180, -75, 160, -45),
}
# Vertical target offset and camera distance, meters.
CAMERAS = {'CoreS': (0.040, 0.505), 'CoreM': (0.060, 0.877),
           'BatteryS': (0.040, 0.505), 'BatteryM': (0.060, 0.877)}


def arguments():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--profiles', nargs='+', choices=['studio', 'solar', 'native'], default=['native'])
    parser.add_argument('--parts', nargs='+', choices=list(CAMERAS), default=['CoreS', 'CoreM'])
    parser.add_argument('--views', nargs='+', choices=list(VIEWS), default=list(VIEWS))
    parser.add_argument('--width', type=int, default=1280, help='16:9 output, width in pixels')
    parser.add_argument('--samples', type=int, default=12)
    parser.add_argument('--device', choices=['CPU', 'OPTIX', 'CUDA', 'HIP', 'METAL', 'ONEAPI'], default='CPU')
    parser.add_argument('--output', type=Path, default=ART / 'out/core-preview')
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])
    if args.width < 64 or args.width % 16 or args.samples < 1:
        parser.error('Width must be a multiple of 16 at least 64 pixels wide. Use at least one sample.')
    args.output = args.output.resolve()
    return args


def direction(azimuth, elevation):
    """Convert the harness view convention to Blender's Z-up frame."""
    a, e = map(math.radians, (azimuth, elevation))
    return Vector((-math.sin(a) * math.cos(e), math.cos(a) * math.cos(e), math.sin(e)))


def rotation(view, up):
    right = up.cross(view).normalized()
    return Matrix([right, view.cross(right), view]).transposed().to_quaternion()


def set_device(scene, backend):
    if backend == 'CPU':
        return
    prefs = bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type = backend
    prefs.get_devices()
    for device in prefs.devices:
        device.use = device.type == backend
    if not any(device.use for device in prefs.devices):
        raise RuntimeError(f'No {backend} device found. Use --device CPU.')
    scene.cycles.device = 'GPU'


def render(args, part, profile):
    scene, meshes, points, center, span = showcase.snapshot_part({'id': part, 'source': ART / f'{part}.blend'})
    camera = showcase.add_camera(scene)
    size = (args.width, args.width * 9 // 16)
    showcase.render_settings(scene, size, args.samples)
    scene.render.use_persistent_data = True
    scene.render.dither_intensity = 0
    scene.cycles.use_adaptive_sampling = True
    scene.cycles.adaptive_threshold = 0.018
    set_device(scene, args.device)
    folder = args.output / profile
    folder.mkdir(exist_ok=True, parents=True)

    if profile == 'studio':
        rig = showcase.studio(scene)
        scene.cycles.denoiser = 'OPTIX' if args.device == 'OPTIX' else 'OPENIMAGEDENOISE'
    else:
        scene.world = bpy.data.worlds.new('Isolated')
        scene.world.use_nodes = True
        scene.world.node_tree.nodes.get('Background').inputs['Color'].default_value = (0, 0, 0, 1)
        scene.cycles.max_bounces = 0
        scene.cycles.use_denoising = False
        axes = preview_materials(meshes, contact=profile == 'native')
        height, distance = CAMERAS[part]
        camera.data.type = 'PERSP'
        camera.data.sensor_fit = 'VERTICAL'
        camera.data.sensor_height = 24
        camera.data.lens = 12 / math.tan(math.radians(16))  # 32 degree vertical FOV
        camera.data.clip_start = 0.1
        camera.rotation_mode = 'QUATERNION'

    for name in args.views:
        az, el, sun_az, sun_el = VIEWS[name]
        view = direction(az, el)
        up = -direction(az, 0) if el == 90 else Vector((0, 0, 1))
        if profile == 'studio':
            rot = showcase.frame_camera(camera, points, center, span, view, size, 1.13)
            if el == 90:
                camera.rotation_quaternion = rot = rotation(view, up)
            showcase.light_studio(rig, showcase.config_profile('studio', {}), center, span, rot)
        else:
            camera.location = Vector((0, 0, height)) + view * distance
            camera.rotation_quaternion = rotation(view, up)
            for axis in axes:
                for i, component in enumerate(direction(sun_az, sun_el)):
                    axis.inputs[i].default_value = component
        bpy.context.view_layer.update()

        print('CAPTURE', part, profile, name, flush=True)
        dest = folder / f'{part}-{name}'
        scene.render.image_settings.file_format = 'PNG'
        scene.render.image_settings.color_depth = '8'
        scene.render.filepath = str(dest) + ('.png' if profile == 'studio' else '-AgX.png')
        bpy.ops.render.render(write_still=True)
        if profile != 'studio':
            scene.render.image_settings.file_format = 'OPEN_EXR'
            scene.render.image_settings.color_depth = '16'
            bpy.data.images['Render Result'].save_render(str(dest.with_suffix('.exr')), scene=scene)
            render_hable(dest, glow=profile == 'native')


if __name__ == '__main__':
    options = arguments()
    for selected_part in options.parts:
        for selected_profile in options.profiles:
            render(options, selected_part, selected_profile)
