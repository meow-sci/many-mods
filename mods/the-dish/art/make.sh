#!/usr/bin/env bash
# Everything from the scripts to the mod's assets: model, textures, meshes, hulls and the kept .blend. About 6 minutes
# with a GPU. BLENDER names the executable (5.1 was used); pass --model, --textures or --export to run one stage.
set -euo pipefail
cd "$(dirname "$0")"
B="${BLENDER:-/c/Program Files/Blender Foundation/Blender 5.1/blender.exe}"
PY="${BLENDER_PYTHON:-/c/Program Files/Blender Foundation/Blender 5.1/5.1/python/bin/python.exe}"
run() { "$B" --background --factory-startup --python-exit-code 1 "$@"; }
stage="${1:-all}"
if [[ $stage == all || $stage == --model ]]; then
  run --python build.py
  run out/the-dish.blend --python check.py
fi
if [[ $stage == all || $stage == --textures ]]; then
  "$PY" surface/reflector.py out/textures
  "$PY" surface/steel.py out/textures
  run out/the-dish.blend --python surface/bake.py
  run --python surface/install.py
fi
if [[ $stage == all || $stage == --export ]]; then
  run out/the-dish.blend --python export.py
  run out/the-dish.blend --python save_blend.py
fi
