#!/usr/bin/env bash
# Lists what is in packages, and fails when they contain something that says who built them, or a key.
# A published package cannot be taken back.
# Usage: scripts/check-private.sh <package or folder>...
set -euo pipefail
temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT
for item in "$@"; do cp -R "$item" "$temp"; done

# Packages can contain packages, for example a JAR in an AAR.
while archive="$(find "$temp" -type f \( -name '*.nupkg' -o -name '*.aar' -o -name '*.jar' -o -name '*.apk' -o -name '*.zip' \) -print -quit)" && [ -n "$archive" ]; do
  mkdir "$archive.contents"
  unzip -qo "$archive" -d "$archive.contents"
  rm "$archive"
done
(cd "$temp" && find . -type f | LC_ALL=C sort)

# /Users/cloudtest is the computer on which Microsoft builds ONNX Runtime. Licenses name their authors.
found="$(cd "$temp" && LC_ALL=C grep -raoE --exclude='*LICENSE*' --exclude='*license*' --exclude='*ThirdPartyNotices*' \
  -e '(/Users|/home|[A-Z]:\\Users)[/\\][A-Za-z0-9._-]+' \
  -e '[A-Za-z0-9._%+-]{2,}@[A-Za-z0-9-]{2,}(\.[A-Za-z0-9-]+)*\.(com|net|org|io|dev|me|kr)\b' \
  -e 'BEGIN [A-Z ]*PRIVATE KEY' \
  -e 'claude\.ai/[A-Za-z]+' . | grep -v ':/Users/cloudtest$' | sort | uniq -c || true)"
if [ -n "$found" ]; then
  printf 'FAILED: the packages contain private information:\n%s\n' "$found" >&2
  exit 1
fi
echo "The packages contain no private information"
