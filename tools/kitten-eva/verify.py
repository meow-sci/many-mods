"""Check a saved character project against the prepared skins and channel data."""
import json
from pathlib import Path
import sys

import bpy


def check_skin(folder, key, rig_name):
    scene = bpy.context.scene
    rig = bpy.data.objects[rig_name]
    source = json.loads((folder / (key + '.gltf')).read_text(encoding='utf-8'))
    nodes = source['nodes']
    joints = source['skins'][0]['joints']
    bones = rig.data.bones
    assert {nodes[i]['name'] for i in joints} == set(bones.keys())
    for i in joints:
        for child in nodes[i].get('children', []):
            assert bones[nodes[child]['name']].parent == bones[nodes[i]['name']]
    for node in nodes:
        if 'skin' in node:
            obj = bpy.data.objects[node['name']]
            assert obj.find_armature() == rig and all(v.groups for v in obj.data.vertices), obj.name

    paths = {'translation': ('location', 3), 'scale': ('scale', 3), 'rotation': ('rotation_quaternion', 4)}
    count = 0
    for anim in source['animations']:
        action = bpy.data.actions[anim['name']]
        assert action.use_fake_user
        rig.animation_data.action = action
        assert rig.animation_data.action_slot is not None
        bag = action.layers[0].strips[0].channelbags[0]
        curves = {(c.data_path, c.array_index): c for c in bag.fcurves}
        for channel in anim['channels']:
            target = channel['target']
            name = nodes[target['node']]['name']
            attr, components = paths[target['path']]
            path = f'pose.bones["{name}"].{attr}' if name in bones else attr
            sampler = anim['samplers'][channel['sampler']]
            keys = source['accessors'][sampler['input']]['count']
            for axis in range(components):
                curve = curves[path, axis]
                assert len(curve.keyframe_points) == keys, (action.name, path, keys)
            count += 1
        scene.frame_set(int(action.frame_range[1] / 2))
        assert all(.0 < (rig.matrix_world @ b.head).length < 2 for b in rig.pose.bones
                   if b.name in {'Head_M', 'Root_M', 'Ankle_L', 'Ankle_R'}), action.name
    print(f'{rig_name}: {len(bones)} joints, {len(source["animations"])} Actions, {count} channels')


def check_dance():
    rig = bpy.data.objects['EVA']
    action = bpy.data.actions['Windmill Floss']
    assert action.frame_range[:] == (1, 151)
    rig.animation_data.action = action
    # The feet stay planted facing -Y. Measure the wrists from the moving hips
    # in that frame, independent of the twist of the chest or the camera.
    for i, frame in enumerate((10, 29, 45, 57, 70, 82, 95, 107, 123, 142)):
        bpy.context.scene.frame_set(frame)
        pose = rig.evaluated_get(bpy.context.evaluated_depsgraph_get()).pose.bones
        hips = rig.matrix_world @ pose['Root_M'].head
        left, right = (rig.matrix_world @ pose['Wrist_' + side].head - hips for side in 'LR')
        front, back = (left, right) if i % 2 == 0 else (right, left)
        assert front.y < -.15 and back.y > .12, (frame, front, back)
        if 42 <= frame <= 110:
            assert front.x * back.x > 0, f'Front wrist missed the midline at {frame}'
    print('PASS: alternating front/back wrists and six cross-body floss accents')


folder = Path(sys.argv[sys.argv.index('--') + 1])
check_dance()
check_skin(folder, 'KittenGlb', 'EVA')
check_skin(folder, 'KittenMMUGlb', 'MMU')
for image in folder.glob('*.png'):
    assert bpy.data.images[image.name].packed_file, image
print('PASS: skins, Actions, per-channel key counts and packed textures')
