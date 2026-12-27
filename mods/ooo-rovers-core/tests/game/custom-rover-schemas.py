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
    sidecar = (folder / "ooo-rovers-core.json").resolve()
    if folder != instance / "saves" / name or xml.parent != folder or sidecar.parent != folder:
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
    for element, key in [(motor, "motor"), (free, "wheel"), (nested, "nested")]:
        element.set("Schema", "99")
        element.set("Future", key)
        ET.SubElement(element, "Extension", Key=key)
    tree.write(xml, encoding="utf-8", xml_declaration=True)
    future = b'{ "schema": 99, "extra": [1,2,3] }\n'
    sidecar.write_bytes(future)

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
    assert sidecar.read_bytes() == future, "newer vehicle sidecar changed"
    saved = ET.parse(xml)
    for tag, key in [(motor.tag, "motor"), (free.tag, "wheel"), (nested.tag, "nested")]:
        parent = "SubPartRef" if key == "nested" else "PartRef"
        records = saved.findall(f".//{parent}/{tag}[@Future='{key}']")
        assert len(records) == 1 and records[0].get("Schema") == "99", key
        assert records[0].find("Extension").get("Key") == key, key
    print(f"PASS: old settings, newer part and sub-part XML, newer vehicle sidecar in {name}")


if __name__ == "__main__":
    main()
