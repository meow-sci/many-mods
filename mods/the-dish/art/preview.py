"""Fast look-and-refine loop for The Dish: render named views of the .blend, each paired with its reference photo.

    blender --background --factory-startup art/out/the-dish.blend --python art/preview.py -- [views] [--res 1200]
            [--zenith 35] [--azimuth 0] [--refs DIR] [--out DIR]

views is a comma list of VIEWS keys (default: all). Each view is written to <out>/<view>.png. With --refs, sheets
<out>/<view>-vs-ref.png put the photo beside the render (needs ffmpeg on PATH). Nothing in the .blend is saved.
"""
import argparse
import math
import subprocess
import sys
import time
from pathlib import Path

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent

# name: (camera position, look-at, lens mm, zenith angle of the dish, azimuth, reference photo[, sun (azimuth, elevation) deg])
# World: metres, +Z up, tower base centre at the origin; at azimuth 0 the dish tips toward -Y.
# The balcony door of the (static) tower faces +Y, so 'azimuth' is what turns the dish relative to the door.
VIEWS = {
    'back':   ((9, 37, 1.7),  (-6, 0, 28),   19, 55, -48,  'Parkes_Radio_Telescope_09.jpg', (125, 45)),
    'hub':    ((3, 33, 2),  (0, 0, 19),   26, 0, 0,  'c6.jpg', (125, 30)),
    'back2':  ((8, 62, 1.7),  (-5, 0, 27),   36, 55, -42,  '../work/s_CSIRO_SI_11094.jpg', (125, 45)),
    'liftfoot': ((0, -45, 2),  (0, -20, 13),   40, 60, 0,  'c5.jpg', (-150, 35)),
    'rim':    ((20, -45, 2),  (24, -25, 36),   60, 0, 0,  'c3.jpg', (-120, 50)),
    'drone':  ((17, 98, 56),     (-9, 0, 30),  40, 50, -68, 'Screenshot_2026-12-11_203906.jpg', (60, 60)),
    'front': ((-12, -110, 2.0),    (0, 0, 30),   45, 33, 8,   '../work/s_2020-10-09_Parkes_Radio_Telescope_2.jpg', (-120, 50)),
    'side': ((-50, 45, 1.7),    (3, 0, 27),  30, 58, 20,   '../work/s_CSIRO_SI_7252.jpg', (-140, 30)),
    'dishface': ((70, -62, 2), (0, -6, 30),  30, 55, 0,   'Parkescomponents.jpg', (-60, 45)),
    'cabin': ((-18, -62, 1.7),   (0, -23, 39), 50, 50, 0, 'Parkes_Radio_Telescope_focus_cabin_August_2020.jpg', (-120, 50)),
    'turret': ((7.3, 41.4, 5),    (-1.0, 0, 15.5),   62, 55, -45,   'c1.jpg', (125, 40)),
    'turret2': ((6, 58, 40),    (0, 0, 14),   75, 55, -90,   'c2.jpg', (60, 55)),
    'turret3': ((75, 0, 3),    (0, 0, 13.5),   85, 30, 100,   '../work/t_2020.jpg', (-35, 40)),
    'tower':  ((14, -34, 7),     (0, 0, 7),    45, 33, 0,   'c4.jpg'),
    'zenith': ((95, -40, 25),    (0, 0, 32),   40, 0,  0,   None),
    'top':    ((0, -0.01, 150),  (0, 0, 30),   50, 0,  0,   None),
    'under':  ((0.5, 30, 1.0),   (0, 0, 30),   16, 0,  0,   None),
}


def args():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    p = argparse.ArgumentParser()
    p.add_argument('views', nargs='?', default=','.join(VIEWS))
    p.add_argument('--res', type=int, default=1200)
    p.add_argument('--samples', type=int, default=32)
    p.add_argument('--zenith', type=float)
    p.add_argument('--azimuth', type=float)
    p.add_argument('--refs', type=Path)
    p.add_argument('--out', type=Path, default=HERE / 'out' / 'previews')
    return p.parse_args(argv)


