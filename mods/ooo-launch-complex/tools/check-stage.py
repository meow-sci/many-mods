#!/usr/bin/env python3
"""ooo-launch-complex payload inventory: run after the Release build.

    check-stage.py <artifacts/stage/ooo-launch-complex>

- exactly our own assemblies: the entry, the contracts, the launch complex and its core
- the cart parts and ready-made carts
- the launch complex: every assets/PreGame*.xml and the scene, layout and proving ground files under Content/
- the .ktx2 textures match the current PNG masters, have sidecars and respect the complex's per-map budgets
- nothing unexpected beside them
- mod.toml names the entry assembly and loads the parts
"""
from pathlib import Path
import hashlib
import json
import math
import struct
import sys
import tomllib
import xml.etree.ElementTree as ET

stage = Path(sys.argv[1])
ASSEMBLIES = ["MeowSci.OutOfOptions.LaunchComplex.Complex.Core.dll", "MeowSci.OutOfOptions.LaunchComplex.Complex.dll", "MeowSci.OutOfOptions.LaunchComplex.Contracts.dll",
              "MeowSci.OutOfOptions.LaunchComplex.dll"]

dlls = sorted(p.relative_to(stage).as_posix() for p in stage.rglob("*.dll"))
assert dlls == sorted(ASSEMBLIES), f"Unexpected assemblies: {dlls}"
assert 'EntryAssembly = "MeowSci.OutOfOptions.LaunchComplex"' in (stage / "mod.toml").read_text(), "mod.toml must name MeowSci.OutOfOptions.LaunchComplex"

assets = Path(__file__).resolve().parent.parent / "assets"
xml = sorted(p.name for p in assets.glob("PreGame*.xml"))
manifest = tomllib.loads((stage / "mod.toml").read_text(encoding="utf-8"))
assert stage.name == "ooo-launch-complex", "the installed mod id is ooo-launch-complex"
assert manifest["name"] == "One Way Works Spaceport", "the manifest display name is One Way Works Spaceport"
assert manifest["StarMap"]["ModDependencies"] == [
    {"ModId": "ooo-rovers-core", "Optional": False, "ImportedAssemblies": ["MeowSci.OutOfOptions.Contracts"]}
], "ooo-launch-complex must consume the required, exported OutOfOptions contract"
assert set(manifest["assets"]) == set(xml), "mod.toml must load all and only the complex/cart XML"
assert len(manifest["assets"]) == len(xml), "duplicate assets in manifest"
assert "OutOfOptionsRovers.xml" not in xml, "rover XML belongs to OutOfOptions"
assert not list((assets / "Meshes").glob("*.glb")), "loose rover meshes belong to OutOfOptions"
assert not list((assets / "Textures").glob("OutOfOptions_Rover_*")), "rover textures belong to OutOfOptions"
art = [p.relative_to(assets).as_posix() for d in ("Meshes", "Textures") for p in (assets / d).rglob("*") if p.suffix in (".glb", ".ktx2", ".png", ".toml")]
masters = assets.parent / "art/textures"
encoded = json.loads((masters / "encoded.json").read_text(encoding="utf-8"))
assert set(encoded) == {p.stem for p in masters.glob("*.png")}, "encoded.json must describe every master exactly once"
stale = [p.stem for p in masters.glob("*.png") if encoded.get(p.stem, "").split(" ")[0] != hashlib.sha256(p.read_bytes()).hexdigest()[:20]]
assert not stale, f"Textures changed since they were compressed (run art/complex/basis.py --all): {sorted(stale)}"
odd = {p.stem for p in masters.glob("*.png")} ^ {p.stem for p in (assets / "Textures").glob("*.ktx2")}
assert not odd, f"A master in art/textures without its .ktx2, or the other way round: {sorted(odd)}"
bare = [p.name for p in (assets / "Textures").glob("*.ktx2") if not p.with_suffix(".toml").exists()]
assert not bare, f"Textures without their .toml take four times the video memory: {bare}"
for png in masters.glob("*.png"):
    with png.open("rb") as f:
        width, height = struct.unpack_from(">II", f.read(24), 16)
    with (stage / "Textures" / (png.stem + ".ktx2")).open("rb") as f:
        shipped = struct.unpack_from("<II", f.read(28), 20)
    assert shipped == (width, height), f"{png.stem} is {shipped}, expected {width}x{height}"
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
content = [f"Content/{p.name}" for p in (assets.parent / "complex/game/Content").glob("*.json")]
# Ready-made carts: every file of assets/Vehicles ships under Vehicles/. The templates tune each cart motor to 10 m/s.
assert {p.name for p in (assets / "Vehicles").iterdir()} == {"GolfCart", "GolfCartBlue", "GolfCartPink"}
cart = ET.parse(assets / "PreGameCarts.xml").getroot()
provider = ET.parse(assets.parent.parent / "ooo-rovers/assets/OutOfOptionsCartGear.xml").getroot()
for subpart in cart.findall("SubPart"):
    visible = subpart.find("Components/PartModel/Mesh")
    if visible is not None:
        view = subpart.find("Components/MeshView/Mesh")
        assert view is not None and view.get("Ref") == visible.get("Ref"), f"{subpart.get('Id')}: missing editor surface mesh"
