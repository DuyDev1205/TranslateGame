#!/bin/zsh
# Chạy script này trên máy Mac (hoặc GitHub Actions macos-latest) để đóng gói thành file .dmg chuẩn Apple
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
RELEASE_DIR="$(cd "$SCRIPT_DIR/../../release" && pwd)"
CONFIG_JSON="$SCRIPT_DIR/../mod/update_config.json"

VERSION="$(python3 -c "import json; print(json.load(open('$CONFIG_JSON', encoding='utf-8'))['version'])")"
MAC_ZIP="$RELEASE_DIR/Pathogenic_VietHoa_macOS_v${VERSION}.zip"
OUT_DMG="$RELEASE_DIR/Pathogenic_VietHoa_macOS_v${VERSION}.dmg"
STAGE_DIR="$(mktemp -d)"

trap 'rm -rf "$STAGE_DIR"' EXIT

unzip -q "$MAC_ZIP" -d "$STAGE_DIR"
rm -f "$OUT_DMG"
hdiutil create \
  -volname "Pathogenic Viet Hoa v${VERSION}" \
  -srcfolder "$STAGE_DIR" \
  -ov -format UDZO \
  "$OUT_DMG"

echo "Đã tạo file DMG chuẩn Apple: $OUT_DMG"
