"""Render authored Blender parts in a repeatable, standalone review studio."""

import argparse
import json
import math
import re
import sys
from pathlib import Path

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))


# Blender authoring convention: +Z up, +X across, +Y forward.
VIEWS = {
    "front": (0, 1, 0),
    "three-quarter": (-0.9, 1.4, 0.75),
    "rear": (0.85, -1.4, 0.65),
    "side": (-1, 0, 0),
    "top": (0, 0, 1),
    "bottom": (0, 0, -1),
}
DEFAULT_VIEWS = ("three-quarter", "front", "rear")

# Key, fill, rim and bounce. Positions are in camera space and relative to
# the longest dimension of the part. Watts scale with that dimension squared.
LIGHTS = (
    ((-1.4, 1.5, 1.8), (1.4, 1.1), 250),
    ((1.7, 0.5, 1.2), (0.9, 1.5), 150),
    ((0.35, 1.2, -1.55), (1.4, 0.7), 220),
    ((-0.3, -1.1, 1.0), (1.1, 0.6), 55),
)
PROFILE_FIELDS = (
    "background", "ambient", "ambient_color", "light_scale", "light_colors",
    "emission_scale", "exposure", "transparent",
)
PROFILES = {
    "ksa": {
        "background": "#000000",
        "ambient": 0,
        "ambient_color": "#000000",
        "light_scale": (0, 0, 0, 0),
        "light_colors": ("#FFFFFF",) * 4,
        "paper": "#141C27",
        "ink": "#F0F4F8",
        "secondary": "#9DADBE",
    },
    "studio": {
        "background": "#A7B6C6",
        "ambient": 0.32,
        "ambient_color": "#D8E5FF",
        "light_scale": (1, 0.8, 1.1, 1),
        "light_colors": ("#FFE7D2", "#D9EBFF", "#E8F2FF", "#FFF0D9"),
        "paper": "#EEF1F4",
        "ink": "#1F2D3A",
        "secondary": "#596D7D",
    },
    "neutral": {
        "background": "#B5B5B5",
        "ambient": 0.45,
        "ambient_color": "#FFFFFF",
        "light_scale": (0.8, 0.85, 0.65, 0.9),
        "light_colors": ("#FFFFFF",) * 4,
        "paper": "#F1F1EF",
        "ink": "#22272A",
        "secondary": "#686D70",
    },
    "dark": {
        "background": "#222D3B",
        "ambient": 0.075,
        "ambient_color": "#B5CEE9",
        "light_scale": (0.42, 0.28, 0.85, 0.25),
        "light_colors": ("#FFE1BB", "#ADCEFF", "#BDDFFF", "#F2E7D8"),
        "paper": "#141C27",
        "ink": "#F0F4F8",
        "secondary": "#9DADBE",
    },
}
GEOMETRY_TYPES = {"MESH", "CURVE", "SURFACE", "FONT", "META"}


def linear_color(value):
    """Convert a display sRGB hexadecimal color into Blender scene linear RGB."""
    if not isinstance(value, str) or not re.fullmatch(r"#[0-9A-Fa-f]{6}", value):
        raise ValueError(f"Expected a #RRGGBB color, got {value!r}")
    rgb = [int(value[index:index + 2], 16) / 255 for index in (1, 3, 5)]
    return tuple(c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in rgb)


def safe_id(value, what):
    if not isinstance(value, str) or not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_-]*", value):
        raise ValueError(f"{what} must contain only letters, digits, underscores and dashes: {value!r}")
    return value


def select_names(requested, defaults, available, what):
    names = list(requested if requested is not None else defaults)
    if not names or len(set(names)) != len(names):
        raise ValueError(f"Choose one or more distinct {what}")
    unknown = set(names) - set(available)
    if unknown:
        raise ValueError(f"Unknown {what}: {', '.join(sorted(unknown))}")
    return names


