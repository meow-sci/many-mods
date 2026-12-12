#!/usr/bin/env python3
"""Writes the designs of tests/game/vehicles:

  dish-alone      The Dish as the root part, nothing else.
  dish-on-rocket  the game's own default "Rocket" with its nose (tank, parachutes, docking port) taken off and The Dish
                  stacked on the crew capsule instead.
  dish-pair       two of them foot to foot, the second at half size and upside down.
  relay-probe     a stock large probe core, to be relayed for.
  parkes-flyer    The Dish flying on its own tank: a stock engine plate on its foot with four LR91 Sea, moved out to the
                  tower's wall as the editor's translate tool does, two LR91 Vac in the next sequence, and three solar
                  panels on the wall. Nothing else.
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
PLATE = "CoreStructuralA_Prefab_EnginePlate1WDouble3WA"
SEA, VAC = "CorePropulsionA_Prefab_EngineA2", "CorePropulsionA_Prefab_EngineA3"
SOLAR = "CoreElectricalA_Prefab_SolarPanelTrackerMediumV1A"
SOLAR_AT = [((3.0601, 5.5859, -3.2242), (-0.032, 0.5227, 1.5068)), ((3.0372, 6.2307, 1.6702), (0.0148, -0.2614, 1.5134)),
            ((3.3359, 3.2257, -5.5858), (-0.0957, 1.0445, 1.4603))]  # as stuck on in the editor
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
    stock = sub_parts_of(pathlib.Path(sys.argv[1]))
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

    flyer(stock)

    for name, dish_id, sub_parts in (("dish-on-rocket", DISH, DISH_SUBPARTS), ("small-on-rocket", SMALL, SMALL_SUBPARTS)):
        on_rocket(name, rocket, dish_id, sub_parts)


def sub_parts_of(content):
    """The sub-parts of every stock part, in the order a saved design lists them."""
    return {p.get("Id"): [s.get("Ref") for s in p.findall("SubParts/SubPart")]
            for f in content.glob("Core*Assets.xml") for p in ET.parse(f).getroot().iter("Part")}


def flyer(stock):
    dish, dish_subs = part("RootPartRef", DISH, 1, (0, 0, 0), DISH_SUBPARTS)
    waiting = [(dish, dish_subs)]
    next_id = 20

    def add(parent, part_id, position, rotation=(0, 0, 0), own=0, theirs=None, sequence=None):
        """Hangs a part on parent by its own connector; `theirs` is the parent's, none on a surface."""
        nonlocal next_id
        e, subs = part("PartRef", part_id, next_id, position, stock[part_id], rotation)
        next_id += 1 + len(subs)
        waiting.append((e, subs))
        if sequence:
            e.set("Sequence", str(sequence))
        e.append(ET.Element("PartConnectorRef", Index=str(own), ConnectedLocalInstanceId=parent.get("LocalInstanceId")))
        if theirs is not None:
            parent.append(ET.Element("PartConnectorRef", Index=str(theirs),
                                     ConnectedLocalInstanceId=e.get("LocalInstanceId")))
        parent.append(e)
        return e

    # The plate hangs upside down, by its second connector, so that its engine nodes look down.
    plate = add(dish, PLATE, (-0.0624, 0, 0), (0, 0, 3.14159265), own=1, theirs=0)
    for node, (y, z) in ((3, (-4.0, 2.3)), (4, (-4.0, -2.3)), (5, (4.0, -2.3)), (6, (4.0, 2.3))):
        add(plate, SEA, (-1.2357, y, z), theirs=node, sequence=1)
    for node, z in ((0, -1.9), (2, 1.9)):
        add(plate, VAC, (-1.3, 0, z), theirs=node, sequence=2)
    for at, rotation in SOLAR_AT:
        add(dish, SOLAR, at, rotation)
    for e, subs in waiting:
        e.extend(subs)
    write("parkes-flyer", dish)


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
