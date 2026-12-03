#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."

tag="${1:-}"
if [[ $# -ne 1 || -z "$tag" ]]; then
  echo "Usage: $0 <tag>" >&2
  exit 1
fi

rid=osx-arm64
version="${tag#v}"
app="ZZMI Icons Editor.app"
out_dir="${RELEASE_DIR:-$PWD/artifacts/release}"
staged="$out_dir/ZZMI-IconsEditor/$app"
zip="$out_dir/ZZMI-IconsEditor-$version-$rid.zip"

scripts/publish-macos.sh "$rid"

rm -rf "$out_dir/ZZMI-IconsEditor"
mkdir -p "$out_dir/ZZMI-IconsEditor"
ditto "artifacts/$rid/$app" "$staged"

codesign --verify --deep "$staged"

rm -f "$zip"
ditto -c -k --norsrc --keepParent "$out_dir/ZZMI-IconsEditor" "$zip"

echo "$zip"
