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


folder = Path(sys.argv[sys.argv.index('--') + 1])
check_skin(folder, 'KittenGlb', 'EVA')
check_skin(folder, 'KittenMMUGlb', 'MMU')
assert bpy.data.actions['Windmill Floss'].frame_range[:] == (1, 151)
for image in folder.glob('*.png'):
    assert bpy.data.images[image.name].packed_file, image
print('PASS: skins, Actions, per-channel key counts and packed textures')
