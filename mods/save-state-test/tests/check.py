"""Check the staged part and, when supplied, the stock XML from the channels scenario."""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET


def check_stage(stage):
    root = ET.parse(stage / "SaveStateTest.xml").getroot()
    probe, = root.findall("Part")
    assert probe.get("Id") == "SaveStateTest_Probe"
    assert probe.get("Parent") == "CoreCommandC_Prefab_ProbeCoreSmallA"
    components = probe.find("Components")
    assert components.get("Modify") == "Extend"
    channel, = components.findall("SaveStateTestChannel")
    assert channel.attrib == {"Key": "Channel", "channel": "0"}


def check_save(path, expected):
    root = ET.parse(path).getroot()
    # Inspect the probe pair directly, even when other craft are present.
    pairs = []
    for part in root.iter("RootPartRef"):
        if part.get("InstanceOf") != "SaveStateTest_Probe":
            continue
        child = part.find("PartRef[@InstanceOf='SaveStateTest_Probe']")
        if child is None:
            continue
        pair = []
        for probe in (part, child):
            data, = probe.findall("SaveStateTestChannelData")
            assert data.get("InstanceOf") == "Channel"
            assert int(data.get("LocalInstanceId")) > 0
            pair.append(int(data.get("channel")))
        pairs.append(pair)
    assert expected in pairs, (path, pairs, expected)
    print(path.name, pairs)


if __name__ == "__main__":
    check_stage(Path(sys.argv[1]))
    if len(sys.argv) > 2:
        instance = Path(sys.argv[2])
        check_save(instance / "Vehicles/SST-Design/vehicle.xml", [3, 9])
        check_save(instance / "Saves/SST-Flight/universe.xml", [7, 0])
    print("Save State Test checks passed.")
