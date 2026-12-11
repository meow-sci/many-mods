#!/usr/bin/env python3
"""Verify mesh-growth adapter contracts against real host metadata/IL without Vulkan."""
from pathlib import Path
import os
import platform
import struct
import subprocess
import xml.etree.ElementTree as ET


root = Path(__file__).resolve().parents[1]
host = Path(os.environ.get("KSA_DLL_DIR", root.parents[2] / "ksa-game-assemblies/current/dll")).resolve()
folder = root / "artifacts/checks/MeshGrowthHostChecks"
folder.mkdir(parents=True, exist_ok=True)
if not (host / "KSA.dll").is_file():
    raise SystemExit("Set KSA_DLL_DIR to the matching game DLL snapshot.")


def managed_reference(dll):
    data = bytearray(dll.read_bytes())
    if data[:2] != b"MZ":
        return None
    coff = struct.unpack_from("<I", data, 0x3C)[0] + 4
    optional = coff + 20
    magic = struct.unpack_from("<H", data, optional)[0]
    directories = optional + (112 if magic == 0x20B else 96)
    cli_rva = struct.unpack_from("<I", data, directories + 14 * 8)[0]
    if not cli_rva:
        return None
    if dll.name != "KSA.dll" or platform.machine().lower() in ("x86_64", "amd64"):
        return dll
    # Adapt only architecture flags of an ignored unsigned IL-only test copy.
    # The source DLL and all game metadata/IL (including MVID) stay unchanged.
    sections = optional + struct.unpack_from("<H", data, coff + 16)[0]
    for i in range(struct.unpack_from("<H", data, coff + 2)[0]):
        section = sections + i * 40
        size, rva, raw_size, raw = struct.unpack_from("<IIII", data, section + 8)
        if rva <= cli_rva < rva + max(size, raw_size):
            flags = struct.unpack_from("<I", data, raw + cli_rva - rva + 16)[0]
            if flags != 1:
                raise RuntimeError("Only unsigned IL-only KSA may be adapted for this metadata test")
            break
    else:
        raise RuntimeError("No CLI header found")
    struct.pack_into("<H", data, coff, 0x14C)
    struct.pack_into("<H", data, coff + 18, struct.unpack_from("<H", data, coff + 18)[0] | 0x100)
    adapted = folder / "host-il" / dll.name
    adapted.parent.mkdir(exist_ok=True)
    adapted.write_bytes(data)
    return adapted


project = ET.Element("Project", Sdk="Microsoft.NET.Sdk")
properties = ET.SubElement(project, "PropertyGroup")
for key, value in {"OutputType": "Exe", "TargetFramework": "net10.0", "ImplicitUsings": "enable",
                   "Nullable": "enable", "AllowUnsafeBlocks": "true",
                   "EnableDefaultCompileItems": "false"}.items():
    ET.SubElement(properties, key).text = value
items = ET.SubElement(project, "ItemGroup")
# KSA.dll logs through Microsoft.Extensions.Logging, which the game ships from the ASP.NET Core shared framework and
# the DLL snapshot leaves out; referencing that framework lets CI resolve it without an installed game.
ET.SubElement(items, "FrameworkReference", Include="Microsoft.AspNetCore.App")
ET.SubElement(properties, "MSBuildWarningsAsMessages").text = "MSB3277"
ET.SubElement(items, "PackageReference", Include="Samboy063.Tomlet", Version="6.2.0")
ET.SubElement(items, "PackageReference", Include="Lib.Harmony", Version="2.4.2")
for source in ["src/Rendering/NativeMeshGrowthHost.cs", "src/Rendering/NativeMeshGrowthBackend.cs",
               "src/Rendering/DedicatedMeshBufferAllocator.cs",
               "src/Core/SliceMeshArena.cs", "src/Core/SliceMeshGrowth.cs", "tests/MeshGrowthHostChecks.cs"]:
    ET.SubElement(items, "Compile", Include=str(root / source))
# KSA 6067's thumbnail/frame paths resolve Microsoft.Extensions.Logging.Abstractions while Harmony
# reads their IL; the reference snapshot omits it. KSA_DEPENDENCY_DIR (e.g. an installed game)
# supplies only such non-framework Microsoft.Extensions assemblies missing from the snapshot.
extra = Path(os.environ["KSA_DEPENDENCY_DIR"]).resolve() if os.environ.get("KSA_DEPENDENCY_DIR") else None
candidates = list(host.glob("*.dll"))
if extra is not None:
    present = {dll.name for dll in candidates}
    candidates += [dll for dll in extra.glob("Microsoft.Extensions.*.dll") if dll.name not in present]
for dll in candidates:
    if (dll.stem.startswith(("System.", "Microsoft.")) and not dll.stem.startswith("Microsoft.Extensions.")) \
            or dll.stem in ("mscorlib", "netstandard"):
        continue
    dll = managed_reference(dll)
    if dll is None:
        continue
    reference = ET.SubElement(items, "Reference", Include=dll.stem)
    ET.SubElement(reference, "HintPath").text = str(dll)
    ET.SubElement(reference, "Private").text = "true"
path = folder / "MeshGrowthHostChecks.csproj"
ET.ElementTree(project).write(path, encoding="unicode")
raise SystemExit(subprocess.run(["dotnet", "run", "--project", str(path), "-c", "Release"], cwd=root).returncode)
