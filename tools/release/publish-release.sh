#!/usr/bin/env bash
# Publish one mod's validated ZIP as a GitHub release. Reruns keep an existing release untouched.
# env: MOD_ID (source folder) MOD_NAME (installed folder; default MOD_ID) DIST_DIR VERSION TAG TITLE PRERELEASE GITHUB_REPOSITORY GITHUB_SHA GH_TOKEN
#      NOTES_FILE (optional: hand-written markdown placed first) RUNNER_TEMP
set -euo pipefail

if gh release view "$TAG" --repo "$GITHUB_REPOSITORY" >/dev/null 2>&1; then
  echo "Preserving existing release $TAG"
  exit 0
fi

MOD_NAME=${MOD_NAME:-$MOD_ID}
ZIP="$DIST_DIR/$MOD_NAME-$VERSION.zip"
test -s "$ZIP"
test -s "$ZIP.sha256"

# Release description: the mod's changelog section for this release (tools/release/changelog.py, generated
# in the build job from Conventional Commits), an optional hand-written mods/<id>/release-notes.md, and
# update instructions.
{
  if [[ -n "${NOTES_FILE:-}" && -s "$NOTES_FILE" ]]; then cat "$NOTES_FILE"; echo; fi
  if [[ -s "$ZIP.notes.md" ]]; then sed '1{/^## /d;}' "$ZIP.notes.md" | sed '/./,$!d'; echo; fi
  echo "**Updating:** back up any settings files in your existing \`$MOD_NAME/\` mod folder, delete that old folder, extract the new \`$MOD_NAME/\` folder from this ZIP, then restore your saved settings. Restart KSA after updating."
} > "$RUNNER_TEMP/release-notes.md"

EXTRA=(--repo "$GITHUB_REPOSITORY")
# One repository holds every mod, so no single mod's release is marked "Latest".
EXTRA+=(--latest=false)
[[ "$PRERELEASE" == true ]] && EXTRA+=(--prerelease)

gh release create "$TAG" "$ZIP" "$ZIP.sha256" \
  --target "$GITHUB_SHA" \
  --title "$TITLE" \
  --notes-file "$RUNNER_TEMP/release-notes.md" \
  "${EXTRA[@]}"
