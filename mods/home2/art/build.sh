#!/usr/bin/env bash
# Everything from the scripts to the mod's assets: textures, model, GLB, checks and review pictures. About 4 minutes.
# BLENDER names the executable. Pass textures, model, balls, check or render to run one stage.
set -euo pipefail
cd "$(dirname "$0")/.."
B="${BLENDER:-/c/Program Files/Blender Foundation/Blender 5.3/blender.exe}"
run() { "$B" --background --factory-startup --python-exit-code 1 "$@"; }
stage="${1:-all}"
[[ $stage == all || $stage == textures ]] && run --python art/textures.py
[[ $stage == all || $stage == model ]] && run --python tools/blender_drum.py
[[ $stage == all || $stage == balls ]] && run --python tools/blender_balls.py
[[ $stage == all || $stage == check ]] && run --python art/check.py
[[ $stage == all || $stage == render ]] && run art/home2.blend --python art/render.py
exit 0
