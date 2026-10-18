#!/usr/bin/env bash
# ============================================================
# SDS Studio — one-command setup for macOS
#
#   curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-macos.sh | bash
#
# Downloads the right SDS Studio disk image (.dmg) for your Mac (Apple Silicon M1/M2/M3/M4, or
# Intel) from the latest GitHub release, copies "SDS Studio" into your Applications folder, and
# opens it. Press Enter at every question to accept the default shown in [brackets].
# Do NOT put sudo in front; it asks for your Mac password only if it needs it.
#
# Options (when piping from curl, put them after "bash -s --"):
#   --yes            Accept every default without asking
#   --dry-run        Show what would be done; change nothing
#   --version 1.2.0  Install that release instead of the latest
#   --help           Show this help
# ============================================================
set -euo pipefail

REPO="KE4CON/SdsStudio"
API="https://api.github.com/repos/$REPO/releases"
APP_NAME="SDS Studio.app"

ASSUME_YES=0
DRY_RUN=0
WANT_VERSION=""
TTY=""
WORK=""
MOUNT=""

if [[ -t 1 ]]; then B=$'\e[1m'; G=$'\e[32m'; Y=$'\e[33m'; R=$'\e[31m'; N=$'\e[0m'; else B=""; G=""; Y=""; R=""; N=""; fi
say()  { printf '%s\n' "$*"; }
step() { printf '\n%s==> %s%s\n' "$B" "$*" "$N"; }
ok()   { printf '%s  OK:%s %s\n' "$G" "$N" "$*"; }
warn() { printf '%s  NOTE:%s %s\n' "$Y" "$N" "$*"; }
die()  { printf '\n%sERROR:%s %s\n' "$R" "$N" "$*" >&2; exit 1; }
run()  { if [[ "$DRY_RUN" -eq 1 ]]; then printf '  [dry-run] %s\n' "$*"; return 0; fi; "$@" </dev/null; }

usage() {
  cat << 'HELP'
SDS Studio setup for macOS.

  curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/setup-macos.sh | bash

Options (put them after "bash -s --" when using curl):
  --yes            Accept every default without asking
  --dry-run        Show what would be done; change nothing
  --version 1.2.0  Install that release instead of the latest
  --help           Show this help
HELP
}

ask_yn() {  # "Question" Y|N → status 0 for yes
  local q="$1" def="$2" hint a
  [[ "$def" == "Y" ]] && hint="Y/n" || hint="y/N"
  while true; do
    if [[ "$ASSUME_YES" -eq 1 || -z "$TTY" ]]; then
      printf '  %s [%s] %s\n' "$q" "$hint" "${G}(default: $def)${N}"
      [[ "$def" == "Y" ]]; return
    fi
    printf '  %s [%s]: ' "$q" "$hint" > "$TTY"
    IFS= read -r a < "$TTY" || a=""
    a="${a:-$def}"
    case "$(printf '%s' "$a" | tr '[:upper:]' '[:lower:]')" in
      y|yes) return 0 ;;
      n|no)  return 1 ;;
      *) printf '  Please type y or n (or just press Enter for %s).\n' "$def" > "$TTY" ;;
    esac
  done
}

parse_args() {
  while [[ $# -gt 0 ]]; do
    case "$1" in
      -y|--yes) ASSUME_YES=1 ;;
      -n|--dry-run) DRY_RUN=1 ;;
      --version) shift; WANT_VERSION="${1:-}"; [[ -n "$WANT_VERSION" ]] || die "--version needs a number, for example: --version 1.2.0" ;;
      --version=*) WANT_VERSION="${1#--version=}" ;;
      -h|--help) usage; exit 0 ;;
      *) die "Unknown option '$1'. Run with --help to see the options." ;;
    esac
    shift
  done
  WANT_VERSION="${WANT_VERSION#v}"
}

cleanup() {
  if [[ -n "$MOUNT" ]]; then hdiutil detach "$MOUNT" -quiet >/dev/null 2>&1 || true; fi
  if [[ -n "$WORK" ]]; then rm -rf "$WORK"; fi
}