def directions(overrides):
    result = dict(VIEWS)
    for name, coords in overrides.items():
        safe_id(name, "view name")
        if len(coords) != 3 or not all(math.isfinite(x) for x in coords) or not any(coords):
            raise ValueError(f"View {name} needs a nonzero finite three-component direction")
        result[name] = tuple(coords)
    return result


def config_profile(name, overrides):
    profile = {**PROFILES[name], "emission_scale": 1.0, "exposure": 0.0, "transparent": False}
    unknown = set(overrides) - set(PROFILE_FIELDS)
    if unknown:
        raise ValueError(f"Unknown profile settings for {name}: {', '.join(sorted(unknown))}")
    profile.update(overrides)
    for color in (profile["background"], profile["ambient_color"], *profile["light_colors"]):
        linear_color(color)
    for field in ("ambient", "emission_scale", "exposure"):
        if not math.isfinite(profile[field]):
            raise ValueError(f"{name}.{field} must be finite")
    if profile["ambient"] < 0 or profile["emission_scale"] < 0:
        raise ValueError(f"{name}: ambient and emission_scale must be nonnegative")
    if isinstance(profile["light_scale"], (int, float)):
        profile["light_scale"] = (profile["light_scale"],) * len(LIGHTS)
    if (
        len(profile["light_scale"]) != len(LIGHTS)
        or len(profile["light_colors"]) != len(LIGHTS)
        or not all(math.isfinite(scale) and scale >= 0 for scale in profile["light_scale"])
    ):
        raise ValueError(f"{name}: provide four nonnegative light scales and four light colors")
    return profile


def excluded(obj):
    role = str(obj.get("ksa_role", "")).casefold()
    name = obj.name.casefold()
    return (
        obj.hide_render
        or role in {"picking", "collision", "collider"}
        or name.endswith(("_vm", "_collision"))
        or "_collision_" in name
    )


def source_scene(part):
    bpy.ops.wm.open_mainfile(filepath=str(part["source"]), load_ui=False, use_scripts=False)
    scene_name = part.get("scene")
    scene = bpy.data.scenes.get(scene_name) if scene_name else bpy.context.scene
    if scene is None:
        raise ValueError(f"{part['id']}: source scene {scene_name!r} not found")
    if part.get("collection"):
        name = part["collection"]
        collection = bpy.data.collections.get(name)
        if collection is None:
            raise ValueError(f"{part['id']}: collection {name!r} not found in {part['source']}")
        # Evaluate only this collection, including its child collections and
        # nested instances. A dedicated scene also handles unused collections.
        selection = bpy.data.scenes.new("Showcase source")
        selection.collection.children.link(collection)
        selection.frame_set(part.get("frame", scene.frame_current))
        scene = selection
    else:
        scene.frame_set(part.get("frame", scene.frame_current))
    bpy.context.window.scene = scene
    return scene


def rendered_objects(collection):
    """Collect objects from render-enabled collection branches and instances."""
    if collection.hide_render:
        return set()
    objects = set()
    for obj in collection.objects:
        if excluded(obj):
            continue
        objects.add(obj.as_pointer())
        if obj.instance_type == "COLLECTION" and obj.instance_collection:
            objects.update(rendered_objects(obj.instance_collection))
    for child in collection.children:
        objects.update(rendered_objects(child))
    return objects


