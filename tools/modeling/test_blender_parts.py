"""Generate a small portable authoring fixture and exercise the complete export."""

import json
import math
from pathlib import Path
import struct
import sys
import tempfile
import unittest
import xml.etree.ElementTree as ET

import bpy
from mathutils import Quaternion

sys.path.insert(0, str(Path(__file__).resolve().parent))
from export_parts import run
from showcase import snapshot_part


SOURCE = """<Assets Library="Library.blend" Atlas="Fixture">
  <Include Path="Legacy.xml" />
  <KeyframeAnimation Id="Aim" Path="Animations/Aim.glb" Assembly="Assembly.blend"
                     StartFrame="1" EndFrame="49" Step="12" RestFrame="0"/>
  <SubPart Id="Plain" Model="FixtureBody">
    <Components>
      <PartModel Key="FixtureModel"><Material Ref="Steel"/></PartModel>
      <Collider Key="Solid"/>
    </Components>
  </SubPart>
  <SubPart Id="Beam" Model="FixtureBody">
    <Components>
      <PartModel Key="FixtureModel"><Material Ref="Steel"/></PartModel>
      <Collider Key="Solid"/>
      <Light Key="Glow"><Type>Point</Type></Light>
    </Components>
  </SubPart>
  <Part Id="FixturePart" Assembly="Assembly.blend">
    <Components><KeyframeAnimationModule Key="Aim"><KeyframeAnimation Ref="Aim"/></KeyframeAnimationModule></Components>
  </Part>
</Assets>"""

VARIANT_SOURCE = """<Assets Library="Library.blend" Atlas="Fixture">
  <PbrMaterial Id="Clear"/>
  <PbrMaterial Id="Red"/>
  <SubPart Id="ClearLens" Model="FixtureLens">
    <Components><PartModel Key="ClearLensModel"><Material Ref="Clear"/></PartModel></Components>
  </SubPart>
  <SubPart Id="RedLens" Model="FixtureLens" Preview="FixtureRedLens">
    <Components><PartModel Key="RedLensModel"><Material Ref="Red"/></PartModel></Components>
  </SubPart>
  <SubPart Id="Guard" Model="FixtureGuard">
    <Components><Collider Key="FixtureGuardCollider"/></Components>
  </SubPart>
  <Part Id="FixturePart" Assembly="Assembly.blend"/>
</Assets>"""


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    return bpy.context.scene


def tetrahedron(name, collection, render=False):
    mesh = bpy.data.meshes.new(name)
    vertices = [(0, 0, 0), (1, 0, 0), (0, 2, 0), (0, 0, 3)]
    mesh.from_pydata(vertices, [], [(0, 2, 1), (0, 1, 3), (0, 3, 2), (1, 2, 3)])
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    if render:
        uv = mesh.uv_layers.new()
        for loop in uv.data:
            loop.uv = (.125, .25)
        # A smooth custom normal is distinct from the outward face normal.
        for polygon in mesh.polygons:
            polygon.use_smooth = True
        mesh.normals_split_custom_set([(0, 1, 0)] * len(mesh.loops))
        obj.location = (.25, .5, .75)
        array = obj.modifiers.new("Two copies", "ARRAY")
        array.count = 2
    else:
        obj.hide_viewport = obj.hide_render = True
    return obj