main() {
  parse_args "$@"
  say "${B}SDS Studio setup for macOS${N} — Uniden SDS100 / SDS200 programming and control"
  [[ "$DRY_RUN" -eq 1 ]] && warn "Dry run: nothing will be changed."
  if [[ "$ASSUME_YES" -eq 0 ]]; then
    if { : < /dev/tty; } 2>/dev/null; then TTY=/dev/tty; else warn "No keyboard available — accepting every default."; fi
  fi
  [[ "$(uname -s)" == Darwin ]] || die "This setup is for macOS. On Linux or a Raspberry Pi use scripts/sdsstudio-setup.sh; on Windows use scripts/setup-windows.ps1."
  [[ "$(id -u)" -ne 0 ]] || die "Please run this WITHOUT sudo. It asks for your Mac password only if it needs it."

  step "Checking this Mac"
  # Under Rosetta, uname -m says x86_64 even on Apple Silicon; ask the hardware instead.
  local arch=x64
  if [[ "$(sysctl -n hw.optional.arm64 2>/dev/null || echo 0)" == "1" ]]; then arch=arm64; fi
  local macos; macos="$(sw_vers -productVersion 2>/dev/null || echo unknown)"
  ok "macOS $macos on $([[ $arch == arm64 ]] && echo "Apple Silicon" || echo "an Intel processor")"
  case "$macos" in
    10.*|11.*) die "SDS Studio needs macOS 12 (Monterey) or newer. This Mac has macOS $macos." ;;
  esac

  WORK="$(mktemp -d)"
  trap cleanup EXIT

  step "Finding the latest SDS Studio"
  local rel_url json tag url
  if [[ -n "$WANT_VERSION" ]]; then rel_url="$API/tags/v$WANT_VERSION"; else rel_url="$API/latest"; fi
  json="$(curl -fsSL --retry 3 --connect-timeout 15 -H "User-Agent: sdsstudio-setup" "$rel_url")" \
    || die "Could not reach GitHub. Check the internet connection, or download the .dmg by hand from https://github.com/$REPO/releases"
  tag="$(printf '%s' "$json" | grep -o '"tag_name": *"[^"]*"' | head -1 | sed 's/.*"\([^"]*\)"$/\1/')"
  url="$(printf '%s' "$json" | grep -o '"browser_download_url": *"[^"]*"' | sed 's/.*"\(https[^"]*\)"$/\1/' \
         | grep -E "macos-$arch\.dmg\$" | head -1 || true)"
  [[ -n "$url" ]] || die "Release ${tag:-?} has no macOS $arch disk image. See https://github.com/$REPO/releases"
  ok "SDS Studio $tag (${url##*/})"

  local dest="/Applications"
  if [[ ! -w "$dest" ]]; then
    dest="$HOME/Applications"
    warn "You cannot write to /Applications, so SDS Studio goes in your own Applications folder: $dest"
  fi
  if [[ -d "$dest/$APP_NAME" ]]; then
    ask_yn "SDS Studio is already installed. Replace it with $tag? (your settings are kept)" Y || { say "  Nothing changed."; exit 0; }
  else
    ask_yn "Install SDS Studio $tag into $dest?" Y || { say "  Nothing changed."; exit 0; }
  fi

  step "Downloading"
  local dmg="$WORK/${url##*/}"
  run curl -fL --retry 3 --connect-timeout 15 -H "User-Agent: sdsstudio-setup" -o "$dmg" "$url"
  if [[ "$DRY_RUN" -eq 0 ]]; then
    local sums_url; sums_url="$(printf '%s' "$json" | grep -o '"browser_download_url": *"[^"]*SHA256SUMS.txt"' | sed 's/.*"\(https[^"]*\)"$/\1/' | head -1 || true)"
    if [[ -n "$sums_url" ]]; then
      local expected actual
      expected="$(curl -fsSL "$sums_url" | awk -v f="${dmg##*/}" '$2==f || $2=="*"f {print $1; exit}' || true)"
      actual="$(shasum -a 256 "$dmg" | awk '{print $1}')"
      if [[ -n "$expected" && "$expected" != "$actual" ]]; then die "The download is damaged (checksum mismatch). Run this setup again."; fi
      [[ -n "$expected" ]] && ok "Download checked (SHA-256)"
    fi
  fi

  step "Installing"
  if [[ "$DRY_RUN" -eq 1 ]]; then
    say "  [dry-run] open the disk image, copy \"$APP_NAME\" to $dest, close the disk image"
  else
    MOUNT="$(mktemp -d "$WORK/mnt.XXXX")"
    hdiutil attach "$dmg" -nobrowse -readonly -mountpoint "$MOUNT" -quiet </dev/null || die "Could not open the disk image."
    [[ -d "$MOUNT/$APP_NAME" ]] || die "The disk image does not contain \"$APP_NAME\"."
    pkill -x SdsStudio 2>/dev/null || true
    mkdir -p "$dest"
    rm -rf "${dest:?}/$APP_NAME"
    ditto "$MOUNT/$APP_NAME" "$dest/$APP_NAME"
    hdiutil detach "$MOUNT" -quiet >/dev/null 2>&1 || true
    MOUNT=""
  fi
  ok "SDS Studio is in $dest"

  if ask_yn "Also add the \"sds\" command-line tool to Terminal? (asks for your Mac password)" N; then
    run sudo mkdir -p /usr/local/bin
    run sudo ln -sf "$dest/$APP_NAME/Contents/MacOS/sds" /usr/local/bin/sds
    ok "Type  sds --help  in a new Terminal window"
  fi

  if ask_yn "Open SDS Studio now?" Y; then
    run open "$dest/$APP_NAME"
    say "  If macOS says SDS Studio \"cannot be opened\": open System Settings > Privacy & Security,"
    say "  scroll down, and click \"Open Anyway\" next to SDS Studio (one time only)."
  fi

  step "All done"
  say "  Find SDS Studio in Launchpad or your Applications folder."
  say "  Installation Guide and help: https://github.com/$REPO"
}

main "$@"
