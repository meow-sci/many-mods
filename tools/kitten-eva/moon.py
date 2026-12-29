"""Bake Moon Shot from a clean EVA studio and the adjacent Blender library."""
from pathlib import Path
import math
import struct
import sys

import bmesh
import bpy
from mathutils import Matrix

here = Path(__file__).resolve().parent
sys.path.insert(0, str(here))
from export import export

scene = bpy.context.scene
rig = bpy.data.objects["EVA"]
mod = here.parents[1] / "mods/dance-party"
assets = mod / "Assets"
if "MOON" not in bpy.data.collections:
    with bpy.data.libraries.load(str(here / "Moon Shot.blend")) as (_, data):
        data.actions = ["Moon Shot"]
        data.collections = ["MOON"]
    scene.collection.children.link(data.collections[0])
    rig.animation_data.action = None
    for bone in rig.pose.bones:
        bone.matrix_basis.identity()
    rig.animation_data.action = data.actions[0]

action = rig.animation_data.action
assert action.name == "Moon Shot"
scene.render.fps, scene.render.fps_base = 60, 1
export(rig, mod / "lib/Moon Shot.eva")
club, ball = (bpy.data.objects[n] for n in ("Wedge", "GolfBall"))
impact, release = (action.pose_markers[n].frame - 1 for n in ("Impact", "Release"))
count = int(action.frame_range[1])
assert 0 < impact < release < count
samples = []
previous = None
for frame in range(1, count + 1):
    scene.frame_set(frame)
    inv = rig.matrix_world.inverted()
    pose = inv @ Matrix.LocRotScale(club.location, club.rotation_quaternion, None)
    p, q, scale = pose.decompose()
    if previous and previous.dot(q) < 0:
        q.negate()
    previous = q
    sample = (*p, q.x, q.y, q.z, q.w, scale.x * club.scale.x, *(inv @ ball.location), scale.x * ball.scale.x)
    assert all(map(math.isfinite, sample))
    samples.append(sample)

assert samples[0] == samples[-1]
# Recover the initial velocity from the first two baked flight intervals.
# The game substitutes local gravity for the preview's lunar acceleration.
velocity = [(4*samples[impact+1][i] - 3*samples[impact][i] - samples[impact+2][i]) * 30
            for i in range(8, 11)]
assert 700 < math.hypot(*velocity) < 750
with (mod / "lib/Moon Shot.prop").open("wb") as stream:
    stream.write(struct.pack("<4sIfII3f", b"GLF1", count, (count-1)/60, impact, release, *velocity))
    for sample in samples:
        stream.write(struct.pack("<12f", *sample))

for suffix in ("Diffuse", "ORM"):
    image = bpy.data.images[f"Moon_{suffix}.png"]
    (assets / image.name).write_bytes(image.packed_file.data)
material = bpy.data.materials.new("DanceParty_Moon")
for source in (club, ball):
    bpy.ops.object.select_all(action="DESELECT")
    mesh = bpy.data.objects.new(source.name + "Export", source.data.copy())
    scene.collection.objects.link(mesh)
    mesh.data.materials[0] = material
    mesh.data.name = "DanceParty_" + source.name + "_Geometry"
    bm = bmesh.new()
    bm.from_mesh(mesh.data)
    bmesh.ops.triangulate(bm, faces=list(bm.faces))
    bm.to_mesh(mesh.data)
    bm.free()
    mesh.select_set(True)
    bpy.context.view_layer.objects.active = mesh
    bpy.ops.export_scene.gltf(filepath=str(assets / (source.name + ".glb")), use_selection=True,
                              export_yup=False, export_animations=False, export_tangents=True,
                              export_materials="EXPORT", export_extras=False)
    bpy.data.objects.remove(mesh, do_unlink=True)
