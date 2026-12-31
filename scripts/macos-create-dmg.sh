#!/usr/bin/env bash
# Build a drag-to-Applications DMG from a stapled TrainArena.app, then
# Developer-ID-sign, notarize, and staple the DMG.
# Layout uses dmgbuild (writes .DS_Store without driving Finder).
# Required env:
#   APPLE_CERTIFICATE_BASE64, APPLE_CERTIFICATE_PASSWORD, APPLE_SIGNING_IDENTITY
#   APPLE_API_KEY_BASE64, APPLE_API_KEY_ID, APPLE_API_ISSUER_ID
set -euo pipefail

if [[ $# -lt 2 ]]; then
  echo "Usage: $0 <TrainArena.app> <output.dmg>" >&2
  exit 2
fi

APP_BUNDLE=$(cd "$(dirname "$1")" && pwd)/$(basename "$1")
DMG_OUT=$2
ROOT=$(cd "$(dirname "$0")/.." && pwd)
SETTINGS="$ROOT/scripts/macos-dmg-settings.py"
APP_ICON="$ROOT/docs/macos/TrainArena.icns"
BACKGROUND="$ROOT/docs/macos/dmg-background.png"

if [[ "$(uname -s)" != "Darwin" ]]; then
  echo "DMG creation requires macOS (diskutil / dmgbuild)." >&2
  exit 1
fi

for var in APPLE_CERTIFICATE_BASE64 APPLE_CERTIFICATE_PASSWORD APPLE_SIGNING_IDENTITY \
           APPLE_API_KEY_BASE64 APPLE_API_KEY_ID APPLE_API_ISSUER_ID; do
  if [[ -z "${!var:-}" ]]; then
    echo "Missing env: $var" >&2
    exit 1
  fi
done

if [[ ! -d "$APP_BUNDLE" ]]; then
  echo "App bundle not found: $APP_BUNDLE" >&2
  exit 1
fi
if [[ ! -f "$SETTINGS" || ! -f "$APP_ICON" || ! -f "$BACKGROUND" ]]; then
  echo "Missing DMG settings, icon, or background under docs/macos or scripts/" >&2
  exit 1
fi

mkdir -p "$(dirname "$DMG_OUT")"
DMG_OUT=$(cd "$(dirname "$DMG_OUT")" && pwd)/$(basename "$DMG_OUT")

KEYCHAIN="trainarena-dmg.keychain-db"
KEYCHAIN_PW=$(uuidgen | tr '[:upper:]' '[:lower:]')
CERT_PATH=$(mktemp "${TMPDIR:-/tmp}/trainarena-cert.XXXXXX.p12")
API_KEY_PATH=$(mktemp "${TMPDIR:-/tmp}/AuthKey.XXXXXX.p8")
VENV=$(mktemp -d "${TMPDIR:-/tmp}/trainarena-dmgbuild.XXXXXX")
UNSIGNED_DMG=$(mktemp "${TMPDIR:-/tmp}/trainarena-unsigned.XXXXXX.dmg")

cleanup() {
  security delete-keychain "$KEYCHAIN" 2>/dev/null || true
  rm -f "$CERT_PATH" "$API_KEY_PATH" "$UNSIGNED_DMG"
  rm -rf "$VENV"
}
trap cleanup EXIT

echo "$APPLE_CERTIFICATE_BASE64" | base64 --decode > "$CERT_PATH"
echo "$APPLE_API_KEY_BASE64" | base64 --decode > "$API_KEY_PATH"

security delete-keychain "$KEYCHAIN" 2>/dev/null || true
security create-keychain -p "$KEYCHAIN_PW" "$KEYCHAIN"
security set-keychain-settings -lut 21600 "$KEYCHAIN"
security unlock-keychain -p "$KEYCHAIN_PW" "$KEYCHAIN"
security import "$CERT_PATH" -k "$KEYCHAIN" -P "$APPLE_CERTIFICATE_PASSWORD" \
  -A -T /usr/bin/codesign -T /usr/bin/security -T /usr/bin/productsign

EXISTING=$(security list-keychains -d user | sed 's/"//g' | tr '\n' ' ')
security list-keychains -d user -s "$KEYCHAIN" $EXISTING
security set-key-partition-list -S apple-tool:,apple:,codesign: -s -k "$KEYCHAIN_PW" "$KEYCHAIN"

python3 -c 'import sys; raise SystemExit(0 if sys.version_info >= (3, 11) else 1)' \
  || { echo "dmgbuild 2.0.0 needs Python 3.11+" >&2; exit 1; }
python3 -m venv "$VENV"
# dmgbuild 2.x writes Finder layout without driving Finder; 2.0 uses diskutil on macOS 14+.
"$VENV/bin/pip" install --disable-pip-version-check --quiet 'dmgbuild==2.0.0'

rm -f "$UNSIGNED_DMG" "$DMG_OUT"
# dmgbuild writes Finder layout via ds_store; no AppleScript / Finder GUI.
(
  cd "$ROOT"
  "$VENV/bin/dmgbuild" \
    -s "$SETTINGS" \
    -D "app=$APP_BUNDLE" \
    -D "icon=$APP_ICON" \
    -D "background=$BACKGROUND" \
    "TrainArena" \
    "$UNSIGNED_DMG"
)

codesign --force --timestamp \
  --keychain "$KEYCHAIN" \
  --sign "$APPLE_SIGNING_IDENTITY" \
  "$UNSIGNED_DMG"
codesign --verify --verbose=2 "$UNSIGNED_DMG"

xcrun notarytool submit "$UNSIGNED_DMG" \
  --key "$API_KEY_PATH" \
  --key-id "$APPLE_API_KEY_ID" \
  --issuer "$APPLE_API_ISSUER_ID" \
  --wait

xcrun stapler staple "$UNSIGNED_DMG"
xcrun stapler validate "$UNSIGNED_DMG"

mv "$UNSIGNED_DMG" "$DMG_OUT"
echo "Signed, notarized, and stapled DMG: $DMG_OUT"
