"""Generate stock fixtures with explicit independent part/placement expectations.

The harness consumes JSON. Keep its repetitive reflection steps reproducible by
running this script after editing the expected layouts or test coverage.
"""
import json
import math
from pathlib import Path


SCENARIOS = Path(__file__).resolve().parent / "scenarios"
DIMS = json.loads((SCENARIOS.parents[2] / "art/dims.json").read_text(encoding="utf-8"))["parts"]
PARTS = "KSA.Program.ControlledVehicle.Parts"
CONSUMERS = PARTS + ".PowerConsumers"
LIGHTS = PARTS + '.Modules._typeListsByType["@KSA.LightModule"]'
AIM = PARTS + '.Modules._typeListsByType["@KSA.KeyframeAnimationModule"]'
WARM = (1, .417266, .100008)
BARS = (("LightPod", 1), ("LightTwin", 2), ("LightFloodS", 4), ("LightFlood", 6), ("LightBar8", 8))
COLORS = {
    "Amber": (1, .25, .015), "Red": (1, .018, .008), "Green": (.025, 1, .045),
    "Blue": (.02, .19, 1), "White": WARM,
}
STRIPS = (("LightAmber", "Amber", -.30, -.30), ("LightRed", "Red", 0, -.30),
          ("LightStripGreen", "Green", .30, -.30), ("LightStripBlue", "Blue", -.15, -.08),
          ("LightStripS", "White", .15, -.08))


class Scenario:
    def __init__(self, name, description):
        self.name = name
        self.description = description
        self.steps = []

    def call(self, command, save=None, **params):
        step = {"call": command}
        if params:
            step["params"] = params
        if save:
            step["save"] = save
        self.steps.append(step)

    def expect(self, path, value, tolerance=None):
        expectation = {"path": path}
        if tolerance is None:
            expectation["equals"] = value
        else:
            expectation.update(min=round(value-tolerance, 7), max=round(value+tolerance, 7))
        self.steps.append({"expect": expectation})

    def get(self, path, value, tolerance=None):
        self.call("reflect.get", "reading", path=path)
        self.expect("reading.value", value, tolerance)

    def vector(self, path, values, tolerance):
        self.call("reflect.get", "reading", path=path)
        for key, value in values.items():
            self.expect("reading.value." + key, value, tolerance)

    def wait(self, frames=18):
        self.call("bridge.wait", frames=frames)

    def shot(self, name):
        self.steps.append({"shot": name})

    def stock_panel(self, location=None):
        self.call("bridge.rescan")
        self.call("time.set", speed=1)
        self.call("ui.set", visible=True)
        self.call("editor.open", "empty", **({"location": location} if location else {}))
        self.expect("empty.parts", 0)
        self.wait()
        self.call("editor.place", "cube", template="CoreStructuralA_Prefab_StrutCubeNode1W1WA")
        self.call("editor.place", "battery", template="CoreElectricalA_Prefab_InlineBattery2WBankV1A",
                  parent="${cube.id}", connector="_connector157", mount="_connector15")
        self.call("editor.place", "panel", template="CoreStructuralA_Prefab_PanelFA",
                  parent="${cube.id}", connector="_connector159", mount="_connector71")

    def place(self, name, y, z):
        self.call("editor.place", "placed", template="RoverLights_" + name, parent="${panel.id}",
                  face="+x", x=.57, y=y, z=z)
        self.expect("placed.kind", "FaceSnap")

    def launch(self, count):
        self.call("editor.parts", "assembly")
        self.expect("assembly.trees.0.count", count+3)
        self.steps.append({"expect": {"path": "assembly.trees.1", "exists": False}})
        self.call("editor.exit", launch=True)
        self.steps.append({"sleep": 3})
        self.call("editor.state", "flight")
        self.expect("flight.open", False)

    def switch(self, index, on):
        self.call("reflect.call", path=f"{CONSUMERS}._modules[{index}]", method="SetLightIsActive", args=[on])

    def watts(self, index, power):
        self.get(f"{CONSUMERS}._states[{index}].Consumed._value", power, .001)

    def light(self, index, active):
        self.get(f"{LIGHTS}[{index}].IsActive", active)

    def color(self, index, rgb):
        self.vector(f"{LIGHTS}[{index}].Template.ColorRgb", dict(zip("RGB", rgb)), .00005)

    def write(self):
        # One JSON object per step keeps the generated scenario easy to scan and diff.
        header = json.dumps({"name": self.name, "description": self.description}, indent=2)[:-2]
        steps = ",\n".join("    " + json.dumps(step, separators=(",", ":")) for step in self.steps)
        (SCENARIOS / f"{self.name}.json").write_text(header + ',\n  "steps": [\n' + steps + '\n  ]\n}\n',
                                                       encoding="utf-8")


