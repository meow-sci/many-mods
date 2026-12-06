#!/usr/bin/env python3
"""unscience payload inventory: run after the Release build.

    check-dist.py <artifacts/stage/unscience>

The generic identity/host checks are tools/release/validate-stage.py; this adds what is specific to
unscience: the Beverage Cooler assets, Tomlyn, the third-party licenses and exactly the feature
assemblies that Unscience.csproj references (and nothing of Wing Walker, which is its own mod).
"""
from pathlib import Path
import subprocess
import sys
import xml.etree.ElementTree as ET

package = Path(sys.argv[1])
mod = Path(__file__).resolve().parent.parent
assert package.name == "unscience", "Expected the staged unscience folder"
assert list(package.rglob("mod.toml")) == [package / "mod.toml"], "Expected one StarMap manifest"
manifest = (package / "mod.toml").read_text()
assert 'EntryAssembly = "MeowSci.Unscience"' in manifest
assert 'assets = [ "BeverageCooler.xml" ]' in manifest
for name in ("MeowSci.Unscience.dll", "MeowSci.Unscience.deps.json", "Tomlyn.dll", "LICENSE", "BeverageCooler.xml",
             "third-party-licenses/LICENSE.harmony", "third-party-licenses/LICENSE.tomlyn"):
    assert (package / name).is_file(), f"Missing runtime file: {name}"
source = mod / "beverage-cooler"
assert (package / "BeverageCooler.xml").read_bytes() == (source / "BeverageCooler.xml").read_bytes(), "BeverageCooler.xml differs from source"
for asset in ET.parse(source / "BeverageCooler.xml").getroot():
    if "Path" in asset.attrib:
        relative = asset.attrib["Path"]
        assert (package / relative).is_file(), f"Missing beverage-cooler art: {relative}"
        assert (package / relative).read_bytes() == (source / relative).read_bytes(), f"Stale beverage-cooler art: {relative}"
assert not (package / "Art").exists(), "Editable Blender art must not be distributed"
wing_walker = [p.relative_to(package).as_posix() for p in package.rglob("*") if "WingWalker" in p.name]
assert not wing_walker, f"Wing Walker is a separate mod; found {wing_walker}"
subprocess.run([sys.executable, str(mod / "tools/check-cooler-assets.py"), str(package)], check=True)

expected = set()
pending = [mod / "Unscience.csproj"]
visited = set()
while pending:
    path = pending.pop().resolve()
    if path in visited:
        continue
    visited.add(path)
    project = ET.parse(path).getroot()
    assembly = project.findtext(".//AssemblyName") or path.stem
    expected.add(f"{assembly}.dll")
    pending.extend(path.parent / reference.attrib["Include"].replace("\\", "/")
                   for reference in project.findall(".//ProjectReference"))
actual = {p.name for p in package.glob("MeowSci.*.dll")}
assert actual == expected, f"Feature assemblies: missing {expected - actual}; unexpected {actual - expected}"
assert not list(package.glob("KSA.dll")), "Do not distribute proprietary game assemblies"
print(f"PASS: one Unscience mod with {len(expected) - 1} explicitly referenced feature assemblies")
