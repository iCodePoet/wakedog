#!/usr/bin/env bash
# Puts ONNX Runtime 1.28.0 for Windows, and the Visual C++ files it needs, into windows/native/ for the build.
# This is the conda-forge build, because Microsoft's own Windows builds are wired up to Windows' usage data
# collection. See "ONNX Runtime" in windows/README.md. Runs in Git Bash on Windows, and on Linux.
set -euo pipefail
target="$(cd "$(dirname "$0")/.." && pwd)/windows/native"
runtime=onnxruntime-cpp-1.28.0-h50ebc8d_0_cpu
runtime_sha=fc6c41e397f6fd74083d6b4d08903cb0f38a6b78daf11468fbdb50cf62aaa1ca
visual_cpp=vc14_runtime-14.44.35208-h818238b_26
visual_cpp_sha=7bad6e25a7c836d99011aee59dcf600b7f849a6fa5caa05a406255527e80a703

if [ "$(cat "$target/version" 2>/dev/null)" = "$runtime $visual_cpp" ]; then
  echo "ONNX Runtime is already in $target"
  exit
fi

temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT

unpack_zst() { # archive, folder
  if command -v zstd >/dev/null; then
    zstd --decompress --quiet --stdout "$1" | tar -x -C "$2"
  else
    # Windows 11 has a tar that knows this format. The one in Git Bash does not.
    (cd "$2" && "$SYSTEMROOT/System32/tar.exe" -xf "$(basename "$1")")
  fi
}
get() { # package, SHA-256
  mkdir "$temp/$1"
  curl --fail --silent --show-error --location --retry 3 --output "$temp/$1.conda" \
    "https://conda.anaconda.org/conda-forge/win-64/$1.conda"
  echo "$2  $temp/$1.conda" | sha256sum --check
  # The package is a zip file with two compressed tar files in it. Git Bash has no unzip.
  if command -v unzip >/dev/null; then
    unzip -q "$temp/$1.conda" -d "$temp/$1"
  else
    (cd "$temp/$1" && "$SYSTEMROOT/System32/tar.exe" -xf "../$1.conda")
  fi
  unpack_zst "$temp/$1/pkg-$1.tar.zst" "$temp/$1"
  unpack_zst "$temp/$1/info-$1.tar.zst" "$temp/$1"
}
get "$runtime" "$runtime_sha"
get "$visual_cpp" "$visual_cpp_sha"

files="$temp/native"
mkdir "$files"
# conda-forge renames the library, but the C# part of ONNX Runtime looks for the usual name.
cp "$temp/$runtime/Library/bin/onnxruntime_conda.dll" "$files/onnxruntime.dll"
for name in msvcp140 msvcp140_1 vcruntime140 vcruntime140_1; do
  cp "$temp/$visual_cpp/Library/bin/$name.dll" "$files/"
done
(
  cd "$temp/$runtime/info/licenses"
  echo "ONNX Runtime and the libraries built into it"
  find . -type f | LC_ALL=C sort | while read -r file; do
    printf '\n======== %s\n\n' "${file#./}"
    cat "$file"
  done
) > "$files/onnxruntime-licenses.txt"
echo "$runtime $visual_cpp" > "$files/version"
rm -rf "$target"
mv "$files" "$target"
echo "ONNX Runtime is in $target"
