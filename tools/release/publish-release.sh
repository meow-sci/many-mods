#!/usr/bin/env bash
# Publish one mod's validated ZIP as a GitHub release. Reruns keep an existing release untouched.
# env: MOD_ID (tag prefix) MOD_NAME (installed folder; default MOD_ID) DIST_DIR VERSION TAG TITLE PRERELEASE GITHUB_REPOSITORY GITHUB_SHA GH_TOKEN
#      NOTES_FILE (optional: markdown prepended to the generated notes)
set -euo pipefail

if gh release view "$TAG" --repo "$GITHUB_REPOSITORY" >/dev/null 2>&1; then
  echo "Preserving existing release $TAG"
  exit 0
fi

MOD_NAME=${MOD_NAME:-$MOD_ID}
ZIP="$DIST_DIR/$MOD_NAME-$VERSION.zip"
test -s "$ZIP"
test -s "$ZIP.sha256"

NOTES="**Updating:** back up any settings files in your existing \`$MOD_NAME/\` mod folder, delete that old folder, extract the new \`$MOD_NAME/\` folder from this ZIP, then restore your saved settings. Restart KSA after updating."
if [[ -n "${NOTES_FILE:-}" && -s "$NOTES_FILE" ]]; then
  NOTES="$(cat "$NOTES_FILE")"$'\n\n'"$NOTES"
fi

EXTRA=(--repo "$GITHUB_REPOSITORY")
# One repository holds every mod, so no single mod's release is marked "Latest".
EXTRA+=(--latest=false)
[[ "$PRERELEASE" == true ]] && EXTRA+=(--prerelease)

# Generated notes start from this mod's previous release, not whichever mod released last.
PREVIOUS=$(gh api --paginate "repos/$GITHUB_REPOSITORY/releases?per_page=100" \
  --jq ".[] | select(.draft == false) | select(.tag_name | startswith(\"$MOD_ID-\")) | select((.tag_name | ltrimstr(\"$MOD_ID-\")) | test(\"^[1-9][0-9]*\\\\.[1-9][0-9]*\\\\.0(-beta)?$\")) | .tag_name" \
  | head -n 1 || true)
if [[ -n "$PREVIOUS" ]]; then
  EXTRA+=(--notes-start-tag "$PREVIOUS")
fi

gh release create "$TAG" "$ZIP" "$ZIP.sha256" \
  --target "$GITHUB_SHA" \
  --title "$TITLE" \
  --notes "$NOTES" \
  --generate-notes \
  "${EXTRA[@]}"
