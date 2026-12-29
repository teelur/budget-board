#!/usr/bin/env bash
# Writes the Compose files of a release, with its images pinned to the given tag.
# Usage: render-compose.sh <git ref to read from> <image tag> [output directory]
set -euo pipefail

ref="$1"
image_tag="$2"
out="${3:-.}"

if [[ ! "$image_tag" =~ ^v[0-9]+(\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?)?$ ]]; then
  echo "Not a version tag: $image_tag" >&2
  exit 1
fi

# Older release branches have no deploy/ directory and keep these files in the root.
source_dir=""
if git cat-file -e "$ref:deploy/compose.yml" 2>/dev/null; then
  source_dir="deploy/"
fi

# Read both files before writing, so a missing one leaves the output untouched.
compose="$(git show "$ref:${source_dir}compose.yml")"
env_file="$(git show "$ref:${source_dir}compose.env")"

printf '%s\n' "$compose" |
  sed -E \
    -e '/^# UNRELEASED/d' \
    -e '/^    build: /d' \
    -e "s#(ghcr\.io/teelur/budget-board/(server|client)):[^[:space:]]+#\1:${image_tag}#" \
    >"$out/compose.yml"
printf '%s\n' "$env_file" | sed -e '/^# UNRELEASED/d' >"$out/compose.env"
