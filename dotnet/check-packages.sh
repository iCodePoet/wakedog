#!/usr/bin/env bash
# Builds the NuGet packages, checks what is in them, and uses them in the example like a developer would.
# Usage: dotnet/check-packages.sh [folder for the packages]
# Needs the .NET SDK and scripts/fetch-onnxruntime-windows.sh. With PulseAudio, the example also listens to a virtual microphone.
set -euo pipefail
repository="$(cd "$(dirname "$0")/.." && pwd)"
packages="$(realpath -m "${1:-$repository/dotnet/dist}")"
version="$(cat "$repository/VERSION")"
temp="$(mktemp -d)"
example=
cleanup() {
  [ -z "$example" ] || kill "$example" 2>/dev/null || true
  [ ! -d "$temp/run" ] || XDG_RUNTIME_DIR="$temp/run" pulseaudio --kill 2>/dev/null || true
  rm -rf "$temp"
}
trap cleanup EXIT
fail() {
  echo "FAILED: $1" >&2
  exit 1
}

rm -f "$packages"/WakeDog*.nupkg
for project in WakeDog.Core WakeDog; do
  dotnet pack "$repository/dotnet/$project" -c Release -o "$packages" -v quiet
done

contents() { unzip -Z1 "$packages/$1.$version.nupkg" | grep -vE '^(_rels|package)/|^\[' | LC_ALL=C sort; }
diff <(contents WakeDog.Core) - <<'END' || fail "WakeDog.Core does not have the expected files"
LICENSE
NOTICE
README.md
WakeDog.Core.nuspec
icon.png
lib/net10.0/WakeDog.Core.dll
lib/net10.0/WakeDog.Core.xml
END
diff <(contents WakeDog) - <<'END' || fail "WakeDog does not have the expected files"
LICENSE
NOTICE
README.md
WakeDog.nuspec
icon.png
lib/net10.0/WakeDog.dll
lib/net10.0/WakeDog.xml
licenses/linux/LICENSE
licenses/linux/ThirdPartyNotices.txt
licenses/windows/onnxruntime-licenses.txt
runtimes/linux-arm64/native/libonnxruntime.so
runtimes/linux-x64/native/libonnxruntime.so
runtimes/win-x64/native/onnxruntime.dll
END
# ONNX Runtime 1.29 and later contain an uploader for usage data. WakeDog must not ship it.
unzip -q "$packages/WakeDog.$version.nupkg" 'runtimes/*' -d "$temp"
if LC_ALL=C grep -raq 'events\.data\.microsoft\.com' "$temp/runtimes"; then fail "ONNX Runtime can send usage data"; fi
echo "The packages have the expected files"
"$repository/scripts/check-private.sh" "$packages"/*."$version".nupkg

# A copy outside the repository, with only the packages from above and nuget.org.
cp -R "$repository/examples/dotnet" "$temp/example"
cat > "$temp/example/nuget.config" <<END
<configuration>
  <config><add key="globalPackagesFolder" value="$temp/cache" /></config>
  <packageSources><clear /><add key="new" value="$packages" /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources>
</configuration>
END
(cd "$temp/example" && rm -rf bin obj && dotnet build -v quiet -p:WarningsAsErrors=true -o "$temp/app")
echo "The example builds"

command -v pulseaudio > /dev/null || { echo "Not checked: listening, because there is no PulseAudio"; exit; }
word="$repository/.models/hey_jarvis_v0.1.onnx"
[ -f "$word" ] || fail "run scripts/fetch-models.sh first"
export XDG_RUNTIME_DIR="$temp/run" XDG_CONFIG_HOME="$temp/config" LC_ALL=C.UTF-8
unset PULSE_SERVER DISPLAY
mkdir -m 700 "$XDG_RUNTIME_DIR"
pulseaudio --daemonize --exit-idle-time=-1 -n --load=module-native-protocol-unix --load="module-null-sink sink_name=speaker" \
  --load="module-remap-source source_name=mic master=speaker.monitor" 2> "$temp/pulse.err"
pactl set-default-source mic
mkfifo "$temp/input"
"$temp/app/WakeDogExample" "$word" < "$temp/input" > "$temp/output" 2>&1 &
example=$!
exec 3> "$temp/input"
wait_for() {
  for _ in $(seq 100); do
    if grep -q "$1" "$temp/output"; then return; fi
    sleep 0.1
  done
  cat "$temp/output" >&2
  fail "the example does not say \"$1\""
}
wait_for "^Listening"
paplay --device=speaker "$repository/spec/testdata/weather_synth.wav"
if grep -q "^Heard" "$temp/output"; then fail "it heard the word in another sentence"; fi
paplay --device=speaker "$repository/spec/testdata/hey_jarvis_synth.wav"
wait_for "^Heard hey_jarvis"
echo >&3
wait "$example" || fail "the example ended with an error"
example=
echo "The example heard the word"
