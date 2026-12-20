"""Blender-side regression check for measured instances and hidden feature lines."""

from pathlib import Path
import sys
import tempfile
import xml.etree.ElementTree as ET

import bpy
from mathutils import Vector

sys.path.insert(0, str(Path(__file__).resolve().parent))
from blueprints import VIEWS, draw_sheet, snapshot, visible_edges


def make_library(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    collection = bpy.data.collections.new("Prototype")
    scene.collection.children.link(collection)
    for name, size, y in (("Panel", .04, 0), ("HiddenBehind", .02, -.05), ("Panel_VM", 1, 0)):
        bpy.ops.mesh.primitive_cube_add(size=size, location=(0, y, 0))
        obj = bpy.context.object
        obj.name = name
        scene.collection.objects.unlink(obj)
        collection.objects.link(obj)
        triangulate = obj.modifiers.new("Test triangulation", "TRIANGULATE")
        triangulate.quad_method = "FIXED"
    bpy.ops.wm.save_as_mainfile(filepath=str(path))


def make_assembly(library, path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    with bpy.data.libraries.load(str(library), link=True) as (_, data):
        data.collections = ["Prototype"]
    hinge = bpy.data.objects.new("Hinge", None)
    scene.collection.objects.link(hinge)
    hinge.location.z = .04
    for x in (-.06, .06):
        obj = bpy.data.objects.new("Instance", None)
        obj.instance_type = "COLLECTION"
        obj.instance_collection = data.collections[0]
        scene.collection.objects.link(obj)
        obj.parent = hinge
        obj.location.x = x
    bpy.ops.wm.save_as_mainfile(filepath=str(path))


def check_geometry(row, dimensions, count):
    geometry = snapshot(row)
    assert (geometry.size-Vector(dimensions)).length < 1e-3, geometry.size
    view = map(Vector, VIEWS["front"])
    edges = visible_edges(geometry, *view, 2, 25)
    # Each visible front cube has four silhouette edges. The larger front
    # cubes hide the rear cubes and the coplanar diagonal should be suppressed.
    assert len(edges["outline"]) == count*4, edges
    assert not edges["feature"], edges
    return geometry


with tempfile.TemporaryDirectory() as directory:
    root = Path(directory)
    library = root / "Library.blend"
    assembly = root / "Assembly.blend"
    make_library(library)
    make_assembly(library, assembly)
    check_geometry({"id": "Prototype", "source": library, "collection": "Prototype"}, (40, 80, 40), 1)
    row = {"id": "Assembly", "source": assembly, "hinge": "Hinge", "mount_axis": "Z"}
    geometry = check_geometry(row, (160, 80, 40), 2)
    assert (geometry.hinge - Vector((0, 0, 40))).length < 1e-3

    sheet = {"id": "test", "title": "Assembled fixture", "view_scales": {"right": 2}}
    draw_sheet("Blueprint check", sheet, [(row, geometry)], root)
    document = ET.parse(root / "test.svg")
    labels = [node.text for node in document.getroot().findall("{http://www.w3.org/2000/svg}text")]
    assert "W 160" in labels and "H 40" in labels and "D 80" in labels
    assert "RIGHT ×2" in labels and "AXIS 40" in labels

print("Blueprint checks passed")
