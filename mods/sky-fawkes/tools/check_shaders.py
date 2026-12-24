#!/usr/bin/env python3
"""Check the sky-fawkes shaders, and compare what they share with the C# side.

From the sources alone: the shader manifest against the renderer's list, the include rule, the structs both sides
declare (GasPush, CraftDraw, DrawPush in src/Rendering/GasPush.cs against Gas.glsl and Glow.glsl: names, types and
std430 offsets), the constants and counts they share, the descriptor bindings against the set layouts, the formats of
storage images, and the values handed from vertex to fragment shaders. Those drawn into the game's multisampled target
must be `centroid` or `flat`: a value taken outside its triangle shows as a bright dot at the triangle's edge.

Compiled with shaderc, the library KSA compiles mod shaders with at boot (RenderCore/ShaderModuleUtils.cs: Vulkan 1.4,
SPIR-V 1.6, `RAY_QUERIES_SUPPORTED` defined when the device supports ray queries, stage from the file extension):
every shader compiles without a warning, and the SPIR-V has the struct offsets worked out from the source and only
bindings the layouts have. spirv-val checks it as well when it is installed.

Includes go through ShaderC.Callbacks.Resolve (Brutal.ShaderCApi/ShaderC.cs), which opens Path.Combine(directory of
the including file, include name) and nothing else: there is no search path. ShaderReference then records each resolved
include by the part of its full path that starts at "Content" (ShaderReloader.GetModPath), which is why shared GLSL
lives under Assets/Shaders/Content/SkyFawkes/.

Usage: python3 tools/check_shaders.py [--root <mod folder>] [--shaderc <library>]
shaderc is looked for in $SHADERC_LIBRARY, the Vulkan SDK ($VULKAN_SDK or ~/VulkanSDK) and an installed KSA
($KSA_GAME_DIR or its default folder). SPIR-V goes to artifacts/spv/.
"""

from __future__ import annotations

import argparse
import ast
import ctypes
import ctypes.util
import os
import re
import shutil
import struct
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path, PurePosixPath

DEFAULT_ROOT = Path(__file__).resolve().parents[1]
SHADER_MANIFEST = "Assets/sky-fawkes.xml"
SHADER_DIR = "Assets/Shaders"
INCLUDE_DIR = "Assets/Shaders/Content/SkyFawkes"
INCLUDE_PREFIX = "Content/SkyFawkes/"
GAS_GLSL = INCLUDE_DIR + "/Gas.glsl"
GLOW_GLSL = INCLUDE_DIR + "/Glow.glsl"
PUSH_CS = "src/Rendering/GasPush.cs"
BOX_CS = "src/Rendering/GasBox.cs"
RESOURCES_CS = "src/Rendering/PlasmaRenderer.Resources.cs"
DRAW_CS = "src/Rendering/PlasmaRenderer.Draw.cs"
TUNING_CS = "src/Core/Physics/LookTuning.cs"
PLANNER_CS = "src/Core/Gpu/DetailPlanner.cs"

# (GLSL name, kind, GLSL file, C# struct). All three are in PUSH_CS.
SHARED_STRUCTS = (("GasPush", "push", GAS_GLSL), ("CraftDraw", "struct", GLOW_GLSL), ("DrawPush", "push", GLOW_GLSL))
# What every Vulkan 1.4 device takes is 256; 128 is what KSA's other passes keep to.
MAX_PUSH_SIZE = 128
# Draws into a target of one sample a pixel, where a value is always taken inside the triangle.
SINGLE_SAMPLE_DRAWS = {"Glow"}
# Sets of the compute passes after their own: the C# property or game class that lays them out.
SECOND_SETS = {"GasSeed": "box", "GasSolid": "voxels", "GasPick": "voxels", "GasEmitters": "voxels"}
# KSA's AeroVoxelizer: ten storage buffers; the open fractions are the ninth.
VOXEL_BUFFERS = 10
VOXEL_FRACTIONS_BINDING = 8
IMAGE_FORMATS = {"rgba16f": "R16G16B16A16SFloat", "r32f": "R32SFloat", "rgba8": "R8G8B8A8UNorm"}

VARIANTS = (("default", ()), ("RAY_QUERIES_SUPPORTED", ("RAY_QUERIES_SUPPORTED",)))
INCLUDE_EXTENSION = re.compile(r"^[ \t]*#[ \t]*extension[ \t]+GL_GOOGLE_include_directive[ \t]*:[ \t]*require[ \t]*$",
                               re.MULTILINE)
INCLUDE_DIRECTIVE = re.compile(r"^[ \t]*#[ \t]*include\b[ \t]*(.*?)[ \t]*$", re.MULTILINE)
STRING_START = re.compile(r'([@$]{0,4})"')
STAGES = {".vert": "Vert", ".frag": "Frag", ".comp": "Comp"}

# GLSL type -> (scalar kind, components, std430 alignment, size).
GLSL_TYPES = {
    "float": ("f", 1, 4, 4), "vec2": ("f", 2, 8, 8), "vec3": ("f", 3, 16, 12), "vec4": ("f", 4, 16, 16),
    "int": ("i", 1, 4, 4), "ivec2": ("i", 2, 8, 8), "ivec3": ("i", 3, 16, 12), "ivec4": ("i", 4, 16, 16),
    "uint": ("u", 1, 4, 4), "uvec2": ("u", 2, 8, 8), "uvec3": ("u", 3, 16, 12), "uvec4": ("u", 4, 16, 16),
    "mat4": ("f", 16, 16, 64),
}

# C# field type -> (size, alignment, scalar kind, components).
CS_TYPES = {
    "float4x4": (64, 4, "f", 16), "Matrix4x4": (64, 4, "f", 16), "Vector4": (16, 4, "f", 4), "Vector3": (12, 4, "f", 3),
    "Vector2": (8, 4, "f", 2), "float": (4, 4, "f", 1), "uint": (4, 4, "u", 1), "int": (4, 4, "i", 1),
}


class CheckError(Exception):
    """A check could not be evaluated; the message says why."""


class Reporter:
    def __init__(self, name: str):
        self.name = name
        self.passed = 0
        self.failed = 0

    def check(self, ok: bool, description: str, detail: str = "") -> bool:
        if ok:
            self.passed += 1
            print(f"PASS: {description}")
        else:
            self.failed += 1
            print(f"FAIL: {description}" + (f"\n      {detail}" if detail else ""))
        return ok

    def fail(self, description: str, detail: str = "") -> bool:
        return self.check(False, description, detail)

    def summary(self) -> int:
        print(f"{self.name}: {self.passed} passed, {self.failed} failed")
        return 1 if self.failed else 0


# ---------------------------------------------------------------------------------------------------------------
# Source scanning helpers (also used by validate.py)
# ---------------------------------------------------------------------------------------------------------------

