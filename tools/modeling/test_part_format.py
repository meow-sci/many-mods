"""Fast tests of the portable XML and binary GLB helpers."""

import json
import struct
import tempfile
import unittest
from pathlib import Path
import xml.etree.ElementTree as ET

from part_format import Glb, placement, relative_path, source_assets, validate_ids, validate_output_paths


class PartFormatTests(unittest.TestCase):
    def test_path(self):
        self.assertEqual(relative_path("Meshes/A.glb", "test").as_posix(), "Meshes/A.glb")
        for value in ("../A.glb", "/A.glb", "C:/A.glb", "Meshes\\A.glb", ""):
            with self.subTest(value=value), self.assertRaises(ValueError):
                relative_path(value, "test")

    def test_native_source_fragment(self):
        with tempfile.TemporaryDirectory() as folder:
            directory = Path(folder)
            (directory / "legacy.xml").write_text('<Assets><Texture Id="Legacy" /></Assets>')
            main = directory / "parts.source.xml"
            main.write_text('<Assets><Include Path="legacy.xml" /><Part Id="New" /></Assets>')
            root, source_paths = source_assets(main)
            self.assertEqual([node.get("Id") for node in root], ["Legacy", "New"])
            self.assertEqual(source_paths, {main.resolve(), (directory / "legacy.xml").resolve()})
            (directory / "legacy.xml").write_text('<Assets><SubPart Id="Legacy" Preview="Alternate"/></Assets>')
            with self.assertRaisesRegex(ValueError, "included fragments must use native KSA XML"):
                source_assets(main)

    def test_output_cannot_overwrite_sources(self):
        with tempfile.TemporaryDirectory() as folder:
            directory = Path(folder).resolve()
            paths = {directory / name for name in ("Parts.source.xml", "Library.blend", "Assembly.blend")}
            validate_output_paths(directory, ["Parts.xml", "Meshes/Library.glb"], paths)
            for source in paths:
                with self.subTest(source=source), self.assertRaisesRegex(ValueError, "overwrite editable source"):
                    validate_output_paths(directory, [source.name], paths)

    def test_reused_model_keys(self):
        root = ET.fromstring("""
            <Assets>
              <SubPart Id="A"><Components><PartModel Key="Shared">
                <Mesh Ref="M" /><Material Ref="Steel" /></PartModel></Components></SubPart>
              <SubPart Id="B"><Components><PartModel Key="Shared">
                <Material Ref="Steel" /><Mesh Ref="M" /></PartModel></Components></SubPart>
            </Assets>""")
        self.assertEqual(validate_ids(root), {"A", "B"})
        root[1].find("Components/PartModel/Material").set("Ref", "Painted")
        with self.assertRaisesRegex(ValueError, "conflicting definitions"):
            validate_ids(root)

    def test_typed_native_ids(self):
        root = ET.fromstring('<Assets><Part Id="Body"/><PbrMaterial Id="Body"/></Assets>')
        self.assertEqual(validate_ids(root), {'Body'})
        ET.SubElement(root, 'Part', Id='Body')
        with self.assertRaisesRegex(ValueError, 'Duplicate Part asset ID'):
            validate_ids(root)

    def test_xml_placement(self):
        node = placement("Body", "A", ((0, 1, 2), (0, 0, 0), (1, 2, 1)))
        self.assertEqual(node.attrib, {"Key": "Body", "Ref": "A"})
        self.assertEqual(node.find("Transform/Position").attrib, {"X": "0", "Y": "1", "Z": "2"})
        self.assertIsNone(node.find("Transform/Rotation"))
        self.assertEqual(node.find("Transform/Scale").attrib, {"X": "1", "Y": "2", "Z": "1"})

    def test_mesh_primitive(self):
        glb = Glb()
        glb.mesh("A", [(0, 0, 0, 0, 0, 1, 0, 0), (1, 0, 0, 0, 0, 1, 1, 0),
                       (0, 1, 0, 0, 0, 1, 0, 1)], [0, 1, 2])
        result = glb.bytes()
        magic, version, total, length, kind = struct.unpack_from("<4sIII4s", result)
        self.assertEqual((magic, version, total, kind), (b"glTF", 2, len(result), b"JSON"))
        doc = json.loads(result[20:20 + length])
        primitive, = doc["meshes"][0]["primitives"]
        self.assertEqual(set(primitive["attributes"]), {"POSITION", "NORMAL", "TEXCOORD_0"})
        index = doc["accessors"][primitive["indices"]]
        view = doc["bufferViews"][index["bufferView"]]
        offset = 28 + length + view["byteOffset"]
        self.assertEqual(struct.unpack_from("<3I", result, offset), (0, 1, 2))
        self.assertEqual(doc["buffers"][0]["byteLength"], len(result) - 28 - length)
        self.assertEqual(result, glb.bytes())


if __name__ == "__main__":
    unittest.main()