def fixed_lights():
    test = Scenario("stock-lights", "Mount and power the ten fixed marker variants (five strips and five round markers) on one stock panel.")
    test.stock_panel()
    fixtures = [(name, y, z, 1, COLORS[color]) for name, color, y, z in STRIPS]
    fixtures.extend(("LightButton"+color, round(-.36+.18*i, 2), .22, .6, rgb)
                    for i, (color, rgb) in enumerate(COLORS.items()))
    for name, y, z, _, _ in fixtures:
        test.place(name, y, z)
    test.launch(len(fixtures))
    test.get(CONSUMERS+".NumModules", len(fixtures))
    test.get(LIGHTS+".NumModules", len(fixtures))
    for i, (name, _, _, _, rgb) in enumerate(fixtures):
        test.get(f"{CONSUMERS}._modules[{i}].Parent.Template.Id", "RoverLights_"+name)
        for j, piece in enumerate(DIMS[name]["subparts"]):
            template = piece.get("template", f"RoverLights_{name}_{piece['name']}")
            path = f"{CONSUMERS}._modules[{i}].Parent._subParts[{j}]"
            test.get(path+".Template.Id", template)
            if piece["name"].startswith("Bolt"):
                test.vector(path+".Scale", dict(zip("XYZ", piece["scale"])), .0001)
        lens = next(piece for piece in DIMS[name]["subparts"] if piece["name"] == "Lens")
        test.get(f"{LIGHTS}[{i}].Parent.FullPart.Template.Id", "RoverLights_"+name)
        test.get(f"{LIGHTS}[{i}].Parent.Template.Id", lens.get("template", f"RoverLights_{name}_Lens"))
        test.get(f"{LIGHTS}[{i}].Template.Type", "Point")
        test.get(f"{LIGHTS}[{i}].Template.Range.Value", .35 if i < len(STRIPS) else .28, .00005)
        test.get(f"{LIGHTS}[{i}].Template.Intensity.Value", .35 if i < len(STRIPS) else .25, .00005)
        test.color(i, rgb)
    test.call("ui.set", visible=False)
    test.call("camera.orbit", frame="Surface", azimuth=90, elevation=-82, distance=2.73)
    test.wait()
    test.shot("off")
    states = [(f"strip-{color.lower()}", {i}) for i, (_, color, _, _) in enumerate(STRIPS)]
    states += [("strips", set(range(len(STRIPS)))), ("round-markers", set(range(len(STRIPS), len(fixtures)))),
               ("all", set(range(len(fixtures)))), ("off-again", set())]
    for shot, active in states:
        for i in range(len(fixtures)):
            test.switch(i, i in active)
        test.wait()
        for i, (_, _, _, power, _) in enumerate(fixtures):
            test.watts(i, power if i in active else 0)
            test.light(i, i in active)
        test.shot(shot)
    test.call("ui.set", visible=True)
    test.write()


def marker_night():
    test = Scenario("marker-night", "After stock-lights on the same fixture, compare all five strip colors and all five round marker colors in darkness.")
    names = [name for name, *_ in STRIPS] + ["LightButton"+color for color in COLORS]
    test.get(CONSUMERS+".NumModules", len(names))
    for i, name in enumerate(names):
        test.get(f"{CONSUMERS}._modules[{i}].Parent.Template.Id", "RoverLights_"+name)
    test.call("time.advance", seconds=36000, speed=60000)
    test.steps[-1]["timeoutMs"] = 60000
    test.call("time.set", speed=1)
    test.call("ui.set", visible=False)
    test.call("camera.orbit", frame="Surface", azimuth=90, elevation=-82, distance=2.73)
    test.wait(30)
    test.shot("marker-night-off")
    for shot, active in (("marker-night-strips", set(range(len(STRIPS)))),
                         ("marker-night-round", set(range(len(STRIPS), len(names)))),
                         ("marker-night-off-again", set())):
        for i in range(len(names)):
            test.switch(i, i in active)
        test.wait(30)
        for i in range(len(names)):
            test.light(i, i in active)
        test.shot(shot)
    test.call("ui.set", visible=True)
    test.write()


