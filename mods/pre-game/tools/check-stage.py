#!/usr/bin/env python3
"""pre-game payload inventory: run after the Release build.

    check-stage.py <artifacts/stage/pre-game>

- exactly the four assemblies of our own: the entry, the contracts, the rovers adapter and the rover physics; no game,
  StarMap, Harmony or Bepu DLL (they are the host's)
- the rover parts: their XML, every mesh and texture of assets/, and the physics numbers
- nothing unexpected beside them
- mod.toml names the entry assembly and loads the parts
"""
from pathlib import Path
import sys

stage = Path(sys.argv[1])
ASSEMBLIES = ["MeowSci.PreGame.Contracts.dll", "MeowSci.PreGame.Rovers.Physics.dll", "MeowSci.PreGame.Rovers.dll",
              "MeowSci.PreGame.dll"]

dlls = sorted(p.relative_to(stage).as_posix() for p in stage.rglob("*.dll"))
assert dlls == sorted(ASSEMBLIES), f"Unexpected assemblies: {dlls}"
assert 'EntryAssembly = "MeowSci.PreGame"' in (stage / "mod.toml").read_text(), "mod.toml must name MeowSci.PreGame"

assert 'assets = [ "PreGameRovers.xml" ]' in (stage / "mod.toml").read_text(), "mod.toml must load PreGameRovers.xml"

assets = Path(__file__).resolve().parent.parent / "assets"
art = [f"{d}/{p.name}" for d in ("Meshes", "Textures") for p in (assets / d).iterdir() if p.suffix in (".glb", ".png")]
files = {"mod.toml", "LICENSE", "MeowSci.PreGame.deps.json", "PreGameRovers.xml", "RoverParts/rover-parts.json",
         *ASSEMBLIES, *art}
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}
# Physics numbers: every RoverParts/*.json is read; ours must be there, other pre-game systems may add theirs.
files |= {f for f in actual if f.startswith("RoverParts/") and f.endswith(".json")}
assert actual == files, f"Payload drift: missing {sorted(files - actual)}; unexpected {sorted(actual - files)}"
print(f"PASS: pre-game payload ({len(actual)} files, {len(ASSEMBLIES)} assemblies)")