def create_fixture(directory):
    scene = reset()
    collection = bpy.data.collections.new("FixtureBody")
    scene.collection.children.link(collection)
    tetrahedron("FixtureBody", collection, render=True)
    tetrahedron("FixtureBody_VM", collection)
    tetrahedron("FixtureBody_Collision", collection)
    path = directory / "Library.blend"
    bpy.ops.wm.save_as_mainfile(filepath=str(path))

    scene = reset()
    with bpy.data.libraries.load(str(path), link=True, relative=True) as (_, data):
        data.collections = ["FixtureBody"]
    collection = data.collections[0]
    scene.render.fps = 24
    scene.frame_start, scene.frame_end = 1, 49
    collection.library.filepath = "//Library.blend"

    def instance(key, template):
        obj = bpy.data.objects.new(key, None)
        obj.instance_type = "COLLECTION"
        obj.instance_collection = collection
        obj["ksa_key"] = key
        obj["ksa_template"] = template
        scene.collection.objects.link(obj)
        return obj

    base = instance("Base", "Plain")
    base.location = (1, 2, 3)
    base.rotation_euler.z = .5
    base.scale = (2, 3, 4)

    hinge = bpy.data.objects.new("Hinge", None)
    scene.collection.objects.link(hinge)
    hinge.location = (4, 5, 6)
    hinge.rotation_mode = "QUATERNION"
    for frame, degrees in [(0, 0), (1, -10), (13, 80), (25, 170), (37, 260), (49, 350)]:
        hinge.rotation_quaternion = Quaternion((1, 0, 0), math.radians(degrees))
        hinge.keyframe_insert(data_path="rotation_quaternion", frame=frame)
    head = instance("Head", "Beam")
    head.parent = hinge
    head.location = (0, 1, 0)
    head.scale = (.5, 1.5, 2)
    scene.frame_set(0)
    bpy.ops.wm.save_as_mainfile(filepath=str(directory / "Assembly.blend"), relative_remap=False)

    (directory / "Legacy.xml").write_text('<Assets><PbrMaterial Id="Steel"/></Assets>')
    source = directory / "Parts.source.xml"
    source.write_text(SOURCE)
    return source


def create_variant_fixture(directory):
    scene = reset()
    canonical = bpy.data.collections.new("FixtureLens")
    preview = bpy.data.collections.new("FixtureRedLens")
    guard = bpy.data.collections.new("FixtureGuard")
    for collection in (canonical, preview, guard):
        scene.collection.children.link(collection)
    lens = tetrahedron(canonical.name, canonical, render=True)
    lens.modifiers.clear()
    lens.data.materials.append(bpy.data.materials.new("Clear"))
    red = lens.copy()
    red.name = preview.name
    preview.objects.link(red)
    red.material_slots[0].link = "OBJECT"
    red.material_slots[0].material = bpy.data.materials.new("Red")
    tetrahedron("FixtureGuard_Collision_A", guard)
    tetrahedron("FixtureGuard_Collision_B", guard).location.z = 3
    library = directory / "Library.blend"
    bpy.ops.wm.save_as_mainfile(filepath=str(library))

    scene = reset()
    names = ["FixtureLens", "FixtureRedLens", "FixtureGuard"]
    with bpy.data.libraries.load(str(library), link=True, relative=True) as (_, data):
        data.collections = names
    for collection, template in zip(data.collections, ("ClearLens", "RedLens", "Guard")):
        obj = bpy.data.objects.new(template, None)
        obj.instance_type = "COLLECTION"
        obj.instance_collection = collection
        collection.library.filepath = "//Library.blend"
        obj["ksa_key"] = template
        obj["ksa_template"] = template
        scene.collection.objects.link(obj)
    bpy.ops.wm.save_as_mainfile(filepath=str(directory / "Assembly.blend"), relative_remap=False)

    source = directory / "Parts.source.xml"
    source.write_text(VARIANT_SOURCE)
    return source


def read_glb(path):
    data = path.read_bytes()
    length = struct.unpack_from("<I", data, 12)[0]
    return json.loads(data[20:20 + length]), data[28 + length:]


def accessor(doc, payload, index, fmt):
    acc = doc["accessors"][index]
    view = doc["bufferViews"][acc["bufferView"]]
    start = view.get("byteOffset", 0) + acc.get("byteOffset", 0)
    return list(struct.iter_unpack(fmt, payload[start:start + view["byteLength"]]))


