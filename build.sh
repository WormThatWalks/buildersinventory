#!/usr/bin/env bash
# Build the mod, assemble a loadable .zip, and (by default) deploy it into the
# lean -Dev game instance so the test loop is one command.
#   ./build.sh                 -> Release, deploy to VintagestoryData-Dev/Mods
#   ./build.sh Debug           -> Debug build
#   ./build.sh Release nodeploy -> build+zip only, don't copy into the game
# Assumes the contained env is active:  source ../activate.sh
set -euo pipefail

PROJ_DIR="$(cd "$(dirname "${BASH_SOURCE[0]:-$0}")" && pwd)"
cd "$PROJ_DIR"

MODID="buildersinventory"
CONFIG="${1:-Release}"
DEPLOY="${2:-deploy}"
OUT="$PROJ_DIR/bin/$CONFIG"
DIST="$PROJ_DIR/dist"
DEV_MODS="$HOME/.config/VintagestoryData-Dev/Mods"

# --- sanity: env active and game DLLs findable -----------------------------
: "${VINTAGE_STORY:?VINTAGE_STORY is not set - run:  source ../activate.sh}"
if [ ! -f "$VINTAGE_STORY/VintagestoryAPI.dll" ]; then
  echo "ERROR: VintagestoryAPI.dll not found under VINTAGE_STORY ($VINTAGE_STORY)." >&2
  exit 1
fi

echo ">> dotnet build ($CONFIG)"
dotnet build -c "$CONFIG" --nologo

# --- package: modinfo.json at root + compiled dll (+ assets/ if any) -------
echo ">> packaging zip"
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
cp modinfo.json "$STAGE/"
cp "$OUT/$MODID.dll" "$STAGE/"
[ -d assets ] && cp -r assets "$STAGE/"

VERSION="$(grep -oP '"version"[[:space:]]*:[[:space:]]*"\K[^"]+' modinfo.json)"
ZIP="$DIST/${MODID}_${VERSION}.zip"
mkdir -p "$DIST"
rm -f "$ZIP"
( cd "$STAGE" && zip -r -q "$ZIP" . )
echo ">> built: $ZIP"

# --- deploy into the lean dev instance -------------------------------------
if [ "$DEPLOY" != "nodeploy" ]; then
  mkdir -p "$DEV_MODS"
  # Clear old versions of THIS mod only, then drop the fresh zip.
  rm -f "$DEV_MODS/${MODID}"_*.zip
  cp "$ZIP" "$DEV_MODS/"
  echo ">> deployed to: $DEV_MODS/$(basename "$ZIP")"
  echo "   Launch:  ~/.local/share/vintagestory/run-dev.sh"
  echo "   Log for: [buildersinventory] loaded  |  press 'B' in-world to open the panel"
fi