def snapshot_part(part):
    source = source_scene(part)
    allowed = rendered_objects(source.collection)
    bpy.context.view_layer.update()
    graph = bpy.context.evaluated_depsgraph_get()
    entries = []
    for instance in graph.object_instances:
        obj = instance.object
        if obj.type not in GEOMETRY_TYPES or not instance.show_self:
            continue
        if obj.original.as_pointer() not in allowed:
            continue
        if instance.parent and instance.parent.original.as_pointer() not in allowed:
            continue
        # Object-instance handles from the iterator are transient. Keep the
        # permanent original datablock and a copy of the instance transform.
        entries.append((obj.original, instance.matrix_world.copy()))

    # Work on evaluated geometry and its authored materials in a new scene.
    # Original transforms, linked datablocks, source lighting and cameras are
    # never edited or saved.
    scene = bpy.data.scenes.new("Showcase")
    meshes = {}
    points = []
    object_count = 0
    for original, matrix in entries:
        source_obj = original.evaluated_get(graph)
        key = original.as_pointer()
        if key not in meshes:
            mesh = bpy.data.meshes.new_from_object(source_obj, preserve_all_data_layers=True, depsgraph=graph)
            # Preserve object-linked material overrides as well as mesh slots.
            for index, slot in enumerate(source_obj.material_slots):
                if index < len(mesh.materials):
                    mesh.materials[index] = slot.material
            meshes[key] = mesh
        mesh = meshes[key]
        if not len(mesh.vertices):
            continue
        obj = bpy.data.objects.new(source_obj.name, mesh)
        scene.collection.objects.link(obj)
        obj.matrix_world = matrix
        object_count += 1
        # Use the exact evaluated mesh extent, including each instance's transform.
        points.extend(matrix @ Vector(corner) for corner in source_obj.bound_box)
    if not points:
        raise ValueError(f"{part['id']}: source contains no visible render geometry")

    bpy.context.window.scene = scene
    coordinates = list(zip(*points))
    minimum = Vector(min(axis) for axis in coordinates)
    maximum = Vector(max(axis) for axis in coordinates)
    span = max(maximum - minimum)
    if not math.isfinite(span) or span <= 0:
        raise ValueError(f"{part['id']}: render geometry has invalid bounds")
    print(f"PART {part['id']}: {object_count} render objects from {len(meshes)} evaluated meshes, extent {span:.5g}", flush=True)
    return scene, meshes.values(), points, (minimum + maximum) / 2, span


def render_settings(scene, size, samples, transparent=False, exposure=0):
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = samples
    scene.cycles.use_denoising = samples > 1
    scene.cycles.max_bounces = 6
    scene.render.resolution_x, scene.render.resolution_y = size
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_depth = "8"
    scene.render.image_settings.color_mode = "RGBA" if transparent else "RGB"
    scene.render.film_transparent = transparent
    scene.view_settings.view_transform = "AgX"
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = exposure


def aim(obj, target, position):
    obj.location = position
    obj.rotation_mode = "QUATERNION"
    obj.rotation_quaternion = (target - position).to_track_quat("-Z", "Y")


def add_camera(scene):
    camera = bpy.data.objects.new("Review camera", bpy.data.cameras.new("Review camera"))
    scene.collection.objects.link(camera)
    camera.data.type = "ORTHO"
    scene.camera = camera
    return camera


def frame_camera(camera, points, center, span, direction, size, margin):
    # The manifest's direction points outward from the part towards the camera.
    # A Blender camera looks down its local -Z axis, so local +Z points outward.
    camera.data.type = "ORTHO"
    rotation = (-Vector(direction).normalized()).to_track_quat("-Z", "Y")
    projected = [rotation.inverted() @ (point - center) for point in points]
    bounds = [(min(axis), max(axis)) for axis in zip(*projected)]
    width, height = (bounds[i][1] - bounds[i][0] for i in (0, 1))
    # Orthographic scale is the larger image dimension in world units.
    aspect = size[0] / size[1]
    extent = max(width, height * aspect) if aspect >= 1 else max(width / aspect, height)
    camera.data.ortho_scale = max(extent, span * 0.002) * margin
    camera.data.clip_start = max(span * 0.001, 0.000001)
    camera.data.clip_end = max(span * 15, 0.01)
    offset = Vector(((bounds[0][0] + bounds[0][1]) / 2, (bounds[1][0] + bounds[1][1]) / 2, 0))
    target = center + rotation @ offset
    camera.location = target + rotation @ Vector((0, 0, span * 3))
    camera.rotation_mode = "QUATERNION"
    camera.rotation_quaternion = rotation
    return rotation


