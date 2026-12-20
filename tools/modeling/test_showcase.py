"""Blender-side regression check for linked templates and camera framing."""

import math
import sys
import tempfile
from pathlib import Path

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
import showcase


def make_library(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    collection = bpy.data.collections.new("Panel")
    scene.collection.children.link(collection)
    bpy.ops.mesh.primitive_cube_add(size=2)
    panel = bpy.context.object
    panel.name = "Panel"
    scene.collection.objects.unlink(panel)
    collection.objects.link(panel)
    panel.data.materials.append(bpy.data.materials.new("Panel finish"))
    for suffix in ("_VM", "_Collision_1"):
        helper = panel.copy()
        helper.name = "Panel" + suffix
        helper.scale = (100, 100, 100)
        collection.objects.link(helper)
    bpy.ops.wm.save_as_mainfile(filepath=str(path))


def make_assembly(library, path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    with bpy.data.libraries.load(str(library), link=True) as (_, data):
        data.collections = ["Panel"]
    for x in (-3, 4):
        obj = bpy.data.objects.new("Panel instance", None)
        obj.instance_type = "COLLECTION"
        obj.instance_collection = data.collections[0]
        bpy.context.scene.collection.objects.link(obj)
        obj.location = (x, 1, 0)
    bpy.ops.wm.save_as_mainfile(filepath=str(path))


def check_part(path, count, center, span, collection=None):
    part = {"source": path, "id": "Check", "collection": collection}
    scene, meshes, points, actual_center, actual_span = showcase.snapshot_part(part)
    assert len(meshes) == 1
    assert len(scene.objects) == count
    assert all(obj.data.materials[0].name == "Panel finish" for obj in scene.objects)
    assert (actual_center - Vector(center)).length < 1e-5
    assert abs(actual_span - span) < 1e-5
    camera = showcase.add_camera(scene)
    showcase.frame_camera(camera, points, actual_center, actual_span, showcase.VIEWS["front"], (320, 240), 1.2)
    assert camera.location.y > actual_center.y
    assert (camera.rotation_quaternion @ Vector((0, 0, -1)) - Vector((0, -1, 0))).length < 1e-5
    assert camera.data.ortho_scale >= span
    showcase.frame_perspective(camera, points, actual_center, actual_span, showcase.VIEWS['front'], (320, 240), 1.2)
    assert camera.data.type == 'PERSP'
    assert (camera.rotation_quaternion @ Vector((0, 0, -1)) - Vector((0, -1, 0))).length < 1e-5
    inverse = camera.rotation_quaternion.inverted()
    for point in points:
        relative = inverse @ (point - camera.location)
        assert -relative.z > abs(relative.y) / math.tan(math.radians(16))
        assert -relative.z > abs(relative.x) / (math.tan(math.radians(16)) * 320 / 240)


with tempfile.TemporaryDirectory(prefix='showcase-test-', dir=Path.cwd()) as directory:
    library = Path(directory) / "Library.blend"
    assembly = Path(directory) / "Assembly.blend"
    make_library(library)
    make_assembly(library, assembly)
    check_part(library, 1, (0, 0, 0), 2, "Panel")
    check_part(assembly, 2, (0.5, 1, 0), 9)
    import OpenImageIO as oiio
    output = Path(directory) / 'renders'
    output.mkdir()
    part = {'id':'Check', 'source':assembly, 'directions':showcase.VIEWS}
    profiles = {'ksa':showcase.config_profile('ksa', {})}
    showcase.render_part(part, ['ksa'], profiles, ['three-quarter'], (96,64), 2, output, 1.22, True)
    image = oiio.ImageInput.open(str(output/'Check--ksa--three-quarter.png'))
    data = image.read_image(format=oiio.UINT8)
    image.close()
    assert data.shape == (64,96,4)
    assert data[...,3].min() == 0 and data[...,3].max() == 255
    assert data[...,:3].max() > 0
    assert not (output/'Check--ksa--three-quarter.exr').exists()
print("Showcase checks passed")
