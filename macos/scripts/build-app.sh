#!/usr/bin/env bash
# Builds dist/WakeDog.app. Signs with $SIGN_IDENTITY, or ad hoc without one.
# macOS ties the microphone permission to the signature, so after an ad hoc rebuild it asks again.
set -euo pipefail
cd "$(dirname "$0")/.."

swift build -c release --arch arm64 --product WakeDog
binary="$(swift build -c release --arch arm64 --show-bin-path)/WakeDog"
onnxruntime=Frameworks/onnxruntime.xcframework

# ONNX Runtime 1.29 and later contain an uploader for usage data. WakeDog must not ship it.
if LC_ALL=C grep -aq 'events\.data\.microsoft\.com' "$onnxruntime/macos-arm64/libonnxruntime.1.dylib"; then
  echo "error: this ONNX Runtime build can send usage data to Microsoft. See README.md." >&2
  exit 1
fi

app=dist/WakeDog.app
rm -rf "$app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Frameworks" "$app/Contents/Resources/licenses"
cp "$binary" "$app/Contents/MacOS/"
cp "$onnxruntime/macos-arm64/libonnxruntime.1.dylib" "$app/Contents/Frameworks/"
cp Resources/Info.plist "$app/Contents/"
cp -R Resources/AppIcon.icns Resources/MenuBar*.png Resources/en.lproj Resources/ko.lproj "$app/Contents/Resources/"
cp ../LICENSE ../NOTICE "$app/Contents/Resources/licenses/"
cp "$onnxruntime/LICENSE" "$app/Contents/Resources/licenses/onnxruntime-LICENSE.txt"
cp "$onnxruntime/ThirdPartyNotices.txt" "$app/Contents/Resources/licenses/onnxruntime-ThirdPartyNotices.txt"
cp ../spec/catalog.json "$app/Contents/Resources/"
plutil -lint -s "$app/Contents/Info.plist" "$app"/Contents/Resources/*.lproj/*.strings

if [ -n "${SIGN_IDENTITY:-}" ]; then
  codesign --force --options runtime --sign "$SIGN_IDENTITY" "$app/Contents/Frameworks/libonnxruntime.1.dylib"
  codesign --force --options runtime --entitlements Resources/WakeDog.entitlements --sign "$SIGN_IDENTITY" "$app"
else
  # The hardened runtime only loads libraries from the same developer, which an ad hoc signature cannot show.
  codesign --force --sign - "$app/Contents/Frameworks/libonnxruntime.1.dylib"
  codesign --force --sign - "$app"
fi
codesign --verify --deep --strict "$app"
echo "Built $PWD/$app"