def frame_perspective(camera, points, center, span, direction, size, margin):
    """Fit the part using KSA's isolated studio's 32-degree vertical field of view."""
    rotation = frame_camera(camera, points, center, span, direction, size, margin)
    target = camera.location - rotation @ Vector((0, 0, span * 3))
    height_tangent = math.tan(math.radians(16))
    width_tangent = height_tangent * size[0] / size[1]
    projected = [rotation.inverted() @ (point - target) for point in points]
    distance = max(point.z + margin * max(abs(point.x) / width_tangent, abs(point.y) / height_tangent)
                   for point in projected)
    camera.data.type = "PERSP"
    camera.data.sensor_fit = "VERTICAL"
    camera.data.sensor_height = 24
    camera.data.lens = 12 / height_tangent
    camera.location = target + rotation @ Vector((0, 0, distance))
    return rotation


def sun_direction(direction):
    """Direct sunlight at a raking angle consistent with the viewed face."""
    horizontal = Vector((direction[0], direction[1], 0))
    if horizontal.length < 1e-6:
        horizontal = Vector((0, 1, 0))
    angle = math.atan2(horizontal.x, horizontal.y) + math.radians(15)
    elevation = math.radians(-45 if direction[2] < -0.9 else 55)
    return Vector((math.sin(angle)*math.cos(elevation), math.cos(angle)*math.cos(elevation), math.sin(elevation)))


def studio(scene):
    scene.world = bpy.data.worlds.new("Review backdrop")
    scene.world.use_nodes = True
    tree = scene.world.node_tree
    tree.nodes.clear()
    ambient = tree.nodes.new("ShaderNodeBackground")
    backdrop = tree.nodes.new("ShaderNodeBackground")
    output = tree.nodes.new("ShaderNodeOutputWorld")
    rays = tree.nodes.new("ShaderNodeLightPath")
    mix = tree.nodes.new("ShaderNodeMixShader")
    tree.links.new(rays.outputs["Is Camera Ray"], mix.inputs[0])
    tree.links.new(ambient.outputs[0], mix.inputs[1])
    tree.links.new(backdrop.outputs[0], mix.inputs[2])
    tree.links.new(mix.outputs[0], output.inputs[0])
    lamps = []
    for role in ("Key", "Fill", "Rim", "Bounce"):
        data = bpy.data.lights.new(role, "AREA")
        data.shape = "RECTANGLE"
        lamp = bpy.data.objects.new(role, data)
        scene.collection.objects.link(lamp)
        lamps.append(lamp)
    return ambient, backdrop, lamps


def light_studio(studio_rig, profile, center, span, rotation):
    ambient, backdrop, lamps = studio_rig
    ambient.inputs["Color"].default_value = (*linear_color(profile["ambient_color"]), 1)
    ambient.inputs["Strength"].default_value = profile["ambient"]
    backdrop.inputs["Color"].default_value = (*linear_color(profile["background"]), 1)
    backdrop.inputs["Strength"].default_value = 1
    for index, (position, dimensions, power) in enumerate(LIGHTS):
        lamp = lamps[index]
        aim(lamp, center, center + rotation @ Vector(position) * span)
        lamp.data.size, lamp.data.size_y = (dimension * span for dimension in dimensions)
        lamp.data.energy = power * span ** 2 * profile["light_scale"][index]
        lamp.data.color = linear_color(profile["light_colors"][index])


def profile_materials(meshes, scale, originals):
    """Optionally scale authored emission on disposable material copies."""
    copies = {}
    for mesh in meshes:
        for slot, material in enumerate(originals[mesh.name]):
            if material is None or scale == 1 or not material.node_tree:
                mesh.materials[slot] = material
                continue
            if material.name not in copies:
                copy = material.copy()
                tree = copy.node_tree
                for node in list(tree.nodes):
                    if node.type not in {"BSDF_PRINCIPLED", "EMISSION"}:
                        continue
                    strength = node.inputs.get("Emission Strength") if node.type == "BSDF_PRINCIPLED" else node.inputs["Strength"]
                    if strength.is_linked:
                        source = strength.links[0].from_socket
                        multiply = tree.nodes.new("ShaderNodeMath")
                        multiply.operation = "MULTIPLY"
                        tree.links.new(source, multiply.inputs[0])
                        multiply.inputs[1].default_value = scale
                        tree.links.new(multiply.outputs[0], strength)
                    else:
                        strength.default_value *= scale
                copies[material.name] = copy
            mesh.materials[slot] = copies[material.name]


