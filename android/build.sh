#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
sdk="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-}}"
: "${sdk:?Set ANDROID_HOME to an Android SDK installation}"
tools="$(find "$sdk/build-tools" -mindepth 1 -maxdepth 1 -type d | sort -V | tail -1)"
platform="$sdk/platforms/android-35/android.jar"
if [[ ! -e "$platform" ]]; then
  platform="$(find "$sdk/platforms" -name android.jar | sort -V | tail -1)"
fi
dir="$(mktemp -d)"
mkdir -p "$dir/classes" dist
javac -encoding UTF-8 -source 8 -target 8 -bootclasspath "$platform" -d "$dir/classes" android/Remote.java
jar cf "$dir/classes.jar" -C "$dir/classes" .
"$tools/d8" --min-api 31 --lib "$platform" --output "$dir" "$dir/classes.jar"
"$tools/aapt2" link --manifest android/AndroidManifest.xml -I "$platform" -o "$dir/raw.apk"
(cd "$dir" && zip -q raw.apk classes.dex)
"$tools/zipalign" -f 4 "$dir/raw.apk" "$dir/ready.apk"
export SIGN_PASS="$(openssl rand -hex 24)"
keytool -genkeypair -alias luma -keystore "$dir/test.p12" -keyalg RSA -keysize 2048 -validity 3650 -dname "CN=Luma Test" -storepass:env SIGN_PASS
"$tools/apksigner" sign --ks "$dir/test.p12" --ks-pass env:SIGN_PASS --out dist/Luma-test.apk "$dir/ready.apk"
"$tools/apksigner" verify --verbose dist/Luma-test.apk
"$tools/aapt2" dump badging dist/Luma-test.apk | grep 'launchable-activity'