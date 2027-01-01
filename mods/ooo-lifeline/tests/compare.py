"""Compare motion against the four-line playtest without loading two game instances."""
from pathlib import Path
import argparse
import subprocess
import tempfile

parser = argparse.ArgumentParser()
parser.add_argument("--exhaustive", action="store_true",
                    help="Compare to the current scalar solver testing every edge")
parser.add_argument("--previous", action="store_true",
                    help="Compare the full dispatch batch against the friction build 67d2e93d")
args = parser.parse_args()
if args.exhaustive and args.previous:
    parser.error("Choose one reference implementation")
here = Path(__file__).resolve().parent
with tempfile.TemporaryDirectory() as temp:
    path = Path(temp)
    revision = "67d2e93d" if args.previous else "e8869d4a"
    sources = ["Cable", "Contacts", "HullIndex"]
    if args.previous:
        sources.append("CableBatch")
    for name in sources:
        if args.exhaustive:
            old = (here.parent / "ooo-lifeline.lib" / (name + ".cs")).read_text()
            if name == "Contacts":
                for find, replacement in [
                    ("int possible = Candidates(p);", "int possible = (1 << Cable.N)-1;"),
                    ("!Contact(i,p[i],p[i+1],pin,out var hit)", "!Cast(p[i],p[i+1],Skin,out var hit,pin)")
                ]:
                    if old.count(find) != 1:
                        raise RuntimeError(f"Update exhaustive reference for {find}")
                    old = old.replace(find, replacement)
        else:
            old = subprocess.check_output(
                ["git", "show", f"{revision}:mods/ooo-lifeline/ooo-lifeline.lib/{name}.cs"],
                cwd=here, text=True)
        (path / (name + ".cs")).write_text(old.replace("namespace OutOfOptions.Lifeline;",
            "using OutOfOptions.Lifeline; namespace Playtest;"), encoding="utf-8")
    body = (here / "Compare.cs.txt").read_text()
    if args.exhaustive:
        body = "#define EXHAUSTIVE\n" + body
    if args.previous:
        body = "#define PREVIOUS\n" + body
    (path / "Compare.cs").write_text(body, encoding="utf-8")
    subprocess.run(["dotnet", "run", "--project", "HostChecks.csproj", "-c", "Release",
                    "--disable-build-servers", "--no-restore", "-p:LifelineBaseline=" + temp], cwd=here, check=True)
