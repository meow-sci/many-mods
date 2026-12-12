#!/usr/bin/env python3
"""Spacecat Spiff payload inventory and part-XML consistency: run after the Release build.

    check-stage.py <artifacts/stage/spacecat-spiff>

- exactly one assembly, MeowSci.SpacecatSpiff.dll (no shared MeowSci.KsaAbstractions, unscience or game DLLs)
- mod.toml lists SpacecatSpiff.xml as its asset; the staged XML is the source XML byte for byte
- the payload is exactly mod.toml, LICENSE, the DLL, its deps.json and the XML (the parts reuse stock meshes)
- the part ids, connector names and editor tag in SpacecatSpiff.xml match src/Core/SpiffLayout.cs, and the
  rocket's exit diameter and minimum throttle match the numbers the code sizes the engines with
"""
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

stage = Path(sys.argv[1])
mod = Path(__file__).resolve().parent.parent
source_xml = mod / "assets" / "SpacecatSpiff.xml"

dlls = sorted(p.name for p in stage.glob("*.dll"))
assert dlls == ["MeowSci.SpacecatSpiff.dll"], f"Unexpected assemblies: {dlls}"
assert 'assets = [ "SpacecatSpiff.xml" ]' in (stage / "mod.toml").read_text(), "mod.toml must list SpacecatSpiff.xml"
assert (stage / "SpacecatSpiff.xml").read_bytes() == source_xml.read_bytes(), "SpacecatSpiff.xml differs from source"
expected = {"mod.toml", "LICENSE", "MeowSci.SpacecatSpiff.dll", "MeowSci.SpacecatSpiff.deps.json", "SpacecatSpiff.xml"}
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}
assert actual == expected, f"Payload drift: missing {sorted(expected - actual)}; unexpected {sorted(actual - expected)}"

layout = (mod / "src" / "Core" / "SpiffLayout.cs").read_text()
def const(name):
    match = re.search(rf'const \w+ {name} = "?([^";]+)"?;', layout)
    assert match, f"SpiffLayout.{name} not found"
    return match.group(1)

root = ET.parse(source_xml).getroot()
parts = {p.get("Id"): p for p in root.findall("Part")}
tag = const("EditorTag")
assert [t.get("Id") for t in root.findall("EditorTagDef")] == [tag], f"EditorTagDef must be {tag!r}"
for part_id, connector in ((const("TankPartId"), const("TankConnector")), (const("EnginePartId"), const("EngineConnector"))):
    part = parts.get(part_id)
    assert part is not None, f"{part_id} missing from SpacecatSpiff.xml"
    assert [t.get("Ref") for t in part.iter("EditorTag")] == [tag], f"{part_id} must carry only the {tag!r} editor tag"
    keys = [c.get("Key") for c in part.find("Connectors")]
    assert keys == [connector], f"{part_id} connectors {keys}, expected [{connector}]"
    assert part.find("Connectors/Connector/Capabilities").text == "BulkFluid", f"{part_id}.{connector} must carry fuel"

tank = parts[const("TankPartId")]
assert tank.find("Components/Tank/SphericalTank/RoleAffinity").text == "Engine", "the tank must feed engines"
nozzle = root.find("SubPart/RocketNozzles/DeLavalNozzle")
bell_scale = float(parts[const("EnginePartId")].find("SubParts/SubPart/Transform/Scale").get("X"))
exit_m = float(nozzle.find("ExitDiameter").get("M")) * bell_scale
assert abs(exit_m - 0.0444) < 0.0005, f"effective exit diameter {exit_m:.4f} m; SpiffLayout's thrust assumes 0.0444 m"
min_throttle = float(root.find("SubPart/Rockets/PressureFedRocket/MinimumThrottle").get("Value"))
assert abs(min_throttle - float(const("MinimumThrottle"))) < 1e-9, "MinimumThrottle differs from SpiffLayout.MinimumThrottle"
trails = {t.get("Id"): t for t in root.findall("PlumeTrailTemplate")}
trail_ref = nozzle.find("ReactionPlumes/ReactionPlume/PlumeTrail").get("Ref")
assert trail_ref in trails, f"the foot rocket's PlumeTrail {trail_ref!r} must be defined in SpacecatSpiff.xml"
print(f"PASS: spacecat-spiff payload ({len(actual)} files) and part XML consistent with SpiffLayout")