def stage(samples):
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE'
    scene.eevee.taa_render_samples = samples
    scene.eevee.use_shadows = True
    try:
        scene.eevee.use_raytracing = True
        scene.eevee.ray_tracing_method = 'SCREEN'
        scene.eevee.fast_gi_method = 'AMBIENT_OCCLUSION_ONLY'
        scene.eevee.fast_gi_distance = 3.0
    except Exception as e:
        print('no AO:', e)
    scene.view_settings.view_transform = 'Standard'
    scene.view_settings.exposure = -0.1
    scene.render.film_transparent = False
    world = bpy.data.worlds.new('PreviewSky')
    world.use_nodes = True
    nt = world.node_tree
    bg = nt.nodes['Background']
    bg.inputs['Color'].default_value = (.50, .62, .85, 1)       # what lights the model
    bg.inputs['Strength'].default_value = .7
    sky = nt.nodes.new('ShaderNodeBackground')
    sky.inputs['Color'].default_value = (.16, .33, .70, 1)      # what the camera sees
    sky.inputs['Strength'].default_value = 1.0
    lp = nt.nodes.new('ShaderNodeLightPath')
    mix = nt.nodes.new('ShaderNodeMixShader')
    nt.links.new(lp.outputs['Is Camera Ray'], mix.inputs[0])
    nt.links.new(bg.outputs[0], mix.inputs[1])
    nt.links.new(sky.outputs[0], mix.inputs[2])
    nt.links.new(mix.outputs[0], nt.nodes['World Output'].inputs['Surface'])
    scene.world = world
    sun = bpy.data.objects.new('PreviewSun', bpy.data.lights.new('PreviewSun', 'SUN'))
    sun.data.energy = 5.0
    sun.data.angle = math.radians(.8)
    scene.collection.objects.link(sun)
    bpy.ops.mesh.primitive_plane_add(size=900, location=(0, 0, -.02))
    ground = bpy.context.object
    mat = bpy.data.materials.new('PreviewGround')
    mat.use_nodes = True
    mat.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (.20, .22, .09, 1)
    mat.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 1
    ground.data.materials.append(mat)
    for m in bpy.data.materials:
        m.use_backface_culling = m.name != 'PreviewGround'      # the game culls back faces: show holes honestly
    cam = bpy.data.objects.new('PreviewCam', bpy.data.cameras.new('PreviewCam'))
    cam.data.clip_start = 0.2
    cam.data.clip_end = 2000
    scene.collection.objects.link(cam)
    scene.camera = cam
    return scene, cam, sun


def aim_sun(sun, azimuth, elevation):
    a, e = math.radians(azimuth), math.radians(elevation)
    to_sun = Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
    sun.rotation_euler = (-to_sun).to_track_quat('-Z', 'Y').to_euler()


def pose(zenith, azimuth):
    """The model is authored at zenith 0; TheDish_AzimuthAxis / TheDish_ElevationAxis empties carry the movement."""
    az, el = bpy.data.objects.get('TheDish_AzimuthAxis'), bpy.data.objects.get('TheDish_ElevationAxis')
    if az:
        az.rotation_euler = (0, 0, math.radians(azimuth))
    if el:
        el.rotation_euler = (math.radians(zenith), 0, 0)


def main():
    a = args()
    a.out.mkdir(parents=True, exist_ok=True)
    scene, cam, sun = stage(a.samples)
    for name in a.views.split(','):
        pos, look, lens, zenith, azimuth, ref, *rest = VIEWS[name]
        if rest:
            aim_sun(sun, *rest[0])
        else:
            c = Vector(pos)
            aim_sun(sun, math.degrees(math.atan2(c.y, c.x)) + 55, 48)
        pose(a.zenith if a.zenith is not None else zenith, a.azimuth if a.azimuth is not None else azimuth)
        cam.location = pos
        cam.rotation_euler = (Vector(look) - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()
        cam.data.lens = lens
        scene.render.resolution_x, scene.render.resolution_y = a.res, a.res
        out = a.out / f'{name}.png'
        scene.render.filepath = str(out)
        t = time.time()
        bpy.ops.render.render(write_still=True)
        print(f'VIEW {name} {time.time() - t:.1f}s -> {out}')
        if a.refs and ref and (a.refs / ref).exists():
            sheet = a.out / f'{name}-vs-ref.png'
            subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', str(a.refs / ref), '-i', str(out), '-filter_complex',
                            f'[0]scale=-2:{a.res}[r];[1]scale=-2:{a.res}[m];[r][m]hstack', str(sheet)], check=True)


main()