class BlenderPartTests(unittest.TestCase):
    def assert_vector(self, actual, expected, places=5):
        self.assertEqual(len(actual), len(expected))
        for a, b in zip(actual, expected):
            self.assertAlmostEqual(a, b, places=places)

    def test_linked_geometry_and_animation(self):
        with tempfile.TemporaryDirectory() as folder:
            directory = Path(folder)
            source = create_fixture(directory)
            output = directory / "assets"
            sources = {path.name: path.read_bytes() for path in directory.glob("*.blend")}
            run(source, output, "Parts.xml", False)
            run(source, output, "Parts.xml", True)
            xml_path = output / "Parts.xml"
            windows_xml = xml_path.read_bytes().replace(b"\n", b"\r\n")
            xml_path.write_bytes(windows_xml)
            run(source, output, "Parts.xml", True)
            run(source, output, "Parts.xml", False)
            self.assertEqual(xml_path.read_bytes(), windows_xml)
            self.assertEqual(sources, {path.name: path.read_bytes() for path in directory.glob("*.blend")})

            root = ET.parse(output / "Parts.xml").getroot()
            self.assertEqual(root.attrib, {})
            self.assertEqual(len(root.findall("MeshAtlas")), 2)
            model_refs = root.findall("SubPart/Components/PartModel/Mesh")
            self.assertEqual([ref.get("Ref") for ref in model_refs], ["FixtureBody"] * 2)
            self.assertEqual(root.find("SubPart/Components/Collider/Colliders/ConvexHull/Mesh").get("Ref"),
                             "FixtureBody_Collision")
            placements = root.find("Part/SubParts")
            base = placements.find("SubPart[@Key='Base']/Transform")
            head = placements.find("SubPart[@Key='Head']/Transform")
            for transform, tag, expected in (
                    (base, "Position", (3, 1, 2)), (base, "Rotation", (.5, 0, 0)),
                    (base, "Scale", (4, 2, 3)), (head, "Position", (6, 4, 6)),
                    (head, "Scale", (2, .5, 1.5))):
                self.assert_vector([float(transform.find(tag).get(axis)) for axis in "XYZ"], expected)

            doc, payload = read_glb(output / "Meshes/Fixture.glb")
            self.assertEqual([m["name"] for m in doc["meshes"]], ["FixtureBody", "FixtureBody_VM"])
            primitive, = doc["meshes"][0]["primitives"]
            attributes = primitive["attributes"]
            pos = doc["accessors"][attributes["POSITION"]]
            self.assert_vector(pos["min"], (.75, .25, .5))
            self.assert_vector(pos["max"], (3.75, 2.25, 2.5))
            self.assertEqual(doc["accessors"][primitive["indices"]]["count"], 24)
            for uv in accessor(doc, payload, attributes["TEXCOORD_0"], "<2f"):
                self.assert_vector(uv, (.125, .75))
            for normal in accessor(doc, payload, attributes["NORMAL"], "<3f"):
                self.assert_vector(normal, (0, 0, 1), places=3)
            collision, _ = read_glb(output / "Meshes/Fixture_Collision.glb")
            self.assertEqual([m["name"] for m in collision["meshes"]], ["FixtureBody_Collision"])

            clip, payload = read_glb(output / "Animations/Aim.glb")
            self.assertEqual([node["name"] for node in clip["nodes"]], ["Hinge", "Head"])
            self.assert_vector(clip["nodes"][0]["translation"], (6, 4, 5))
            self.assert_vector(clip["nodes"][1]["translation"], (0, 0, 1))
            self.assert_vector(clip["nodes"][1]["scale"], (2, .5, 1.5))
            animation, = clip["animations"]
            sampler, = animation["samplers"]
            self.assertEqual([row[0] for row in accessor(clip, payload, sampler["input"], "<f")],
                             [0, .5, 1, 1.5, 2])
            rotations = accessor(clip, payload, sampler["output"], "<4f")
            for degrees, (x, y, z, w) in zip((-10, 80, 170, 260, 350), rotations):
                angle = math.radians(degrees) / 2
                self.assert_vector((x, y, z, w), (0, math.sin(angle), 0, math.cos(angle)))

            # A stale artifact fails without overwriting it.
            (output / "Parts.xml").write_text("stale")
            with self.assertRaisesRegex(ValueError, "stale"):
                run(source, output, "Parts.xml", True)
            self.assertEqual((output / "Parts.xml").read_text(), "stale")

            # Even an output directory accidentally set to the art directory must
            # leave both the authored XML fragments and any other outputs untouched.
            fragment = directory / "Legacy.xml"
            fragment_content = fragment.read_bytes()
            with self.assertRaisesRegex(ValueError, "overwrite editable source"):
                run(source, directory, fragment.name, False)
            self.assertEqual(fragment.read_bytes(), fragment_content)
            self.assertFalse((directory / "Meshes").exists())
            self.assertFalse((directory / "Animations").exists())

            # A reused model key must describe identical geometry and render state.
            source.write_text(SOURCE.replace('<Material Ref="Steel"/></PartModel>\n      <Collider Key="Solid"/>\n      <Light',
                                             '<Material Ref="Other"/></PartModel>\n      <Collider Key="Solid"/>\n      <Light'))
            with self.assertRaisesRegex(ValueError, "conflicting definitions"):
                run(source, output, "Parts.xml", False)

    def test_material_previews_and_collider_only_subpart(self):
        with tempfile.TemporaryDirectory() as folder:
            directory = Path(folder)
            source = create_variant_fixture(directory)
            output = directory / "assets"
            library = directory / "Library.blend"
            authored = {path.name: path.read_bytes() for path in directory.glob("*.blend")}
            run(source, output, "Parts.xml", False)
            run(source, output, "Parts.xml", True)
            self.assertEqual(authored, {path.name: path.read_bytes() for path in directory.glob("*.blend")})

            root = ET.parse(output / "Parts.xml").getroot()
            for name, material in (("ClearLens", "Clear"), ("RedLens", "Red")):
                lens = root.find(f"SubPart[@Id='{name}']")
                self.assertEqual(lens.attrib, {"Id": name})
                model = lens.find("Components/PartModel")
                self.assertEqual(model.get("Key"), name + "Model")
                self.assertEqual(model.find("Mesh").get("Ref"), "FixtureLens")
                self.assertEqual(model.find("Material").get("Ref"), material)
            guard = root.find("SubPart[@Id='Guard']/Components")
            self.assertEqual([node.tag for node in guard], ["Collider"])
            hulls = ["FixtureGuard_Collision_A", "FixtureGuard_Collision_B"]
            self.assertEqual([mesh.get("Ref") for mesh in guard.findall("Collider/Colliders/ConvexHull/Mesh")], hulls)
            placements = root.find("Part/SubParts")
            self.assertEqual({node.get("Ref") for node in placements}, {"ClearLens", "RedLens", "Guard"})
            render, _ = read_glb(output / "Meshes/Fixture.glb")
            self.assertEqual([mesh["name"] for mesh in render["meshes"]], ["FixtureLens"])
            collision, _ = read_glb(output / "Meshes/Fixture_Collision.glb")
            self.assertEqual([mesh["name"] for mesh in collision["meshes"]], hulls)
            generated = {path: path.read_bytes() for path in output.rglob("*") if path.is_file()}

            # The Blender showcase retains each object's preview material when copying shared meshes.
            scene, _, _, _, _ = snapshot_part({"id": "FixturePart", "source": directory / "Assembly.blend"})
            self.assertEqual({obj.data.materials[0].name for obj in scene.objects}, {"Clear", "Red"})
            self.assertEqual(len(scene.objects), 2)

            # The preview selection and collider-only wrapper are explicit source contracts.
            for changed, message in (
                    (VARIANT_SOURCE.replace(' Preview="FixtureRedLens"', ''), "link the collection FixtureLens"),
                    (VARIANT_SOURCE.replace('Model="FixtureLens" Preview=', 'Preview='), "Preview requires Model"),
                    (VARIANT_SOURCE.replace('<Collider Key="FixtureGuardCollider"/>', ''), "one Collider"),
                    (VARIANT_SOURCE.replace('<Collider Key="FixtureGuardCollider"/>',
                                            '<PartModel Key="GuardModel"><Material Ref="Clear"/></PartModel>'),
                     "PartModel only if")):
                with self.subTest(message=message):
                    source.write_text(changed)
                    with self.assertRaisesRegex(ValueError, message):
                        run(source, output, "Parts.xml", False)
            source.write_text(VARIANT_SOURCE)

            def detach_mesh(obj):
                obj.data = obj.data.copy()

            def change_transform(obj):
                obj.location.z += .1

            def add_modifier(obj):
                obj.modifiers.new("Extra geometry", "ARRAY")

            for modify, message in ((detach_mesh, "share the Model mesh datablock"),
                                    (change_transform, "transform must match"),
                                    (add_modifier, "applied modifiers")):
                with self.subTest(message=message):
                    library.write_bytes(authored[library.name])
                    bpy.ops.wm.open_mainfile(filepath=str(library))
                    bpy.context.preferences.filepaths.save_version = 0
                    modify(bpy.data.objects["FixtureRedLens"])
                    bpy.ops.wm.save_as_mainfile(filepath=str(library))
                    with self.assertRaisesRegex(ValueError, message):
                        run(source, output, "Parts.xml", False)
            self.assertEqual(generated, {path: path.read_bytes() for path in output.rglob("*") if path.is_file()})


if __name__ == "__main__":
    unittest.main(argv=[__file__])