def strip_c_comments(text: str) -> str:
    """Remove // and /* */ comments from GLSL, keeping newlines and quoted strings (include names)."""
    out: list[str] = []
    i, n = 0, len(text)
    while i < n:
        c = text[i]
        if c == "/" and i + 1 < n and text[i + 1] == "/":
            while i < n and text[i] != "\n":
                i += 1
        elif c == "/" and i + 1 < n and text[i + 1] == "*":
            end = text.find("*/", i + 2)
            end = n if end < 0 else end + 2
            out.append("\n" * text.count("\n", i, end) or " ")
            i = end
        elif c == '"':
            end = text.find('"', i + 1)
            newline = text.find("\n", i + 1)
            if end < 0 or (0 <= newline < end):
                end = newline - 1 if newline >= 0 else n - 1
            out.append(text[i:end + 1])
            i = end + 1
        else:
            out.append(c)
            i += 1
    return "".join(out)


def strip_csharp(text: str) -> str:
    """Remove comments and the contents of string and char literals from C# source, keeping newlines.

    String literals become "" so the remaining text is only code. Handles regular, verbatim (@"..."),
    interpolated ($"...", treated as opaque) and raw (three or more quotes) strings and char literals.
    """
    out: list[str] = []
    i, n = 0, len(text)
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            while i < n and text[i] != "\n":
                i += 1
            continue
        if c == "/" and nxt == "*":
            end = text.find("*/", i + 2)
            end = n if end < 0 else end + 2
            out.append("\n" * text.count("\n", i, end) or " ")
            i = end
            continue
        literal = STRING_START.match(text, i) if c in '@$"' else None
        if literal and c != '"' and i > 0 and (text[i - 1].isalnum() or text[i - 1] == "_"):
            literal = None  # '@' or '$' after an identifier character cannot start a literal
        if literal:
            verbatim = "@" in literal.group(1)
            j = literal.end() - 1  # first quote
            quotes = 0
            while j + quotes < n and text[j + quotes] == '"':
                quotes += 1
            if quotes >= 3:  # raw string literal: closes with the same number of quotes
                end = text.find('"' * quotes, j + quotes)
                end = n if end < 0 else end + quotes
            elif quotes == 2 and not verbatim:  # empty string ""
                end = j + 2
            else:
                k = j + 1
                while k < n:
                    if verbatim and text[k] == '"':
                        if k + 1 < n and text[k + 1] == '"':
                            k += 2
                            continue
                        break
                    if not verbatim and text[k] == "\\":
                        k += 2
                        continue
                    if not verbatim and text[k] in '"\n':
                        break
                    k += 1
                end = k + 1
            out.append('""' + "\n" * text.count("\n", i, end))
            i = end
            continue
        if c == "'":
            k = i + 1
            while k < n and text[k] not in "'\n":
                k += 2 if text[k] == "\\" else 1
            out.append("''")
            i = k + 1
            continue
        out.append(c)
        i += 1
    return "".join(out)


def evaluate_int(expression: str, constants: dict[str, int] | None = None) -> int:
    """Evaluate a C#/GLSL integer constant expression made of literals (decimal or hex, with or without a u/l
    suffix), + - * / ( ) and known names."""
    expression = re.sub(r"\b(0[xX][0-9A-Fa-f]+|\d+)[uUlL]+\b", r"\1", expression.strip())
    try:
        tree = ast.parse(expression, mode="eval")
    except SyntaxError as exc:
        raise CheckError(f"cannot evaluate integer expression {expression!r}") from exc

    def walk(node: ast.AST) -> int:
        if isinstance(node, ast.Expression):
            return walk(node.body)
        if isinstance(node, ast.Constant) and isinstance(node.value, int) and not isinstance(node.value, bool):
            return node.value
        if isinstance(node, ast.Name) and constants is not None and node.id in constants:
            return constants[node.id]
        if isinstance(node, ast.UnaryOp) and isinstance(node.op, (ast.USub, ast.UAdd)):
            value = walk(node.operand)
            return -value if isinstance(node.op, ast.USub) else value
        if isinstance(node, ast.BinOp) and isinstance(node.op, (ast.Add, ast.Sub, ast.Mult, ast.Div, ast.FloorDiv)):
            left, right = walk(node.left), walk(node.right)
            if isinstance(node.op, ast.Add):
                return left + right
            if isinstance(node.op, ast.Sub):
                return left - right
            if isinstance(node.op, ast.Mult):
                return left * right
            if right == 0:
                raise CheckError(f"division by zero in {expression!r}")
            return int(left / right)  # C# and GLSL integer division truncates toward zero
        raise CheckError(f"unsupported integer expression {expression!r}")

    return walk(tree)


# ---------------------------------------------------------------------------------------------------------------
# C# struct layout
# ---------------------------------------------------------------------------------------------------------------

class CsField:
    def __init__(self, name: str, type_name: str, offset: int):
        self.name = name
        self.type_name = type_name
        self.size, self.align, self.kind, self.components = CS_TYPES[type_name]
        self.offset = offset

    @property
    def end(self) -> int:
        return self.offset + self.size

    def __repr__(self) -> str:
        return f"{self.name}({self.type_name})@{self.offset}"


class CsStruct:
    def __init__(self, name: str, fields: list[CsField], constants: dict[str, int], layout: str,
                 pack: int, declared_size: int | None, size: int):
        self.name = name
        self.fields = fields
        self.constants = constants
        self.layout = layout
        self.pack = pack
        self.declared_size = declared_size
        self.size = size


def _matching_brace(text: str, start: int) -> int:
    depth = 0
    for index in range(start, len(text)):
        if text[index] == "{":
            depth += 1
        elif text[index] == "}":
            depth -= 1
            if depth == 0:
                return index
    raise CheckError("unbalanced braces")


def _members(body: str) -> list[str]:
    """Split a type body into top-level members (ending with ';' or with a closing block)."""
    members, current, depth = [], [], 0
    for char in body:
        current.append(char)
        if char == "{":
            depth += 1
        elif char == "}":
            depth -= 1
            if depth == 0:
                members.append("".join(current).strip())
                current = []
        elif char == ";" and depth == 0:
            members.append("".join(current).strip())
            current = []
    tail = "".join(current).strip()
    if tail:
        members.append(tail)
    return [member for member in members if member]


