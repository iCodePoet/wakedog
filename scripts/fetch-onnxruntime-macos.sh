#!/usr/bin/env bash
# Puts the official ONNX Runtime 1.28.0 library for Mac into macos/Frameworks/ for the build.
# The library comes from Microsoft's Python package on PyPI and the headers from the source at the same version.
set -euo pipefail
frameworks="$(cd "$(dirname "$0")/.." && pwd)/macos/Frameworks"
target="$frameworks/onnxruntime.xcframework"
version=1.28.0
wheel=https://files.pythonhosted.org/packages/98/f8/dcbe7700dca82fa540035abd3c868fe5ad0f86af00b9a3db7c2e27d15c7d/onnxruntime-$version-cp312-cp312-macosx_14_0_arm64.whl
headers=https://raw.githubusercontent.com/microsoft/onnxruntime/v$version/include/onnxruntime/core/session

if [ "$(cat "$target/version" 2>/dev/null)" = "$version" ]; then
  echo "ONNX Runtime $version is already in $frameworks"
  exit
fi

temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT
get() { # address, file name, SHA-256
  curl --fail --silent --show-error --location --retry 3 --output "$temp/$2" "$1"
  echo "$3  $temp/$2" | shasum -a 256 -c -
}
get "$wheel" onnxruntime.whl 26ff0fdd06efb6c155bae95387a09db1a2be89c7a03e4d0bffd5a171cc2826da
get "$headers/onnxruntime_c_api.h" onnxruntime_c_api.h b69a133143c0da61782b2b02cc8a620d21ac139231fd211719776d10385135c1
get "$headers/onnxruntime_ep_c_api.h" onnxruntime_ep_c_api.h db86df0f846b8d3bdbf429a5c76c5805293196575ca3c475878612591cd18e51
get "$headers/onnxruntime_error_code.h" onnxruntime_error_code.h 5ce3b054e798eced8d14f5b86e98692fd33470463f96194ce0700a2d53dd8721
unzip -q "$temp/onnxruntime.whl" 'onnxruntime/*' -d "$temp"

framework="$temp/onnxruntime.xcframework"
mkdir -p "$framework/macos-arm64/Headers/onnxruntime"
cp "$temp"/*.h "$framework/macos-arm64/Headers/onnxruntime/"
# The name that the library gives itself, which is the one macOS looks for at launch.
cp "$temp/onnxruntime/capi/libonnxruntime.$version.dylib" "$framework/macos-arm64/libonnxruntime.1.dylib"
cp "$temp/onnxruntime/LICENSE" "$temp/onnxruntime/ThirdPartyNotices.txt" "$framework/"
cat > "$framework/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>AvailableLibraries</key>
    <array>
        <dict>
            <key>HeadersPath</key><string>Headers</string>
            <key>LibraryIdentifier</key><string>macos-arm64</string>
            <key>LibraryPath</key><string>libonnxruntime.1.dylib</string>
            <key>SupportedArchitectures</key><array><string>arm64</string></array>
            <key>SupportedPlatform</key><string>macos</string>
        </dict>
    </array>
    <key>CFBundlePackageType</key><string>XFWK</string>
    <key>XCFrameworkFormatVersion</key><string>1.0</string>
</dict>
</plist>
PLIST
echo "$version" > "$framework/version"
mkdir -p "$frameworks"
rm -rf "$target"
mv "$framework" "$target"
echo "ONNX Runtime $version is in $frameworks"
