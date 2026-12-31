#!/usr/bin/env bash
# Publishes the libraries to a folder, checks what is in them, and builds the example with them like a developer would.
# Usage: android/check-packages.sh [file for the example APK]
# Needs the Android SDK and scripts/fetch-models.sh.
set -euo pipefail
repository="$(cd "$(dirname "$0")/.." && pwd)"
apk="$(realpath -m "${1:-$repository/dist/example.apk}")"
version="$(cat "$repository/VERSION")"
temp="$(mktemp -d)"
trap 'rm -rf "$temp"' EXIT
fail() {
  echo "FAILED: $1" >&2
  exit 1
}

(cd "$repository/android" && ./gradlew -q -Dmaven.repo.local="$temp/maven" :engine:publishToMavenLocal :listener:publishToMavenLocal)
group="$temp/maven/io/github/icodepoet"

for name in wakedog wakedog-core; do
  [ -f "$group/$name/$version/$name-$version-sources.jar" ] || fail "$name has no source code"
  [ -f "$group/$name/$version/$name-$version-javadoc.jar" ] || fail "$name has no javadoc file, which Maven Central requires"
  if grep -E 'com\.example|unspecified|<version></version>' "$group/$name/$version/$name-$version.pom"; then fail "the $name POM is not complete"; fi
done
grep -q '<artifactId>wakedog-core</artifactId>' "$group/wakedog/$version/wakedog-$version.pom" || fail "wakedog does not need wakedog-core"
# ONNX Runtime 1.29 and later send usage data from Android apps. WakeDog must not bring that along.
grep -A1 '<artifactId>onnxruntime-android</artifactId>' "$group/wakedog/$version/wakedog-$version.pom" | grep -q '<version>1\.28\.0</version>' ||
  fail "wakedog needs another version of ONNX Runtime"

files() { unzip -Z1 "$1" | grep -v '/$'; }
core="$(files "$group/wakedog-core/$version/wakedog-core-$version.jar")"
library="$(files "$group/wakedog/$version/wakedog-$version.aar")"
for file in META-INF/wakedog/LICENSE META-INF/wakedog/NOTICE; do
  grep -qx "$file" <<< "$core" || fail "wakedog-core has no $file"
done
for file in LICENSE NOTICE classes.jar proguard.txt; do
  grep -qx "$file" <<< "$library" || fail "wakedog has no $file"
done
# The two shared models are Apache 2.0. Word models have other licenses and never belong in here.
models="$(grep '\.onnx$' <<< "$core" | sed 's|.*/||' | LC_ALL=C sort | tr '\n' ' ')"
[ "$models" = "embedding_model.onnx melspectrogram.onnx " ] || fail "wakedog-core has other models: $models"
if grep -E '\.onnx$|^assets/' <<< "$library"; then fail "wakedog has models or assets"; fi
unzip -p "$group/wakedog/$version/wakedog-$version.aar" AndroidManifest.xml > "$temp/manifest.xml"
[ "$(grep -o 'android.permission.[A-Z_]*' "$temp/manifest.xml")" = android.permission.RECORD_AUDIO ] || fail "wakedog has other permissions"
echo "The packages have the expected files"
"$repository/scripts/check-private.sh" "$group"

# A copy outside the repository. Only these two packages come from the folder above.
cp -R "$repository/examples/android" "$temp/example"
cp "$repository/.models/hey_jarvis_v0.1.onnx" "$temp/example/app/src/main/assets/my_word.onnx"
cat > "$temp/local.gradle.kts" <<END
settingsEvaluated {
    dependencyResolutionManagement.repositories {
        exclusiveContent {
            forRepository { maven(uri("$temp/maven")) }
            filter { includeGroup("io.github.icodepoet") }
        }
    }
}
END
(cd "$temp/example" && ./gradlew --stacktrace -I "$temp/local.gradle.kts" :app:lintRelease :app:assembleRelease)
mkdir -p "$(dirname "$apk")"
cp "$temp/example/app/build/outputs/apk/release/app-release.apk" "$apk"
unzip -Z1 "$apk" | grep -q '^lib/arm64-v8a/libonnxruntime4j_jni\.so$' || fail "the example has no ONNX Runtime"
echo "The example builds"