def parse_cs_struct(path: Path, name: str) -> CsStruct:
    if not path.is_file():
        raise CheckError(f"{path} not found")
    text = strip_csharp(path.read_text(encoding="utf-8"))
    match = re.search(r"\bstruct\s+" + re.escape(name) + r"\b", text)
    if not match:
        raise CheckError(f"{path.name}: no struct {name}")
    boundary = max(text.rfind(c, 0, match.start()) for c in ";{}")
    preamble = text[boundary + 1:match.start()]
    open_brace = text.find("{", match.end())
    if open_brace < 0:
        raise CheckError(f"{path.name}: struct {name} has no body")
    body = text[open_brace + 1:_matching_brace(text, open_brace)]

    constants = cs_constants(body)
    declarations: list[tuple[str, str]] = []
    for member in _members(body):
        member = re.sub(r"^\s*(\[[^\]]*\]\s*)+", "", member).strip().rstrip(";").strip()
        if re.search(r"\{\s*(get|set|init)\b", member):
            raise CheckError(f"{path.name}: {name} has an auto-property ({member.split('{')[0].strip()}); "
                             "properties add hidden fields, use plain fields")
        if re.search(r"\bstatic\b|\bconst\b|\(|=>|\{", member):
            continue  # static members, methods, constructors, expression-bodied members
        field = re.match(r"^((?:(?:public|internal|private|protected|readonly|volatile|new)\s+)*)"
                         r"([A-Za-z_][\w.]*)\s+([A-Za-z_]\w*(?:\s*,\s*[A-Za-z_]\w*)*)\s*(=.*)?$", member, re.DOTALL)
        if not field:
            raise CheckError(f"{path.name}: cannot read member of {name}: {member!r}")
        if "fixed" in field.group(1):
            raise CheckError(f"{path.name}: fixed buffers are not supported in {name}")
        type_name = field.group(2).split(".")[-1]
        for field_name in re.split(r"\s*,\s*", field.group(3).strip()):
            declarations.append((field_name, type_name))

    layout_match = re.search(r"StructLayout\s*\(([^)]*)\)", preamble)
    layout_args = layout_match.group(1) if layout_match else ""
    if "LayoutKind.Explicit" in layout_args:
        raise CheckError(f"{path.name}: {name} uses LayoutKind.Explicit; this checker expects Sequential")
    layout = "Sequential" if (not layout_match or "LayoutKind.Sequential" in layout_args) else layout_args
    pack_match = re.search(r"\bPack\s*=\s*([^,)]+)", layout_args)
    pack = evaluate_int(pack_match.group(1), constants) if pack_match else 0
    size_match = re.search(r"\bSize\s*=\s*([^,)]+)", layout_args)
    declared_size = evaluate_int(size_match.group(1), constants) if size_match else None

    fields: list[CsField] = []
    offset, max_align = 0, 1
    for field_name, type_name in declarations:
        if type_name not in CS_TYPES:
            raise CheckError(f"{path.name}: {name}.{field_name} has type {type_name}, which this checker does not "
                             f"know (known: {', '.join(sorted(CS_TYPES))})")
        align = CS_TYPES[type_name][1]
        if pack:
            align = min(align, pack)
        offset = (offset + align - 1) // align * align
        fields.append(CsField(field_name, type_name, offset))
        offset += CS_TYPES[type_name][0]
        max_align = max(max_align, align)
    size = (offset + max_align - 1) // max_align * max_align
    if declared_size is not None:
        size = max(size, declared_size)
    return CsStruct(name, fields, constants, layout, pack, declared_size, size)


# ---------------------------------------------------------------------------------------------------------------
# Constants and GLSL blocks
# ---------------------------------------------------------------------------------------------------------------

def read_code(path: Path) -> str:
    """A C# file without comments and string contents."""
    if not path.is_file():
        raise CheckError(f"{path} not found")
    return strip_csharp(path.read_text(encoding="utf-8"))


def cs_constants(text: str) -> dict[str, int]:
    """Every integer constant in C# code that a later one or a literal defines."""
    constants: dict[str, int] = {}
    for declaration in re.findall(r"\bconst\s+(?:int|uint)\s+([^;]+);", text):
        for name, expression in re.findall(r"(\w+)\s*=\s*([^,]+)", declaration):
            try:
                constants[name] = evaluate_int(expression, constants)
            except CheckError:
                continue  # made from something this reader does not know
    return constants


def glsl_constants(text: str) -> dict[str, int]:
    constants: dict[str, int] = {}
    for name, expression in re.findall(r"\bconst\s+(?:int|uint)\s+(\w+)\s*=\s*([^;]+);", text):
        constants[name] = evaluate_int(expression, constants)
    return constants


class GlslMember:
    def __init__(self, name: str, type_name: str, offset: int):
        self.name, self.type_name, self.offset = name, type_name, offset
        self.kind, self.components, _, self.size = GLSL_TYPES[type_name]


def glsl_members(text: str, name: str, kind: str) -> tuple[list[GlslMember], int]:
    """The members of a push-constant block or a struct with their std430 offsets, and its size."""
    pattern = rf"layout\s*\(\s*push_constant\s*\)\s*uniform\s+{name}\s*\{{" if kind == "push" else rf"\bstruct\s+{name}\s*\{{"
    match = re.search(pattern, text)
    if not match:
        raise CheckError(f"no {'push-constant block' if kind == 'push' else 'struct'} {name}")
    body = text[match.end():_matching_brace(text, match.end() - 1)]
    members: list[GlslMember] = []
    offset, widest = 0, 4
    for declaration in (piece.strip() for piece in body.split(";")):
        if not declaration:
            continue
        parts = re.fullmatch(r"(\w+)\s+(\w+(?:\s*,\s*\w+)*)", declaration)
        if not parts or parts.group(1) not in GLSL_TYPES:
            raise CheckError(f"{name}: cannot read member {declaration!r}")
        for member in re.split(r"\s*,\s*", parts.group(2)):
            _, _, align, size = GLSL_TYPES[parts.group(1)]
            offset = (offset + align - 1) // align * align
            members.append(GlslMember(member, parts.group(1), offset))
            offset += size
            widest = max(widest, align)
    return members, (offset + widest - 1) // widest * widest


# ---------------------------------------------------------------------------------------------------------------
# Compiling, and reading SPIR-V
# ---------------------------------------------------------------------------------------------------------------

def find_tool(name: str) -> Path | None:
    executable = name + (".exe" if os.name == "nt" else "")
    candidates: list[Path] = []
    sdk = os.environ.get("VULKAN_SDK")
    if sdk:
        candidates += [Path(sdk) / folder / executable for folder in ("bin", "Bin")]
    located = shutil.which(executable)
    if located:
        candidates.append(Path(located))
    home_sdk = Path.home() / "VulkanSDK"
    if home_sdk.is_dir():
        for pattern in (f"*/macOS/bin/{executable}", f"*/x86_64/bin/{executable}", f"*/Bin/{executable}",
                        f"*/bin/{executable}"):
            candidates += sorted(home_sdk.glob(pattern), reverse=True)
    return next((path for path in candidates if path.is_file() and os.access(path, os.X_OK)), None)


