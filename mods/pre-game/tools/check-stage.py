#!/usr/bin/env python3
"""pre-game payload inventory: run after the Release build.

    check-stage.py <artifacts/stage/pre-game>

- exactly our own assemblies: the entry, the contracts, the rovers adapter and physics, the launch complex and its core; no
  game, StarMap, Harmony or Bepu DLL (they are the host's)
- the rover parts: their XML (with the physics numbers), every mesh and texture of assets/, and the ready-made rovers
- the launch complex: every assets/PreGame*.xml and the scene, layout and proving ground files under Content/
- the .ktx2 textures match the current PNG masters, have sidecars and respect the complex's per-map budgets
- nothing unexpected beside them
- mod.toml names the entry assembly and loads the parts
"""
from pathlib import Path
import hashlib
import json
import struct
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
art = [p.relative_to(assets).as_posix() for d in ("Meshes", "Textures") for p in (assets / d).rglob("*") if p.suffix in (".glb", ".ktx2", ".png", ".toml")]
masters = assets.parent / "art/textures"
encoded = json.loads((masters / "encoded.json").read_text(encoding="utf-8"))
stale = [p.stem for p in masters.glob("*.png") if encoded.get(p.stem, "").split(" ")[0] != hashlib.sha256(p.read_bytes()).hexdigest()[:20]]
assert not stale, f"Textures changed since they were compressed (run art/complex/basis.py --all): {sorted(stale)}"
odd = {p.stem for p in masters.glob("*.png")} ^ {p.stem for p in (assets / "Textures").glob("*.ktx2")}
assert not odd, f"A master in art/textures without its .ktx2, or the other way round: {sorted(odd)}"
bare = [p.name for p in (assets / "Textures").glob("*.ktx2") if not p.with_suffix(".toml").exists()]
assert not bare, f"Textures without their .toml take four times the video memory: {bare}"
# A fresh bake can still hash correctly if it skipped compact.py. Check the dimensions that will ship.
sys.path.insert(0, str(assets.parent / "art/complex"))
import materials

shared = materials.shared()
for name in materials.TABLE:
    for channel in materials.maps(name):
        path = stage / "Textures" / (materials.tex_file(name, channel, shared) + ".ktx2")
        with path.open("rb") as f:
            width, height = struct.unpack_from("<II", f.read(28), 20)
        limit = materials.map_size(name, channel)
        assert max(width, height) <= limit, (
            f"{path.name} is {width}x{height}, over {name}/{channel}'s {limit}px limit. "
            "Run art/complex/surfaces/compact.py in Blender, then make.ps1 -Stage textures."
        )
content = ["Content/rover-parts.json", *(f"Content/{p.name}" for p in (assets.parent / "complex/game/Content").glob("*.json"))]
# Ready-made rovers: every file of assets/Vehicles ships under Vehicles/. Physics numbers live in the part XML.
vehicles = [f"Vehicles/{p.relative_to(assets / 'Vehicles').as_posix()}" for p in (assets / "Vehicles").rglob("*") if p.is_file()]
files = {"mod.toml", "LICENSE", "MeowSci.PreGame.deps.json", *xml, *ASSEMBLIES, *art, *content, *vehicles}
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}

assert actual == files, f"Payload drift: missing {sorted(files - actual)}; unexpected {sorted(actual - files)}"
print(f"PASS: pre-game payload ({len(actual)} files, {len(ASSEMBLIES)} assemblies)")
