#!/usr/bin/env bash
# Every headless check for sky-fawkes, in order, stopping at the first failure. None of this runs the game: a green
# run says the build, shaders, package and hook signatures are consistent and that the mesh path copes with what
# the game's aero mesher produces, not that the effect works or looks right in KSA. For that, run the game through
# the harness (docs/game-tests.md).
#
# The game DLL directory comes from $KSA_DLL_DIR, else ../ksa-game-assemblies/current/dll beside the many-mods
# checkout. Usage (from anywhere): mods/sky-fawkes/tools/check_all.sh
set -euo pipefail

MOD="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
ROOT="$(cd -- "$MOD/../.." && pwd)"
cd "$ROOT"
PYTHON="${PYTHON:-python3}"

fail() { echo "check_all: FAILED at: $*" >&2; exit 1; }

if [[ -z "${KSA_DLL_DIR:-}" ]]; then
  if [[ -f "$ROOT/../ksa-game-assemblies/current/dll/KSA.dll" ]]; then
    KSA_DLL_DIR="$(cd -- "$ROOT/../ksa-game-assemblies/current/dll" && pwd)"
  else
    fail "locating the game DLLs: set KSA_DLL_DIR (see build/ksa-game-assemblies.env for the pinned build)"
  fi
fi
[[ -f "$KSA_DLL_DIR/KSA.dll" ]] || fail "locating the game DLLs: $KSA_DLL_DIR/KSA.dll does not exist"
export KSA_DLL_DIR
command -v dotnet >/dev/null || fail "locating dotnet: install the .NET 10 SDK"
command -v "$PYTHON" >/dev/null || fail "locating $PYTHON: install Python 3 or set PYTHON"
echo "check_all: repository $ROOT"
echo "check_all: game DLLs $KSA_DLL_DIR"

step() {
  local name="$1"; shift
  echo
  echo "== $name"
  "$@" || fail "$name"
}

VERSION="$(sed -n 's/^version = "\(.*\)"$/\1/p' "$MOD/mod.toml")"
step "build (Release: stage and zip)" dotnet build mods/sky-fawkes/SkyFawkes.slnx -c Release --nologo -v quiet
step "core checks" dotnet run -c Release --no-build --project mods/sky-fawkes/tests/core/SkyFawkes.CoreChecks.csproj
step "shaders" "$PYTHON" mods/sky-fawkes/tools/check_shaders.py
step "source and stage validation" "$PYTHON" mods/sky-fawkes/tools/validate.py --source --stage artifacts/stage/sky-fawkes
step "repository stage contract" "$PYTHON" tools/release/validate-stage.py artifacts/stage/sky-fawkes --mod-id sky-fawkes \
  --project mods/sky-fawkes/SkyFawkes.csproj
step "release archive" "$PYTHON" tools/release/check-release-archive.py artifacts/stage/sky-fawkes "artifacts/dist/sky-fawkes-$VERSION.zip"
step "host contract" dotnet run --file mods/sky-fawkes/tools/inspect_host.cs -- \
  "$KSA_DLL_DIR/KSA.dll" artifacts/stage/sky-fawkes/SkyFawkes.dll --project mods/sky-fawkes/SkyFawkes.csproj
step "aero mesh host (the game's mesher, no game process)" "$PYTHON" mods/sky-fawkes/tools/aero_host.py

# The game scenarios run in the game; here each one is only read and checked for mistakes that would otherwise
# show up a minute into a run. The harness's own build and checks are the harness CI workflow's job.
step "harness controller" dotnet build harness/src/KsaAgent/KsaAgent.csproj -c Release --nologo -v quiet
check_scenarios() {
  local file
  for file in mods/sky-fawkes/tests/game/scenarios/*.json; do
    dotnet harness/artifacts/bin/ksa-agent.dll --quiet --mod sky-fawkes run "$file" --check >/dev/null \
      || { dotnet harness/artifacts/bin/ksa-agent.dll --quiet --mod sky-fawkes run "$file" --check; return 1; }
    echo "ok  $file"
  done
}
step "game scenarios (format only, not run)" check_scenarios

echo
echo "check_all: all checks passed. Nothing here proves in-game behaviour."
