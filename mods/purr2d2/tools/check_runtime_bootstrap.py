#!/usr/bin/env python3
"""Build isolated .NET load-context regressions from the production bootstrap source."""
import argparse
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import escape


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--entry-assembly", type=Path, action="append", default=[], help="Also verify the built production entry module contains its initializer.")
    args = parser.parse_args()
    root = Path(__file__).resolve().parents[1]
    repo = root.parents[1]
    source = root / "tests/runtime-bootstrap"
    # many-mods keeps one bootstrap source, compiled into each consuming entry module through
    # shared/RuntimeBootstrap/RuntimeBootstrap.props. Fail if purr2d2 stops importing it or grows a private copy.
    shared = repo / "shared/RuntimeBootstrap"
    bootstrap = shared / "RuntimeBootstrap.cs"
    if not bootstrap.is_file():
        raise RuntimeError(f"Shared runtime bootstrap is missing: {bootstrap}")
    if "shared/RuntimeBootstrap/RuntimeBootstrap.props" not in (root / "Purr2D2.csproj").read_text(encoding="utf-8"):
        raise RuntimeError("Purr2D2.csproj must import shared/RuntimeBootstrap/RuntimeBootstrap.props")
    copies = [path for path in root.rglob("RuntimeBootstrap.cs") if "artifacts" not in path.relative_to(root).parts]
    if copies:
        raise RuntimeError("Private RuntimeBootstrap.cs copies drift from the shared source: " + ", ".join(map(str, copies)))
    with tempfile.TemporaryDirectory(prefix="meowsci-runtime-") as folder:
        work = Path(folder)
        (work / "NuGet.Config").write_text('<configuration><packageSources><clear /></packageSources></configuration>')
        common = '<TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><EnableDefaultCompileItems>false</EnableDefaultCompileItems><TreatWarningsAsErrors>true</TreatWarningsAsErrors><NuGetAudit>false</NuGetAudit>'
        references = []
        for name in ("GatOSFixture", "UnscienceFixture", "Purr2D2Fixture", "NetworkConsumer"):
            project = work / name
            project.mkdir()
            inputs = [source / "Consumer.cs"] if name == "NetworkConsumer" else [bootstrap, source / "Fixture.cs"]
            includes = ''.join(f'<Compile Include="{escape(str(p), {chr(34): "&quot;"})}" />' for p in inputs)
            (project / f"{name}.csproj").write_text(f'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>{common}</PropertyGroup><ItemGroup>{includes}</ItemGroup></Project>')
            references.append(f'<ProjectReference Include="{name}/{name}.csproj" />')
        runner = work / "Runner.csproj"
        runner.write_text(f'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>{common}<OutputType>Exe</OutputType></PropertyGroup><ItemGroup><Compile Include="{escape(str(source / "Runner.cs"))}" />{"".join(references)}</ItemGroup></Project>')
        build = subprocess.run(["dotnet", "build", str(runner), "--nologo", "-v:q", "--disable-build-servers", "-m:1"], text=True, capture_output=True, timeout=180)
        if build.returncode:
            raise RuntimeError(build.stdout + build.stderr)
        command = ["dotnet", str(work / "bin/Debug/net10.0/Runner.dll")]
        for entry in args.entry_assembly:
            command += ["--verify-entry", str(entry.resolve())]
        subprocess.run(command, check=True)


if __name__ == "__main__":
    main()