def configure_device(scene, backend):
    if backend == "CPU":
        return
    prefs = bpy.context.preferences.addons['cycles'].preferences
    prefs.compute_device_type = backend
    prefs.get_devices()
    for device in prefs.devices:
        device.use = device.type == backend
    if not any(device.use for device in prefs.devices):
        raise ValueError(f"No {backend} render device found. Use --device CPU.")
    scene.cycles.device = "GPU"


def render_part(part, profile_names, profiles, views, size, samples, output, margin, transparent, device="CPU"):
    scene, meshes, points, center, span = snapshot_part(part)
    camera = add_camera(scene)
    studio_rig = studio(scene) if any(name != "ksa" for name in profile_names) else None
    studio_world = scene.world
    originals = {mesh.name: list(mesh.materials) for mesh in meshes}
    for name in profile_names:
        profile = profiles[name]
        render_settings(scene, size, samples, transparent or profile["transparent"], profile["exposure"])
        configure_device(scene, device)
        if name == "ksa":
            from ksa_preview_lighting import preview_materials
            from ksa_preview_display import render_hable
            profile_materials(meshes, 1, originals)
            scene.world = bpy.data.worlds.new("KSA isolated sky")
            scene.world.use_nodes = True
            scene.world.node_tree.nodes.get("Background").inputs["Color"].default_value = (0, 0, 0, 1)
            scene.cycles.max_bounces = 0
            scene.cycles.use_denoising = False
            scene.render.use_persistent_data = True
            scene.render.dither_intensity = 0
            axes = preview_materials(meshes, contact=True, emission_scale=profile["emission_scale"],
                                     contact_distance=min(0.018, span * 0.08))
        else:
            scene.world = studio_world
            profile_materials(meshes, profile["emission_scale"], originals)
        for view in views:
            stem = output / f"{part['id']}--{name}--{view}"
            direction = part["directions"][view]
            if name == "ksa":
                frame_perspective(camera, points, center, span, direction, size, margin)
                for axis in axes:
                    for index, value in enumerate(sun_direction(direction)):
                        axis.inputs[index].default_value = value
                scene.render.image_settings.file_format = "OPEN_EXR"
                scene.render.image_settings.color_depth = "16"
                scene.render.filepath = str(stem.with_suffix(".exr"))
            else:
                rotation = frame_camera(camera, points, center, span, direction, size, margin)
                light_studio(studio_rig, profile, center, span, rotation)
                scene.render.filepath = str(stem.with_suffix(".png"))
            bpy.context.view_layer.update()
            bpy.ops.render.render(write_still=True)
            if name == "ksa":
                alpha = transparent or profile["transparent"]
                render_hable(stem, glow=not alpha, transparent=alpha)
                stem.with_suffix(".exr").unlink()


def emission_material(name, color=None, image=None, backdrop=None):
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    tree = material.node_tree
    tree.nodes.clear()
    emission = tree.nodes.new("ShaderNodeEmission")
    output = tree.nodes.new("ShaderNodeOutputMaterial")
    tree.links.new(emission.outputs[0], output.inputs[0])
    if image is None:
        emission.inputs["Color"].default_value = (*linear_color(color), 1)
    else:
        texture = tree.nodes.new("ShaderNodeTexImage")
        texture.image = image
        texture.interpolation = "Closest"
        mix = tree.nodes.new("ShaderNodeMixRGB")
        mix.blend_type = "MIX"
        mix.inputs[1].default_value = (*linear_color(backdrop), 1)
        tree.links.new(texture.outputs["Alpha"], mix.inputs[0])
        tree.links.new(texture.outputs["Color"], mix.inputs[2])
        tree.links.new(mix.outputs[0], emission.inputs["Color"])
    return material


