#!/usr/bin/env python3
"""pre-game payload inventory: run after the Release build.

    check-stage.py <artifacts/stage/pre-game>

- exactly our own assemblies: the entry, the contracts, the rovers adapter and physics, the launch complex and its core; no
  game, StarMap, Harmony or Bepu DLL (they are the host's)
- the rover parts: their XML (with the physics numbers), every mesh and texture of assets/, and the ready-made rovers
- the launch complex: every assets/PreGame*.xml and the scene, layout and proving ground files under Content/
- nothing unexpected beside them
- mod.toml names the entry assembly and loads the parts
"""
from pathlib import Path
import sys

stage = Path(sys.argv[1])
ASSEMBLIES = ["MeowSci.PreGame.Complex.Core.dll", "MeowSci.PreGame.Complex.dll", "MeowSci.PreGame.Contracts.dll", "MeowSci.PreGame.Rovers.Physics.dll", "MeowSci.PreGame.Rovers.dll",
              "MeowSci.PreGame.dll"]

dlls = sorted(p.relative_to(stage).as_posix() for p in stage.rglob("*.dll"))
assert dlls == sorted(ASSEMBLIES), f"Unexpected assemblies: {dlls}"
assert 'EntryAssembly = "MeowSci.PreGame"' in (stage / "mod.toml").read_text(), "mod.toml must name MeowSci.PreGame"

assets = Path(__file__).resolve().parent.parent / "assets"
xml = sorted(p.name for p in assets.glob("PreGame*.xml"))
loaded = (stage / "mod.toml").read_text().split("assets", 1)[1]
for name in xml:
    assert f'"{name}"' in loaded, f"mod.toml must load {name}"
art = [p.relative_to(assets).as_posix() for d in ("Meshes", "Textures") for p in (assets / d).rglob("*") if p.suffix in (".glb", ".png", ".toml")]
content = ["Content/rover-parts.json", *(f"Content/{p.name}" for p in (assets.parent / "complex/game/Content").glob("*.json"))]
# Ready-made rovers: every file of assets/Vehicles ships under Vehicles/. Physics numbers live in the part XML.
vehicles = [f"Vehicles/{p.relative_to(assets / 'Vehicles').as_posix()}" for p in (assets / "Vehicles").rglob("*") if p.is_file()]
files = {"mod.toml", "LICENSE", "MeowSci.PreGame.deps.json", *xml, *ASSEMBLIES, *art, *content, *vehicles}
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}

assert actual == files, f"Payload drift: missing {sorted(files - actual)}; unexpected {sorted(actual - files)}"
print(f"PASS: pre-game payload ({len(actual)} files, {len(ASSEMBLIES)} assemblies)")