def moving_layout(name, count):
    """Native subparts are sorted by name, including the stationary Base."""
    pieces = {"Base": (None, None), "BracketLeft": ("Bracket", None), "BracketRight": ("Bracket", None),
              "PivotLeft": ("Pivot", None), "PivotRight": ("Pivot", None)}
    for i in range(count):
        suffix = "" if count == 1 else f"{i+1:02}"
        y = .125*(i-(count-1)/2)
        variant = "Left" if i == 0 else "Right" if i == count-1 else "Center"
        pieces["Head"+suffix] = ("LightPod_Head" if count == 1 else "Projector_Bar"+variant, y)
        pieces["Cooler"+suffix] = ("Projector_Cooler", y)
        key = f"Plate{i+1:02}"
        pieces[key] = ("OopsPlacardPart", next(piece for piece in DIMS[name]["subparts"] if piece["name"] == key))
        if i < count-1:
            pieces["Spacer"+suffix] = ("Projector_Spacer", y+.0625)
    # The hex-head bolt positions and rotations are specified by the authored dimensions
    # and statically validated by check-parts.py. Keep explicit key and count expectations
    # here while using those documented offsets for the native pose checks.
    bolts = {piece["name"]: piece for piece in DIMS[name]["subparts"] if piece["name"].startswith("Bolt")}
    expected_bolts = {f"BoltPivot{side}" for side in ("Left", "Right")} | {
        f"BoltFoot{side}{i:02}" for side in ("Left", "Right") for i in (1, 2)} | {
        f"BoltHead{i+1:02}Plate{j:02}" for i in range(count) for j in range(1, 5)}
    assert bolts.keys() == expected_bolts, f"{name}: unexpected bolt layout"
    return sorted({**pieces, **{key: ("Bolt", piece) for key, piece in bolts.items()}}.items())


def rotate_xyz(vector, rotation):
    x, y, z = vector
    sx, sy, sz = (math.sin(angle) for angle in rotation)
    cx, cy, cz = (math.cos(angle) for angle in rotation)
    y, z = cx*y-sx*z, sx*y+cx*z
    x, z = cy*x+sy*z, -sy*x+cy*z
    return (cz*x-sz*y, sz*x+cz*y, z)


