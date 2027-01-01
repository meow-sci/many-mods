"""Compare motion against the four-line playtest without loading two game instances."""
from pathlib import Path
import argparse
import subprocess
import tempfile

parser = argparse.ArgumentParser()
parser.add_argument("--exhaustive", action="store_true",
                    help="Compare to the current scalar solver testing every edge")
args = parser.parse_args()
here = Path(__file__).resolve().parent
with tempfile.TemporaryDirectory() as temp:
    path = Path(temp)
    for name in ("Cable", "Contacts", "HullIndex"):
        if args.exhaustive:
            old = (here.parent / "ooo-lifeline.lib" / (name + ".cs")).read_text()
            if name == "Contacts":
                start = old.index("        Span<Vector3> chain =")
                end = old.index("        return Resolve(", start)
                old = old[:start] + "        int possible = (1 << Cable.N)-1;\n" + old[end:]
        else:
            old = subprocess.check_output(
                ["git", "show", f"e8869d4a:mods/ooo-lifeline/ooo-lifeline.lib/{name}.cs"],
                cwd=here, text=True)
        (path / (name + ".cs")).write_text(old.replace("namespace OutOfOptions.Lifeline;",
            "using OutOfOptions.Lifeline; namespace Playtest;"), encoding="utf-8")
    body = (here / "Compare.cs.txt").read_text()
    if args.exhaustive:
        body = "#define EXHAUSTIVE\n" + body
    (path / "Compare.cs").write_text(body, encoding="utf-8")
    subprocess.run(["dotnet", "run", "--project", "HostChecks.csproj", "-c", "Release",
                    "--disable-build-servers", "--no-restore", "-p:LifelineBaseline=" + temp], cwd=here, check=True)