def rectangle(scene, name, x, y, width, height, z, material):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(
        [(x, y, z), (x + width, y, z), (x + width, y + height, z), (x, y + height, z)],
        [], [(0, 1, 2, 3)],
    )
    uv = mesh.uv_layers.new()
    for index, coords in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))):
        uv.data[index].uv = coords
    mesh.materials.append(material)
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)


def label(scene, body, x, y, size, material, width, align="LEFT"):
    curve = bpy.data.curves.new("Sheet label", "FONT")
    curve.body = str(body)
    curve.size = size
    curve.align_x = align
    curve.materials.append(material)
    obj = bpy.data.objects.new("Sheet label", curve)
    scene.collection.objects.link(obj)
    obj.location = (x, y, 0.2)
    bpy.context.view_layer.update()
    if obj.dimensions.x > width:
        curve.size *= width / obj.dimensions.x


def render_sheet(output, title, profile_name, profile, views, parts, size, page, page_count):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    # Work in pixel units so the saved review PNGs enter the sheet at 1:1 size.
    tile_w, tile_h = size
    unit = max(1, round(min(tile_w, tile_h) / 160))
    gutter, heading, column_label, row_label = 7 * unit, 21 * unit, 7 * unit, 10 * unit
    width = len(views) * tile_w + (len(views) + 1) * gutter
    height = heading + column_label + gutter + len(parts) * (row_label + tile_h + gutter)
    if width > 16384 or height > 16384:
        raise ValueError("Contact sheet exceeds 16384 pixels. Reduce --size, --views or --rows-per-sheet.")
    render_settings(scene, (width, height), 32)
    scene.cycles.use_denoising = False
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.render.dither_intensity = 0
    camera = add_camera(scene)
    camera.location = (width / 2, height / 2, 100)
    camera.data.ortho_scale = max(width, height)
    camera.data.clip_end = 200
    paper = emission_material("Paper", profile["paper"])
    ink = emission_material("Ink", profile["ink"])
    secondary = emission_material("Secondary ink", profile["secondary"])
    rectangle(scene, "Paper", 0, 0, width, height, -1, paper)

    top = height - gutter
    label(scene, title, gutter, top - 8 * unit, 12 * unit, ink, width * 0.72)
    page_text = f" / {page} OF {page_count}" if page_count > 1 else ""
    profile_label = "KSA-STYLE BLENDER" if profile_name == "ksa" else profile_name.upper()
    label(scene, profile_label + page_text, width - gutter, top - 7 * unit,
          7 * unit, secondary, width * 0.25, "RIGHT")
    for column, view in enumerate(views):
        x = gutter + column * (tile_w + gutter)
        label(scene, view.replace("-", " ").title(), x, height - heading - 4 * unit,
              6 * unit, secondary, tile_w)
    row_top = height - heading - column_label
    for part in parts:
        label(scene, part["label"], gutter, row_top - 6 * unit, 8 * unit, ink, width * 0.65)
        if part.get("detail"):
            label(scene, part["detail"], width - gutter, row_top - 6 * unit, 6 * unit, secondary,
                  width * 0.3, "RIGHT")
        y = row_top - row_label - tile_h
        for column, view in enumerate(views):
            image = bpy.data.images.load(str(output / f"{part['id']}--{profile_name}--{view}.png"))
            if tuple(image.size) != tuple(size):
                raise ValueError(f"{image.filepath}: expected {size[0]} x {size[1]} pixels, got {tuple(image.size)}")
            tile = emission_material("Review tile", image=image, backdrop=profile["background"])
            x = gutter + column * (tile_w + gutter)
            rectangle(scene, "Review tile", x, y, tile_w, tile_h, 0, tile)
        row_top = y - gutter
    suffix = f"-{page:02d}" if page_count > 1 else ""
    scene.render.filepath = str(output / f"sheet-{profile_name}{suffix}.png")
    bpy.ops.render.render(write_still=True)


