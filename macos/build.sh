#!/bin/sh
# Builds "Ribbit.app" next to this script. Needs only the Xcode Command Line Tools.
set -e
cd "$(dirname "$0")"
APP="Ribbit.app/Contents"
rm -rf Ribbit.app
mkdir -p "$APP/MacOS" "$APP/Resources"
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
for arch in arm64 x86_64; do
  swiftc -O -swift-version 5 -parse-as-library -target "$arch-apple-macos14.0" Sources/*.swift -o "$TMP/Ribbit-$arch"
done
lipo -create "$TMP/Ribbit-arm64" "$TMP/Ribbit-x86_64" -output "$APP/MacOS/Ribbit"
cp ../shared/orb.html "$APP/Resources/"
cat > "$APP/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleIdentifier</key><string>io.github.lovechef.ribbit</string>
<key>CFBundleName</key><string>Ribbit</string>
<key>CFBundleExecutable</key><string>Ribbit</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>0.1.1</string>
<key>CFBundleVersion</key><string>1</string>
<key>CFBundleIconFile</key><string>AppIcon</string>
<key>LSMinimumSystemVersion</key><string>14.0</string>
<key>LSUIElement</key><true/>
<key>NSMicrophoneUsageDescription</key><string>So you can talk to Ribbit.</string>
<key>NSSpeechRecognitionUsageDescription</key><string>To turn your speech into text.</string>
</dict></plist>
PLIST
"$APP/MacOS/Ribbit" --iconset "$TMP/AppIcon.iconset"
iconutil -c icns "$TMP/AppIcon.iconset" -o "$APP/Resources/AppIcon.icns"
codesign --force --sign - Ribbit.app
echo "Built: $(pwd)/Ribbit.app"
