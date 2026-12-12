#!/usr/bin/env python3
"""unscience payload inventory: run after the Release build.

    check-dist.py <artifacts/stage/unscience>

The generic identity/host checks are tools/release/validate-stage.py; this adds what is specific to
unscience: Tomlyn, the third-party licenses and exactly the feature
assemblies that Unscience.csproj references (and nothing of Wing Walker or its Beverage Cooler, which are their own mod).
"""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

package = Path(sys.argv[1])
mod = Path(__file__).resolve().parent.parent
assert package.name == "unscience", "Expected the staged unscience folder"
assert list(package.rglob("mod.toml")) == [package / "mod.toml"], "Expected one StarMap manifest"
manifest = (package / "mod.toml").read_text()
assert 'EntryAssembly = "MeowSci.Unscience"' in manifest
assert "assets" not in manifest, "unscience ships no part definitions"
for name in ("MeowSci.Unscience.dll", "MeowSci.Unscience.deps.json", "Tomlyn.dll", "LICENSE",
             "third-party-licenses/LICENSE.harmony", "third-party-licenses/LICENSE.tomlyn"):
    assert (package / name).is_file(), f"Missing runtime file: {name}"
assert not (package / "Art").exists(), "Editable Blender art must not be distributed"
wing_walker = [p.relative_to(package).as_posix() for p in package.rglob("*") if "WingWalker" in p.name or "BeverageCooler" in p.name]
assert not wing_walker, f"Wing Walker (with the Beverage Cooler) is a separate mod; found {wing_walker}"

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
