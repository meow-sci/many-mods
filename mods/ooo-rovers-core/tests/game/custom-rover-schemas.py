"""Run after custom-rover-saves in a dedicated, running harness instance.

Exercise mixed XML versions and directory replacement on a new copy of the game.
"""
import argparse
from pathlib import Path
import json
import subprocess
import uuid
import xml.etree.ElementTree as ET


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--instance", required=True)
    args = parser.parse_args()
    instances = Path(".harness/instances").resolve()
    instance = (instances / args.instance).resolve()
    if instance.parent != instances or not instance.is_dir():
        raise ValueError("select an existing harness instance by name")

    def call(method, **params):
        result = subprocess.run(
            ["dotnet", "harness/artifacts/bin/ksa-agent.dll", "--instance", args.instance,
             "call", method, "--params", json.dumps(params), "--timeout-ms", "180000"],
            capture_output=True, text=True, encoding="utf-8",
        )
        reply = json.loads(result.stdout)
        if result.returncode or not reply["ok"]:
            raise RuntimeError(f"{method}: {reply.get('error', result.stderr)}")
        return reply["result"]

    call("game.load", name="pg-custom-rovers")
    call("bridge.wait", frames=30)
    name = "pg-schema-" + uuid.uuid4().hex[:12]
    folder = Path(call("game.save", name=name)["folder"]).resolve()
    xml = (folder / "universe.xml").resolve()
    if folder != instance / "saves" / name or xml.parent != folder:
        raise RuntimeError(f"refusing to edit unexpected fixture paths under {folder}")

    tree = ET.parse(xml)
    copy = tree.find(".//Vehicle[@Id='BajaCopy']")
    motor, governor = copy.findall(".//OutOfOptionsMotorSettings")
    cap, free = copy.findall(".//OutOfOptionsWheelSettings")
    governor.set("Schema", "1")  # governor and ramp only, even with a stray boost field
    cap.set("Schema", "1")
    del cap.attrib["SteeringRatePercent"]
    # Also exercise the sub-parts KSA writes inline instead of recursively.
    stator = copy.find(".//PartRef[OutOfOptionsMotorSettings]/SubPartRef")
    nested = ET.SubElement(stator, motor.tag, InstanceOf=motor.tag)
    runtime = copy.find("RootPartRef/OutOfOptionsRoverState")
    core = copy.find(".//PartRef[@InstanceOf='OutOfOptions_Rover_CoreM']")
    defaults = ET.SubElement(core, "OutOfOptionsRoverDefaults", InstanceOf="OutOfOptionsRoverDefaults")
    ET.SubElement(defaults, "Controls", DriveMode="Sticky", NewSetting="set")
    runtime.find("Controls").set("NewSetting", "set")
    records = [(motor, "motor"), (free, "wheel"), (nested, "nested"), (runtime, "runtime"), (defaults, "defaults")]
    for element, key in records:
        element.set("Schema", "99")
        element.set("Future", key)
        ET.SubElement(element, "Extension", Key=key)
    # The native writer rounds numeric attributes. Exercise full float precision on a supported
    # vehicle, plus an invalid field and an incompatible pose that must not discard its controls.
    live = ".//Vehicle[@Id='WeaponRover']/RootPartRef/OutOfOptionsRoverState"
    controls = tree.find(live + "/Controls")
    controls.set("DriveMode", "Sticky")
    controls.set("SteeringLevel", "bad")
    controls.find("SpeedLimit").text = "4.123456"
    tree.find(live + "/Flight/SetSpeed").text = "3.98547"
    tree.find(live + "/Flight/Pose").set("Layout", "different-rig")
    tree.write(xml, encoding="utf-8", xml_declaration=True)

    call("game.load", name=name)
    call("bridge.wait", frames=30)
    motors = call("rover.motorSettings", id="BajaCopy")["motors"]
    controls = call("rover.wheelControls", id="BajaCopy")
    wheels = controls["wheels"]
    assert motors[0]["stallTorque"] == motors[0]["ratedTorque"], motors[0]
    assert motors[1]["rpmScale"] == 1 and motors[1]["cruise"] == 8 and motors[1]["speedChange"] == 1.75, motors[1]
    assert wheels[0]["torquePercent"] == 36 and wheels[0]["steeringRatePercent"] == 100, wheels[0]
    assert wheels[2]["mode"] == "Drive" and controls["driveMode"] == "Car", controls

    call("game.save", name=name)
    assert not (folder / "ooo-rovers-core.json").exists()
    saved = ET.parse(xml)
    assert saved.findtext(live + "/Controls/SpeedLimit") == "4.123456"
    assert saved.findtext(live + "/Flight/SetSpeed") == "3.98547"
    assert saved.find(live + "/Controls").get("SteeringLevel") == "2"
    assert saved.find(live + "/Flight/Pose").get("Layout") != "different-rig"
    for element, key in records:
        parent = {"nested": "SubPartRef", "runtime": "RootPartRef"}.get(key, "PartRef")
        found = saved.findall(f".//{parent}/{element.tag}[@Future='{key}']")
        assert len(found) == 1 and found[0].get("Schema") == "99", key
        assert found[0].find("Extension").get("Key") == key, key
        if key in ("runtime", "defaults"):
            assert found[0].find("Controls").get("NewSetting") == "set"
    print(f"PASS: old settings, future part, sub-part, core and vehicle XML in {name}")


if __name__ == "__main__":
    main()
