#!/usr/bin/env python3
"""Assert that the core ships code, the shared editor category, rover sounds and the tread atlas, without rover parts or craft."""
import sys
import tomllib
import xml.etree.ElementTree as ET
from pathlib import Path

stage = Path(sys.argv[1])
manifest = tomllib.loads((stage / "mod.toml").read_text(encoding="utf-8"))
assert manifest["name"] == "Out of Options Rovers (Core)"
assert manifest["StarMap"]["EntryAssembly"] == "MeowSci.OutOfOptions"
assert manifest["StarMap"]["ExportedAssemblies"] == ["MeowSci.OutOfOptions.Contracts"]
assert not manifest["StarMap"].get("ModDependencies")
assert manifest["assets"] == ["OutOfOptionsEditor.xml", "RoverSounds.xml"]
expected = {"mod.toml", "LICENSE", "OutOfOptionsEditor.xml", "MeowSci.OutOfOptions.deps.json",
            "MeowSci.SurfaceMarks.dll", "MeowSci.OutOfOptions.dll", "MeowSci.OutOfOptions.Contracts.dll",
            "MeowSci.OutOfOptions.Rovers.dll", "MeowSci.OutOfOptions.Rovers.Physics.dll", "RoverSounds.xml", "Tread.png"}
# Exactly the sound files the XML names.
expected |= {e.get("Path") for e in ET.parse(stage / "RoverSounds.xml").iter("SoundFile") if e.get("Path")}
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}
assert expected == actual, f"Core payload differs: {expected ^ actual}"
print("PASS: part-less rover core payload")