def find_shaderc(given: Path | None) -> Path | None:
    if given is not None:
        return given if given.is_file() else None
    names = ("shaderc_shared.dll", "libshaderc_shared.so", "libshaderc_shared.so.1", "libshaderc_shared.dylib")
    candidates: list[Path] = []
    if os.environ.get("SHADERC_LIBRARY"):
        candidates.append(Path(os.environ["SHADERC_LIBRARY"]))
    folders: list[Path] = []
    if os.environ.get("VULKAN_SDK"):
        folders += [Path(os.environ["VULKAN_SDK"]) / folder for folder in ("Bin", "bin", "lib")]
    home_sdk = Path.home() / "VulkanSDK"
    if home_sdk.is_dir():
        for pattern in ("*/macOS/lib", "*/x86_64/lib", "*/Bin", "*/lib"):
            folders += sorted(home_sdk.glob(pattern), reverse=True)
    if os.environ.get("KSA_GAME_DIR"):
        folders.append(Path(os.environ["KSA_GAME_DIR"]))
    if os.environ.get("ProgramFiles"):
        folders.append(Path(os.environ["ProgramFiles"]) / "Ahwoo" / "Games" / "Kitten Space Agency")
    candidates += [folder / name for folder in folders for name in names]
    found = next((path for path in candidates if path.is_file()), None)
    if found is None and os.name != "nt" and (located := ctypes.util.find_library("shaderc_shared")):
        return Path(located)  # a name the loader resolves
    return found


class IncludeResult(ctypes.Structure):
    _fields_ = [("source_name", ctypes.c_char_p), ("source_name_length", ctypes.c_size_t),
                ("content", ctypes.c_char_p), ("content_length", ctypes.c_size_t), ("user_data", ctypes.c_void_p)]


RESOLVE = ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p, ctypes.c_char_p, ctypes.c_int, ctypes.c_char_p, ctypes.c_size_t)
RELEASE = ctypes.CFUNCTYPE(None, ctypes.c_void_p, ctypes.POINTER(IncludeResult))


class Compiler:
    """shaderc through its C API, set up as KSA sets it up."""

    KINDS = {".vert": 0, ".frag": 1, ".comp": 2}

    def __init__(self, library: Path):
        self.path = library
        self.lib = lib = ctypes.CDLL(str(library))
        for name, result, arguments in (
                ("shaderc_compiler_initialize", ctypes.c_void_p, []),
                ("shaderc_compile_options_initialize", ctypes.c_void_p, []),
                ("shaderc_compile_options_release", None, [ctypes.c_void_p]),
                ("shaderc_compile_options_set_target_env", None, [ctypes.c_void_p, ctypes.c_int, ctypes.c_uint32]),
                ("shaderc_compile_options_set_target_spirv", None, [ctypes.c_void_p, ctypes.c_int]),
                ("shaderc_compile_options_add_macro_definition", None,
                 [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_size_t, ctypes.c_char_p, ctypes.c_size_t]),
                ("shaderc_compile_options_set_include_callbacks", None, [ctypes.c_void_p, RESOLVE, RELEASE, ctypes.c_void_p]),
                ("shaderc_compile_into_spv", ctypes.c_void_p,
                 [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_size_t, ctypes.c_int, ctypes.c_char_p, ctypes.c_char_p, ctypes.c_void_p]),
                ("shaderc_result_get_compilation_status", ctypes.c_int, [ctypes.c_void_p]),
                ("shaderc_result_get_num_warnings", ctypes.c_size_t, [ctypes.c_void_p]),
                ("shaderc_result_get_error_message", ctypes.c_char_p, [ctypes.c_void_p]),
                ("shaderc_result_get_length", ctypes.c_size_t, [ctypes.c_void_p]),
                ("shaderc_result_get_bytes", ctypes.c_void_p, [ctypes.c_void_p]),
                ("shaderc_result_release", None, [ctypes.c_void_p])):
            function = getattr(lib, name)
            function.restype, function.argtypes = result, arguments
        self.handle = lib.shaderc_compiler_initialize()
        self.held: dict[int, IncludeResult] = {}
        self.resolve, self.release = RESOLVE(self._resolve), RELEASE(self._release)

    def _resolve(self, _user, requested, _kind, requesting, _depth) -> int:
        target = Path(requesting.decode()).parent / requested.decode()
        try:
            name, content = str(target).encode(), target.read_bytes()
        except OSError as exc:
            name, content = b"", str(exc).encode()  # an empty name tells shaderc that this is an error message
        result = IncludeResult(name, len(name), content, len(content), None)
        address = ctypes.addressof(result)
        self.held[address] = result
        return address

    def _release(self, _user, result) -> None:
        self.held.pop(ctypes.addressof(result.contents), None)

    def compile(self, path: Path, defines: tuple[str, ...]) -> tuple[bytes | None, str]:
        """The SPIR-V, or None, and shaderc's errors and warnings."""
        lib, source = self.lib, path.read_bytes()
        options = lib.shaderc_compile_options_initialize()
        lib.shaderc_compile_options_set_target_env(options, 0, (1 << 22) | (4 << 12))  # Vulkan 1.4
        lib.shaderc_compile_options_set_target_spirv(options, 0x010600)
        lib.shaderc_compile_options_set_include_callbacks(options, self.resolve, self.release, None)
        for define in defines:
            lib.shaderc_compile_options_add_macro_definition(options, define.encode(), len(define), None, 0)
        result = lib.shaderc_compile_into_spv(self.handle, source, len(source), self.KINDS[path.suffix], str(path).encode(), b"main", options)
        try:
            message = (lib.shaderc_result_get_error_message(result) or b"").decode("utf-8", "replace").strip()
            if lib.shaderc_result_get_compilation_status(result) != 0:
                return None, message
            return ctypes.string_at(lib.shaderc_result_get_bytes(result), lib.shaderc_result_get_length(result)), message
        finally:
            lib.shaderc_result_release(result)
            lib.shaderc_compile_options_release(options)


class Spirv:
    """What the checks need of a module: member names and offsets of its structs, array strides, and its resources."""

    def __init__(self, code: bytes):
        words = struct.unpack(f"<{len(code) // 4}I", code)
        if words[0] != 0x07230203:
            raise CheckError("not SPIR-V")
        names: dict[int, str] = {}
        member_names: dict[int, dict[int, str]] = {}
        offsets: dict[int, dict[int, int]] = {}
        decorations: dict[int, dict[int, int]] = {}
        pointers: dict[int, int] = {}
        arrays: dict[int, int] = {}
        kinds: dict[int, str] = {}
        variables: list[tuple[int, int, int]] = []
        at = 5
        while at < len(words):
            opcode, count = words[at] & 0xFFFF, words[at] >> 16
            a = words[at + 1:at + count]
            at += count
            if opcode == 5:
                names[a[0]] = self._text(a[1:])
            elif opcode == 6:
                member_names.setdefault(a[0], {})[a[1]] = self._text(a[2:])
            elif opcode == 71:
                decorations.setdefault(a[0], {})[a[1]] = a[2] if len(a) > 2 else 1
            elif opcode == 72 and a[2] == 35:
                offsets.setdefault(a[0], {})[a[1]] = a[3]
            elif opcode == 25:
                kinds[a[0]] = "storage image" if a[6] == 2 else "image"
            elif opcode == 27:
                kinds[a[0]] = "sampled image"
            elif opcode == 30:
                kinds[a[0]] = "struct"
            elif opcode in (28, 29):
                arrays[a[0]] = a[1]
            elif opcode == 32:
                pointers[a[0]] = a[2]
            elif opcode == 59:
                variables.append((a[0], a[1], a[2]))
        # glslang gives a struct used under two layouts two types of one name; only one of them has offsets.
        self.structs = {names.get(i, ""): [(member_names.get(i, {}).get(k, ""), offset) for k, offset in sorted(members.items())]
                        for i, members in offsets.items()}
        self.strides = {names.get(element, ""): decorations.get(array, {}).get(6) for array, element in arrays.items()
                        if 6 in decorations.get(array, {}) and element in offsets}
        self.resources = {(d.get(34, 0), d[33]): "storage buffer" if storage == 12 else kinds.get(pointers.get(pointer, 0), "?")
                          for pointer, variable, storage in variables if 33 in (d := decorations.get(variable, {}))}

    @staticmethod
    def _text(words: tuple[int, ...]) -> str:
        return struct.pack(f"<{len(words)}I", *words).split(b"\0", 1)[0].decode("utf-8", "replace")


