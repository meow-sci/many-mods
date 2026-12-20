"""Offline checks for the XML to preview-scene converter. Run with unittest discovery here."""
import json
import tempfile
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

from lighting_demo import generate, place
from part_scene import emitter, glb_json, scene, transform


HERE = Path(__file__).resolve().parent
PACK = HERE.parents[1] / "mods/ooo-rovers/assets/OutOfOptionsRovers.xml"
LAMPS = HERE.parents[1] / "mods/ooo-electrics/assets/RoverLights.xml"
FACILITY = HERE.parents[1] / "mods/ooo-launch-complex/assets"


class SceneTests(unittest.TestCase):
    def test_battery_matches_hand_written_scene(self):
        expected = json.loads((HERE / "battery.json").read_text())["models"][0]
        models = scene(PACK, "OutOfOptions_Rover_BatteryS")["models"]
        actual, = [model for model in models if model["mesh"] == expected["mesh"]]
        bolts = [model for model in models if model["mesh"] == "OutOfOptions_Rover_Visual_HexHead304"]
        self.assertEqual(18, len(bolts))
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
        stretched = transform(ET.fromstring('<SubPart><Transform><Scale X="2" Y="2" Z="3"/></Transform></SubPart>'))
        self.assertEqual({"scale": [2, 2, 3]}, stretched)
        with self.assertRaises(ValueError):
            transform(ET.fromstring('<SubPart><Transform><Scale X="2" Y="-2" Z="3"/></Transform></SubPart>'))

    def test_missing_part(self):
        with self.assertRaises(KeyError):
            scene(PACK, "MissingPart")

    def test_projector_animation_mounts(self):
        lamps = place(scene(LAMPS, "RoverLights_LightTwin"), (1, 2, 3))
        left, right = lamps["lights"]
        self.assertEqual("Spot", left["type"])
        self.assertAlmostEqual(8, left["innerAngle"], places=4)
        self.assertAlmostEqual(18, right["outerAngle"], places=4)
        for light in lamps["lights"]:
            mount = light["mount"]
            self.assertIn("animation", mount)
            self.assertEqual((1, 2, 3), mount["parent"]["position"])
            head, = [m for m in lamps["models"] if m["key"] == mount["key"]]
            self.assertTrue(mount.items() <= head.items())
        for draw in lamps["models"]:
            self.assertEqual(draw["key"].startswith(("Head", "BoltHead", "Cooler", "Spacer", "Plate")), "animation" in draw)

    def test_explicit_rgb_and_pose(self):
        light = emitter(ET.fromstring('<Light><Type>Point</Type><Color R=".8" G=".4" B="0"/>'
                                      '<Range Value=".35"/><Intensity Value="0.9"/></Light>'), {"key": "Panel"})
        self.assertEqual({"type": "Point", "color": [.8, .4, 0], "range": .35, "intensity": .9,
                          "mount": {"key": "Panel"}}, light)
        with self.assertRaises(ValueError):
            emitter(ET.fromstring('<Light><Color Name="Amber"/></Light>'), {})
        rounded = transform(ET.fromstring('<SubPart><Transform><Scale X="1" Y="1.0000001" Z="1"/></Transform></SubPart>'))
        self.assertEqual({"scale": 1}, rounded)

    def test_facility_glass(self):
        glass, = scene(FACILITY / "PreGameComplex_Science.xml", "PreGameComplex_Prop_Glassware",
                       FACILITY / "PreGameComplex_Materials.xml")["models"]
        self.assertEqual("static", glass["renderer"])
        self.assertEqual(glass["thinFilm"], glass["alpha"])
        self.assertFalse(glass["shadowCaster"])

    def test_lighting_study(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            generate(LAMPS, root)
            wall = json.loads((root / "wall.json").read_text())
            self.assertEqual("Spot", wall["lights"][0]["type"])
            box = glb_json(Path(wall["models"][-1]["glb"]))
            self.assertEqual([24, 24, 24, 36], [a["count"] for a in box["accessors"]])
            self.assertEqual(6, len(json.loads((root / "poses.json").read_text())["shots"]))
