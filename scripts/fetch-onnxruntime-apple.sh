#!/usr/bin/env bash
# Puts the official ONNX Runtime 1.28.0 library into apple/Frameworks/ for the Mac or the iPhone app.
# Usage: scripts/fetch-onnxruntime-apple.sh macos|ios [another folder]
#
# The folder holds the library for one platform at a time, because Xcode refuses to combine the two kinds of library.
# Run the script again before you build the other app.
#
# Mac: from Microsoft's Python package on PyPI, with the headers from the source at the same version.
# iPhone: from Microsoft's NuGet package, for devices and the simulator.
set -euo pipefail
platform="${1:-}"
frameworks="${2:-$(cd "$(dirname "$0")/.." && pwd)/apple/Frameworks}"
target="$frameworks/onnxruntime.xcframework"
version=1.28.0

case "$platform" in
  macos | ios) ;;
  *) echo "usage: $0 macos|ios [folder]" >&2; exit 2 ;;
esac
if [ "$(cat "$target/version" 2>/dev/null)" = "$platform $version" ]; then
  echo "ONNX Runtime $version for $platform is already in $frameworks"
  exit
fi

temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT
get() { # address, file name, SHA-256
  curl --fail --silent --show-error --location --retry 3 --output "$temp/$2" "$1"
  echo "$3  $temp/$2" | shasum -a 256 -c -
}

new="$temp/new"
mkdir -p "$new" "$temp/licenses"
if [ "$platform" = macos ]; then
  headers=https://raw.githubusercontent.com/microsoft/onnxruntime/v$version/include/onnxruntime/core/session
  get "https://files.pythonhosted.org/packages/98/f8/dcbe7700dca82fa540035abd3c868fe5ad0f86af00b9a3db7c2e27d15c7d/onnxruntime-$version-cp312-cp312-macosx_14_0_arm64.whl" \
    onnxruntime.whl 26ff0fdd06efb6c155bae95387a09db1a2be89c7a03e4d0bffd5a171cc2826da
  get "$headers/onnxruntime_c_api.h" onnxruntime_c_api.h b69a133143c0da61782b2b02cc8a620d21ac139231fd211719776d10385135c1
  get "$headers/onnxruntime_ep_c_api.h" onnxruntime_ep_c_api.h db86df0f846b8d3bdbf429a5c76c5805293196575ca3c475878612591cd18e51
  get "$headers/onnxruntime_error_code.h" onnxruntime_error_code.h 5ce3b054e798eced8d14f5b86e98692fd33470463f96194ce0700a2d53dd8721
  unzip -q "$temp/onnxruntime.whl" 'onnxruntime/*' -d "$temp/wheel"
  mkdir -p "$new/macos-arm64/Headers/onnxruntime"
  cp "$temp"/*.h "$new/macos-arm64/Headers/onnxruntime/"
  # The name that the library gives itself, which is the one macOS looks for at launch.
  cp "$temp/wheel/onnxruntime/capi/libonnxruntime.$version.dylib" "$new/macos-arm64/libonnxruntime.1.dylib"
  licenses="$temp/wheel/onnxruntime"
else
  get "https://api.nuget.org/v3-flatcontainer/microsoft.ml.onnxruntime/$version/microsoft.ml.onnxruntime.$version.nupkg" \
    onnxruntime.nupkg 769d1d3ea8ab6cd69f737c9dd4d4462aa4ad0ccfa106eaf506efc40d7bead5db
  unzip -q "$temp/onnxruntime.nupkg" LICENSE ThirdPartyNotices.txt runtimes/ios/native/onnxruntime.xcframework.zip -d "$temp/nuget"
  unzip -q "$temp/nuget/runtimes/ios/native/onnxruntime.xcframework.zip" -x '*maccatalyst*' -d "$temp/ios"
  cp -R "$temp/ios/onnxruntime.xcframework/ios-arm64" "$temp/ios/onnxruntime.xcframework/ios-arm64_x86_64-simulator" "$new/"
  licenses="$temp/nuget"
fi

# ONNX Runtime 1.29 and later contain an uploader for usage data. WakeDog must not ship it.
if LC_ALL=C grep -raq 'events\.data\.microsoft\.com' "$new"; then
  echo "error: this ONNX Runtime build can send usage data to Microsoft. See apple/README.md." >&2
  exit 1
fi

rm -rf "$target"
mkdir -p "$target" "$frameworks/licenses"
cp "$licenses/LICENSE" "$frameworks/licenses/onnxruntime-LICENSE.txt"
cp "$licenses/ThirdPartyNotices.txt" "$frameworks/licenses/onnxruntime-ThirdPartyNotices.txt"
mv "$new"/* "$target/"

{
  cat <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>AvailableLibraries</key>
    <array>
PLIST
  if [ "$platform" = macos ]; then
    cat <<'PLIST'
        <dict>
            <key>HeadersPath</key><string>Headers</string>
            <key>LibraryIdentifier</key><string>macos-arm64</string>
            <key>LibraryPath</key><string>libonnxruntime.1.dylib</string>
            <key>SupportedArchitectures</key><array><string>arm64</string></array>
            <key>SupportedPlatform</key><string>macos</string>
        </dict>
PLIST
  else
    cat <<'PLIST'
        <dict>
            <key>LibraryIdentifier</key><string>ios-arm64</string>
            <key>LibraryPath</key><string>onnxruntime.framework</string>
            <key>SupportedArchitectures</key><array><string>arm64</string></array>
            <key>SupportedPlatform</key><string>ios</string>
        </dict>
        <dict>
            <key>LibraryIdentifier</key><string>ios-arm64_x86_64-simulator</string>
            <key>LibraryPath</key><string>onnxruntime.framework</string>
            <key>SupportedArchitectures</key><array><string>arm64</string><string>x86_64</string></array>
            <key>SupportedPlatform</key><string>ios</string>
            <key>SupportedPlatformVariant</key><string>simulator</string>
        </dict>
PLIST
  fi
  cat <<'PLIST'
    </array>
    <key>CFBundlePackageType</key><string>XFWK</string>
    <key>XCFrameworkFormatVersion</key><string>1.0</string>
</dict>
</plist>
PLIST
} > "$target/Info.plist"
echo "$platform $version" > "$target/version"
echo "ONNX Runtime $version for $platform is in $frameworks"
