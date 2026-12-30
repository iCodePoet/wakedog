#!/usr/bin/env bash
# Uses the Swift package like a developer would: builds examples/apple with it, for the Mac and the iPhone.
# Usage: apple/check-package.sh
# Needs Xcode and scripts/fetch-models.sh, and checks the last commit. In CI it also opens the example in the simulator.
set -euo pipefail
repository="$(cd "$(dirname "$0")/.." && pwd)"
version="$(cat "$repository/VERSION")"
simulator="${SIMULATOR:-platform=iOS Simulator,name=iPhone 17,OS=latest}"
temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT
fail() {
  echo "FAILED: $1" >&2
  exit 1
}

# The package from the last commit in a repository of its own, with the libraries inside, because the release that has
# them may not exist yet.
mkdir "$temp/package"
git -C "$repository" archive HEAD | tar -x -C "$temp/package"
"$repository/scripts/pack-onnxruntime-apple.sh" "$temp/zips"
for zip in "$temp"/zips/*.zip; do unzip -q "$zip" -d "$temp/package/libraries"; done
cd "$temp/package"
perl -0pi -e 's|url: "[^"]*/([^/"]+)\.zip",\s*checksum: "[0-9a-f]*"|path: "libraries/$1"|g' Package.swift
[ "$(grep -c 'path: "libraries/' Package.swift)" = 2 ] || fail "Package.swift has other libraries than expected"
git init -q -b main
git add -Af
git -c user.name=check -c user.email=check@example.com -c commit.gpgsign=false commit -q -m "Check"
git -c tag.gpgsign=false tag "$version"

cp -R "$repository/examples/apple" "$temp/example"
cp "$repository/.models/hey_jarvis_v0.1.onnx" "$temp/example/WakeWordExample/my_word.onnx"
cd "$temp/example"
# Xcode finds the repository from above at the public address.
export GIT_CONFIG_COUNT=1 GIT_CONFIG_KEY_0="url.file://$temp/package.insteadOf" GIT_CONFIG_VALUE_0=https://github.com/iCodePoet/wakedog
build() {
  xcodebuild build -quiet -scheme WakeWordExample -scmProvider system -clonedSourcePackagesDirPath "$temp/packages" \
    -derivedDataPath "$temp/build" "$@"
}
products="$temp/build/Build/Products"

build -configuration Release -destination 'generic/platform=macOS' CODE_SIGN_IDENTITY=-
app="$products/Release/WakeWordExample.app"
find "$app" -type f
[ -f "$app/Contents/Frameworks/libonnxruntime.1.dylib" ] || fail "the Mac app has no ONNX Runtime"
find "$app" -name embedding_model.onnx | grep -q . || fail "the Mac app does not have the shared models"
codesign --verify --deep --strict "$app"
echo "The example builds for the Mac"

build -configuration Release -destination 'generic/platform=iOS' CODE_SIGNING_ALLOWED=NO
app="$products/Release-iphoneos/WakeWordExample.app"
find "$app" -type f
find "$app" -name embedding_model.onnx | grep -q . || fail "the iPhone app does not have the shared models"
if find "$app" -name '*.dylib' | grep .; then fail "the iPhone app has the library for the Mac"; fi
echo "The example builds for the iPhone"

[ -n "${CI:-}" ] || exit 0
build -configuration Debug -destination "$simulator"
name="$(sed -E 's/.*name=([^,]+).*/\1/' <<< "$simulator")"
xcrun simctl boot "$name" 2> /dev/null || true
xcrun simctl bootstatus "$name"
xcrun simctl install "$name" "$products/Debug-iphonesimulator/WakeWordExample.app"
xcrun simctl privacy "$name" grant microphone com.example.wakeword
xcrun simctl launch "$name" com.example.wakeword
sleep 10
xcrun simctl spawn "$name" launchctl list | grep com.example.wakeword || fail "the example closed in the simulator"
echo "The example runs in the simulator"
