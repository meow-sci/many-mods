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
        # KSA skips joint zero. Preserve its keys, but suppress the extra
        # turn in the legacy runs and the MMU clip's root correction.
        if action.name in ('KSA_Cat.Anim.Run', 'KSA_Cat.Anim.Run.1', 'ANI_VEH_KSA_MMU_ArmRetract'):
            root = 'MMU_Root' if key == 'KittenMMUGlb' else 'root'
            for bag in action.layers[0].strips[0].channelbags:
                for curve in bag.fcurves:
                    if curve.data_path.startswith(f'pose.bones["{root}"].'):
                        curve.mute = True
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
    # KSA evaluates the first MMU joint as identity. Cancel its bind rotation
    # at the socket, leaving the original armature and retract Action editable.
    mmu = next((o for o in objects if o.type == 'ARMATURE' and 'MMU_Root' in o.data.bones), None)
    if mmu:
        mmu.name = 'MMU'
        # The embedded dance leaves the pack off. Keep its rig available and
        # group all pack geometry, including the label meshes, for one-click preview.
        pack = bpy.data.collections.new('MMU geometry')
        bpy.context.scene.collection.children.link(pack)
        for obj in objects:
            if obj.type == 'MESH':
                for collection in list(obj.users_collection):
                    collection.objects.unlink(obj)
                pack.objects.link(obj)
        bpy.context.view_layer.layer_collection.children[pack.name].exclude = True
        # Park at the end of the retract clip, as when RCS is off in KSA.
        retract = bpy.data.actions.get('ANI_VEH_KSA_MMU_ArmRetract')
        if retract:
            mmu.animation_data.action = retract
            bpy.context.scene.frame_set(round(retract.frame_range[1]))
            parked = {b.name: b.matrix_basis.copy() for b in mmu.pose.bones}
            mmu.animation_data.action = None
            for name, basis in parked.items():
                mmu.pose.bones[name].matrix_basis = basis
        offset = offset @ mmu.data.bones['MMU_Root'].matrix_local.inverted()
    else:
        offset = offset @ Matrix.Rotation(-pi/2, 4, 'X')
    # Bone parenting uses the tail, but KSA sockets use the joint origin.
    offset.translation.y -= body.data.bones[joint].length
    for obj in objects:
        if obj.parent is None:
            obj.parent = body
            obj.parent_type = 'BONE'
            obj.parent_bone = joint
            obj.matrix_parent_inverse = offset


def helmet_mask(body):
    # KSA overlays this pose on just the ears whenever the helmet is on.
    mask = bpy.data.actions.get('KSA_Cat.Anim.MaskHelmet')
    if mask is None:
        return
    body.animation_data.action = mask
    bpy.context.scene.frame_set(0)
    ears = {b.name: b.matrix_basis.copy() for b in body.pose.bones if b.name.startswith('ear')}
    body.animation_data.action = None
    for name, basis in ears.items():
        target = bpy.data.objects.new('Helmet • ' + name, None)
        bpy.context.scene.collection.objects.link(target)
        target.matrix_basis = basis
        target.hide_set(True)
        constraint = body.pose.bones[name].constraints.new('COPY_TRANSFORMS')
        constraint.name = 'EVA helmet preview'
        constraint.target = target
        constraint.owner_space = 'LOCAL'
        constraint.target_space = 'LOCAL'


def glass(obj, strength):
    # Workbench has no transparent shaders. Keep the actual glass for Cycles.
    obj.hide_set(True)
    obj.visible_shadow = False
    mat = obj.active_material
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    bsdf = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs['Roughness'].default_value = .16
    bsdf.inputs['Metallic'].default_value = .15
    for link in list(bsdf.inputs['Alpha'].links):
        links.remove(link)
    bsdf.inputs['Alpha'].default_value = 1
    if mat.name == 'Sclera':
        bsdf.inputs['Base Color'].default_value = (.008, .014, .022, 1)
        bsdf.inputs['Roughness'].default_value = .07
        bsdf.inputs['IOR'].default_value = 2.2
    out = next(n for n in nodes if n.type == 'OUTPUT_MATERIAL')
    transparent = nodes.new('ShaderNodeBsdfTransparent')
    transparent.location = (bsdf.location.x, bsdf.location.y + 180)
    mix = nodes.new('ShaderNodeMixShader')
    mix.location = (bsdf.location.x + 360, bsdf.location.y)
    out.location = (bsdf.location.x + 600, bsdf.location.y)
    mix.inputs[0].default_value = strength
    links.new(transparent.outputs[0], mix.inputs[1])
    links.new(bsdf.outputs[0], mix.inputs[2])
    links.new(mix.outputs[0], out.inputs['Surface'])


