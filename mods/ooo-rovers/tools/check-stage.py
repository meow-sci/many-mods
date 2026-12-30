#!/usr/bin/env python3
"""Check an independently staged Out of Alignment Rovers asset pack."""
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
manifest = tomllib.loads((stage / "mod.toml").read_text(encoding="utf-8"))
assert manifest["name"] == "Out of Alignment Rovers"
assert "StarMap" not in manifest, "the parts pack must ship only assets"
assert manifest["assets"] == ["OutOfOptionsRovers.xml", "OutOfOptionsCartGear.xml", "OutOfOptionsPrebuilts.xml"]
assert {p.name for p in assets.glob("*.xml")} == set(manifest["assets"])

gear = ET.parse(assets / "OutOfOptionsCartGear.xml").getroot()
assert {p.get("Id") for p in gear.findall("Part")} == {
    "OutOfOptions_Rover_Cart_" + name for name in ("CornerFront", "CornerRear", "Motor", "Wheel")
}, "shared cart part definitions must live in OutOfOptions"
atlas = (assets / "Meshes/OutOfOptions_Rover_CartGear.glb").read_bytes()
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
sets = json.loads((mod / "art/dims.json").read_text(encoding="utf-8"))["sets"]
for name, png in pngs.items():
    assert name.startswith("OutOfOptions_Rover_"), f"unexpected atlas {name}"
    fingerprint = hashlib.sha256(png.read_bytes()).hexdigest()[:20]
    assert encoded[name].split(" ")[0] == fingerprint, f"{name} needs recompression"
    width, height = struct.unpack_from(">II", png.read_bytes(), 16)
    atlas, role = name.removeprefix("OutOfOptions_Rover_").rsplit("_", 1)
    quality = sets.get(atlas, {}).get("uastc", {}).get(role)
    if quality is not None:
        assert f"force-uastc-{quality}" in encoded[name].split(), f"{name} has stale UASTC settings"
    limit = sets.get(atlas, {}).get("ship", {}).get(role)
    if limit is not None:
        assert encoded[name].endswith(f" size-{limit}"), f"{name} has stale ship limit"
        scale = min(1.0, limit / max(width, height))
        width, height = round(width * scale), round(height * scale)
    texture = stage / "Textures" / f"{name}.ktx2"
    with texture.open("rb") as f:
        shipped = struct.unpack_from("<II", f.read(28), 20)
    assert shipped == (width, height), f"{name} is {shipped}, expected {width}x{height}"

designs = {"DuneRunner", "EarthBaja", "Hauler", "MarsBaja", "MoonBuggy", "Plank", "Scout", "Surveyor", "TankCrawler"}
assert {p.name for p in (assets / "Vehicles").iterdir()} == designs
templates = ET.parse(stage / "OutOfOptionsPrebuilts.xml").getroot().findall("OutOfOptionsPrebuilt")
assert len(templates) == len(designs) and {row.get("Id") for row in templates} == designs
for row in templates:
    name = row.get("Id")
    assert row.get("Path") == f"Vehicles/{name}"
    folder = stage / "Vehicles" / name
    assert tomllib.loads((folder / "meta.toml").read_text())["name"] == name
    craft = ET.parse(folder / "vehicle.xml")
    assert craft.getroot().get("Id") == name
    buggy = name in ("MoonBuggy", "DuneRunner")
    core, = [part for part in craft.iter("PartRef") if part.get("InstanceOf").startswith("OutOfOptions_Rover_Core")]
    defaults = core.find("OutOfOptionsRoverDefaults/Controls")
    levels = tuple(defaults.get(key, "2") if defaults is not None else "2" for key in ("TractionLevel", "SteeringLevel"))
    assert levels == (("1", "1") if buggy else ("2", "2")), f"{name} TRAC and STEER levels: {levels}"
    if buggy:
        wheels = [p for p in craft.iter("PartRef") if p.get("InstanceOf").startswith("OutOfOptions_Rover_Wheel")]
        rear = [w for w in wheels if float(w.find("Transform/Position").get("Z")) < 0]
        assert len(wheels) == 4 and len(rear) == 2
        for wheel in wheels:
            setting = wheel.find("OutOfOptionsWheelSettings")
            if wheel in rear:
                assert setting is not None and setting.get("Steering") == "false"
            else:
                assert setting is None or setting.get("Steering") == "true"
assert not (assets / "Meshes/Complex").exists(), "complex meshes belong to ooo-launch-complex"
payload = {p.relative_to(assets).as_posix() for p in assets.rglob("*") if p.is_file()}
expected = {"mod.toml", "LICENSE", *payload}
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}
assert actual == expected, f"Payload drift: missing {sorted(expected - actual)}; unexpected {sorted(actual - expected)}"
for name in payload:
    assert (stage / name).read_bytes() == (assets / name).read_bytes(), f"Staged asset differs from source: {name}"
print(f"PASS: Out of Alignment Rovers payload ({len(actual)} files, no assemblies, {len(designs)} rover designs)")
