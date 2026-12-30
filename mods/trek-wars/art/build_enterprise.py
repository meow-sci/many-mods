"""Rebuild the Enterprise from the saved Blender library, layout and PNG masters."""
import argparse
import os
from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory
import xml.etree.ElementTree as ET

from encode_maps import textures

ART = Path(__file__).resolve().parent
MOD = ART.parent
ROOT = MOD.parents[1]
TOOLS = ROOT / "tools" / "modeling"
SOURCE = "TrekWars.source.xml"
DEFAULT_BLENDER = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Blender Foundation/Blender 5.3/blender.exe"


def run(*args):
    subprocess.run(args, cwd=ROOT, check=True)


def same(a, b):
    if not b.is_file():
        return False
    if a.suffix in (".xml", ".toml"):
        return a.read_text(encoding="utf-8") == b.read_text(encoding="utf-8")
    return a.read_bytes() == b.read_bytes()


def generate(blender, scratch, check, relink):
    art = scratch / "art"
    assets = scratch / "assets"
    art.mkdir()
    # Never run the procedural ship generator over hand-edited Blender sources.
    for name in ("Library.blend", "Enterprise.blend", "layout.json", "assemble.py", "verify.py", "propulsion.py"):
        shutil.copyfile(ART / name, art / name)

    def background(script, *args):
        run(blender, "-b", "--factory-startup", "--python-exit-code", "1", "-P", script, "--", *args)

    background(art / "assemble.py")
    background(art / "verify.py", TOOLS)
    textures(blender, ART / "textures", scratch)
    export = (TOOLS / "export_parts.py", "--source", art / SOURCE, "--output", assets)
    background(*export)

    assemblies = [art / p.attrib["Assembly"] for p in ET.parse(art / SOURCE).findall("Part[@Assembly]")]
    if not relink:
        # Blender embeds session data. Compare the exported result of the saved
        # assemblies to the layout rebuild, instead of comparing .blend bytes.
        for path in assemblies:
            shutil.copyfile(ART / path.name, path)
        background(*export, "--check")

    files = [art / SOURCE, *(p for p in assets.rglob("*") if p.is_file())]
    changed = [p for p in files if not same(p, MOD / p.relative_to(scratch))]
    if check and changed:
        raise SystemExit("Stale Enterprise files\n" + "\n".join(str(p.relative_to(scratch)) for p in changed))
    if relink:
        changed.extend(assemblies)
    for file in changed:
        target = MOD / file.relative_to(scratch)
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(file, target)
        print("Updated", target.relative_to(ROOT))
    print(f"Verified {len(assemblies)} assemblies and {len(files)} generated files", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--blender", type=Path, default=os.environ.get("BLENDER_EXE", DEFAULT_BLENDER))
    modes = parser.add_mutually_exclusive_group()
    modes.add_argument("--check", action="store_true", help="Compare generated files without writing or packaging")
    modes.add_argument("--relink", action="store_true", help="Replace all nine linked assemblies from layout.json")
    args = parser.parse_args()
    blender = args.blender.resolve()
    if not blender.is_file() or not (blender.parent / "blender.shared/ktx.dll").is_file():
        parser.error("Specify the Windows Blender 5.3 executable with --blender")
    with TemporaryDirectory(prefix="trek-wars-") as folder:
        generate(blender, Path(folder), args.check, args.relink)
    if args.check:
        return
    run("dotnet", "build", MOD / "TrekWars.slnx", "-c", "Release")
    stage = ROOT / "artifacts/stage/trek-wars"
    run(sys.executable, ROOT / "tools/release/validate-stage.py", stage,
        "--mod-id", "trek-wars", "--project", MOD / "TrekWars.csproj")
    save = Path("Vehicles/Enterprise/vehicle.xml")
    if not same(MOD / "assets" / save, stage / save):
        raise SystemExit("Staged vehicle does not match the generated save")
    print("Prebuilt vehicle", stage / save)


if __name__ == "__main__":
    main()