def run(command: list[str], cwd: Path) -> tuple[int, str]:
    try:
        result = subprocess.run(command, cwd=str(cwd), stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                text=True, timeout=120, check=False)
    except (OSError, subprocess.TimeoutExpired) as exc:
        return 1, str(exc)
    return result.returncode, result.stdout.strip()


def indent(text: str) -> str:
    return "\n      ".join(text.splitlines()[:40])


# ---------------------------------------------------------------------------------------------------------------
# Checks
# ---------------------------------------------------------------------------------------------------------------

def check_manifest(root: Path, report: Reporter) -> list[Path]:
    manifest = root / SHADER_MANIFEST
    try:
        tree = ET.parse(manifest)
    except (OSError, ET.ParseError) as exc:
        report.fail(f"{SHADER_MANIFEST} parses", str(exc))
        return []
    shaders = [element for element in tree.iter() if element.tag == "Shader"]
    report.check(bool(shaders), f"{SHADER_MANIFEST} declares shaders", "no <Shader> elements")
    ids = [element.get("Id") for element in shaders]
    report.check(all(ids) and len(set(ids)) == len(ids), f"{SHADER_MANIFEST}: shader Ids are present and unique",
                 f"Ids: {ids}")
    paths: list[Path] = []
    for element in shaders:
        raw, name = element.get("Path") or "", element.get("Id")
        posix = PurePosixPath(raw)
        target = (root / raw).resolve() if raw else root
        description = f"<Shader Id={name!r} Path={raw!r}>"
        if not raw or "\\" in raw or posix.is_absolute() or ".." in posix.parts:
            report.fail(f"{description}: path is relative and uses forward slashes", "fix the Path attribute")
        elif not target.is_relative_to(root.resolve()) or not target.is_file():
            report.fail(f"{description}: file exists", f"missing {raw}")
        elif posix.suffix not in STAGES:
            report.fail(f"{description}: extension is .vert, .frag or .comp",
                        "KSA picks the stage from the extension (ShaderModuleUtils.ShaderStageFromFileExtension)")
        else:
            expected = f"SkyFawkes_{posix.stem}_{STAGES[posix.suffix]}"
            report.check(name == expected, f"{description}: exists, and its Id names file and stage", f"expected {expected}")
            paths.append(root / raw)
    files = {path for path in (root / SHADER_DIR).glob("*.*") if path.suffix in STAGES}
    report.check(files == set(paths), f"every one of the {len(files)} shaders in {SHADER_DIR}/ is declared",
                 f"not declared: {sorted(path.name for path in files - set(paths))}")
    return paths


def check_renderer_list(root: Path, entries: list[Path], report: Reporter) -> None:
    """PlasmaRenderer.ShaderIds is indexed by its enums: compute passes in order, then two shaders for every draw."""
    code = read_code(root / RESOURCES_CS)
    raw = strip_c_comments((root / RESOURCES_CS).read_text(encoding="utf-8"))
    block = re.search(r"\bShaderIds\s*=\s*\[(.*?)\]", raw, re.DOTALL)
    listed = re.findall(r'"([^"]+)"', block.group(1)) if block else []
    enums = {name: [item.strip() for item in body.split(",") if item.strip()]
             for name, body in re.findall(r"\benum\s+(\w+)\s*\{([^}]*)\}", code)}
    passes, draws = enums.get("Pass", [])[:-1], enums.get("Draws", [])[:-1]  # the last of each is its count
    declared = {f"SkyFawkes_{path.stem}_{STAGES[path.suffix]}" for path in entries}
    report.check(bool(listed) and set(listed) == declared and len(listed) == len(declared),
                 f"PlasmaRenderer.ShaderIds lists exactly the {len(declared)} shaders of the manifest",
                 f"only in C#: {sorted(set(listed) - declared)}; only in the manifest: {sorted(declared - set(listed))}")
    problems = []
    if len(listed) != len(passes) + 2 * len(draws):
        problems.append(f"{len(listed)} ids for {len(passes)} passes and {len(draws)} draws")
    for name, shader in zip(passes, listed):
        if shader != f"SkyFawkes_Gas{name}_Comp":
            problems.append(f"Pass.{name} would run {shader}")
    for i, name in enumerate(draws):
        pair = listed[len(passes) + 2 * i:len(passes) + 2 * i + 2]
        stem = pair[0].removesuffix("_Vert").removeprefix("SkyFawkes_") if pair else "?"
        if len(pair) != 2 or pair[1] != f"SkyFawkes_{stem}_Frag" or not pair[0].endswith("_Vert") \
                or name.rstrip("s") not in stem:
            problems.append(f"Draws.{name} would use {pair}")
    report.check(bool(passes) and bool(draws) and not problems,
                 f"ShaderIds are in the order of Pass ({', '.join(passes)}) and Draws ({', '.join(draws)})",
                 "\n      ".join(problems))


