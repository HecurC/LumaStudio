#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
mkdir -p dist
tmp="$(mktemp -d)"
app="$tmp/Payload/Luma.app"
mkdir -p "$app"
sdk="$(xcrun --sdk iphoneos --show-sdk-path)"
xcrun --sdk iphoneos swiftc -swift-version 5 -parse-as-library -target arm64-apple-ios15.0 -sdk "$sdk" -O -module-name Luma ios/Luma.swift -o "$app/Luma" -framework UIKit -framework CoreBluetooth
cp ios/Info.plist "$app/"
plutil -lint "$app/Info.plist"
file "$app/Luma" | grep arm64
out="$PWD/dist/Luma-unsigned.ipa"
(cd "$tmp" && /usr/bin/ditto -c -k --keepParent Payload "$out")
unzip -t "$out"