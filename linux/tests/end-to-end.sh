#!/usr/bin/env bash
# Runs the finished program with a virtual microphone that plays the test recordings.
# Usage: linux/tests/end-to-end.sh path/to/wakedog
# Needs PulseAudio (pulseaudio, pactl, paplay), libasound and the internet for the models.
# It does not say how well a real voice is recognized with a real microphone.
set -euo pipefail
wakedog="$(realpath "$1")"
testdata="$(cd "$(dirname "$0")/../../spec/testdata" && pwd)"
temp="$(mktemp -d)"
# Nothing here touches the user's own settings or sound server.
export HOME="$temp" XDG_RUNTIME_DIR="$temp/run" XDG_CONFIG_HOME="$temp/config" XDG_DATA_HOME="$temp/data" LC_ALL=C.UTF-8
unset PULSE_SERVER DISPLAY
mkdir -m 700 "$XDG_RUNTIME_DIR"
listener=
cleanup() {
  [ -z "$listener" ] || kill "$listener" 2>/dev/null || true
  pulseaudio --kill 2>/dev/null || true
  rm -rf "$temp"
}
trap cleanup EXIT

fail() {
  echo "FAILED: $1"
  tail -n 20 "$temp"/*.out "$temp"/*.err 2>/dev/null || true
  exit 1
}
start_listening() { # name
  "$wakedog" listen > "$temp/$1.out" 2> "$temp/$1.err" &
  listener=$!
}
stop_listening() {
  kill "$listener"
  wait "$listener" || fail "it ended with an error"
  listener=
}
wait_for() { # text, file
  for _ in $(seq 100); do
    if grep -q "$1" "$2" 2>/dev/null; then return; fi
    sleep 0.1
  done
  fail "no \"$1\" in $(basename "$2")"
}

echo "== Words"
"$wakedog" listen 2> "$temp/none.err" && fail "it listens without a word"
"$wakedog" shared 2> /dev/null | grep -q "^hey_claude_ko " || fail "the list of shared words"
"$wakedog" download hey_jarvis < /dev/null > /dev/null 2>&1 && fail "it downloads without accepting the license"
"$wakedog" download hey_jarvis --accept-license > /dev/null 2>&1 || fail "the download"
cp "$XDG_DATA_HOME/wakedog/models/words/hey_jarvis.onnx" "$temp/My Word.onnx"
"$wakedog" import "$temp/My Word.onnx"
"$wakedog" set my_word 0.6
"$wakedog" words | grep -q 'my_word .*0.60' || fail "the imported word"
echo hello > "$temp/bad.onnx"
"$wakedog" import "$temp/bad.onnx" 2> /dev/null && fail "it imports a file that is not a model"
"$wakedog" delete my_word

echo "== Language"
"$wakedog" language ko > /dev/null
"$wakedog" words | grep -q '^설치됨' || fail "the Korean texts"
"$wakedog" language nothing 2> /dev/null && fail "it accepts an unknown language"
LC_ALL=ko_KR.UTF-8 "$wakedog" language system | grep -q '^\* system *시스템 언어$' || fail "the system language"
# The detections below look the same in every language.
"$wakedog" words | grep -q '^Installed' || fail "the English texts"

echo "== PulseAudio"
pulseaudio --daemonize --exit-idle-time=-1 -n --load=module-native-protocol-unix --load="module-null-sink sink_name=speaker" 2> "$temp/pulse.err"
start_listening pulse
# The only source is the monitor of the speaker, and WakeDog must not listen to that.
wait_for "Waiting for a microphone" "$temp/pulse.err"
pactl load-module module-remap-source source_name=mic master=speaker.monitor \
  source_properties=device.description=TestMicrophone > /dev/null
pactl set-default-source mic
wait_for "Listening on TestMicrophone" "$temp/pulse.err"
paplay --device=speaker "$testdata/weather_synth.wav"
sleep 1
[ ! -s "$temp/pulse.out" ] || fail "it heard the word in another sentence"
paplay --device=speaker "$testdata/hey_jarvis_synth.wav"
wait_for " hey_jarvis [01]\.[0-9][0-9]$" "$temp/pulse.out"

echo "== Sound server restarts"
pulseaudio --kill
sleep 1
pulseaudio --daemonize --exit-idle-time=-1 -n --load=module-native-protocol-unix --load="module-null-sink sink_name=speaker" \
  --load="module-remap-source source_name=mic master=speaker.monitor source_properties=device.description=SecondMicrophone" 2>> "$temp/pulse.err"
pactl set-default-source mic
wait_for "Listening on SecondMicrophone" "$temp/pulse.err"
: > "$temp/pulse.out"
paplay --device=speaker "$testdata/hey_jarvis_synth.wav"
wait_for hey_jarvis "$temp/pulse.out"
stop_listening
pulseaudio --kill

echo "== ALSA without a sound server"
tail -c +45 "$testdata/hey_jarvis_synth.wav" > "$temp/recording.raw"
cat > "$HOME/.asoundrc" <<EOF
pcm.!default { type file slave.pcm null file /dev/null infile "$temp/recording.raw" format raw }
EOF
export PULSE_SERVER="unix:$temp/nothing"
start_listening alsa
wait_for "Listening on ALSA default" "$temp/alsa.err"
wait_for hey_jarvis "$temp/alsa.out"
stop_listening
echo "All passed"