def check_includes(root: Path, entries: list[Path], report: Reporter) -> None:
    include_root = (root / INCLUDE_DIR).resolve()
    library = sorted((root / INCLUDE_DIR).glob("*.glsl")) if include_root.is_dir() else []
    report.check(bool(library), f"shared GLSL lives in {INCLUDE_DIR}/", "no .glsl files found there")
    for path in entries + library:
        relative = path.relative_to(root).as_posix()
        try:
            text = strip_c_comments(path.read_text(encoding="utf-8"))
        except (OSError, UnicodeDecodeError) as exc:
            report.fail(f"{relative}: readable", str(exc))
            continue
        problems = []
        includes = INCLUDE_DIRECTIVE.findall(text)
        for argument in includes:
            quoted = re.fullmatch(r'"([^"]+)"', argument)
            if not quoted:
                problems.append(f"#include {argument}: use a quoted name (KSA resolves every include relative "
                                "to the including file; <...> has no search path)")
                continue
            name = quoted.group(1)
            parts = PurePosixPath(name).parts
            if "\\" in name or PurePosixPath(name).is_absolute() or re.match(r"^[A-Za-z]:", name) \
                    or any(part in (".", "..") for part in parts):
                problems.append(f'#include "{name}": must be a plain relative path with forward slashes')
                continue
            target = (path.parent / name).resolve()
            if path.parent.resolve() == (root / SHADER_DIR).resolve() and not (
                    name.startswith(INCLUDE_PREFIX) and len(parts) == 3):
                problems.append(f'#include "{name}": entry shaders must include "{INCLUDE_PREFIX}<file>"')
                continue
            if target.parent != include_root:
                problems.append(f'#include "{name}": resolves (relative to {relative}, as KSA does) to '
                                f"{target}, outside {INCLUDE_DIR}/")
                continue
            if not target.is_file():
                problems.append(f'#include "{name}": {target.relative_to(root.resolve()).as_posix()} does not exist')
        if includes:
            extension = INCLUDE_EXTENSION.search(text)
            first_include = INCLUDE_DIRECTIVE.search(text)
            if not extension:
                problems.append("has #include but no '#extension GL_GOOGLE_include_directive : require'")
            elif first_include and extension.start() > first_include.start():
                problems.append("'#extension GL_GOOGLE_include_directive : require' comes after the first #include")
        summary = f"{len(includes)} include(s), resolved like KSA relative to the including file, all land in " \
            f"{INCLUDE_DIR}/" if includes else "no includes"
        report.check(not problems, f"{relative}: include rule ({summary})", "\n      ".join(problems))


def expand(path: Path, seen: set[Path] | None = None) -> str:
    """A shader's source with its includes in place, without comments."""
    seen = set() if seen is None else seen
    if path in seen or not path.is_file():
        return ""
    seen.add(path)
    text = strip_c_comments(path.read_text(encoding="utf-8"))
    return INCLUDE_DIRECTIVE.sub(lambda m: expand((path.parent / m.group(1).strip('"<>')).resolve(), seen), text)


def check_structs(root: Path, report: Reporter) -> dict[str, list[GlslMember]]:
    layouts: dict[str, list[GlslMember]] = {}
    for name, kind, file in SHARED_STRUCTS:
        try:
            members, size = glsl_members(strip_c_comments((root / file).read_text(encoding="utf-8")), name, kind)
            other = parse_cs_struct(root / PUSH_CS, name)
        except (CheckError, OSError, UnicodeDecodeError) as exc:
            report.fail(f"{name} readable from {PUSH_CS} and {file}", str(exc))
            continue
        layouts[name] = members
        problems, covered = [], set()
        for member in members:
            start, end = member.offset, member.offset + member.size
            fields = [f for f in other.fields if start <= f.offset < end]
            covered.update(f.name for f in fields)
            stem = member.name.rstrip("s").lower()  # otherCells is OtherCellsX, OtherCellsY, OtherCellsZ; dims DimX...
            if not fields or fields[0].offset != start or fields[-1].end != end \
                    or any(a.end != b.offset for a, b in zip(fields, fields[1:])) \
                    or any(f.kind != member.kind or not f.name.lower().startswith(stem) for f in fields) \
                    or sum(f.components for f in fields) != member.components:
                problems.append(f"{member.type_name} {member.name} at {start}: C# has {fields or 'nothing'} there")
        problems += [f"C# {f} is in no GLSL member" for f in other.fields if f.name not in covered]
        if other.layout != "Sequential":
            problems.append(f"StructLayout is {other.layout}, not Sequential")
        if other.size != size:
            problems.append(f"C# has {other.size} bytes, GLSL {size}")
        report.check(not problems, f"{name}: C# and GLSL agree on its {len(members)} members, their names, types and "
                     f"offsets, and its {size} bytes", "\n      ".join(problems))
        if kind == "push":
            report.check(size <= MAX_PUSH_SIZE, f"{name}: no larger than {MAX_PUSH_SIZE} bytes of push constants", f"{size}")
    return layouts


def check_shared_values(root: Path, report: Reporter) -> None:
    sources = {path.name: strip_c_comments(path.read_text(encoding="utf-8")) for path in (root / SHADER_DIR).rglob("*.*")}
    push, box, resources, draw = (cs_constants(read_code(root / file)) for file in (PUSH_CS, BOX_CS, RESOURCES_CS, DRAW_CS))
    tuning = cs_constants(read_code(root / TUNING_CS))
    points = tuning.get("SurfacePoints", 0)
    gas = glsl_constants(sources["Gas.glsl"])
    for name in ("Fresh", "Count"):
        report.check(gas.get(f"GAS_{name.upper()}") == push.get(name) is not None, f"GAS_{name.upper()} == GasPush.{name} ({push.get(name)})",
                     f"GLSL {gas.get(f'GAS_{name.upper()}')}")

    segments = glsl_constants(sources["Streamer.vert"]).get("SEGMENTS", 0)
    report.check(0 < 6 * segments == draw.get("StreamerVertices"), f"Streamer.vert: {segments} quads of 6 vertices == StreamerVertices",
                 f"C# {draw.get('StreamerVertices')}")
    plume = glsl_constants(sources["Streamer.vert"]).get("PLUME_SEGMENTS", 0)
    report.check(0 < 6 * plume == draw.get("PlumeVertices"), f"Streamer.vert: {plume} quads of 6 vertices of the plume == PlumeVertices",
                 f"C# {draw.get('PlumeVertices')}")
    for file, constant in (("Spark.vert", "SparkVertices"), ("Glow.vert", "BoxVertices")):
        match = re.search(r"\bcorners\[(\d+)\]", sources[file])
        count = int(match.group(1)) if match else 0
        report.check(0 < count == draw.get(constant), f"{file}: corners[{count}] == {constant}", f"C# {draw.get(constant)}")

    places = glsl_constants(sources["Streams.glsl"]).get("STREAM_POINTS", 0)
    report.check(0 < places == tuning.get("StreamPoints"), f"STREAM_POINTS == LookTuning.StreamPoints ({places})", f"C# {tuning.get('StreamPoints')}")

    stats = re.search(r"\bbuffer\s+StatsBuffer\s*\{([^}]*)\}", sources["Gas.glsl"])
    words = len(re.findall(r"\buint\s+\w+\s*;", stats.group(1))) if stats else 0
    report.check(0 < words <= box.get("StatisticsWords", 0), f"StatsBuffer: {words} counters fit GasBox.StatisticsWords ({box.get('StatisticsWords')})")

    # The group counts in PlasmaRenderer.Compute.cs divide by these.
    groups = {name: tuple(int(n) for n in re.findall(r"\blocal_size_[xyz]\s*=\s*(\d+)", text)) for name, text in sources.items() if name.endswith(".comp")}
    wrong = {name: size for name, size in groups.items() if size != ((64,) if name in ("GasEmitters.comp", "GasStreams.comp") else (4, 4, 4))}
    report.check(not wrong, f"{len(groups)} compute shaders: groups of 4 x 4 x 4 cells, the emitters' and the streams' of 64 points", f"{wrong}")
    report.check(points > 0 and points % 64 == 0, f"LookTuning.SurfacePoints ({points}) fills whole groups of 64")
    noise = resources.get("NoiseCells", 0)
    finest = max((int(period) for period in re.findall(r"\bNoise\(at, (\d+)", sources["GasNoise.comp"])), default=0)
    report.check(noise % 4 == 0 and 0 < 2 * finest <= noise, f"the noise block ({noise} cells) fills whole groups and has 2 cells for each of its {finest} finest features")
    tiers = re.search(r"\bTiers\s*=>\s*\[([^\]]*)\]", read_code(root / PLANNER_CS))
    sizes = [int(n) for n in tiers.group(1).split(",")] if tiers else []
    report.check(bool(sizes) and all(n % 16 == 0 for n in sizes), f"every box size ({', '.join(map(str, sizes))}) fills whole groups of cells and of bricks")


