#!/usr/bin/env bash
# Downloads the models in spec/catalog.json into .models/ (or $WAKEDOG_MODELS_DIR) for tests.
# They are CC BY-NC-SA 4.0 (non-commercial), which is why they are not in this repository.
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
dir="${WAKEDOG_MODELS_DIR:-$root/.models}"
mkdir -p "$dir"
# macOS has shasum, Git Bash on Windows has sha256sum.
if command -v shasum >/dev/null; then sha256=(shasum -a 256); else sha256=(sha256sum); fi
python3 - "$root/spec/catalog.json" <<'PY' | while IFS=$'\t' read -r name url sha; do
import json, sys
sys.stdout.reconfigure(newline="\n")  # Windows would add carriage returns.
c = json.load(open(sys.argv[1]))
for f in [x["file"] for x in c["common"]["files"] + c["words"]]:
    print(f["name"], f["url"], f["sha256"], sep="\t")
PY
  if [ ! -f "$dir/$name" ] || ! echo "$sha  $dir/$name" | "${sha256[@]}" -c --status - 2>/dev/null; then
    curl --fail --silent --show-error --location --retry 3 --output "$dir/$name" "$url"
    echo "$sha  $dir/$name" | "${sha256[@]}" -c -
  fi
done
