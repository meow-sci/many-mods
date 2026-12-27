"""Open a prepared character pack as one editable, packed Blender project."""
import json
from math import pi
from pathlib import Path
import sys
from xml.etree import ElementTree as ET

import bpy
from mathutils import Matrix, Euler, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from motion import dance


def load(folder, key):
    path = folder / (key + '.gltf')
    source = json.loads(path.read_text(encoding='utf-8'))
    before = set(bpy.data.objects)
    actions = set(bpy.data.actions)
    bpy.ops.import_scene.gltf(filepath=str(path), bone_heuristic='BLENDER',
                              disable_bone_shape=True, guess_original_bind_pose=False,
                              import_pack_images=True)
    added = set(bpy.data.objects) - before
    clips = set(bpy.data.actions) - actions
    for action in clips:
        action.use_fake_user = True
    for anim in source.get('animations', []):
        if not any(a.name == anim['name'] for a in clips):
            raise ValueError(f"Missing Action: {anim['name']}")
    for obj in added:
        if obj.type != 'ARMATURE':
            continue
        names = [source['nodes'][i]['name'] for i in source['skins'][0]['joints']]
        if set(names) - set(obj.data.bones.keys()):
            raise ValueError(f"Missing joints in {key}")
        obj['eva_joints'] = names
        obj.data.display_type = 'STICK'
        if obj.animation_data:
            obj.animation_data.action = None
            obj.animation_data.use_nla = False
        for b in obj.pose.bones:
            b.matrix_basis.identity()
    print(f"{key}: {len(added)} objects, {len(clips)} Actions")
    return added


def attach(body, objects, entry):
    # KSA uses row vectors. Convert the socket correction to Blender column order.
    joint = entry.find('Socket').get('Name')
    offset = Matrix.Rotation(-pi/2, 4, 'X') @ Matrix.Rotation(-pi/2, 4, 'Z')
    transform = entry.find('Transform')
    if transform is not None:
        def xyz(tag):
            return Vector(float(transform.find(tag).get(axis)) for axis in 'XYZ')
        offset = offset @ Matrix.Translation(xyz('Position')) @ Euler(xyz('Rotation')).to_matrix().to_4x4()
    offset = offset @ Matrix.Rotation(-pi/2, 4, 'X')
    # Bone parenting uses the tail, but KSA sockets use the joint origin.
    offset.translation.y -= body.data.bones[joint].length
    for obj in objects:
        if obj.parent is None:
            obj.parent = body
            obj.parent_type = 'BONE'
            obj.parent_bone = joint
            obj.matrix_parent_inverse = offset


def studio(folder, output):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = 30
    body = next(o for o in load(folder, 'KittenGlb') if o.type == 'ARMATURE')
    body.name = 'EVA'
    for entry in ET.parse(folder / 'CharacterAssets.xml').findall('CharacterAttachment'):
        key = entry.find('Source').get('Ref')
        objects = load(folder, key)
        attach(body, objects, entry)
    for path in folder.glob('*.png'):
        image = bpy.data.images.load(str(path), check_existing=True)
        image.use_fake_user = True
        if not image.packed_file:
            image.pack()
    bpy.context.view_layer.update()
    dance(body)
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    for area in bpy.context.screen.areas:
        if area.type == 'VIEW_3D':
            view = area.spaces.active
            view.region_3d.view_location = (0, 0, .4)
            view.region_3d.view_distance = 1.55
            view.region_3d.view_rotation = Euler((1.47, 0, .22)).to_quaternion()
            view.shading.color_type = 'TEXTURE'
            view.overlay.show_overlays = False
    bpy.ops.wm.save_as_mainfile(filepath=str(output.resolve()))


if __name__ == '__main__':
    studio(*(Path(p).resolve() for p in sys.argv[sys.argv.index('--') + 1:]))
