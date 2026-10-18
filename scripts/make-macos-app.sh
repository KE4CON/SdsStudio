#!/usr/bin/env bash
# ============================================================
# SDS Studio — macOS .app bundle + .dmg
#
# Builds an UNSIGNED bundle by default. Until Apple notarization is configured
# (see the Release workflow), users bypass Gatekeeper with right-click → Open on
# first launch. Once the Apple secrets are set, the Release workflow signs,
# notarizes, staples, and re-signs the .dmg automatically.
#
# The bundle holds the desktop app (Contents/MacOS/SdsStudio) and the command-line
# tool (Contents/MacOS/sds); scripts/setup-macos.sh can put `sds` on the Terminal PATH.
#
# Usage:
#   bash scripts/make-macos-app.sh [osx-arm64|osx-x64] [--dmg-only]
#   VERSION=1.2.0 bash scripts/make-macos-app.sh osx-arm64      (else the latest git tag)
#
# Output:
#   artifacts/installers/SDS Studio.app
#   artifacts/installers/SdsStudio-v<version>-macos-<arm64|x64>.dmg
#
# Requirements (macOS only):
#   - .NET 10 SDK
#   - create-dmg (optional, brew install create-dmg — falls back to hdiutil)
# ============================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
RID="${1:-osx-arm64}"
APP_EXE="SdsStudio"

# Second arg (or DMG_ONLY=1) repackages the EXISTING .app into the .dmg without rebuilding the bundle.
# Used by the signing flow: build once, sign+notarize+staple the .app, then repackage the stapled .app
# into the .dmg — a plain re-run would rm -rf and rebuild the .app unsigned.
DMG_ONLY="${DMG_ONLY:-0}"
if [[ "${2:-}" == "--dmg-only" ]]; then
  DMG_ONLY=1
fi

if [[ "$RID" != "osx-arm64" && "$RID" != "osx-x64" ]]; then
  echo "Usage: $0 [osx-arm64|osx-x64] [--dmg-only]" >&2
  exit 2
fi

# Version: $VERSION, else the latest git tag, else a dev version.
VERSION="${VERSION:-$(git -C "$REPO_ROOT" describe --tags --abbrev=0 2>/dev/null | sed 's/^v//' || true)}"
VERSION="${VERSION:-0.0.0-dev}"
# CFBundleVersion must be numeric (1.2.0); the full string (1.2.0-beta.1) goes in the short version.
BUNDLE_VERSION="${VERSION%%-*}"
ARCH="${RID#osx-}"
PUBLISH_DIR="$REPO_ROOT/artifacts/publish/$RID"
INSTALLER_DIR="$REPO_ROOT/artifacts/installers"
APP_NAME="SDS Studio"
APP_BUNDLE="$INSTALLER_DIR/$APP_NAME.app"
DMG_OUT="$INSTALLER_DIR/SdsStudio-v$VERSION-macos-$ARCH.dmg"

mkdir -p "$INSTALLER_DIR"

if [[ "$DMG_ONLY" -eq 1 ]]; then
  # Repackage-only: the .app must already exist (signed + stapled by the caller).
  if [[ ! -d "$APP_BUNDLE" ]]; then
    echo "ERROR: --dmg-only requires an existing $APP_BUNDLE (build it first)." >&2
    exit 3
  fi
  echo "Repackaging existing (signed) $APP_BUNDLE into the DMG..."
else

# ── 1. Publish ────────────────────────────────────────────────────────────────
if [[ ! -f "$PUBLISH_DIR/$APP_EXE" || ! -f "$PUBLISH_DIR/sds" ]]; then
  bash "$SCRIPT_DIR/publish-all.sh" "$RID" "$VERSION"
fi

# ── 2. .app bundle ────────────────────────────────────────────────────────────
echo "Building $APP_NAME.app..."
rm -rf "$APP_BUNDLE"
mkdir -p "$APP_BUNDLE/Contents/MacOS" "$APP_BUNDLE/Contents/Resources"
cp -R "$PUBLISH_DIR"/. "$APP_BUNDLE/Contents/MacOS/"
chmod +x "$APP_BUNDLE/Contents/MacOS/$APP_EXE" "$APP_BUNDLE/Contents/MacOS/sds"

# No CFBundleIconFile: the project has no app icon yet (the Avalonia placeholder is not ours to ship).
cat > "$APP_BUNDLE/Contents/Info.plist" << PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN"
  "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleName</key>              <string>SDS Studio</string>
  <key>CFBundleDisplayName</key>       <string>SDS Studio</string>
  <key>CFBundleIdentifier</key>        <string>com.ke4con.sdsstudio</string>
  <key>CFBundleVersion</key>           <string>$BUNDLE_VERSION</string>
  <key>CFBundleShortVersionString</key><string>$VERSION</string>
  <key>CFBundleExecutable</key>        <string>$APP_EXE</string>
  <key>CFBundlePackageType</key>       <string>APPL</string>
  <key>LSMinimumSystemVersion</key>    <string>12.0</string>
  <key>NSHighResolutionCapable</key>   <true/>
  <key>NSHumanReadableCopyright</key>  <string>Copyright © 2026 James Rospopo, KE4CON.</string>
  <key>NSLocalNetworkUsageDescription</key><string>SDS Studio talks to your SDS200 scanner over your local network.</string>
  <key>LSArchitecturePriority</key>
  <array><string>$ARCH</string></array>
  <key>NSAppTransportSecurity</key>
  <dict><key>NSAllowsLocalNetworking</key><true/></dict>
</dict>
</plist>
PLIST

echo "  -> $APP_BUNDLE"

fi  # end of the build-the-.app section (skipped in --dmg-only mode)

# ── 3. .dmg ───────────────────────────────────────────────────────────────────
rm -f "$DMG_OUT"
DMG_STAGING="$(mktemp -d)"
# shellcheck disable=SC2064  # expand now: capture this temporary path
trap "rm -rf '$DMG_STAGING'" EXIT
cp -R "$APP_BUNDLE" "$DMG_STAGING/"

if command -v create-dmg >/dev/null 2>&1; then
  echo "Building DMG with create-dmg..."
  create-dmg \
    --volname "SDS Studio" \
    --window-pos 200 120 --window-size 560 400 \
    --icon-size 100 \
    --icon "$APP_NAME.app" 140 190 \
    --hide-extension "$APP_NAME.app" \
    --app-drop-link 420 190 \
    "$DMG_OUT" "$DMG_STAGING/" 2>/dev/null || {
      echo "  create-dmg failed, falling back to hdiutil..."
      hdiutil create -volname "SDS Studio" -srcfolder "$DMG_STAGING" \
        -ov -format UDZO "$DMG_OUT"
    }
elif command -v hdiutil >/dev/null 2>&1; then
  echo "Building DMG with hdiutil..."
  hdiutil create -volname "SDS Studio" -srcfolder "$DMG_STAGING" \
    -ov -format UDZO "$DMG_OUT"
else
  echo "Neither create-dmg nor hdiutil found."
  echo "App bundle is ready at: $APP_BUNDLE"
  exit 0
fi

echo ""
echo "Done."
echo "  App bundle : $APP_BUNDLE"
echo "  DMG        : $DMG_OUT"
echo ""
echo "NOTE: An unsigned build. On first launch, users must right-click the .app"
echo "  and choose Open, then click Open again (until Apple notarization is set up)."
