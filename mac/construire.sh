#!/bin/bash
# Fabrique sortie/Vitrail-Mac.dmg (Apple Silicon et Intel). Demande les outils de ligne de commande Xcode.
set -euo pipefail
cd "$(dirname "$0")/.."
app=sortie/Vitrail.app
rm -rf "$app" sortie/dmg sortie/Vitrail-Mac.dmg; mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" sortie/i.iconset
for a in arm64 x86_64; do
  swiftc -O -swift-version 5 -parse-as-library -target $a-apple-macos13.0 mac/Vitrail.swift -o "sortie/Vitrail-$a"
done
lipo -create sortie/Vitrail-arm64 sortie/Vitrail-x86_64 -output "$app/Contents/MacOS/Vitrail"
cp mac/Info.plist "$app/Contents/"
for t in 16 32 128 256 512; do
  sips -z $t $t icone.png --out "sortie/i.iconset/icon_${t}x${t}.png" >/dev/null
  sips -z $((t*2)) $((t*2)) icone.png --out "sortie/i.iconset/icon_${t}x${t}@2x.png" >/dev/null
done
iconutil -c icns sortie/i.iconset -o "$app/Contents/Resources/Vitrail.icns"
codesign --force --sign - "$app"   # signature locale, sans compte développeur Apple
"$app/Contents/MacOS/Vitrail" --verifier
mkdir sortie/dmg; cp -R "$app" sortie/dmg/; ln -s /Applications sortie/dmg/Applications
hdiutil create -volname Vitrail -srcfolder sortie/dmg -ov -format UDZO sortie/Vitrail-Mac.dmg