BINDING = re.compile(r"layout\s*\(([^)]*\bbinding\s*=\s*\d+[^)]*)\)\s*([^;{]*)")


def layout_kinds(code: str, name: str) -> dict[int, str]:
    """The bindings KSA's Utils.BuildDescriptorSetLayout makes of `new Utils.BindingCounts { ... }`: storage images
    first, then sampled images, then storage buffers."""
    match = re.search(rf"\b{name}\s*(?:=>|=)\s*new(?:\s+Utils\.BindingCounts)?\s*\(\s*\)\s*\{{([^}}]*)\}}", code)
    if not match:
        raise CheckError(f"cannot find the binding counts {name}")
    counts = {key: int(value) for key, value in re.findall(r"(\w+)\s*=\s*(\d+)", match.group(1))}
    unknown = set(counts) - {"StorageImages", "ImageSamplers", "StorageBuffers"}
    if unknown:
        raise CheckError(f"{name}: this checker does not know {sorted(unknown)}")
    kinds = ["storage image"] * counts.get("StorageImages", 0) + ["sampled image"] * counts.get("ImageSamplers", 0) \
        + ["storage buffer"] * counts.get("StorageBuffers", 0)
    return dict(enumerate(kinds))


def expected_bindings(root: Path) -> dict[str, dict[tuple[int, int], str]]:
    """Set and binding -> kind, for every shader by its file's stem."""
    box, resources = read_code(root / BOX_CS), read_code(root / RESOURCES_CS)
    sets = {"box": layout_kinds(box, "ComputeBindings"), "draw": layout_kinds(box, "DrawBindings"),
            "view": layout_kinds(resources, "ViewBindings"), "noise": {0: "storage image"},
            "voxels": {i: "storage buffer" for i in range(VOXEL_BUFFERS)}}
    result = {}
    for path in (root / SHADER_DIR).glob("*.*"):
        if path.suffix == ".comp":
            used = ["noise"] if path.stem == "GasNoise" else ["box"] + ([SECOND_SETS[path.stem]] if path.stem in SECOND_SETS else [])
        else:
            used = ["view", "draw"]
        result[path.name] = {(s, binding): kind for s, name in enumerate(used) for binding, kind in sets[name].items()}
    return result


def check_bindings(root: Path, entries: list[Path], expected: dict, report: Reporter) -> None:
    box, resources = read_code(root / BOX_CS), read_code(root / RESOURCES_CS)
    problems, count = [], 0
    for path in entries:
        seen: dict[tuple[int, int], str] = {}
        for qualifiers, rest in BINDING.findall(expand(path.resolve())):
            numbers = {key: int(value) for key, value in re.findall(r"\b(set|binding)\s*=\s*(\d+)", qualifiers)}
            key = (numbers.get("set", 0), numbers["binding"])
            kind = "storage buffer" if re.search(r"\bbuffer\b", rest) else "sampled image" if "sampler" in rest else "storage image" if "image" in rest else "?"
            count += 1
            where = f"{path.name}: set {key[0]} binding {key[1]} ({rest.strip()})"
            if key in seen:
                problems.append(f"{where} is declared twice")
            seen[key] = kind
            if expected[path.name].get(key) != kind:
                problems.append(f"{where}: the layout has {expected[path.name].get(key, 'nothing')} there")
            if kind == "storage image":
                image_format = next((IMAGE_FORMATS[q.strip()] for q in qualifiers.split(",") if q.strip() in IMAGE_FORMATS), None)
                if image_format is None or f"VkFormat.{image_format}" not in (resources if path.stem == "GasNoise" else box):
                    problems.append(f"{where}: no image of its format is made in C#")
            if "fractions" in rest.lower() and key != (1, VOXEL_FRACTIONS_BINDING):
                problems.append(f"{where}: the voxelizer's open fractions are binding {VOXEL_FRACTIONS_BINDING}")
    report.check(count > 0 and not problems, f"{count} descriptor bindings of {len(entries)} shaders are of the kind their set layouts have, "
                 "and the images of the format C# makes", "\n      ".join(problems))


def check_voxelizer(root: Path, report: Reporter) -> None:
    """The binding and cell order of the game's own voxels, where a copy of its shaders is at hand."""
    places = [root.parents[2] / "ksa-game-assemblies" / "current" / "Content"] if len(root.parents) > 2 else []
    if os.environ.get("KSA_DLL_DIR"):
        places.insert(0, Path(os.environ["KSA_DLL_DIR"]).parent / "Content")
    folder = next((p / "Core/Shaders/Aero/Geometry" for p in places if (p / "Core/Shaders/Aero/Geometry").is_dir()), None)
    if folder is None:
        found = [str(p) for p in places if p.is_dir()]
        if found:
            report.check(False, "KSA's voxelizer shaders are where they were", f"no Core/Shaders/Aero/Geometry in {', '.join(found)}")
        else:
            print("INFO: no copy of the game's shaders; its voxel layout is not compared")
        return
    text = "\n".join(strip_c_comments(path.read_text(encoding="utf-8")) for path in sorted(folder.glob("*.glsl")))
    binding = re.search(r"\bAERO_GEOMETRY_FRACTIONS_BINDING\s*=?\s*(\d+)", text)
    flat = re.sub(r"\s+", " ", text)
    report.check(binding is not None and int(binding.group(1)) == VOXEL_FRACTIONS_BINDING
                 and "(cell.z * volume.cells.y + cell.y) * volume.cells.x + cell.x" in flat,
                 f"KSA's voxelizer: open fractions at binding {VOXEL_FRACTIONS_BINDING}, cells numbered along x, then y, then z",
                 f"binding {binding.group(1) if binding else 'not found'}, or AeroGeometryCellIndex changed ({folder})")