def modular_lights():
    test = Scenario("modular-lights", "Mount all five modular assemblies on separate rows; verify all native beams, "
                    "one switch per bar, shared subpart templates and full-circle motion of every optical and cooling component.")
    test.stock_panel()
    for i, (name, _) in enumerate(BARS):
        test.place(name, 0, round(-.36+.18*i, 2))
    test.launch(len(BARS))
    test.get(CONSUMERS+".NumModules", len(BARS))
    test.get(AIM+".NumModules", len(BARS))
    test.get(LIGHTS+".NumModules", sum(count for _, count in BARS))
    beam_owners = []
    moving = []
    stationary_bolts = []
    for i, (name, count) in enumerate(BARS):
        test.get(f"{CONSUMERS}._modules[{i}].Parent.Template.Id", "RoverLights_"+name)
        test.get(f"{AIM}[{i}].Parent.Template.Id", "RoverLights_"+name)
        for j, (key, (template, y)) in enumerate(moving_layout(name, count)):
            path = f"{AIM}[{i}].Parent._subParts[{j}]"
            test.get(path+".Template.Id", "RoverLights_"+(template or name+"_Base"))
            if key.startswith("Bolt"):
                test.vector(path+".Scale", dict(zip("XYZ", y["scale"])), .0001)
                if key.startswith("BoltHead"):
                    moving.append((path, y))
                else:
                    stationary_bolts.append((path, y))
            elif y is not None:
                moving.append((path, y))
            if key.startswith("Head"):
                beam_owners.append((i, name, template))
    for index, (_, name, template) in enumerate(beam_owners):
        test.get(f"{LIGHTS}[{index}].Parent.FullPart.Template.Id", "RoverLights_"+name)
        test.get(f"{LIGHTS}[{index}].Parent.Template.Id", "RoverLights_"+template)
        test.color(index, WARM)
        test.light(index, False)
    test.call("ui.set", visible=False)
    test.call("camera.orbit", frame="Surface", azimuth=90, elevation=-82, distance=2.73)
    test.wait()
    test.shot("factory-aim")
    test.call("camera.orbit", frame="Surface", azimuth=135, elevation=-55, distance=2.85)
    test.wait()
    test.shot("daylight-oblique")
    test.call("camera.orbit", frame="Surface", azimuth=90, elevation=-82, distance=2.73)
    test.wait()
    for i, (name, _) in enumerate(BARS):
        test.switch(i, True)
        test.wait()
        for j, (_, count) in enumerate(BARS):
            test.watts(j, count*7 if i == j else 0)
        for index, (owner, _, _) in enumerate(beam_owners):
            test.light(index, owner == i)
        test.shot(name+"-on")
        test.switch(i, False)
        test.wait(8)

    for tag, goal, angle in (("home", 0, -10), ("quarter", .5, 80), ("half", 1, 170),
                             ("three-quarter", 1.5, -100), ("end", 2, -10), ("level", 1/18, 0)):
        if goal:
            for i in range(len(BARS)):
                test.call("reflect.set", path=f"{AIM}[{i}].TimeGoal", value=goal)
            # KSA advances the animation on simulation frames. A slow render frame
            # rate can provide fewer than 60 updates during two wall-clock seconds.
            test.call("bridge.wait", frames=90, seconds=2.3)
        radians = math.radians(angle)/2
        for path, y in moving:
            if isinstance(y, dict):
                # A bolt or placard is off-axis and rotates around the common hinge along with its
                # owning projector. Compare its transformed pivot and head-face normal.
                pivot = y["pivot"]
                hinge_rotation = (0, 2*radians, 0)
                position = rotate_xyz((pivot[0]-.072, pivot[1], pivot[2]), hinge_rotation)
                test.vector(path+".PositionParentAsmb", dict(zip("XYZ", (position[0]+.072, *position[1:]))), .0001)
                normal = rotate_xyz(rotate_xyz((1, 0, 0), y.get("rotation", (0, 0, 0))), hinge_rotation)
                # LightBolt's source +Z becomes native +X. Rotating the unit normal
                # avoids the sign ambiguity of equivalent quaternions at 180 degrees.
                normal_path = "Brutal.Numerics.double3.Transform(" + ",".join(json.dumps("@"+p) for p in (
                    "Brutal.Numerics.double3.UnitX", path+".Asmb2ParentAsmb")) + ")"
                test.vector(normal_path, dict(zip("XYZ", normal)), .001)
            else:
                test.vector(path+".Asmb2ParentAsmb", {"X": 0, "Y": math.sin(radians), "Z": 0,
                                                      "W": math.cos(radians)}, .001)
                test.vector(path+".PositionParentAsmb", {"X": .072, "Y": y, "Z": 0}, .0001)
        if tag in ("home", "quarter", "end", "level"):
            for path, piece in stationary_bolts:
                test.vector(path+".PositionParentAsmb", dict(zip("XYZ", piece["pivot"])), .0001)
                normal_path = "Brutal.Numerics.double3.Transform(" + ",".join(json.dumps("@"+p) for p in (
                    "Brutal.Numerics.double3.UnitX", path+".Asmb2ParentAsmb")) + ")"
                normal = rotate_xyz((1, 0, 0), piece.get("rotation", (0, 0, 0)))
                test.vector(normal_path, dict(zip("XYZ", normal)), .001)
        # LightModule starts each native beam along +X in its template rotation, then
        # applies the owning head's animated transform. Evaluate the same operations
        # in part space so the result is independent of the vehicle's world attitude.
        for index, (_, _, template) in enumerate(beam_owners):
            path = f"{LIGHTS}[{index}]"
            rotation = "Brutal.Numerics.doubleQuat.Multiply(" + ",".join(json.dumps("@"+p) for p in (
                path+".Parent.Asmb2ParentAsmb", path+".Template.Transform.RotationValue")) + ")"
            direction = "Brutal.Numerics.double3.Transform(" + ",".join(json.dumps("@"+p) for p in (
                "Brutal.Numerics.double3.UnitX", rotation)) + ")"
            spread = math.radians(-6 if template.endswith("Left") else 6 if template.endswith("Right") else 0)
            test.vector(direction, {"X": math.sin(2*radians)*math.cos(spread),
                                    "Y": math.sin(spread),
                                    "Z": math.cos(2*radians)*math.cos(spread)}, .001)
        test.shot("aim-"+tag)
    for i in range(len(BARS)):
        test.watts(i, 0)
    for index in range(len(beam_owners)):
        test.light(index, False)
    test.call("ui.set", visible=True)
    test.write()


if __name__ == "__main__":
    fixed_lights()
    marker_night()
    modular_lights()
