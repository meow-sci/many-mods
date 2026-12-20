"""Render three studio views from the saved light models. lights_review.ps1 runs this and assembles proof sheets."""
import math
import os
import sys
from pathlib import Path

import bpy
from mathutils import Vector

ART = Path(__file__).resolve().parent
os.environ['KSA_ROVER_ART_ROOT'] = str(ART)
sys.path[:0] = [str(ART), str(ART.parents[1] / 'ooo-rovers' / 'art')]
import bake
import geo
import spec

OUT = spec.OUT / 'review'
PARTS = (
    'LightAmber', 'LightRed', 'LightFlood', 'LightTwin', 'LightPod',
    'LightStripS', 'LightStripL', 'LightButtonAmber', 'LightButtonRed', 'LightFloodS',
)


def principled(obj):
    return next(node for node in obj.active_material.node_tree.nodes if node.type == 'BSDF_PRINCIPLED')


def aim(obj, target, position):
    obj.location = position
    obj.rotation_euler = (target - position).to_track_quat('-Z', 'Y').to_euler()


def load_parts():
    groups = {}
    for key in PARTS:
        with bpy.data.libraries.load(str(spec.ART / f'{key}.blend'), link=False) as (_, into):
            into.collections = [key]
        assembly = into.collections[0]
        objects = []
        materials = {}
        for instance in assembly.objects:
            if instance.instance_type != 'COLLECTION':
                continue
            prototype = instance.instance_collection
            # The guard is a physical-only prototype. Preview variants can override
            # the render object's material, while sharing the original mesh data.
            sources = [obj for obj in prototype.objects if obj.type == 'MESH' and not obj.hide_render]
            if not sources:
                continue
            source, = sources
            mesh = source.data.copy()
            material = source.active_material
            if material not in materials:
                materials[material] = material.copy()
            mesh.materials.clear()
            mesh.materials.append(materials[material])
            obj = bpy.data.objects.new(f"{key}_{instance['ksa_key']}", mesh)
            bpy.context.scene.collection.objects.link(obj)
            transform = instance.matrix_basis
            if instance.parent:
                transform = instance.parent.matrix_basis @ transform
            obj.matrix_world = transform
            objects.append(obj)
        groups[key] = objects
    for key, axis, offset in [('LightRed', 2, -.08), ('LightButtonRed', 0, -.065),
                               ('LightButtonAmber', 0, .065)]:
        for obj in groups[key]:
            obj.location[axis] += offset
    groups['LightAmber'].extend(groups.pop('LightRed'))
    groups['LightButtonAmber'].extend(groups.pop('LightButtonRed'))
    return groups


def frame(scene, cam, objects, direction):
    """Fit the perspective camera to projected vertices. Leave air around the outline even on the long bars."""
    points = [obj.matrix_world @ Vector(corner) for obj in objects for corner in obj.bound_box]
    centre = Vector([(min(axis) + max(axis)) * .5 for axis in zip(*points)])
    direction.normalize()
    aim(cam, centre, centre + direction)
    to_camera = cam.rotation_euler.to_matrix().transposed()
    points = (to_camera @ ((o.matrix_world @ v.co) - centre) for o in objects for v in o.data.vertices)
    aspect = scene.render.resolution_x / scene.render.resolution_y
    dist = max(p.z + max(abs(p.x), aspect * abs(p.y)) * cam.data.lens / 18 for p in points)
    aim(cam, centre, centre + direction * dist * 1.17)
    return centre


def studio(scene):
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Medium High Contrast'
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 3
    scene.render.use_persistent_data = True
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.resolution_x, scene.render.resolution_y = 1500, 672
    cam = bpy.data.objects.new('Camera', bpy.data.cameras.new('Camera'))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.lens, cam.data.clip_start = 95, .005
    scene.world = bpy.data.worlds.new('Studio')
    scene.world.use_nodes = True
    bg = next(node for node in scene.world.node_tree.nodes if node.type == 'BACKGROUND')
    bg.inputs[0].default_value = (.72, .83, 1, 1)
    sources = []
    for pos, w, h, power, colour in [
        ((.6, .45, .7), .6, .42, 18, (1, .88, .74)),
        ((-.7, .4, .42), .28, .75, 11, (.75, .9, 1)),
        ((-.2, -.5, .4), 1, .12, 14, (.87, .93, 1)),
        ((.25, 1, -.04), .6, .075, 1.5, (1, .9, .74)),
    ]:
        light = bpy.data.lights.new('Source', 'AREA')
        light.shape, light.size, light.size_y, light.color = 'RECTANGLE', w, h, colour
        obj = bpy.data.objects.new('Softbox', light)
        scene.collection.objects.link(obj)
        sources.append((obj, pos, power))
    bpy.ops.mesh.primitive_plane_add(size=30, location=(0, -.0002, -.00017))
    plane = bpy.context.object
    plane.data.materials.append(geo.material('Shelf', rough=.8))
    return cam, bg, sources, plane


