"""Offline checks for the XML to preview-scene converter. Run with unittest discovery here."""
import json
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

from part_scene import scene, transform


HERE = Path(__file__).resolve().parent
PACK = HERE.parents[1] / "mods/ooo-rovers/assets/OutOfOptionsRovers.xml"


class SceneTests(unittest.TestCase):
    def test_battery_matches_hand_written_scene(self):
        expected = json.loads((HERE / "battery.json").read_text())["models"][0]
        actual, = scene(PACK, "OutOfOptions_Rover_BatteryS")["models"]
        self.assertEqual(expected["mesh"], actual["mesh"])
        for path in ("glb", "diffuse", "normal", "orm"):
            self.assertEqual((HERE / expected[path]).resolve(), Path(actual[path]))

    def test_wheel_two_meshes_shared_material(self):
        wheel, hub = scene(PACK, "OutOfOptions_Rover_WheelChevron")["models"]
        self.assertNotEqual(wheel["mesh"], hub["mesh"])
        self.assertEqual([0, -0.05, 0], wheel["position"])
        for key in ("glb", "diffuse", "normal", "orm", "position"):
            self.assertEqual(wheel[key], hub[key])

    def test_transform(self):
        pose = transform(ET.fromstring('<SubPart><Transform><Rotation Z="1.5707963267948966"/>'
                                       '<Scale X="2" Y="2" Z="2"/></Transform></SubPart>'))
        self.assertEqual({"rotation": [0, 0, 90], "scale": 2}, pose)
        with self.assertRaises(ValueError):
            transform(ET.fromstring('<SubPart><Transform><Scale X="2" Y="2" Z="3"/></Transform></SubPart>'))

    def test_missing_part(self):
        with self.assertRaises(KeyError):
            scene(PACK, "MissingPart")
