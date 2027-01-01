"""Compare motion against the four-line playtest without loading two game instances."""
from pathlib import Path
import subprocess
import tempfile

here = Path(__file__).resolve().parent
with tempfile.TemporaryDirectory() as temp:
    path = Path(temp)
    for name in ("Cable", "Contacts", "HullIndex"):
        old = subprocess.check_output(
            ["git", "show", f"e8869d4a:mods/ooo-lifeline/ooo-lifeline.lib/{name}.cs"],
            cwd=here, text=True)
        (path / (name + ".cs")).write_text(old.replace("namespace OutOfOptions.Lifeline;",
            "using OutOfOptions.Lifeline; namespace Playtest;"), encoding="utf-8")
    (path / "Compare.cs").write_bytes((here / "Compare.cs.txt").read_bytes())
    subprocess.run(["dotnet", "run", "--project", "HostChecks.csproj", "-c", "Release",
                    "--disable-build-servers", "--no-restore", "-p:LifelineBaseline=" + temp], cwd=here, check=True)
