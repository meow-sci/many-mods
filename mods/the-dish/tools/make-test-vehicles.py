#!/usr/bin/env python3
"""Writes the designs of tests/game/vehicles:

  dish-alone      The Dish as the root part, nothing else.
  dish-on-rocket  the game's own default "Rocket" with its nose (tank, parachutes, docking port) taken off and The Dish
                  stacked on the crew capsule instead.
  dish-pair       two of them foot to foot, the second at half size and upside down.
  relay-probe     a stock large probe core, to be relayed for.
  small-alone     the 2 m Dish as the root part, nothing else.
  small-on-rocket the 2 m Dish on the default Rocket, where dish-on-rocket has the full-size one.

Run: python make-test-vehicles.py <KSA>/Content/Core   (the game's content folder; only the Rocket design is read)
"""
import copy
import pathlib
import sys
import xml.etree.ElementTree as ET

GAME_VERSION = "v2026.12.7.6067"
OUT = pathlib.Path(__file__).resolve().parents[1] / "tests" / "game" / "vehicles"
DISH = "TheDish_Prefab_ParkesTelescope"
DISH_SUBPARTS = ["TheDish_Subpart_" + s
                 for s in ("Tower", "Turret", "Hub", "Reflector", "BackStructure", "FocusCabin")]
SMALL = "TheDish_Prefab_ParkesTelescopeSmall"
SMALL_SUBPARTS = DISH_SUBPARTS[:-1] + ["TheDish_Subpart_FocusCabinSmall"]
PROBE = "CoreCommandC_Prefab_ProbeCoreLargeA"
PROBE_SUBPARTS = ["CoreSurfacesB_Subpart_TrussEFoilA", "CoreElectricalA_Subpart_RadialBatteryACaseA",
                  "CoreElectricalA_Subpart_RadialBatteryACaseA"]
POD_TOP = 1.0325  # the capsule's top connector, above its origin (Core/CoreCommandAAssets.xml)


def part(tag, part_id, first_id, position, sub_parts, rotation=(0, 0, 0), scale=1):
    e = ET.Element(tag, InstanceOf=part_id, LocalInstanceId=str(first_id), Stage="0")
    transform = ET.SubElement(e, "Transform")
    for name, values in (("Position", position), ("Rotation", rotation), ("Scale", (scale,) * 3)):
        ET.SubElement(transform, name, X=f"{values[0]:.9g}", Y=f"{values[1]:.9g}", Z=f"{values[2]:.9g}")
    subs = [ET.Element("SubPartRef", InstanceOf=s, LocalInstanceId=str(first_id + 1 + i), Stage="0")
            for i, s in enumerate(sub_parts)]
    return e, subs


def write(name, root_part, extra=()):
    root = ET.Element("VehicleSaveData", Id=name, ActiveSequence="0")
    root.append(root_part)
    for e in extra:
        root.append(e)
    ET.indent(root, "  ")
    folder = OUT / name
    folder.mkdir(parents=True, exist_ok=True)
    text = '<?xml version="1.0" encoding="utf-8"?>\n' + ET.tostring(root, encoding="unicode") + "\n"
    (folder / "vehicle.xml").write_text(text, encoding="utf-8", newline="\n")
    (folder / "meta.toml").write_text(
        f'name = "{name}"\ncreated = 2026-12-11T00:00:00\nupdated = 2026-12-11T00:00:00\n'
        f'version = "{GAME_VERSION}"\nsystems = [ "Sol", ]\n', encoding="utf-8", newline="\n")
    print(f"{folder}: {sum(1 for _ in root.iter('PartRef')) + 1} parts")


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    rocket = ET.parse(pathlib.Path(sys.argv[1]) / "defaultvehicles" / "Rocket" / "vehicle.xml").getroot()

    dish, subs = part("RootPartRef", DISH, 1, (0, 0, 0), DISH_SUBPARTS)
    dish.extend(subs)
    write("dish-alone", dish)

    dish, subs = part("RootPartRef", SMALL, 1, (0, 0, 0), SMALL_SUBPARTS)
    dish.extend(subs)
    write("small-alone", dish)

    dish, subs = part("RootPartRef", DISH, 1, (0, 0, 0), DISH_SUBPARTS)
    other, other_subs = part("PartRef", DISH, 8, (0, 0, 0), DISH_SUBPARTS, rotation=(0, 0, 3.14159265), scale=0.5)
    other.append(ET.Element("PartConnectorRef", Index="0", ConnectedLocalInstanceId="1"))
    other.extend(other_subs)
    dish.append(ET.Element("PartConnectorRef", Index="0", ConnectedLocalInstanceId="8"))
    dish.append(other)
    dish.extend(subs)
    write("dish-pair", dish)

    probe, subs = part("RootPartRef", PROBE, 1, (0, 0, 0), PROBE_SUBPARTS)
    probe.extend(subs)
    write("relay-probe", probe)

    for name, dish_id, sub_parts in (("dish-on-rocket", DISH, DISH_SUBPARTS), ("small-on-rocket", SMALL, SMALL_SUBPARTS)):
        on_rocket(name, rocket, dish_id, sub_parts)


def on_rocket(name, rocket, dish_id, sub_parts):
    pod = copy.deepcopy(rocket.find("RootPartRef"))
    pod_id = pod.get("LocalInstanceId")
    link = next(c for c in pod.findall("PartConnectorRef") if c.get("Index") == "0")
    nose = next(p for p in pod.findall("PartRef") if p.get("LocalInstanceId") == link.get("ConnectedLocalInstanceId"))
    at = list(pod).index(nose)
    pod.remove(nose)
    first = 1 + max(int(e.get("LocalInstanceId")) for e in rocket.iter() if e.get("LocalInstanceId"))
    link.set("ConnectedLocalInstanceId", str(first))
    p = pod.find("Transform/Position")
    dish, subs = part("PartRef", dish_id, first, (float(p.get("X")) + POD_TOP, float(p.get("Y")), float(p.get("Z"))),
                      sub_parts)
    dish.append(ET.Element("PartConnectorRef", Index="0", ConnectedLocalInstanceId=pod_id))
    dish.extend(subs)
    pod.insert(at, dish)
    write(name, pod, [copy.deepcopy(e) for e in rocket if e.tag != "RootPartRef"])


if __name__ == "__main__":
    main()
