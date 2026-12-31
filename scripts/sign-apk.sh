#!/usr/bin/env bash
# Signs a release build of the Android app.
# Usage: scripts/sign-apk.sh <unsigned APK> <signed APK>
# APP_SIGNING_KEYSTORE has a PKCS12 keystore as base64, and APP_SIGNING_PASSWORD its password.
# --trial before the APKs uses a key that is thrown away afterwards, to try everything out.
# Needs the Android SDK build tools and OpenSSL.
set -euo pipefail
trial=
if [ "$1" = --trial ]; then trial=yes; shift; fi
temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT

if [ -n "$trial" ]; then
  export APP_SIGNING_PASSWORD=trial
  openssl req -x509 -newkey rsa:4096 -sha256 -days 2 -subj /CN=Trial -passout env:APP_SIGNING_PASSWORD \
    -keyout "$temp/key.pem" -out "$temp/certificate.pem" 2> /dev/null
  openssl pkcs12 -export -name wakedog -keypbe PBE-SHA1-3DES -certpbe PBE-SHA1-3DES -macalg sha1 \
    -inkey "$temp/key.pem" -in "$temp/certificate.pem" \
    -passin env:APP_SIGNING_PASSWORD -passout env:APP_SIGNING_PASSWORD -out "$temp/app.p12"
else
  [ -n "${APP_SIGNING_KEYSTORE:-}" ] && [ -n "${APP_SIGNING_PASSWORD:-}" ] || { echo "The signing key is missing" >&2; exit 1; }
  (umask 077; printf '%s' "$APP_SIGNING_KEYSTORE" | openssl base64 -d -A > "$temp/app.p12")
fi

tools="$(find "$ANDROID_HOME/build-tools" -mindepth 1 -maxdepth 1 | sort -V | tail -1)"
"$tools/apksigner" sign --ks "$temp/app.p12" --ks-type PKCS12 --ks-key-alias wakedog \
  --ks-pass env:APP_SIGNING_PASSWORD --out "$2" "$1"
rm -f "$2.idsig"
"$tools/zipalign" -c -P 16 4 "$2"
"$tools/apksigner" verify --verbose --print-certs "$2" | grep -E '^Verified using v[23] scheme|certificate (DN|SHA-256)'

# Phones only accept an update that has the same key, so another one must never get out.
if [ -z "$trial" ]; then
  expected="$(cat "$(dirname "$0")/../android/app/release-certificate.txt")"
  "$tools/apksigner" verify --print-certs "$2" | grep -q "certificate SHA-256 digest: $expected\$" ||
    { echo "This is not the key in android/app/release-certificate.txt" >&2; rm -f "$2"; exit 1; }
fi
