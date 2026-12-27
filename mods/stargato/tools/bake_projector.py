"""Blender 5.3 authoring step. Bake the approved source without saving over it."""
import hashlib
import math
from pathlib import Path
import sys

import bpy

MOD = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(MOD.parents[1] / "tools/modeling"))
from part_format import Glb


def prepare():
    bpy.ops.wm.open_mainfile(filepath=str(MOD / "art/Stargato-02.blend"), load_ui=False, use_scripts=False)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 4
    scene.cycles.use_denoising = False
    bpy.ops.object.select_all(action='DESELECT')
    parts = sorted((o for o in scene.objects if o.type == 'MESH'), key=lambda o: o.name)
    for part in parts:
        part.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.convert(target='MESH')
    bpy.ops.object.join()
    body = bpy.context.active_object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    # The rolled saddle creates coincident bevel corners at the millimetre scale.
    bpy.ops.mesh.dissolve_degenerate(threshold=1e-7)
    bpy.ops.uv.smart_project(angle_limit=1.14, island_margin=.0035, margin_method='FRACTION')
    bpy.ops.mesh.quads_convert_to_tris(quad_method='FIXED', ngon_method='BEAUTY')
    bpy.ops.object.mode_set(mode='OBJECT')
    return body.data


def connect(tree, target, source):
    if source.is_linked:
        tree.links.new(source.links[0].from_socket, target)
    else:
        target.default_value = source.default_value


def bake(mesh, channel):
    # Share the weathered metal, enamel and rubber across all eight charge states.
    normal = channel == "Normal"
    image = bpy.data.images.new(channel, width=512, height=512, alpha=False,
                                is_data=channel != "Diffuse")
    for material in mesh.materials:
        tree = material.node_tree
        shader = next(n for n in tree.nodes if n.type == 'BSDF_PRINCIPLED')
        output = next(n for n in tree.nodes if n.type == 'OUTPUT_MATERIAL')
        if normal:
            tree.links.new(shader.outputs[0], output.inputs['Surface'])
        else:
            emission = tree.nodes.new('ShaderNodeEmission')
            tree.links.new(emission.outputs[0], output.inputs['Surface'])
            if channel == "Diffuse":
                connect(tree, emission.inputs[0], shader.inputs['Base Color'])
            else:
                packed = tree.nodes.new('ShaderNodeCombineXYZ')
                packed.inputs[0].default_value = 1
                connect(tree, packed.inputs[1], shader.inputs['Roughness'])
                connect(tree, packed.inputs[2], shader.inputs['Metallic'])
                tree.links.new(packed.outputs[0], emission.inputs[0])
        target = tree.nodes.new('ShaderNodeTexImage')
        target.image = image
        tree.nodes.active = target
    bpy.ops.object.bake(type='NORMAL' if normal else 'EMIT', margin=3, margin_type='EXTEND')
    image.file_format = 'PNG'
    image.filepath_raw = str(MOD / f"Assets/Projector_{channel}.png")
    image.save()


def axis(v):
    # Avatar space uses +Z down the barrel and +Y up. Keep right-handed winding.
    return -v.x, v.z, v.y


def charge_uv(mesh):
    """Wrap dashes around the emitter collar and along the shaft. Keep the lens lit."""
    uv = mesh.uv_layers.active.data
    for tri in mesh.loop_triangles:
        if not mesh.materials[tri.material_index].name.startswith(("08 ", "09 ")):
            continue
        points = [mesh.vertices[i].co for i in tri.vertices]
        y = [p.y for p in points]
        shaft = -.13 < min(y) and max(y) < -.03 and max(y) - min(y) > .05
        ring = mesh.materials[tri.material_index].name.startswith("09 ") and max(y) - min(y) > .0001
        angles = [math.atan2(p.x, p.z) / math.tau + .5 for p in points]
        if max(angles) - min(angles) > .5:
            angles = [a + 1 if a < .5 else a for a in angles]
        for i, depth, angle in zip(tri.loops, y, angles):
            if shaft:
                uv[i].uv = ((-depth - .036) * 5 + .035, .08 + .74 * angle)
            elif ring:
                uv[i].uv = (.03 + .4 * angle, .12 if depth == min(y) else .88)
            else:
                uv[i].uv.x = .6 + .3 * uv[i].uv.x


def export(mesh):
    charge_uv(mesh)
    mesh.calc_tangents()
    uv = mesh.uv_layers.active.data
    glb = Glb()
    glb.doc["materials"] = []
    for slot, name in enumerate(("Housing", "Charge")):
        vertices, indices = {}, []
        for tri in mesh.loop_triangles:
            mat = mesh.materials[tri.material_index]
            if mat.name.startswith(("08 ", "09 ")) != bool(slot):
                continue
            for corner in tri.loops:
                loop = mesh.loops[corner]
                pos = mesh.vertices[loop.vertex_index].co
                normal = mesh.corner_normals[corner].vector
                texcoord = uv[corner].uv
                u, v = texcoord.x, 1 - texcoord.y
                tangent = loop.tangent
                if tangent.length < .99:
                    raise ValueError(f"Invalid tangent on triangle {tri.index}")
                sign = -loop.bitangent_sign
                vertex = (*axis(pos), *axis(normal), u, v, *axis(tangent), sign)
                indices.append(vertices.setdefault(vertex, len(vertices)))
        glb.mesh(name, [v[:8] for v in vertices], indices)
        primitive = glb.doc["meshes"][slot]["primitives"][0]
        primitive["attributes"]["TANGENT"] = glb.accessor([v[8:] for v in vertices], 4, target=34962)
        primitive["material"] = slot
        glb.doc["materials"].append({"name": name, "pbrMetallicRoughness": {}})
        print(name, len(indices) // 3, "triangles")
    (MOD / "Assets/Projector.glb").write_bytes(glb.bytes())


if __name__ == "__main__":
    model = prepare()
    for layer in ("Diffuse", "ORM", "Normal"):
        bake(model, layer)
    export(model)

    paths = ["art/Stargato-02.blend", "Assets/Projector.glb",
             "Assets/Projector_Diffuse.png", "Assets/Projector_ORM.png", "Assets/Projector_Normal.png"]
    (MOD / "art/bake.sha256").write_text("".join(
        f"{hashlib.sha256((MOD / path).read_bytes()).hexdigest()}  {path}\n" for path in paths))