def preview(scene):
    studio = bpy.data.collections.new('Studio • camera, lights and floor')
    scene.collection.children.link(studio)

    def place(name, data, location):
        obj = bpy.data.objects.new(name, data)
        studio.objects.link(obj)
        obj.location = location
        obj.rotation_euler = (Vector((0, 0, .575)) - obj.location).to_track_quat('-Z', 'Y').to_euler()
        return obj

    scene.world = bpy.data.worlds.new('Soft blue')
    scene.world.color = (.28, .37, .53)
    scene.camera = place('Portrait', bpy.data.cameras.new('Portrait'), (.58, -4.6, 1.14))
    scene.camera.data.lens = 118
    for name, pos, rgb, energy, size in [
            ('Key', (-1.65, -2.4, 2.6), (1, .85, .68), 135, 1.7),
            ('Fill', (1.8, -1.8, 1.3), (.55, .78, 1), 85, 1.45),
            ('Edge', (-.95, .85, 1.75), (.26, .69, 1), 150, 1.2),
            ('Rim', (1.45, .8, 1.8), (1, .66, .29), 100, 1),
            ('Eye glint', (-.3, -1, 1.1), (1, .95, .9), 4, .16)]:
        lamp = bpy.data.lights.new(name, 'AREA')
        lamp.color, lamp.energy, lamp.size, lamp.shape = rgb, energy, size, 'DISK'
        place(name, lamp, pos)

    def surface(name, color, emission=0):
        mat = bpy.data.materials.new(name)
        shader = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        shader.inputs['Base Color'].default_value = (*color, 1)
        shader.inputs['Roughness'].default_value = .55
        if emission:
            shader.inputs['Emission Color'].default_value = (*color, 1)
            shader.inputs['Emission Strength'].default_value = emission
        return mat

    floor = surface('Midnight', (.011, .027, .062))
    deck = surface('Slate', (.051, .102, .16))
    ring = surface('Runway lights', (.14, .74, 1), 2)
    def move_to_studio(mat):
        obj = bpy.context.object
        for collection in list(obj.users_collection):
            collection.objects.unlink(obj)
        studio.objects.link(obj)
        obj.data.materials.append(mat)

    bpy.ops.mesh.primitive_plane_add(size=100, location=(0,0,-.055))
    move_to_studio(floor)
    bpy.ops.mesh.primitive_plane_add(size=30, location=(0,2,0), rotation=(pi/2,0,0))
    move_to_studio(floor)
    bpy.ops.mesh.primitive_cylinder_add(vertices=192, radius=.67, depth=.05, location=(0,0,-.026))
    bevel = bpy.context.object.modifiers.new('Rounded edge', 'BEVEL')
    bevel.width, bevel.segments = .01, 4
    move_to_studio(deck)
    for radius, z in ((.609,-.001), (.67,-.027)):
        bpy.ops.mesh.primitive_torus_add(major_radius=radius, minor_radius=.003,
                                        major_segments=192, location=(0,0,z))
        move_to_studio(ring)
    for obj in studio.objects:
        obj.hide_set(True)
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x = scene.render.resolution_y = 960
    scene.render.resolution_percentage = 100
    scene.render.filepath = '//frames/'
    scene.render.use_persistent_data = True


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
    if 'KittyHelmet_Combined' in bpy.data.objects:
        helmet_mask(body)
        glass(bpy.data.objects['KittyHelmet_Glass'], .095)
        glass(bpy.data.objects['model:Sklera_L'], .36)
        bpy.data.objects['model:Sklera_R'].hide_set(True)
        bpy.data.objects['model:Sklera_R'].visible_shadow = False
        preview(scene)
    dance(body)
    bpy.ops.object.select_all(action='DESELECT')
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    for area in bpy.context.screen.areas:
        if area.type == 'VIEW_3D':
            view = area.spaces.active
            view.region_3d.view_location = (0, 0, .58)
            view.region_3d.view_distance = 2.15
            view.region_3d.view_rotation = Euler((1.47, 0, .22)).to_quaternion()
            view.shading.color_type = 'TEXTURE'
            view.overlay.show_overlays = False
    bpy.ops.wm.save_as_mainfile(filepath=str(output.resolve()))


if __name__ == '__main__':
    studio(*(Path(p).resolve() for p in sys.argv[sys.argv.index('--') + 1:]))
