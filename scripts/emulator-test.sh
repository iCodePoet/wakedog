#!/usr/bin/env bash
# Runs the tests of the library and the app on the connected emulator, and collects the app's screenshots.
# With an APK from android/check-packages.sh as its argument, it also opens the example.
set -uo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
cd "$root/android"
# A slow emulator can show that its home screen is not responding, on top of the app.
adb shell settings put global hide_error_dialogs 1
timeout 600 ./gradlew :app:connectedPreviewAndroidTest -Pwakedog.abis=x86_64
status=$?
timeout 300 ./gradlew :listener:connectedDebugAndroidTest || status=1
if [ -n "${1:-}" ]; then
  example=com.example.wakeword
  adb install -g "$(cd "$root" && realpath "$1")"
  adb shell input keyevent KEYCODE_WAKEUP
  adb shell am start -W -n "$example/.MainActivity"
  screen=
  for _ in $(seq 15); do
    adb shell uiautomator dump /sdcard/example.xml > /dev/null
    screen="$(adb shell cat /sdcard/example.xml)"
    if grep -q LISTENING <<< "$screen"; then break; fi
    sleep 1
  done
  if grep -q LISTENING <<< "$screen"; then
    echo "The example listens"
  else
    echo "FAILED: the example does not listen: $screen"
    status=1
  fi
fi
mkdir -p "$root/screenshots"
for name in $(adb shell ls /sdcard/Download | tr -d '\r' | grep '^wakedog-'); do
  adb pull "/sdcard/Download/$name" "$root/screenshots/"
done
adb logcat -d -s ListeningService:* MainViewModel:* ListeningTest:* AndroidRuntime:E > "$root/screenshots/logcat.txt"
# The emulator's crash reporter can outlive it and keep the CI step from ever finishing.
if [ -n "${CI:-}" ]; then pkill -INT crashpad_handle || true; fi
exit $status
