#!/usr/bin/env bash
# Runs every game-free unscience test executable after `dotnet build mods/unscience/Unscience.slnx -c Release`.
# Run from the repository root. The *.native-tests projects are excluded: they load the real KSA.dll and
# need game-shipped managed dependencies that ksa-game-assemblies/current/dll does not contain (see their READMEs).
set -euo pipefail
cd "$(dirname "$0")/.."
failed=0
for project in $(grep -o 'Path="[^"]*\.\(tests\|patch-tests\)/[^"]*\.csproj"' Unscience.slnx | sed 's/^Path="//; s/"$//'); do
  echo "::group::$project"
  if dotnet run -c Release --no-build --project "$project"; then
    echo "::endgroup::"
  else
    echo "::endgroup::"
    echo "FAIL: $project" >&2
    failed=1
  fi
done
exit "$failed"
