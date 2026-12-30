#!/usr/bin/env bash
# Packs ONNX Runtime for the Swift package at the top of the repository: one zip for the Mac and one for the iPhone.
# Usage: scripts/pack-onnxruntime-apple.sh [folder for the zips]
#
# They belong to the release onnxruntime-1.28.0 of this repository, and Package.swift has their SHA-256.
# Only make new ones for another version of ONNX Runtime. Files that apps already use must never change.
set -euo pipefail
scripts="$(cd "$(dirname "$0")" && pwd)"
target="${1:-$scripts/../dist/onnxruntime}"
mkdir -p "$target"
target="$(cd "$target" && pwd)"
temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT

for platform in macos ios; do
  name="onnxruntime_$platform.xcframework"
  "$scripts/fetch-onnxruntime-apple.sh" "$platform" "$temp/$platform"
  mv "$temp/$platform/onnxruntime.xcframework" "$temp/$platform/$name"
  cp "$temp/$platform"/licenses/* "$temp/$platform/$name/"
  find "$temp/$platform/$name" -exec touch -t 202601010000 {} +
  # The file "version" is only for the fetch script.
  (cd "$temp/$platform" && find "$name" -type f ! -name version | LC_ALL=C sort | zip -q -X -9 "$temp/$name.zip" -@)
  mv "$temp/$name.zip" "$target/"
done
cd "$target" && shasum -a 256 onnxruntime_*.zip
