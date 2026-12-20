"""Export native KSA parts from linked Blender collections and a source XML file.

Run with Blender in background mode; arguments after '--' belong to this script.
"""

import argparse
from dataclasses import dataclass
import math
from pathlib import Path
import sys
import tempfile
import xml.etree.ElementTree as ET

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from part_format import (Glb, identifier, mesh_names, placement, relative_path, require,
                         source_assets, validate_ids, validate_output_paths)


# Blender +Z up, +X lateral, +Y forward become KSA +X, +Y, +Z.
TO_KSA = Matrix(((0, 0, 1, 0), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
FROM_KSA = TO_KSA.transposed()


@dataclass
class Model:
    render: str | None
    picking: str | None
    hulls: list[str]


def matrix_close(a, b):
    return all(abs(x - y) <= 1e-6 * max(1, abs(x), abs(y))
               for row_a, row_b in zip(a, b) for x, y in zip(row_a, row_b))


def decompose(matrix, label):
    require(all(math.isfinite(n) for row in matrix for n in row), f"{label}: non-finite transform")
    require(matrix.determinant() > 0, f"{label}: mirrored or singular transform")
    loc, rot, scale = matrix.decompose()
    require(all(s > 0 for s in scale) and matrix_close(matrix, Matrix.LocRotScale(loc, rot, scale)),
            f"{label}: transform contains shear or invalid scale")
    return loc, rot, scale


def ksa_trs(matrix, label):
    return decompose(TO_KSA @ matrix @ FROM_KSA, label)


def xml_trs(matrix, label):
    loc, rot, scale = ksa_trs(matrix, label)
    return loc, rot.to_euler("XYZ"), scale


def open_blend(path):
    require(path.is_file(), f"Missing Blender file {path}")
    bpy.ops.wm.open_mainfile(filepath=str(path))


def enable_mesh_evaluation():
    """Evaluate even the hidden picking/collider meshes in an isolated authoring library."""
    scene = bpy.context.scene
    layer = scene.view_layers.new("KSA temporary export")
    bpy.context.window.view_layer = layer
    for collection in scene.collection.children:
        collection.hide_viewport = False
    for obj in scene.objects:
        obj.hide_viewport = False
        obj.hide_set(False, view_layer=layer)
    layer.update()
    return bpy.context.evaluated_depsgraph_get()


def evaluated_geometry(obj, graph, require_uv):
    """Read triangulated corner attributes, including evaluated custom split normals."""
    require(obj.parent is None, f"{obj.name}: library meshes must be unparented")
    require(all(s > 0 for s in obj.scale), f"{obj.name}: scale must be positive")
    evaluated = obj.evaluated_get(graph)
    transform = TO_KSA @ evaluated.matrix_world
    decompose(transform, obj.name)
    normal_transform = transform.to_3x3().inverted().transposed()
    mesh = evaluated.to_mesh(preserve_all_data_layers=True, depsgraph=graph)
    try:
        mesh.calc_loop_triangles()
        uv = mesh.uv_layers.active
        require(uv is not None or not require_uv, f"{obj.name}: render mesh needs an active UV map")
        vertices = []
        indices = []
        known = {}
        for triangle in mesh.loop_triangles:
            require(triangle.area > 0, f"{obj.name}: degenerate triangle {triangle.index}")
            for vertex_index, loop_index in zip(triangle.vertices, triangle.loops):
                position = transform @ mesh.vertices[vertex_index].co
                normal = (normal_transform @ mesh.corner_normals[loop_index].vector).normalized()
                require(normal.length > 0.9, f"{obj.name}: invalid loop normal {loop_index}")
                texcoord = uv.data[loop_index].uv if uv else (0, 1)
                # glTF texture origin is the opposite of Blender's UV origin.
                vertex = (*position, *normal, texcoord[0], 1 - texcoord[1])
                if vertex not in known:
                    known[vertex] = len(vertices)
                    vertices.append(vertex)
                indices.append(known[vertex])
        require(indices, f"{obj.name}: no triangles")
        return vertices, indices
    finally:
        evaluated.to_mesh_clear()


def validate_hull(name, vertices):
    points = [Vector(v[:3]) for v in vertices]
    origin = points[0]
    displacements = [point - origin for point in points]
    edge = max(displacements, key=lambda v: v.length_squared)
    cross = max((edge.cross(v) for v in displacements), key=lambda v: v.length_squared)
    signed_volume = max(abs(cross.dot(v)) for v in displacements)
    require(edge.length > 0 and signed_volume > edge.length ** 3 * 1e-9,
            f"{name}: collider must have positive volume (noncoplanar points)")


def library_collection(collections, path, name):
    require(name in collections, f"{path.name}: missing root collection {name}")
    collection = collections[name]
    require(collection.library is None and not collection.children and
            collection.instance_offset.length <= 1e-7,
            f"{name}: expected a local flat collection with zero instance offset")
    return collection


def validate_preview(path, collections, models, name, preview):
    model = models[name]
    require(model.render and not model.picking and not model.hulls,
            f"{preview}: alternate Preview requires a render-only Model ({name})")
    collection = library_collection(collections, path, preview)
    obj = collection.objects.get(preview)
    canonical = collections[name].objects[name]
    require(len(collection.objects) == 1 and obj is not None and obj.library is None and obj.type == "MESH",
            f"{preview}: expected one local render mesh named {preview}")
    require(obj.data == canonical.data,
            f"{preview}: render object must share the Model mesh datablock ({name})")
    for item in (obj, canonical):
        require(item.parent is None and not item.constraints and item.animation_data is None and not item.modifiers,
                f"{item.name}: material-only previews require static unparented meshes with applied modifiers")
        require(all(s > 0 for s in item.scale), f"{item.name}: scale must be positive")
    require(matrix_close(obj.matrix_local, canonical.matrix_local),
            f"{preview}: render object transform must match Model ({name})")


def read_library(path, templates):
    open_blend(path)
    graph = enable_mesh_evaluation()
    scene = bpy.context.scene
    collections = {item.name: item for item in scene.collection.children}
    render_atlas = Glb()
    collision_atlas = Glb()
    models = {}
    all_names = set()
    for name in sorted({name for name, _ in templates.values()}):
        collection = library_collection(collections, path, name)
        render = None
        picking = None
        hulls = []
        objects = sorted(collection.objects, key=lambda obj: obj.name)
        for obj in objects:
            mesh_id = identifier(obj.name, "Mesh ID")
            require(mesh_id not in all_names and obj.library is None and obj.type == "MESH",
                    f"{name}/{mesh_id}: expected one unique local mesh object")
            all_names.add(mesh_id)
            if mesh_id == name:
                render = mesh_id
                target = render_atlas
            elif mesh_id == name + "_VM":
                picking = mesh_id
                target = render_atlas
            elif mesh_id == name + "_Collision" or mesh_id.startswith(name + "_Collision_"):
                hulls.append(mesh_id)
                target = collision_atlas
            else:
                raise ValueError(f"{name}: unexpected object {mesh_id}; use {name}, {name}_VM "
                                 f"or {name}_Collision[_suffix]")
            vertices, indices = evaluated_geometry(obj, graph, require_uv=mesh_id == name)
            if target is collision_atlas:
                validate_hull(mesh_id, vertices)
            target.mesh(mesh_id, vertices, indices)
        require(render or (hulls and not picking),
                f"{name}: expected a render mesh or collider hulls without a picking mesh")
        models[name] = Model(render, picking, hulls)
    for name, preview in sorted(set(templates.values())):
        if preview != name:
            validate_preview(path, collections, models, name, preview)
    return models, render_atlas, collision_atlas


def subpart(node, model):
    """Complete one native SubPart wrapper with references to its canonical geometry."""
    asset_id = identifier(node.get("Id"), "SubPart Id")
    components = node.find("Components")
    require(components is not None, f"{asset_id}: missing Components")
    models = components.findall("PartModel")
    require(len(models) == (1 if model.render else 0),
            f"{asset_id}: provide one PartModel only if the model contains a render mesh")
    require(components.find("MeshView") is None, f"{asset_id}: MeshView is generated from the collection")
    if model.render:
        part_model = models[0]
        identifier(part_model.get("Key"), f"{asset_id} PartModel Key")
        material = part_model.findall("Material")
        require(len(material) == 1 and material[0].get("Ref"),
                f"{asset_id}: PartModel requires an explicit Material reference")
        identifier(material[0].get("Ref"), f"{asset_id} Material Ref")
        require(part_model.find("Mesh") is None, f"{asset_id}: Mesh is generated from the collection")
        part_model.insert(0, ET.Element("Mesh", Ref=model.render))
        insert_at = list(components).index(part_model) + 1
        if model.picking:
            picking = ET.Element("MeshView")
            ET.SubElement(picking, "Mesh", Ref=model.picking)
            components.insert(insert_at, picking)
    else:
        require(all(child.tag == "Collider" or not isinstance(child.tag, str) for child in components),
                f"{asset_id}: collider-only model requires only a Collider component")
    colliders = components.findall("Collider")
    require(len(colliders) == (1 if model.hulls else 0),
            f"{asset_id}: provide one Collider component only if the model contains hulls")
    if colliders:
        collider = colliders[0]
        identifier(collider.get("Key"), f"{asset_id} Collider Key")
        require(collider.find("Colliders") is None, f"{asset_id}: Collider/Colliders is generated")
        container = ET.SubElement(collider, "Colliders")
        for hull in model.hulls:
            entry = ET.SubElement(container, "ConvexHull", Key=hull)
            ET.SubElement(entry, "Mesh", Ref=hull)
    return asset_id


def assembly_instances(scene, library_path, templates):
    instances = []
    parents = set()
    keys = set()
    for obj in scene.objects:
        if obj.instance_type != "COLLECTION":
            continue
        name = obj.name
        key = identifier(obj.get("ksa_key"), f"{name} ksa_key")
        template = identifier(obj.get("ksa_template"), f"{name} ksa_template")
        require(obj.type == "EMPTY" and obj.library is None, f"{name}: use a local collection-instance Empty")
        require(key not in keys, f"Duplicate placement key {key}")
        keys.add(key)
        require(template in templates, f"{name}: unknown SubPart template {template}")
        collection = obj.instance_collection
        _, preview = templates[template]
        require(collection is not None and collection.library is not None and
                collection.name == preview and collection.instance_offset.length <= 1e-7,
                f"{name}: link the collection {preview} from the model library")
        linked_path = collection.library.filepath
        require(linked_path.startswith("//") and Path(bpy.path.abspath(linked_path)).resolve() == library_path,
                f"{name}: use a relative Blender library link to {library_path}")
        require(not obj.constraints and obj.animation_data is None,
                f"{name}: placements must be static; animate their parent Empty")
        require(all(s > 0 for s in obj.scale), f"{name}: scale must be positive")
        if obj.parent:
            parents.add(obj.parent)
        instances.append((key, template, obj))
    require(instances, "Assembly must contain at least one linked collection instance")
    require(len(parents) <= 1, "Assembly supports one animated parent Empty")
    for obj in scene.objects:
        if obj in parents:
            require(obj.type == "EMPTY" and obj.instance_type == "NONE" and obj.parent is None and
                    obj.library is None and not obj.constraints, f"{obj.name}: expected a local root Empty")
            require(all(s > 0 for s in obj.scale), f"{obj.name}: scale must be positive")
        elif obj.type not in ("CAMERA", "LIGHT"):
            require(any(obj == item[2] for item in instances),
                    f"{obj.name}: assembly contains an object outside its linked instances or hinge")
    return sorted(instances), next(iter(parents), None)


def animation_settings(node):
    try:
        start = int(node.get("StartFrame"))
        end = int(node.get("EndFrame"))
        step = int(node.get("Step"))
        rest = int(node.get("RestFrame"))
    except (ValueError, TypeError):
        raise ValueError("Animated KeyframeAnimation needs integer StartFrame, EndFrame, Step and RestFrame") from None
    require(start < end and step > 0 and (end - start) % step == 0,
            "Animation frame range must span a positive whole number of steps")
    return start, end, step, rest


def gltf_trs(matrix, label):
    loc, rot, scale = ksa_trs(matrix, label)
    return {"translation": tuple(loc), "rotation": (rot.x, rot.y, rot.z, rot.w), "scale": tuple(scale)}


def export_animation(node, scene, hinge, children):
    start, end, step, _ = animation_settings(node)
    rest_matrix = hinge.matrix_world.copy()
    initial = gltf_trs(rest_matrix, hinge.name)
    clip = Glb()
    clip.doc["scenes"][0]["nodes"] = [0]
    nodes = clip.doc["nodes"]
    nodes.append(dict(name=hinge.name, children=list(range(1, len(children) + 1)), **initial))
    children_at_rest = []
    for key, _, obj in children:
        require(key != hinge.name, f"{key}: placement key conflicts with hinge name")
        local = rest_matrix.inverted() @ obj.matrix_world
        children_at_rest.append(local)
        nodes.append(dict(name=key, **gltf_trs(local, key)))
    samples = {path: [] for path in initial}
    fps = scene.render.fps / scene.render.fps_base
    frames = list(range(start, end + 1, step))
    for frame in frames:
        scene.frame_set(frame)
        current = gltf_trs(hinge.matrix_world, hinge.name)
        for (key, _, obj), expected in zip(children, children_at_rest):
            require(matrix_close(hinge.matrix_world.inverted() @ obj.matrix_world, expected),
                    f"{key}: child placement animates independently of its hinge")
        for path, value in current.items():
            if path == "rotation" and samples[path] and sum(a*b for a, b in zip(samples[path][-1], value)) < 0:
                value = tuple(-component for component in value)
            samples[path].append(value)
    input_index = clip.accessor([((f - start) / fps,) for f in frames], 1, bounds=True)
    channels = []
    samplers = []
    for path, values in samples.items():
        if all(all(abs(a - b) < 1e-6 for a, b in zip(value, values[0])) for value in values):
            # Matrix decomposition of pure Blender rotation can introduce a few ulps of scale
            # noise. Prefer the exactly authored rest value when the samples agree with it.
            if any(abs(a - b) >= 1e-6 for a, b in zip(initial[path], values[0])):
                nodes[0][path] = values[0]
            continue
        channels.append({"sampler": len(samplers), "target": {"node": 0, "path": path}})
        output_index = clip.accessor(values, len(values[0]))
        samplers.append({"input": input_index, "output": output_index, "interpolation": "LINEAR"})
    require(channels, f"{hinge.name}: no animation in the chosen frames")
    clip.doc["animations"] = [{"channels": channels, "samplers": samplers}]
    return clip.bytes()


def read_assembly(path, library_path, templates, animation):
    open_blend(path)
    scene = bpy.context.scene
    instances, parent = assembly_instances(scene, library_path, templates)
    if animation is not None:
        require(parent is not None, f"{path.name}: animation needs one parent Empty")
        scene.frame_set(animation_settings(animation)[3])
    bpy.context.view_layer.update()
    placements = ET.Element("SubParts")
    for key, template, obj in instances:
        placements.append(placement(key, template, xml_trs(obj.matrix_world, key)))
    if animation is None:
        require(parent is None or parent.animation_data is None,
                f"{path.name}: animated hinge needs a KeyframeAnimation in the source XML")
        return placements, None
    children = [item for item in instances if item[2].parent == parent]
    clip = export_animation(animation, scene, parent, children)
    return placements, clip


def validate_references(root, output, generated_paths, generated_meshes):
    ids = validate_ids(root)
    mesh_ids = set()
    for atlas in root.findall("MeshAtlas"):
        path = relative_path(atlas.get("Path"), "MeshAtlas Path").as_posix()
        names = generated_meshes.get(path)
        if names is None:
            require((output / path).is_file(), f"Missing native atlas {path}")
            names = mesh_names(output / path)
        only = {item.text for item in atlas.findall("Meshes/Mesh")}
        for name in names:
            if only and name not in only:
                continue
            if atlas.get("HostOnly") != "true" and name.startswith("_Col"):
                continue
            if name.startswith(("_ColPrim_Box", "_ColPrim_Sphere", "_ColPrim_Capsule", "_ColPrim_Cylinder")):
                continue
            if atlas.get("Inverted") == "true":
                name += "_Inverted"
            require(name not in mesh_ids and name not in ids, f"Duplicate mesh ID {name}")
            mesh_ids.add(name)
    for asset in root:
        if asset.get("Path"):
            path = relative_path(asset.get("Path"), str(asset.tag)).as_posix()
            require(path in generated_paths or (output / path).is_file(), f"Missing asset {path}")
        for mesh in asset.findall(".//Mesh[@Ref]"):
            require(mesh.get("Ref") in mesh_ids, f"{asset.get('Id')}: unresolved mesh {mesh.get('Ref')}")
    subparts = {node.get("Id") for node in root.findall("SubPart")}
    for part in root.findall("Part"):
        keys = set()
        for ref in part.findall("SubParts/SubPart"):
            key = identifier(ref.get("Key"), f"{part.get('Id')} SubPart Key")
            require(key not in keys, f"{part.get('Id')}: repeated subpart key {key}")
            keys.add(key)
            require(ref.get("Ref") in subparts, f"{part.get('Id')}: unresolved SubPart {ref.get('Ref')}")
    animations = {node.get("Id") for node in root.findall("KeyframeAnimation")}
    for ref in root.findall(".//KeyframeAnimation[@Ref]"):
        require(ref.get("Ref") in animations, f"Unresolved KeyframeAnimation {ref.get('Ref')}")


def matches_output(path, data):
    if not path.is_file():
        return False
    existing = path.read_bytes()
    if path.suffix.lower() == ".xml":
        # Git may convert generated XML to CRLF on a Windows checkout.
        existing = existing.replace(b"\r\n", b"\n")
    return existing == data


def write_outputs(output, outputs, check):
    # Complete validation before changing any generated output.
    if check:
        changed = [name for name, data in outputs.items()
                   if not matches_output(output / name, data)]
        require(not changed, "Generated assets are stale: " + ", ".join(changed))
        print(f"Checked {len(outputs)} generated assets")
        return
    for name, data in outputs.items():
        path = output / name
        path.parent.mkdir(parents=True, exist_ok=True)
        if not matches_output(path, data):
            with tempfile.TemporaryDirectory(dir=path.parent, prefix=".ksapart-") as folder:
                temporary = Path(folder) / path.name
                temporary.write_bytes(data)
                temporary.replace(path)
        print(f"EXPORT {path}")


def run(source, output, xml_name, check):
    require(Path(xml_name).suffix.lower() == ".xml", "Generated XML must have an .xml extension")
    root, source_paths = source_assets(source)
    library_path = (source.parent / relative_path(root.attrib.pop("Library", "Library.blend"),
                                                 "Library")).resolve()
    source_paths.add(library_path)
    atlas_prefix = identifier(root.attrib.pop("Atlas", "Library"), "Atlas")
    require(not root.attrib, "Unknown attributes on source Assets")
    outputs = {}
    mesh_registry = {}
    templates = {}
    for node in root.findall("SubPart"):
        if "Model" in node.attrib:
            model = identifier(node.get("Model"), "Model")
            preview = identifier(node.get("Preview", model), "Preview")
            templates[identifier(node.get("Id"), "SubPart Id")] = (model, preview)
        else:
            require("Preview" not in node.attrib, "SubPart Preview requires Model")
    require(templates, "No source SubPart wrappers with Model attributes")
    models, render, collisions = read_library(library_path, templates)
    for node in root.findall("SubPart"):
        if "Model" in node.attrib:
            node.attrib.pop("Preview", None)
            subpart(node, models[node.attrib.pop("Model")])
    for atlas, suffix, id_suffix, host_only in (
            (render, "", "_Atlas", False), (collisions, "_Collision", "_CollisionAtlas", True)):
        if not atlas.doc.get("meshes"):
            continue
        path = f"Meshes/{atlas_prefix}{suffix}.glb"
        element = ET.Element("MeshAtlas", Id=atlas_prefix + id_suffix, Path=path)
        if host_only:
            element.set("HostOnly", "true")
        root.insert(0, element)
        outputs[path] = atlas.bytes()
        mesh_registry[path] = [mesh["name"] for mesh in atlas.doc["meshes"]]
    animation_by_assembly = {}
    for animation in root.findall("KeyframeAnimation"):
        if "Assembly" in animation.attrib:
            assembly = relative_path(animation.get("Assembly"), "KeyframeAnimation Assembly")
            require(assembly not in animation_by_assembly, f"{assembly}: only one animation per assembly")
            animation_by_assembly[assembly] = animation
    for part in root.findall("Part"):
        if "Assembly" not in part.attrib:
            continue
        assembly = relative_path(part.attrib.pop("Assembly"), "Part Assembly")
        assembly_path = source.parent / assembly
        source_paths.add(assembly_path.resolve())
        require(part.find("SubParts") is None, f"{part.get('Id')}: SubParts placements are generated")
        animation = animation_by_assembly.pop(assembly, None)
        placements, clip = read_assembly(assembly_path, library_path, templates, animation)
        # SubParts preceding Connectors and Components follows the native template layout.
        part.insert(0, placements)
        if clip:
            ref = animation.get("Id")
            require(any(item.get("Ref") == ref for item in part.findall(".//KeyframeAnimation")),
                    f"{part.get('Id')}: missing reference to animation {ref}")
            path = relative_path(animation.get("Path"), "KeyframeAnimation Path").as_posix()
            require(Path(path).suffix.lower() == ".glb", f"{path}: generated animations must be .glb files")
            require(path not in outputs, f"Duplicate generated path {path}")
            outputs[path] = clip
            for name in ("Assembly", "StartFrame", "EndFrame", "Step", "RestFrame"):
                animation.attrib.pop(name)
    require(not animation_by_assembly, f"Animations without matching Part Assembly: {list(animation_by_assembly)}")
    validate_references(root, output, outputs, mesh_registry)
    ET.indent(root, space="  ")
    require(xml_name not in outputs, f"Generated XML collides with asset path {xml_name}")
    outputs[xml_name] = ET.tostring(root, encoding="utf-8") + b"\n"
    validate_output_paths(output, outputs, source_paths)
    write_outputs(output, outputs, check)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--xml-name", help="Generated XML path relative to --output")
    parser.add_argument("--check", action="store_true", help="Verify existing assets byte-for-byte")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])
    xml_name = relative_path(args.xml_name or args.source.name.replace(".source.xml", ".xml"),
                             "Generated XML").as_posix()
    run(args.source.resolve(), args.output.resolve(), xml_name, args.check)


if __name__ == "__main__":
    main()