def comparison(scene, cam, bg, sources, plane, groups):
    """An orthographic front elevation. Horizontal scale is exactly 2.2 px/mm on all six parts."""
    parts = {'LightFlood': .190, 'LightFloodS': -.245, 'LightStripL': .190,
             'LightStripS': -.145, 'LightButtonAmber': -.284, 'LightButtonRed': -.402}
    for group in groups.values():
        for obj in group:
            key = obj.name.rsplit('_', 1)[0]
            obj.hide_render = key not in parts
            if obj.hide_render:
                continue
            fixed = key.startswith(('LightButton', 'LightStrip'))
            if fixed:
                obj.location.x = parts[key]
                obj.location.y, obj.location.z = -.0439, .239
            else:
                obj.location.x += parts[key]
                if '_Head' in obj.name:
                    obj.rotation_euler[0] = math.radians(6)
            principled(obj).inputs['Emission Strength'].default_value = 3 if fixed else 6
    scene.render.resolution_x, scene.render.resolution_y = 2048, 840
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = scene.render.resolution_x / 2200
    centre = Vector((0, 0, .1375))
    aim(cam, centre, centre + Vector((0, 1.8, .32)))
    plane.location = (0, 0, -.00017)
    plane.rotation_euler[0] = 0
    # Set the fixed lights on a wall just behind the heads. The two movable assemblies rest on the bench.
    wall = plane.copy()
    scene.collection.objects.link(wall)
    wall.rotation_euler[0] = -math.pi/2
    wall.location = (0, -.044, 0)
    principled(plane).inputs['Base Color'].default_value = (.03, .044, .062, 1)
    bg.inputs[1].default_value = .10
    for obj, pos, power in sources:
        aim(obj, centre, centre + Vector(pos))
        obj.data.energy = power * .35
    scene.render.filepath = str(OUT / 'comparison.png')
    bpy.ops.render.render(write_still=True)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    OUT.mkdir(exist_ok=True, parents=True)
    scene = bake.cycles(48)
    devices = bpy.context.preferences.addons['cycles'].preferences.devices
    if any(d.type == 'OPTIX' for d in devices):
        for d in devices:
            d.use = d.type == 'OPTIX'
    else:
        scene.cycles.device = 'CPU'
    cam, bg, sources, plane = studio(scene)
    groups = load_parts()
    modes = () if '--comparison-only' in sys.argv else ('day', 'rear', 'lit')
    for mode in modes:
        rear, lit = mode == 'rear', mode == 'lit'
        for key, objects in groups.items():
            marker = key in ('LightAmber', 'LightButtonAmber')
            strip = key.startswith('LightStrip')
            fixed = marker or strip
            side = -1 if rear and not fixed else 1
            for group in groups.values():
                for obj in group:
                    obj.hide_render = obj not in objects
                    if '_Head' in obj.name:
                        obj.rotation_euler[0] = math.radians(24 if rear else (6 if lit else 0))
                    bsdf = principled(obj)
                    bsdf.inputs['Emission Strength'].default_value = (3 if fixed else 6) if lit else 0.
            bpy.context.view_layer.update()
            direction = (-.7 if key == 'LightPod' else -.58, side, .58 if rear else .32)
            if lit:
                direction = (.23, 1, .22)
            if marker:
                direction = (-1, .5, .35) if rear else (.38, 1, .23)
            if key == 'LightButtonAmber':
                direction = (-.75, .65, .32) if rear else (.32, 1, .24)
            if strip:
                direction = (-1.8, .6, .32) if rear else (.72, 1, .42)
                if key == 'LightStripL':
                    direction = (-1.5, .7, .26) if rear else (.91, 1, .36)
            centre = frame(scene, cam, objects, Vector(direction))
            plane.rotation_euler[0] = -math.pi/2 if fixed else 0.
            for obj, pos, power in sources:
                aim(obj, centre, centre + Vector((pos[0], pos[1] * side, pos[2])))
                obj.data.energy = power * (.28 if lit else 1.)
            shelf = principled(plane)
            shelf.inputs['Base Color'].default_value = (.03, .044, .062, 1) if lit else (.36, .39, .41, 1)
            bg.inputs[1].default_value = .10 if lit else .28
            scene.render.filepath = str(OUT / f'{key}-{mode}.png')
            bpy.ops.render.render(write_still=True)
    comparison(scene, cam, bg, sources, plane, groups)


if __name__ == '__main__':
    main()