def parse_args():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("manifest", type=Path, help="Showcase JSON manifest")
    parser.add_argument("--output", type=Path, required=True, help="Directory for renders and contact sheets")
    parser.add_argument("--parts", nargs="+", help="Part IDs to render")
    parser.add_argument("--profiles", nargs="+", help="Lighting profiles to render")
    parser.add_argument("--views", nargs="+", help="View names to render")
    parser.add_argument("--size", nargs=2, type=int, metavar=("WIDTH", "HEIGHT"), help="Individual render size in pixels")
    parser.add_argument("--samples", type=int, help="Cycles samples per render")
    parser.add_argument("--device", choices=("CPU", "OPTIX", "CUDA", "HIP", "METAL", "ONEAPI"), default="CPU",
                        help="Cycles render device for individual part images")
    parser.add_argument("--rows-per-sheet", type=int, help="Maximum parts on each contact sheet")
    parser.add_argument("--transparent", action="store_true", help="Transparent standalone renders")
    sheets = parser.add_mutually_exclusive_group()
    sheets.add_argument("--no-sheets", action="store_true", help="Render standalone images only")
    sheets.add_argument("--sheets-only", action="store_true", help="Reassemble contact sheets from existing PNGs")
    return parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else [])


def main():
    args = parse_args()
    manifest_path = args.manifest.resolve()
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    output = args.output.resolve()
    size = tuple(args.size or manifest.get("size", (960, 640)))
    samples = args.samples if args.samples is not None else manifest.get("samples", 32)
    rows_per_sheet = args.rows_per_sheet if args.rows_per_sheet is not None else manifest.get("rows_per_sheet", 5)
    margin = manifest.get("margin", 1.22)
    if len(size) != 2 or not all(isinstance(dim, int) and 32 <= dim <= 4096 for dim in size):
        raise ValueError("size must contain two integer dimensions between 32 and 4096")
    if samples < 1 or rows_per_sheet < 1 or not math.isfinite(margin) or margin < 1:
        raise ValueError("samples and rows_per_sheet must be positive; margin must be at least 1")

    common_directions = directions(manifest.get("view_directions", {}))
    profile_overrides = manifest.get("profile_overrides", {})
    unknown_profiles = set(profile_overrides) - set(PROFILES)
    if unknown_profiles:
        raise ValueError(f"Unknown profile overrides: {', '.join(sorted(unknown_profiles))}")
    profiles = {name: config_profile(name, profile_overrides.get(name, {})) for name in PROFILES}
    profile_names = select_names(args.profiles, manifest.get("profiles", ("ksa",)), profiles, "profiles")
    views = select_names(args.views, manifest.get("views", DEFAULT_VIEWS), common_directions, "views")
    catalogue = {}
    for record in manifest["parts"]:
        part = dict(record)
        key = safe_id(part["id"], "part id")
        if key in catalogue:
            raise ValueError(f"Duplicate part ID: {key}")
        part["source"] = (manifest_path.parent / part["source"]).resolve()
        part["label"] = part.get("label", key)
        part["directions"] = directions({**common_directions, **part.get("view_directions", {})})
        catalogue[key] = part
    parts = [catalogue[key] for key in select_names(args.parts, catalogue, catalogue, "parts")]
    if not args.sheets_only:
        for part in parts:
            if not part["source"].is_file():
                raise FileNotFoundError(part["source"])
    output.mkdir(parents=True, exist_ok=True)
    if not args.sheets_only:
        for part in parts:
            render_part(part, profile_names, profiles, views, size, samples, output, margin, args.transparent, args.device)
    if not args.no_sheets:
        for name in profile_names:
            page_count = math.ceil(len(parts) / rows_per_sheet)
            for index in range(page_count):
                page_parts = parts[index * rows_per_sheet:(index + 1) * rows_per_sheet]
                render_sheet(output, manifest.get("title", "Part showcase"), name, profiles[name],
                             views, page_parts, size, index + 1, page_count)
    print(f"Showcase complete: {output}", flush=True)


if __name__ == "__main__":
    main()
