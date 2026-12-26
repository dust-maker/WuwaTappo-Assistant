#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ "$(uname -s)" != Darwin || "$(uname -m)" != arm64 ]]; then
  echo "Use an Apple Silicon Mac with Xcode command line tools." >&2
  exit 1
fi
export MACOSX_DEPLOYMENT_TARGET=13.0
temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT
mkdir -p dist
app="$temp/TappoChestHelper.app"
resources="$app/Contents/Resources"
icon="$temp/AppIcon.iconset"
mkdir -p "$app/Contents/MacOS" "$resources" "$icon"
compile() {
  xcrun swiftc -swift-version 5 -target arm64-apple-macos13.0 -parse-as-library \
    -framework AppKit -framework ApplicationServices -framework ServiceManagement \
    macOS/Accessibility.swift macOS/Engine.swift "$@"
}
xcrun swiftc -version
compile macOS/Tests.swift -o "$temp/Tests"
"$temp/Tests"
compile -O macOS/App.swift -o "$app/Contents/MacOS/TappoChestHelper"
cp macOS/Info.plist "$app/Contents/"
plutil -lint "$app/Contents/Info.plist"
cp macOS/Guide.html "$resources/"
cp macOS/Guide.html "$temp/Guide.html"
for n in 16 32 128 256 512; do
  sips -z "$n" "$n" macOS/Icon.png --out "$icon/icon_$n""x$n.png" >/dev/null
  sips -z "$((n*2))" "$((n*2))" macOS/Icon.png --out "$icon/icon_$n""x$n@2x.png" >/dev/null
done
iconutil -c icns "$icon" -o "$resources/AppIcon.icns"
codesign --force --sign - --timestamp=none "$app"
codesign --verify --deep --strict --verbose=2 "$app"
file "$app/Contents/MacOS/TappoChestHelper"
name=TappoChestHelper-macOS-arm64.zip
(cd "$temp" && /usr/bin/zip -qr "$name" TappoChestHelper.app Guide.html)
mkdir "$temp/check"
ditto -x -k "$temp/$name" "$temp/check/"
codesign --verify --deep --strict "$temp/check/TappoChestHelper.app"
test -x "$temp/check/TappoChestHelper.app/Contents/MacOS/TappoChestHelper"
cp "$temp/$name" dist/
(cd dist && shasum -a 256 "$name" | tee SHA256-macOS.txt)