VARYING = re.compile(r"layout\s*\(\s*location\s*=\s*(\d+)\s*\)\s*((?:(?:flat|centroid|smooth|noperspective|sample)\s+)*)(in|out)\s+"
                     r"((?:(?:flat|centroid|highp|mediump)\s+)*)(\w+)\s+(\w+)\s*;")


def varyings(text: str, direction: str) -> dict[int, tuple[str, str, set[str]]]:
    return {int(location): (kind, name, set((before + after).split()))
            for location, before, way, after, kind, name in VARYING.findall(text) if way == direction}


def check_varyings(root: Path, entries: list[Path], report: Reporter) -> None:
    stems = sorted({path.stem for path in entries if path.suffix == ".vert"})
    fragments = sorted({path.stem for path in entries if path.suffix == ".frag"})
    report.check(bool(stems) and stems == fragments, f"every draw has both stages ({', '.join(stems)})", f".vert {stems}, .frag {fragments}")
    resources = read_code(root / RESOURCES_CS)
    for stem in (s for s in stems if s in fragments):
        vert, frag = (expand((root / SHADER_DIR / (stem + suffix)).resolve()) for suffix in (".vert", ".frag"))
        out, into = varyings(vert, "out"), varyings(frag, "in")
        shown = ", ".join(f"{location} {kind} {name}" for location, (kind, name, _) in sorted(into.items())) or "nothing"
        report.check({k: v[:2] for k, v in out.items()} == {k: v[:2] for k, v in into.items()},
                     f"{stem}: the vertex shader hands over what the fragment shader takes ({shown})", f".vert {out}; .frag {into}")
        loose = [name for kind, name, how in into.values() if not how & {"flat", "centroid"}]
        if stem in SINGLE_SAMPLE_DRAWS:
            report.check(re.search(rf"BuildDraw\(renderer, Draws\.{stem}, \w+, VkSampleCountFlags\._1Bit, onScreen: false\)", resources) is not None,
                         f"{stem}: drawn into a target of one sample a pixel, so its values need no `centroid`", "its pipeline has another sample count")
        else:
            report.check(not loose, f"{stem}: every value is `centroid` or `flat`", f"plain: {', '.join(loose)}")
        whole = [name for kind, name, how in into.values() if kind.startswith(("i", "u")) and "flat" not in how]
        report.check(not whole and not varyings(vert, "in") and {k: v[0] for k, v in varyings(frag, "out").items()} == {0: "vec4"},
                     f"{stem}: no vertex input, one colour output at location 0, integers flat",
                     f"inputs {varyings(vert, 'in')}, outputs {varyings(frag, 'out')}, integers not flat {whole}")


def check_compiled(root: Path, entries: list[Path], expected: dict, layouts: dict[str, list[GlslMember]], compiler: Compiler,
                   report: Reporter) -> None:
    out = root / "artifacts" / "spv"
    try:
        out.mkdir(parents=True, exist_ok=True)
    except OSError as exc:
        report.fail(f"create {out}", str(exc))
        return
    validator = find_tool("spirv-val")
    if validator is None:
        print("INFO: spirv-val is not installed; the SPIR-V is not validated")
    offsets, bindings, seen = [], [], set()
    for path in entries:
        for variant, defines in VARIANTS:
            label = f"{path.name} [{variant}]"
            code, message = compiler.compile(path.resolve(), defines)
            if not report.check(code is not None and not message, f"{label}: compiles without a warning", indent(message)):
                if code is None:
                    continue
            spv = out / f"{path.name}{'' if variant == 'default' else '.rq'}.spv"
            spv.write_bytes(code)
            if validator is not None:
                status, output = run([str(validator), "--target-env", "vulkan1.4", str(spv)], cwd=out)
                report.check(status == 0, f"{label}: spirv-val --target-env vulkan1.4", indent(output))
            try:
                module = Spirv(code)
            except (CheckError, struct.error, IndexError) as exc:
                report.fail(f"{label}: SPIR-V readable", str(exc))
                continue
            for name, members in layouts.items():
                if name not in module.structs:
                    continue
                seen.add(name)
                wanted = [(m.name, m.offset) for m in members]
                if module.structs[name] != wanted:
                    offsets.append(f"{label}: {name} has {module.structs[name]}, the source reads as {wanted}")
                size = members[-1].offset + members[-1].size
                if module.strides.get(name) not in (None, size):
                    offsets.append(f"{label}: an array of {name} has a stride of {module.strides[name]}, C# {size}")
            for key, kind in module.resources.items():
                if expected[path.name].get(key) != kind:
                    bindings.append(f"{label}: set {key[0]} binding {key[1]} is a {kind}, the layout has {expected[path.name].get(key, 'nothing')}")
    report.check(seen == set(layouts) and not offsets, f"SPIR-V: {', '.join(sorted(seen))} have the offsets worked out from the source",
                 "\n      ".join(offsets) or f"not found in any shader: {sorted(set(layouts) - seen)}")
    report.check(not bindings, "SPIR-V: every resource is in its set layout, of the same kind", "\n      ".join(bindings))


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("--root", type=Path, default=DEFAULT_ROOT, help="the mod folder (default: this checkout)")
    parser.add_argument("--shaderc", type=Path, default=None, help="the shaderc_shared library to compile with")
    args = parser.parse_args(argv)
    root = args.root.resolve()
    report = Reporter("check_shaders")
    print(f"Shader checks for {root}")

    entries = check_manifest(root, report)
    check_includes(root, entries, report)
    layouts = check_structs(root, report)
    expected: dict[str, dict[tuple[int, int], str]] = {}
    for name, check in (("the renderer's shader list", lambda: check_renderer_list(root, entries, report)),
                        ("shared constants", lambda: check_shared_values(root, report)),
                        ("set layouts", lambda: expected.update(expected_bindings(root))),
                        ("descriptor bindings", lambda: check_bindings(root, entries, expected, report)),
                        ("the game's voxel layout", lambda: check_voxelizer(root, report)),
                        ("stage interfaces", lambda: check_varyings(root, entries, report))):
        try:
            check()
        except (CheckError, KeyError, OSError, UnicodeDecodeError) as exc:
            report.fail(f"{name} readable", f"{type(exc).__name__}: {exc}")

    library = find_shaderc(args.shaderc)
    if library is None:
        report.fail("shaderc found", "nothing was compiled: install the Vulkan SDK or KSA, or name the library with --shaderc or $SHADERC_LIBRARY")
    elif entries and expected:
        try:
            compiler = Compiler(library)
        except (OSError, AttributeError) as exc:
            report.fail(f"shaderc loads from {library}", str(exc))
            return report.summary()
        print(f"INFO: compiling with {library}")
        check_compiled(root, entries, expected, layouts, compiler, report)
    return report.summary()


if __name__ == "__main__":
    sys.exit(main())
