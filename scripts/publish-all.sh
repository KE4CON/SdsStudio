#!/usr/bin/env bash
# ============================================================
# SDS Studio — publish every app for one runtime into ONE folder
#
# Publishes, self-contained, into artifacts/publish/<rid>/:
#   SdsStudio          desktop app      (SdsStudio.Desktop)
#   sds                command line     (SdsStudio.Cli)
#   sdsstudio-server   station server   (SdsStudio.Server — Linux only, and only if the project
#                                        exists; skipped with a message otherwise)
# All three share one copy of the .NET runtime. Each app is published to its own staging folder
# first and then merged; if two apps ship DIFFERENT copies of the same file the merge stops, so
# one app can never silently break another.
#
# Used by make-linux-packages.sh, make-macos-app.sh and the Release workflow's portable zips.
#
# Usage:
#   bash scripts/publish-all.sh <rid> [version]
#   rid: linux-x64 | linux-arm64 | osx-arm64 | osx-x64 | win-x64
# ============================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
RID="${1:-}"
VERSION="${2:-${VERSION:-$(git -C "$REPO_ROOT" describe --tags --abbrev=0 2>/dev/null | sed 's/^v//' || true)}}"
VERSION="${VERSION:-0.0.0-dev}"

case "$RID" in
  linux-x64|linux-arm64|osx-arm64|osx-x64|win-x64) ;;
  *) echo "Usage: $0 <linux-x64|linux-arm64|osx-arm64|osx-x64|win-x64> [version]" >&2; exit 2 ;;
esac

PUBLISH_DIR="$REPO_ROOT/artifacts/publish/$RID"
STAGE_ROOT="$REPO_ROOT/artifacts/publish-stage/$RID"
rm -rf "$PUBLISH_DIR" "$STAGE_ROOT"
mkdir -p "$PUBLISH_DIR" "$STAGE_ROOT"

publish() {  # <project dir> <stage name>
  local proj="$REPO_ROOT/$1/$1.csproj"
  echo "Publishing $1 for $RID (version $VERSION)..."
  # ReadyToRun only when the target OS matches the build machine's OS (crossgen limitation for
  # cross-OS); cross-architecture on the same OS is fine.
  local r2r=false
  case "$(uname -s)-$RID" in
    Linux-linux-*|Darwin-osx-*|MINGW*-win-*|MSYS*-win-*|CYGWIN*-win-*) r2r=true ;;
  esac
  dotnet publish "$proj" -c Release -r "$RID" --self-contained true \
    -p:PublishSingleFile=false -p:PublishReadyToRun="$r2r" -p:Version="$VERSION" \
    -o "$STAGE_ROOT/$2"
}

publish SdsStudio.Desktop desktop
publish SdsStudio.Cli cli
APPS=(desktop cli)

if [[ "$RID" == linux-* ]]; then
  if [[ -f "$REPO_ROOT/SdsStudio.Server/SdsStudio.Server.csproj" ]]; then
    publish SdsStudio.Server server
    APPS+=(server)
  else
    echo "NOTE: SdsStudio.Server project not found — skipping the station server (sdsstudio-server)."
  fi
fi

# ── Merge into one folder, refusing conflicting copies ─────────────────────────
conflicts=0
for app in "${APPS[@]}"; do
  src="$STAGE_ROOT/$app"
  while IFS= read -r -d '' f; do
    rel="${f#"$src"/}"
    dest="$PUBLISH_DIR/$rel"
    if [[ -e "$dest" ]]; then
      if ! cmp -s "$f" "$dest"; then
        echo "CONFLICT: $rel differs between apps (from '$app')." >&2
        conflicts=$((conflicts + 1))
      fi
    else
      mkdir -p "$(dirname "$dest")"
      cp -p "$f" "$dest"
    fi
  done < <(find "$src" -type f -print0)
done

if [[ "$conflicts" -gt 0 ]]; then
  echo "ERROR: $conflicts file(s) differ between apps; they cannot share one folder." >&2
  echo "       Align the package versions, or publish the apps to separate folders." >&2
  exit 4
fi

rm -rf "$STAGE_ROOT"
echo "  -> $PUBLISH_DIR (${APPS[*]})"