socket_keys = [f"Suspension{axle}{side}" for axle in ("Front", "Rear") for side in ("Right", "Left")]
for body in cart.findall("Part"):
    assert body.get("FaceSnapMode", "Mesh") == "Mesh", f"{body.get('Id')}: surface snapping must use the body mesh"
    assert [c.get("Key") for c in body.findall("Connectors/Connector")] == ["Node", *socket_keys], f"{body.get('Id')}: missing cart suspension sockets"
for axle in ("Front", "Rear"):
    plugs = provider.findall(f'Part[@Id="OutOfOptions_Rover_Cart_Corner{axle}"]/Connectors/Connector')
    assert [c.get("Key") for c in plugs] == ["Mount", "Hub", "ChassisMount"] and plugs[2].find("Flags") is None, f"{axle}: missing chassis stack connector or legacy mount"
known = {e.get("Id") for root in (cart, provider) for e in root if e.tag in ("Part", "SubPart")}
for design in (assets / "Vehicles").glob("*/vehicle.xml"):
    craft = ET.parse(design)
    missing = {e.get("InstanceOf") for e in craft.iter()
               if e.tag in ("PartRef", "RootPartRef", "SubPartRef")} - known
    assert not missing, f"{design}: unknown cart references {missing}"
    root = craft.find("RootPartRef")
    body = cart.find(f'Part[@Id="{root.get("InstanceOf")}"]')
    sockets = body.findall("Connectors/Connector")[1:]
    joints = {int(ref.get("Index")): ref.get("ConnectedLocalInstanceId") for ref in root.findall("PartConnectorRef")}
    assert set(joints) == {1, 2, 3, 4}, f"{design}: incomplete chassis stack connections"
    for index, socket in enumerate(sockets, 1):
        corner = root.find(f'PartRef[@LocalInstanceId="{joints[index]}"]')
        assert corner is not None and corner.get("InstanceOf").startswith("OutOfOptions_Rover_Cart_Corner"), f"{design}: invalid suspension child"
        assert corner.find(f'PartConnectorRef[@Index="2"][@ConnectedLocalInstanceId="{root.get("LocalInstanceId")}"]') is not None, f"{design}: missing reciprocal chassis connection"
        assert corner.find("Transform/Position").attrib == socket.find("Transform/Position").attrib, f"{design}: suspension displaced from its chassis socket"
    radius = float(provider.find('Part[@Id="OutOfOptions_Rover_Cart_Wheel"]/Components/OutOfOptionsWheel').get("Radius"))
    motors = craft.findall('.//PartRef[@InstanceOf="OutOfOptions_Rover_Cart_Motor"]')
    assert len(motors) == 4, f"{design}: expected four cart hub motors"
    for motor in motors:
        settings = motor.find("OutOfOptionsMotorSettings")
        assert settings is not None and settings.get("Schema") == "2", f"{design}: missing motor overdrive"
        assert math.isclose(float(settings.get("NoLoadSpeed")) * .85 * radius, 10.0, abs_tol=1e-5), f"{design}: motor cruise speed differs from 10 m/s"
        wheel = motor.find('PartRef[@InstanceOf="OutOfOptions_Rover_Cart_Wheel"]')
        assert wheel is not None and math.isclose(abs(float(wheel.find("Transform/Position").get("Y"))), .4808, abs_tol=1e-5), f"{design}: cart wheel centre must be 480.8 mm off the centreline"
vehicles = [f"Vehicles/{p.relative_to(assets / 'Vehicles').as_posix()}" for p in (assets / "Vehicles").rglob("*") if p.is_file()]
files = {"mod.toml", "LICENSE", "MeowSci.OutOfOptions.LaunchComplex.deps.json", *xml, *ASSEMBLIES, *art, *content, *vehicles}
actual = {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}

assert actual == files, f"Payload drift: missing {sorted(files - actual)}; unexpected {sorted(actual - files)}"
for name in (*xml, *art, *vehicles):
    assert (stage / name).read_bytes() == (assets / name).read_bytes(), f"Staged asset differs from source: {name}"
print(f"PASS: ooo-launch-complex payload ({len(actual)} files, {len(ASSEMBLIES)} assemblies)")
