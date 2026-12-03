#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
if [[ "$(uname -s)" != Darwin ]]; then
  echo "Run this script on a Mac with the .NET 11 SDK and Xcode Command Line Tools." >&2
  exit 1
fi

rid="${1:-osx-arm64}"
case "$rid" in
  osx-arm64|osx-x64) ;;
  *) echo "Usage: $0 [osx-arm64|osx-x64]" >&2; exit 1 ;;
esac

if ! xcrun --find clang >/dev/null; then
  echo "Install Xcode Command Line Tools with xcode-select --install." >&2
  exit 1
fi

bundle="$PWD/artifacts/$rid/ZZMI Icons Editor.app"
licenses="$bundle/Contents/Resources/licenses"
rm -rf "$bundle"
dotnet publish ZZMI-IconsEditor.csproj -c Release -r "$rid" -o "$bundle/Contents/MacOS"
find "$bundle" -name '*.dSYM' -prune -exec rm -rf {} +
# Signed via xattrs that zip drops; the copies in Resources are enough.
rm -rf "$bundle/Contents/MacOS/Themes/street/fonts/licenses"
mkdir -p "$licenses"
cp Themes/street/fonts/licenses/*.txt "$licenses/"
if [[ -f LICENSE ]]; then cp LICENSE "$licenses/"; fi
cp scripts/Info.plist "$bundle/Contents/Info.plist"
codesign --force --deep --sign - "$bundle"
echo "$bundle"
