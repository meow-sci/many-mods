"""Check native Enterprise discovery and template updates in a fresh harness instance."""
import json
import os
from pathlib import Path
import subprocess
import uuid

ROOT = Path(__file__).resolve().parents[4]
INSTANCE = "twreg-" + uuid.uuid4().hex[:8]
NAME = "USS_Enterprise_NCC_1701"


def agent(*args):
    command = ["dotnet", "harness/artifacts/bin/ksa-agent.dll", "--instance", INSTANCE,
               "--mod", "trek-wars", *args]
    result = subprocess.run(command, cwd=ROOT, stdout=subprocess.PIPE, encoding="utf-8")
    if result.returncode:
        raise RuntimeError(result.stdout)
    return json.loads(result.stdout)


def check_launch(folder, expected):
    try:
        agent("launch", "--profile", "low", "--no-startup")
        # Read KSA's startup list before spawning or requesting a refresh.
        saves = agent("call", "vehicle.saves")["result"]["saves"]
        saved = [(s["id"], s["folderName"]) for s in saves if s["source"] == "saved"]
        assert saved == [(NAME, folder.name)], saved
        assert list(folder.parent.iterdir()) == [folder]
        for file, content in expected.items():
            assert (folder / file).read_bytes() == content, file
        craft = agent("call", "vehicle.spawn", "source=saved", f"save={NAME}",
                      "body=Earth", "site=GSC ELA-4")["result"]
        assert (craft["id"], craft["parent"], craft["parts"]) == (NAME, "Earth", 12)
        print(f"PASS: {folder.name} offered once by KSA and launched on Earth with 12 parts", flush=True)
    finally:
        agent("stop")


def main():
    instance = agent("setup", "--profile", "low")["instance"]
    if not instance["created"]:
        raise RuntimeError("A fresh test instance is required")
    root = Path(instance["dir"])
    vehicles = root / "Vehicles"
    vehicles.mkdir(exist_ok=True)
    assert not any(vehicles.iterdir()), "Harness must not install the save"
    print(f"Empty before launch: {vehicles}", flush=True)

    source = root / "mods/trek-wars/Vehicles/Enterprise"
    files = {file: (source / file).read_bytes() for file in ("meta.toml", "vehicle.xml")}
    # End with a one-byte final block. Only modify this isolated instance's bundled copy.
    files["vehicle.xml"] = files["vehicle.xml"].ljust(3 * 65536, b" ") + b"\n"
    (source / "vehicle.xml").write_bytes(files["vehicle.xml"])
    folder = vehicles / "Enterprise"
    check_launch(folder, files)

    # Simulate an old launch ID and a newer local edit of exactly the same length.
    xml = folder / "vehicle.xml"
    meta = folder / "meta.toml"
    # A final newline versus a space is identical to an XML parser but differs on disk.
    xml.write_bytes(files["vehicle.xml"][:-1] + b" ")
    meta.write_bytes(files["meta.toml"].replace(NAME.encode(), b"U.S.S. Enterprise NCC-1701"))
    notes = folder / "notes.txt"
    notes.write_text("keep me")
    check_launch(folder, files)
    assert notes.read_text() == "keep me"

    # Matching content must keep its timestamp even when older than the shipped file.
    for path in (xml, meta):
        os.utime(path, (1000000000, 1000000000))
    check_launch(folder, files)
    assert all(p.stat().st_mtime == 1000000000 for p in (xml, meta))

    xml.unlink()
    check_launch(folder, files)
    assert meta.stat().st_mtime == 1000000000

    # Matching metadata in another folder is a name collision, never an update target.
    renamed = folder.rename(vehicles / "PlayerCopy")
    files["vehicle.xml"] += b"\n<!-- Player edit -->\n"
    (renamed / "vehicle.xml").write_bytes(files["vehicle.xml"])
    check_launch(renamed, files)
    print("PASS: stale files updated, unchanged files skipped, missing XML restored, variant preserved")


if __name__ == "__main__":
    main()
