#!/usr/bin/env bash
# Runs the app tests on the connected emulator and collects their screenshots.
set -uo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root/android"
timeout 600 ./gradlew :app:connectedPreviewAndroidTest -Pwakedog.abis=x86_64
status=$?
mkdir -p "$root/screenshots"
for name in $(adb shell ls /sdcard/Download | tr -d '\r' | grep '^wakedog-'); do
  adb pull "/sdcard/Download/$name" "$root/screenshots/"
done
adb logcat -d -s ListeningService:* MainViewModel:* ListeningTest:* AndroidRuntime:E > "$root/screenshots/logcat.txt"
# The emulator's crash reporter can outlive it and keep the CI step from ever finishing.
if [ -n "${CI:-}" ]; then pkill -INT crashpad_handle || true; fi
exit $status
