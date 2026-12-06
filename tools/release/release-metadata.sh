#!/usr/bin/env bash
# Release metadata for one mod, written to $GITHUB_OUTPUT.
#   release-metadata.sh <mod-id> <title> <release-major-file>
# main -> <mod-id>-MAJOR.RUN.0 (stable); any other branch -> <mod-id>-MAJOR.RUN.0-beta.
# RUN is the run number of the mod's own workflow file, so every mod counts its builds separately.
# PRs and tag refs build and validate only.
set -euo pipefail

MOD_ID=${1:?mod id}
TITLE=${2:?title}
MAJOR_FILE=${3:?release major file}

if [[ "${GITHUB_EVENT_NAME:-}" != push && "${GITHUB_EVENT_NAME:-}" != workflow_dispatch ]] ||
   [[ "${GITHUB_REF:-}" != refs/heads/* ]]; then
  echo 'publish=false' >> "$GITHUB_OUTPUT"
  exit 0
fi

if [[ ! "$MOD_ID" =~ ^[a-z0-9]+(-[a-z0-9]+)*$ ]]; then
  echo "::error::Mod id '$MOD_ID' must be lower-case kebab-case" >&2
  exit 1
fi
MAJOR=$(tr -d '[:space:]' < "$MAJOR_FILE")
if [[ ! "$MAJOR" =~ ^[1-9][0-9]*$ ]] ||
   [[ ! "${GITHUB_RUN_NUMBER:-}" =~ ^[1-9][0-9]*$ ]]; then
  echo '::error::Release major and workflow run number must be positive decimal integers' >&2
  exit 1
fi

CHANNEL=main
PRERELEASE=false
VERSION="$MAJOR.$GITHUB_RUN_NUMBER.0"
if [[ "$GITHUB_REF" != refs/heads/main ]]; then
  CHANNEL=beta
  PRERELEASE=true
  VERSION+=-beta
fi
{
  echo 'publish=true'
  echo "version=$VERSION"
  echo "tag=$MOD_ID-$VERSION"
  echo "title=$TITLE $VERSION"
  echo "prerelease=$PRERELEASE"
  echo "channel=$CHANNEL"
} >> "$GITHUB_OUTPUT"
