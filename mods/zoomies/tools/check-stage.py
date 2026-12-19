#!/usr/bin/env python3
"""Check an independently staged Zoomies Release: tools/check-stage.py <artifacts/stage/zoomies>."""
import hashlib
import json
from pathlib import Path
import struct
import sys
import tomllib
import xml.etree.ElementTree as ET

stage = Path(sys.argv[1])
mod = Path(__file__).resolve().parent.parent
assets = mod / "assets"
masters = mod / "art/textures"
assemblies = {
    "MeowSci.Zoomies.dll", "MeowSci.Zoomies.Contracts.dll",
    "MeowSci.Zoomies.Rovers.dll", "MeowSci.Zoomies.Rovers.Physics.dll",
}
manifest = tomllib.loads((stage / "mod.toml").read_text(encoding="utf-8"))
assert manifest["name"] == "Zoomies"
assert manifest["StarMap"]["EntryAssembly"] == "MeowSci.Zoomies"
assert manifest["StarMap"]["ExportedAssemblies"] == ["MeowSci.Zoomies.Contracts"]
assert not manifest["StarMap"].get("ModDependencies"), "Zoomies must run with just the stock game and loader"
assert manifest["assets"] == ["ZoomiesRovers.xml", "ZoomiesCartGear.xml"]
assert {p.name for p in assets.glob("*.xml")} == set(manifest["assets"])

gear = ET.parse(assets / "ZoomiesCartGear.xml").getroot()
assert {p.get("Id") for p in gear.findall("Part")} == {
    "Zoomies_Rover_Cart_" + name for name in ("CornerFront", "CornerRear", "Motor", "Wheel")
}, "shared cart part definitions must live in Zoomies"
atlas = (assets / "Meshes/Zoomies_Rover_CartGear.glb").read_bytes()
length = struct.unpack_from("<I", atlas, 12)[0]
mesh_names = {m["name"] for m in json.loads(atlas[20:20 + length])["meshes"]}
assert {e.get("Ref") for e in gear.iter("Mesh")} == mesh_names, "shared cart mesh references differ from the atlas"
assert {e.get("Ref") for e in gear.findall(".//MeshView/Mesh")} == mesh_names, "each visible cart gear mesh must support picking and surface attachment"

encoded = json.loads((masters / "encoded.json").read_text(encoding="utf-8"))
pngs = {p.stem: p for p in masters.glob("*.png")}
textures = assets / "Textures"
ktx = {p.stem for p in textures.glob("*.ktx2")}
sidecars = {p.stem for p in textures.glob("*.toml")}
assert set(encoded) == set(pngs) == ktx == sidecars, "texture masters, fingerprints or sidecars differ"
for name, png in pngs.items():
    assert name.startswith("Zoomies_Rover_"), f"unexpected atlas {name}"
    fingerprint = hashlib.sha256(png.read_bytes()).hexdigest()[:20]
    assert encoded[name].split(" ")[0] == fingerprint, f"{name} needs recompression"
    width, height = struct.unpack_from(">II", png.read_bytes(), 16)
    texture = stage / "Textures" / f"{name}.ktx2"
    with texture.open("rb") as f:
        shipped = struct.unpack_from("<II", f.read(28), 20)
    assert shipped == (width, height), f"{name} is {shipped}, expected {width}x{height}"

designs = {"DuneRunner", "Hauler", "MoonBuggy", "Plank", "Scout", "Surveyor", "TankCrawler"}
assert {p.name for p in (assets / "Vehicles").iterdir()} == designs
assert not (assets / "Meshes/Complex").exists(), "complex meshes belong to pre-game"
payload = {p.relative_to(assets).as_posix() for p in assets.rglob("*") if p.is_file()}
expected = {
    "mod.toml", "LICENSE", "MeowSci.Zoomies.deps.json", "Content/rover-parts.json",
    *assemblies, *payload,
}
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}
assert actual == expected, f"Payload drift: missing {sorted(expected - actual)}; unexpected {sorted(actual - expected)}"
for name in payload:
    assert (stage / name).read_bytes() == (assets / name).read_bytes(), f"Staged asset differs from source: {name}"
print(f"PASS: Zoomies payload ({len(actual)} files, {len(assemblies)} assemblies, {len(designs)} rover designs)")
