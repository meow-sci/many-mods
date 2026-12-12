#!/usr/bin/env python3
"""Wing Walker payload inventory: run after the Release build.

    check-stage.py <artifacts/stage/wing-walker>

- exactly the expected DLLs (entry + library; no shared MeowSci.KsaAbstractions or unscience assemblies)
- mod.toml lists WingWalker.xml and BeverageCooler.xml as its assets; the staged XML is the source XML byte for byte
- every Path= in them is staged and identical to the source art; editable Blender art is not shipped
- the staged chair and cooler pass their geometry/texture budget checks
"""
from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET

stage = Path(sys.argv[1])
mod = Path(__file__).resolve().parent.parent
assets = mod / "assets"

dlls = sorted(p.name for p in stage.glob("*.dll"))
assert dlls == ["MeowSci.WingWalker.dll", "MeowSci.WingWalkerLib.dll"], f"Unexpected assemblies: {dlls}"
definitions = ["WingWalker.xml", "BeverageCooler.xml"]
assert 'assets = [ "WingWalker.xml", "BeverageCooler.xml" ]' in (stage / "mod.toml").read_text(), f"mod.toml must list {definitions}"
expected = {"mod.toml", "LICENSE", "MeowSci.WingWalker.dll", "MeowSci.WingWalker.deps.json", "MeowSci.WingWalkerLib.dll", *definitions}
for definition in definitions:
    assert (stage / definition).read_bytes() == (assets / definition).read_bytes(), f"{definition} differs from source"
    for asset in ET.parse(assets / definition).getroot():
        if "Path" in asset.attrib:
            relative = asset.attrib["Path"]
            assert (stage / relative).is_file(), f"Missing art: {relative}"
            assert (stage / relative).read_bytes() == (assets / relative).read_bytes(), f"Stale art: {relative}"
            expected.add(relative)
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}
assert actual == expected, f"Payload drift: missing {sorted(expected - actual)}; unexpected {sorted(actual - expected)}"
for check in ("check-chair-assets.py", "check-cooler-assets.py"):
    subprocess.run([sys.executable, str(mod / "tools" / check), str(stage)], check=True)
print(f"PASS: wing-walker payload ({len(actual)} files)")
