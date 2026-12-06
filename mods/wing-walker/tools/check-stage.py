#!/usr/bin/env python3
"""Wing Walker payload inventory: run after the Release build.

    check-stage.py <artifacts/stage/wing-walker>

- exactly the expected DLLs (entry + library; no shared MeowSci.KsaAbstractions or unscience assemblies)
- mod.toml lists WingWalker.xml as its asset; the staged XML is the source XML byte for byte
- every Path= in WingWalker.xml is staged and identical to the source art; editable Blender art is not shipped
- the staged chair passes the geometry/texture budget check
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
assert 'assets = [ "WingWalker.xml" ]' in (stage / "mod.toml").read_text(), "mod.toml must list WingWalker.xml"
assert (stage / "WingWalker.xml").read_bytes() == (assets / "WingWalker.xml").read_bytes(), "WingWalker.xml differs from source"
expected = {"mod.toml", "LICENSE", "MeowSci.WingWalker.dll", "MeowSci.WingWalker.deps.json", "MeowSci.WingWalkerLib.dll", "WingWalker.xml"}
for asset in ET.parse(assets / "WingWalker.xml").getroot():
    if "Path" in asset.attrib:
        relative = asset.attrib["Path"]
        assert (stage / relative).is_file(), f"Missing art: {relative}"
        assert (stage / relative).read_bytes() == (assets / relative).read_bytes(), f"Stale art: {relative}"
        expected.add(relative)
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}
assert actual == expected, f"Payload drift: missing {sorted(expected - actual)}; unexpected {sorted(actual - expected)}"
subprocess.run([sys.executable, str(mod / "tools/check-chair-assets.py"), str(stage)], check=True)
print(f"PASS: wing-walker payload ({len(actual)} files)")
