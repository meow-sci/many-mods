"""Bake Neat from a clean EVA studio and the adjacent action/prop library."""
import math
from pathlib import Path
import struct
import sys

import bmesh
import bpy
from mathutils import Matrix

here = Path(__file__).resolve().parent
sys.path.insert(0, str(here))
from export import export

mod = here.parents[1] / "mods/dance-party"
assets = mod / "Assets"
assets.mkdir(exist_ok=True)
scene = bpy.context.scene
rig = bpy.data.objects["EVA"]
if "NEAT" not in bpy.data.collections:
    with bpy.data.libraries.load(str(here / "Neat.blend")) as (_, data):
        data.actions = ["Neat"]
        data.collections = ["NEAT"]
    scene.collection.children.link(data.collections[0])
    rig.animation_data.action = None
    for bone in rig.pose.bones:
        bone.matrix_basis.identity()
    rig.animation_data.action = data.actions[0]

action = rig.animation_data.action
assert action.name == "Neat" and tuple(action.frame_range) == (1, 125)
scene.render.fps, scene.render.fps_base = 60, 1
export(rig, mod / "lib/Neat.eva")
camera = bpy.data.objects["NEAT Camera"]
button = bpy.data.objects["NEAT Shutter"]
flash = bpy.data.objects["NEAT Flash"]
assert button.parent == flash.parent == camera

# Model-local centimetres for the camera, camera-local metres for its children.
# Use the quaternion directly because the pop scales through zero.
samples = []
previous = None
for frame in range(1, 126):
    scene.frame_set(frame)
    transform = rig.matrix_world.inverted() @ Matrix.LocRotScale(
        camera.location, camera.rotation_quaternion, None)
    position, rotation, scale = transform.decompose()
    if previous and previous.dot(rotation) < 0:
        rotation.negate()
    previous = rotation
    assert max(camera.scale) - min(camera.scale) < 1e-6 and camera.scale.x >= 0
    sample = (*position, rotation.x, rotation.y, rotation.z, rotation.w,
              scale.x * camera.scale.x, *button.location, flash.data.energy)
    assert all(map(math.isfinite, sample))
    samples.append(struct.pack("<12f", *sample))
assert samples[0] == samples[-1]
with (mod / "lib/Neat.prop").open("wb") as stream:
    stream.write(struct.pack("<4sIf6f", b"CAM1", len(samples), 124/60, *flash.location, *flash.data.color))
    stream.writelines(samples)

# Both rigid meshes share one XML PBR material. Export each in its own local
# coordinates so KSA only needs the two sampled model matrices.
diffuse = bpy.data.images["Neat_Diffuse.png"]
(assets / diffuse.name).write_bytes(diffuse.packed_file.data)
# The game's fallback normal is white. Supply a neutral tangent normal and
# soften the lens reflection so the blue optics survive a bright sky.
normal = bpy.data.images.new("Neat_Normal.png", width=4, height=4, alpha=False)
normal.colorspace_settings.name = 'Non-Color'
normal.pixels[:] = [.5, .5, 1, 1] * 16
orm = bpy.data.images["Neat_ORM.png"].copy()
pixels = list(orm.pixels)
for y in range(64):
    for x in range(64, 128):
        pixels[4 * (128 * y + x) + 1] = .52
orm.pixels[:] = pixels
for image, filename in [(normal, normal.name), (orm, "Neat_ORM.png")]:
    image.filepath_raw = str(assets / filename)
    image.save()
material = bpy.data.materials.new("DanceParty_Neat")
for obj, stem in [(bpy.data.objects["NEAT Body"], "Neat"), (button, "Shutter")]:
    bpy.ops.object.select_all(action="DESELECT")
    mesh = bpy.data.objects.new(stem, obj.data.copy())
    scene.collection.objects.link(mesh)
    mesh.data.materials[0] = material
    bm = bmesh.new()
    bm.from_mesh(mesh.data)
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    bm.to_mesh(mesh.data)
    bm.free()
    mesh.select_set(True)
    bpy.context.view_layer.objects.active = mesh
    bpy.ops.export_scene.gltf(filepath=str(assets / (stem + ".glb")), use_selection=True,
                              export_yup=False, export_animations=False, export_tangents=True,
                              export_materials="EXPORT", export_extras=False)
    bpy.data.objects.remove(mesh, do_unlink=True)
