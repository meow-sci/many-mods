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
    # Compare the posed segments against the supplied skeleton. Checking only
    # for a constant length would miss an arm stretched on every frame.
    segments = {}
    for side in ('_L', '_R'):
        for start, end in (('Shoulder', 'Elbow'), ('Elbow', 'Wrist')):
            a, b = start + side, end + side
            segments[a, b] = (rig.data.bones[b].head_local - rig.data.bones[a].head_local).length
    for frame in range(1, 152):
        bpy.context.scene.frame_set(frame)
        pose = rig.evaluated_get(bpy.context.evaluated_depsgraph_get()).pose.bones
        for (a, b), length in segments.items():
            assert abs((pose[b].head - pose[a].head).length - length) < length * 1e-4, (a, b, frame)

    # The fixed feet face -Y. Measure each wrist relative to the moving hips.
    def sample(frame, sign):
        bpy.context.scene.frame_set(frame)
        pose = rig.evaluated_get(bpy.context.evaluated_depsgraph_get()).pose.bones
        hips = rig.matrix_world @ pose['Root_M'].head
        sides = 'LR' if sign == 1 else 'RL'
        lead, other = (rig.matrix_world @ pose['Wrist_' + side].head - hips for side in sides)
        return hips.x * sign, lead, other

    for half in range(4):
        start = 1 + half * 37.5
        sign = -1 if half % 2 == 0 else 1
        # A complete low-side-high-side-low circle, reversing each time.
        for frame in (round(start), round(start + 17)):
            _, lead, other = sample(frame, sign)
            assert max(lead.z, other.z) < .09 and max(lead.y, other.y) < -.18, ('low', frame)
        for offset, direction in ((4.25, sign), (12.75, -sign)):
            frame = round(start + offset)
            _, lead, other = sample(frame, sign)
            assert min(direction * lead.x, direction * other.x) > .06, ('sweep', frame)
        frame = round(start + 8.5)
        _, lead, other = sample(frame, sign)
        assert min(lead.z, other.z) > .24 and max(lead.y, other.y) < -.19, ('crest', frame)
        for frame in (round(start + 20.5), round(start + 34)):
            hip, lead, other = sample(frame, sign)
            assert hip < -.035 and min(sign * lead.x, sign * other.x) > .02, ('out', frame)
            assert lead.z < .09 and other.z < .13, ('elbows down', frame)
        center = round(start + 27.25)
        for frame in range(center - 1, center + 2):
            hip, lead, other = sample(frame, sign)
            assert hip > .035 and lead.y > .16 and other.y < -.15, ('thread', frame)
            assert sign * lead.x < -.04 and sign * other.x < -.15, ('pull across', frame)
    assert bpy.context.view_layer.layer_collection.children["MMU geometry"].exclude
    print('PASS: original arm lengths, four alternating circles, cross-back pulls and returns')


folder = Path(sys.argv[sys.argv.index('--') + 1])
check_dance()
check_skin(folder, 'KittenGlb', 'EVA')
check_skin(folder, 'KittenMMUGlb', 'MMU')
for image in folder.glob('*.png'):
    assert bpy.data.images[image.name].packed_file, image
print('PASS: skins, Actions, per-channel key counts and packed textures')
