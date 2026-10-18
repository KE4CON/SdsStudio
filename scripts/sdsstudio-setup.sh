#!/usr/bin/env bash
# ============================================================
# SDS Studio — one-command setup for Raspberry Pi and Linux
#
#   curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash
#
# What it does (press Enter at every question to accept the default shown in [brackets]):
#   1. Works out your computer type (64-bit Intel/AMD or 64-bit ARM such as a Raspberry Pi 4/5).
#   2. Downloads the matching SDS Studio package from the latest GitHub release and installs it
#      (or installs a package file you already have:  sudo bash sdsstudio-setup.sh ./sdsstudio_1.0.0_arm64.deb).
#   3. Adds you to the "dialout" group so SDS Studio may use the scanner's USB cable.
#   4. Optionally sets up the station server (the phone/tablet web remote):
#        port [8536], a random access token [Y], which scanners to use (USB ones are found
#        automatically; an SDS200 can also be added by its network address).
#      It writes /etc/sdsstudio/server.json (readable only by the server), opens the firewall
#      port if a firewall is on, starts the server, and prints the exact address for your phone.
#
# Options (when piping from curl, put them after "bash -s --"):
#   --yes            Accept every default without asking (unattended install)
#   --dry-run        Show what would be done; change nothing (no sudo needed)
#   --version 1.2.0  Install that release instead of the latest
#   --help           Show this help
#   e.g.  curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --yes
# ============================================================
set -euo pipefail

REPO="KE4CON/SdsStudio"
API="https://api.github.com/repos/$REPO/releases"
PKG="sdsstudio"
DEFAULT_PORT=8536
SDS200_UDP_PORT=50536          # SDS200 network-control UDP port (see CLAUDE.md Key References)
CONFIG_DIR="/etc/sdsstudio"
CONFIG_FILE="$CONFIG_DIR/server.json"
SERVICE="sdsstudio-server"
SERVER_BIN="/opt/sdsstudio/sdsstudio-server"
SERVICE_USER="sdsstudio"
UNIDEN_USB_VENDOR="1965"       # Uniden Corporation (linux-usb.org usb.ids)

ASSUME_YES=0
DRY_RUN=0
WANT_VERSION=""
LOCAL_PKG=""
TTY=""
WORK=""

# ── Output helpers ────────────────────────────────────────────────────────────
if [[ -t 1 ]]; then B=$'\e[1m'; G=$'\e[32m'; Y=$'\e[33m'; R=$'\e[31m'; N=$'\e[0m'; else B=""; G=""; Y=""; R=""; N=""; fi
say()  { printf '%s\n' "$*"; }
step() { printf '\n%s==> %s%s\n' "$B" "$*" "$N"; }
ok()   { printf '%s  OK:%s %s\n' "$G" "$N" "$*"; }
warn() { printf '%s  NOTE:%s %s\n' "$Y" "$N" "$*"; }
die()  { printf '\n%sERROR:%s %s\n' "$R" "$N" "$*" >&2; exit 1; }

# Run a command, or only show it in --dry-run. stdin is /dev/null so nothing can swallow the
# rest of this script when it is piped from curl.
run() {
  if [[ "$DRY_RUN" -eq 1 ]]; then printf '  [dry-run] %s\n' "$*"; return 0; fi
  "$@" </dev/null
}

usage() {
  cat << 'HELP'
SDS Studio setup for Raspberry Pi and Linux.

  curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash

Installs SDS Studio from the latest release, allows USB scanner access, and (optionally)
sets up the station server for phones and tablets. Press Enter at each question to accept
the default shown in [brackets].

  sudo bash sdsstudio-setup.sh [options] [package-file]

  package-file     Install this .deb/.rpm instead of downloading one
  --yes            Accept every default without asking
  --dry-run        Show what would be done; change nothing
  --version 1.2.0  Install that release instead of the latest
  --help           Show this help

With curl, put options after "bash -s --", for example:
  curl -fsSL https://raw.githubusercontent.com/KE4CON/SdsStudio/main/scripts/sdsstudio-setup.sh | sudo bash -s -- --yes
HELP
}

# ── Prompts (read from the keyboard even when the script itself arrives on stdin) ─
# ask "Question" "default"  → sets ANSWER (Enter = default)
ask() {
  local q="$1" def="${2:-}"
  if [[ "$ASSUME_YES" -eq 1 || -z "$TTY" ]]; then
    ANSWER="$def"
    printf '  %s [%s] %s\n' "$q" "$def" "${G}(default)${N}"
    return
  fi
  printf '  %s [%s]: ' "$q" "$def" > "$TTY"
  IFS= read -r ANSWER < "$TTY" || ANSWER=""
  ANSWER="${ANSWER#"${ANSWER%%[![:space:]]*}"}"; ANSWER="${ANSWER%"${ANSWER##*[![:space:]]}"}"
  [[ -z "$ANSWER" ]] && ANSWER="$def"
  return 0
}

# ask_yn "Question" Y|N  → exit status 0 for yes
ask_yn() {
  local q="$1" def="$2" hint
  [[ "$def" == "Y" ]] && hint="Y/n" || hint="y/N"
  while true; do
    if [[ "$ASSUME_YES" -eq 1 || -z "$TTY" ]]; then
      printf '  %s [%s] %s\n' "$q" "$hint" "${G}(default: $def)${N}"
      [[ "$def" == "Y" ]]; return
    fi
    printf '  %s [%s]: ' "$q" "$hint" > "$TTY"
    local a=""
    IFS= read -r a < "$TTY" || a=""
    a="${a:-$def}"
    case "${a,,}" in
      y|yes) return 0 ;;
      n|no)  return 1 ;;
      *) printf '  Please type y or n (or just press Enter for %s).\n' "$def" > "$TTY" ;;
    esac
  done
}

# ── Argument parsing ──────────────────────────────────────────────────────────
parse_args() {
  while [[ $# -gt 0 ]]; do
    case "$1" in
      -y|--yes) ASSUME_YES=1 ;;
      -n|--dry-run) DRY_RUN=1 ;;
      --version) shift; WANT_VERSION="${1:-}"; [[ -n "$WANT_VERSION" ]] || die "--version needs a number, for example: --version 1.2.0" ;;
      --version=*) WANT_VERSION="${1#--version=}" ;;
      -h|--help) usage; exit 0 ;;
      -*) die "Unknown option '$1'. Run with --help to see the options." ;;
      *) LOCAL_PKG="$1" ;;
    esac
    shift
  done
  WANT_VERSION="${WANT_VERSION#v}"
}

# ── Checks ────────────────────────────────────────────────────────────────────
detect_tty() {
  if [[ "$ASSUME_YES" -eq 0 ]]; then
    if { : < /dev/tty; } 2>/dev/null; then
      TTY=/dev/tty
    else
      warn "No keyboard available (running unattended) — accepting every default, as with --yes."
    fi
  fi
}

check_root() {
  [[ "$DRY_RUN" -eq 1 ]] && return 0
  if [[ "$(id -u)" -ne 0 ]]; then
    die "This setup needs administrator rights. Run it again with sudo in front, like this:
  curl -fsSL https://raw.githubusercontent.com/$REPO/main/scripts/sdsstudio-setup.sh | sudo bash"
  fi
}

ARCH=""        # amd64 | arm64 (Debian names)
PKG_KIND=""    # deb | rpm
detect_platform() {
  step "Checking this computer"
  local m; m="$(uname -m)"
  case "$m" in
    x86_64|amd64)   ARCH=amd64 ;;
    aarch64|arm64)  ARCH=arm64 ;;
    armv7l|armv6l|armhf)
      die "This is a 32-bit system ($m). SDS Studio needs a 64-bit operating system.
  On a Raspberry Pi 4 or 5, install \"Raspberry Pi OS (64-bit)\" with Raspberry Pi Imager, then run this again." ;;
    *) die "Unsupported processor type '$m'. SDS Studio runs on 64-bit Intel/AMD (x86_64) and 64-bit ARM (aarch64)." ;;
  esac
  # A 64-bit kernel can run a 32-bit userland (older Raspberry Pi OS); packages must match userland.
  if command -v dpkg >/dev/null 2>&1; then
    local da; da="$(dpkg --print-architecture 2>/dev/null || true)"
    if [[ "$da" == "armhf" ]]; then
      die "Your Raspberry Pi OS is the 32-bit version (even though the processor is 64-bit).
  Install \"Raspberry Pi OS (64-bit)\" with Raspberry Pi Imager, then run this again."
    fi
  fi

  if command -v apt-get >/dev/null 2>&1 && command -v dpkg >/dev/null 2>&1; then
    PKG_KIND=deb
  elif command -v dnf >/dev/null 2>&1 || command -v yum >/dev/null 2>&1 || command -v zypper >/dev/null 2>&1; then
    PKG_KIND=rpm
  else
    die "Could not find apt, dnf, yum or zypper. SDS Studio packages are for Debian/Ubuntu/Raspberry Pi OS (.deb) and Fedora/RHEL/openSUSE (.rpm)."
  fi

  local model=""
  [[ -r /proc/device-tree/model ]] && model="$(tr -d '\0' < /proc/device-tree/model)"
  ok "Processor: $m ($ARCH), packages: .$PKG_KIND${model:+, model: $model}"
}

is_raspberry_pi() { [[ -r /proc/device-tree/model ]] && grep -qa "Raspberry Pi" /proc/device-tree/model; }

# ── Download ──────────────────────────────────────────────────────────────────
fetch() {  # <url> <outfile|->
  if command -v curl >/dev/null 2>&1; then
    curl -fsSL --retry 3 --connect-timeout 15 -H "User-Agent: sdsstudio-setup" -o "$2" "$1"
  elif command -v wget >/dev/null 2>&1; then
    wget -q --tries=3 --timeout=15 --header="User-Agent: sdsstudio-setup" -O "$2" "$1"
  else
    die "Neither curl nor wget is installed. Install one first:  sudo apt install curl"
  fi
}

download_package() {
  step "Downloading SDS Studio"
  local rel_url
  if [[ -n "$WANT_VERSION" ]]; then rel_url="$API/tags/v$WANT_VERSION"; else rel_url="$API/latest"; fi

  local json
  if ! json="$(fetch "$rel_url" - 2>/dev/null)" && [[ "$DRY_RUN" -eq 1 ]]; then
    warn "Could not reach GitHub ($rel_url); the dry run continues with a stand-in file name."
    LOCAL_PKG="$WORK/${PKG}_latest_${ARCH}.$PKG_KIND"
    return 0
  fi
  if [[ -z "$json" ]]; then
    # A concrete example of the package file name for this computer (never a placeholder).
    local example ending
    if [[ "$PKG_KIND" == deb ]]; then ending="_${ARCH}.deb"; example="${PKG}_1.2.0${ending}"
    elif [[ "$ARCH" == amd64 ]]; then ending=".x86_64.rpm"; example="${PKG}-1.2.0-1${ending}"
    else ending=".aarch64.rpm"; example="${PKG}-1.2.0-1${ending}"; fi
    die "Could not reach GitHub ($rel_url).
  Check the internet connection and run this setup again.
  Or download the package by hand: open https://github.com/$REPO/releases, and under the
  newest release download the file ending in $ending (it is saved in your Downloads folder).
  Then run the setup again with that file's real name after it. For example, if you downloaded
  version 1.2.0, the name is $example and you would type:
    curl -fsSL https://raw.githubusercontent.com/$REPO/main/scripts/sdsstudio-setup.sh | sudo bash -s -- ~/Downloads/$example"
  fi

  local tag; tag="$(printf '%s' "$json" | grep -o '"tag_name": *"[^"]*"' | head -1 | sed 's/.*"\([^"]*\)"$/\1/')"
  [[ -n "$tag" ]] || die "GitHub did not return a release. There may not be a published release yet;
  see https://github.com/$REPO/releases"

  local pattern
  if [[ "$PKG_KIND" == deb ]]; then
    pattern="/${PKG}_[^/\"]*_${ARCH}\.deb"
  else
    local rarch; [[ "$ARCH" == amd64 ]] && rarch=x86_64 || rarch=aarch64
    pattern="/${PKG}-[^/\"]*\.${rarch}\.rpm"
  fi
  local url
  url="$(printf '%s' "$json" | grep -o '"browser_download_url": *"[^"]*"' | sed 's/.*"\(https[^"]*\)"$/\1/' \
         | grep -E "$pattern\$" | head -1 || true)"
  [[ -n "$url" ]] || die "Release $tag has no .$PKG_KIND package for $ARCH. See https://github.com/$REPO/releases"

  local file="$WORK/${url##*/}"
  say "  Release $tag: ${url##*/}"
  if [[ "$DRY_RUN" -eq 1 ]]; then
    printf '  [dry-run] download %s\n' "$url"
  else
    fetch "$url" "$file" || die "Download failed: $url"
    verify_checksum "$json" "$file"
  fi
  LOCAL_PKG="$file"
  ok "Downloaded ${url##*/}"
}

# Verifies against the release's SHA256SUMS.txt when the release has one.
verify_checksum() {
  local json="$1" file="$2" sums_url
  sums_url="$(printf '%s' "$json" | grep -o '"browser_download_url": *"[^"]*SHA256SUMS.txt"' | sed 's/.*"\(https[^"]*\)"$/\1/' | head -1 || true)"
  if [[ -z "$sums_url" ]] || ! command -v sha256sum >/dev/null 2>&1; then
    warn "No checksum list in this release — skipping the download check."
    return 0
  fi
  local sums expected actual
  sums="$(fetch "$sums_url" - 2>/dev/null)" || { warn "Could not download SHA256SUMS.txt — skipping the download check."; return 0; }
  expected="$(printf '%s\n' "$sums" | awk -v f="${file##*/}" '$2==f || $2=="*"f {print $1; exit}')"
  actual="$(sha256sum "$file" | awk '{print $1}')"
  if [[ -z "$expected" ]]; then
    warn "${file##*/} is not in SHA256SUMS.txt — skipping the download check."
  elif [[ "$expected" != "$actual" ]]; then
    die "The download is damaged (checksum mismatch). Run this setup again."
  else
    ok "Download checked (SHA-256)"
  fi
}

# ── Install ───────────────────────────────────────────────────────────────────
install_package() {
  step "Installing SDS Studio"
  local f="$LOCAL_PKG"
  [[ "$DRY_RUN" -eq 1 || -f "$f" ]] || die "Package file not found: $f"
  case "$f" in /*) ;; *) f="$PWD/$f" ;; esac
  case "$f" in
    *.deb)
      [[ "$PKG_KIND" == deb ]] || die "$f is a .deb package, but this system uses .rpm packages."
      export DEBIAN_FRONTEND=noninteractive
      run apt-get update -q || warn "apt-get update reported a problem; trying the install anyway."
      # apt (not dpkg -i) so the libraries SDS Studio needs are installed automatically.
      run apt-get install -y -q "$f" ;;
    *.rpm)
      [[ "$PKG_KIND" == rpm ]] || die "$f is an .rpm package, but this system uses .deb packages."
      if command -v dnf >/dev/null 2>&1; then run dnf install -y "$f"
      elif command -v zypper >/dev/null 2>&1; then run zypper --non-interactive install --allow-unsigned-rpm "$f"
      else run yum install -y "$f"; fi ;;
    *) die "'$f' is not a .deb or .rpm package file." ;;
  esac
  ok "SDS Studio installed in /opt/sdsstudio  (commands: sdsstudio, sds)"
}

add_user_to_dialout() {
  step "Allowing USB scanner access"
  local u="${SUDO_USER:-}"
  if [[ -z "$u" || "$u" == root ]]; then
    warn "Run from the root account, so no personal account was added to \"dialout\"."
    say  "  To use the scanner's USB cable from the desktop app, run (with your own user name):"
    say  "    sudo usermod -aG dialout your-user-name      for example: sudo usermod -aG dialout pi"
    return 0
  fi
  if id -nG "$u" 2>/dev/null | tr ' ' '\n' | grep -qx dialout; then
    ok "$u is already in the dialout group"
  else
    run usermod -aG dialout "$u"
    ok "Added $u to the dialout group — log out and back in (or restart) for this to take effect"
  fi
}

# ── Station server ────────────────────────────────────────────────────────────
json_escape() { local s="$1"; s="${s//\\/\\\\}"; s="${s//\"/\\\"}"; printf '%s' "$s"; }

random_token() {
  # 32 random bytes as URL-safe text (~43 characters).
  if command -v openssl >/dev/null 2>&1; then
    openssl rand -base64 32 | tr '+/' '-_' | tr -d '=\n'
  else
    head -c 32 /dev/urandom | base64 | tr '+/' '-_' | tr -d '=\n'
  fi
}

valid_ipv4() {
  local ip="$1" IFS=. ; local -a o
  [[ "$ip" =~ ^[0-9]{1,3}(\.[0-9]{1,3}){3}$ ]] || return 1
  read -r -a o <<< "$ip"
  for x in "${o[@]}"; do (( 10#$x <= 255 )) || return 1; done
}

this_ip() {
  local ip=""
  ip="$(ip -4 route get 1.1.1.1 2>/dev/null | awk '{for(i=1;i<=NF;i++) if($i=="src"){print $(i+1); exit}}' || true)"
  [[ -n "$ip" ]] || ip="$(hostname -I 2>/dev/null | awk '{print $1}' || true)"
  printf '%s' "$ip"
}

# USB vendor ID of the device behind a serial port (e.g. 1965 for Uniden), or empty.
usb_vendor_of() {
  local real name dir
  real="$(readlink -f "$1" 2>/dev/null)" || return 0
  name="${real##*/}"
  dir="$(readlink -f "/sys/class/tty/$name/device" 2>/dev/null)" || return 0
  while [[ -n "$dir" && "$dir" != / ]]; do
    if [[ -r "$dir/idVendor" ]]; then cat "$dir/idVendor"; return 0; fi
    dir="${dir%/*}"
  done
}

SCANNERS_JSON=()
add_scanners() {
  say ""
  say "  ${B}Scanners${N} — the server can run one or more SDS100/SDS200 scanners."
  say "  (USB: set the scanner's USB mode to \"Serial Port\" when it asks after plugging in.)"

  # 1. USB serial devices. /dev/serial/by-id names never change between restarts; prefer them.
  local -a devs=()
  local d
  if compgen -G "/dev/serial/by-id/*" >/dev/null; then
    for d in /dev/serial/by-id/*; do devs+=("$d"); done
  fi
  if [[ ${#devs[@]} -eq 0 ]] && compgen -G "/dev/ttyACM*" >/dev/null; then
    for d in /dev/ttyACM*; do devs+=("$d"); done
  fi

  local n=0
  if [[ ${#devs[@]} -eq 0 ]]; then
    warn "No USB scanner found right now. Plug it in (Serial Port mode) and run this setup again to add it,"
    say  "        or edit $CONFIG_FILE later."
  fi
  for d in "${devs[@]}"; do
    local label="${d##*/}" def_name="Scanner $((n + 1))"
    [[ "$label" == *SDS100* || "$label" == *sds100* ]] && def_name="SDS100"
    [[ "$label" == *SDS200* || "$label" == *sds200* ]] && def_name="SDS200"
    # Default to Yes for Uniden devices (USB vendor 1965); other serial devices (GPS receivers,
    # radios) default to No. If the vendor cannot be read, a ttyACM device defaults to Yes.
    local vendor def=N
    vendor="$(usb_vendor_of "$d")"
    if [[ "$vendor" == "$UNIDEN_USB_VENDOR" || "$label" == *[Uu]niden* || "$label" == *SDS* ]]; then def=Y
    elif [[ -z "$vendor" && "$(readlink -f "$d")" == /dev/ttyACM* ]]; then def=Y; fi
    if ask_yn "Use the USB scanner on $d ?" "$def"; then
      ask "  Name for this scanner" "$def_name"; local name="$ANSWER"
      SCANNERS_JSON+=("    { \"id\": \"usb$((n + 1))\", \"name\": \"$(json_escape "$name")\", \"serial\": \"$(json_escape "$d")\" }")
      n=$((n + 1))
    fi
  done

  # 2. SDS200 over the network.
  while true; do
    ask "Add an SDS200 by its network IP address? Type the address, e.g. 192.168.1.60 (Enter = no more)" ""
    local ip="$ANSWER"
    [[ -z "$ip" ]] && break
    if ! valid_ipv4 "$ip"; then
      say "  '$ip' is not an IP address. It should be four numbers with dots between them, like 192.168.1.60."
      # Menu wording is not verified on hardware (see CLAUDE.md "Unverified on hardware"), so no menu path is given.
      say "  To find it, look in the SDS200's network settings menu for its IP address"
      say "  (check your scanner's manual — the menu wording varies by firmware version)."
      continue
    fi
    ask "  Name for this scanner" "SDS200"; local name="$ANSWER"
    SCANNERS_JSON+=("    { \"id\": \"net$((n + 1))\", \"name\": \"$(json_escape "$name")\", \"udp\": \"$ip\", \"udpPort\": $SDS200_UDP_PORT }")
    n=$((n + 1))
  done
  if [[ "$n" -gt 0 ]]; then ok "$n scanner(s) added"; else warn "No scanners added yet."; fi
}

open_firewall() {
  local port="$1"
  if command -v ufw >/dev/null 2>&1 && ufw status 2>/dev/null | grep -q "Status: active"; then
    if ask_yn "The ufw firewall is on. Allow port $port so phones on your network can connect?" Y; then
      run ufw allow "$port/tcp" comment "SDS Studio station server"
    fi
  elif command -v firewall-cmd >/dev/null 2>&1 && firewall-cmd --state >/dev/null 2>&1; then
    if ask_yn "The firewall is on. Allow port $port so phones on your network can connect?" Y; then
      run firewall-cmd --permanent --add-port="$port/tcp"
      run firewall-cmd --reload
    fi
  fi
}

setup_server() {
  step "Station server (phone/tablet web remote)"
  if [[ "$DRY_RUN" -eq 0 && ! -x "$SERVER_BIN" ]]; then
    warn "This SDS Studio release does not include the station server yet — skipping this part."
    return 0
  fi

  # Default Yes on a Raspberry Pi or a computer without a desktop; No on a desktop PC.
  local def=N
  if is_raspberry_pi || ! systemctl get-default 2>/dev/null | grep -q graphical; then def=Y; fi
  say "  The station server lets a phone or tablet on your network see and control the scanner."
  if ! ask_yn "Set up the station server on this computer?" "$def"; then
    say "  Skipped. Run this setup again any time to add it."
    return 0
  fi

  if [[ -f "$CONFIG_FILE" ]] && ! config_has_scanner "$CONFIG_FILE"; then
    warn "$CONFIG_FILE has no scanners in it, so the station server cannot run with it. Let's set it up again."
  elif [[ -f "$CONFIG_FILE" ]]; then
    if ask_yn "Settings already exist in $CONFIG_FILE. Keep them (and the same access token)?" Y; then
      start_server "$(grep -o '"port": *[0-9]*' "$CONFIG_FILE" | head -1 | grep -o '[0-9]*$' || echo "$DEFAULT_PORT")" ""
      return 0
    fi
  fi

  local port
  while true; do
    ask "Web remote port" "$DEFAULT_PORT"; port="$ANSWER"
    if [[ "$port" =~ ^[0-9]+$ ]] && (( port >= 1024 && port <= 65535 )); then break; fi
    say "  Please enter a number from 1024 to 65535 (or press Enter for $DEFAULT_PORT)."
  done

  local token
  if ask_yn "Create a random access token (the password your phone uses)?" Y; then
    token="$(random_token)"
  else
    while true; do
      ask "Type the access token to use (at least 12 characters, no spaces)" ""
      token="$ANSWER"
      if [[ ${#token} -ge 12 && "$token" != *[[:space:]]* ]]; then break; fi
      say "  The token must be at least 12 characters with no spaces — the server never runs without one."
    done
  fi

  # The server refuses to start with no scanners, so never write or enable a config without one.
  while true; do
    SCANNERS_JSON=()
    add_scanners
    [[ ${#SCANNERS_JSON[@]} -gt 0 ]] && break
    warn "The station server needs at least one scanner. It will not be switched on without one."
    if [[ "$ASSUME_YES" -eq 0 && -n "$TTY" ]] \
       && ask_yn "Go back and add a scanner now? (plug in a USB scanner first, or have the SDS200's IP address ready)" Y; then
      continue
    fi
    # An older setup could have enabled the service with an empty scanner list; switch that off.
    if [[ -f "$CONFIG_FILE" ]] && ! config_has_scanner "$CONFIG_FILE" \
       && systemctl is-enabled --quiet "$SERVICE" 2>/dev/null; then
      run systemctl disable --now "$SERVICE"
      warn "Switched the station server off: its settings in $CONFIG_FILE list no scanners."
    fi
    say "  The station server was NOT set up."
    say "  When a scanner is ready (USB plugged in and set to \"Serial Port\", or an SDS200 on your"
    say "  network), run this setup again and answer Y to the station server question."
    return 0
  done

  local body="" i
  for i in "${!SCANNERS_JSON[@]}"; do
    body+="${SCANNERS_JSON[$i]}"
    [[ "$i" -lt $(( ${#SCANNERS_JSON[@]} - 1 )) ]] && body+=","
    body+=$'\n'
  done
  local json
  # Format = SdsStudio.Server's StationConfigFile (port, bind, token, activityDb, scanners[]).
  json="$(printf '{\n  "port": %s,\n  "bind": "0.0.0.0",\n  "token": "%s",\n  "activityDb": "/var/lib/sdsstudio/activity.db",\n  "scanners": [\n%s  ]\n}\n' \
          "$port" "$(json_escape "$token")" "$body")"

  if [[ "$DRY_RUN" -eq 1 ]]; then
    printf '  [dry-run] write %s (owner %s, mode 600):\n' "$CONFIG_FILE" "$SERVICE_USER"
    printf '%s\n' "$json" | sed 's/"token": "[^"]*"/"token": "(hidden)"/; s/^/      /'
  else
    install -d -m 750 "$CONFIG_DIR"
    local tmp; tmp="$(mktemp "$CONFIG_DIR/.server.json.XXXXXX")"
    chmod 600 "$tmp"
    printf '%s\n' "$json" > "$tmp"
    if getent passwd "$SERVICE_USER" >/dev/null; then
      chown "$SERVICE_USER:$SERVICE_USER" "$tmp"
      chown "root:$SERVICE_USER" "$CONFIG_DIR"
    fi
    mv -f "$tmp" "$CONFIG_FILE"
    ok "Settings saved to $CONFIG_FILE (only the server can read it)"
  fi

  open_firewall "$port"
  start_server "$port" "$token"
}

# True when a server.json lists at least one scanner (a USB "serial" or network "udp" entry).
config_has_scanner() {
  [[ -r "$1" ]] || return 0   # unreadable (a --dry-run without sudo): don't claim it is empty
  grep -Eq '"(serial|udp)"[[:space:]]*:' "$1" 2>/dev/null
}

start_server() {  # <port> <token or "" if unchanged>
  local port="$1" token="$2"
  run systemctl daemon-reload
  run systemctl enable "$SERVICE"
  run systemctl restart "$SERVICE"

  if [[ "$DRY_RUN" -eq 0 ]]; then
    # Poll (rather than one fixed wait) for the service to settle.
    local i active=0
    for i in $(seq 1 10); do
      if systemctl is-active --quiet "$SERVICE"; then active=1; break; fi
      sleep 1
    done
    if [[ "$active" -eq 1 ]]; then
      ok "Station server is running and will start automatically after every restart"
    else
      warn "The station server did not start. See why with:  sudo journalctl -u $SERVICE -n 50"
    fi
  fi

  local ip host
  ip="$(this_ip)"; host="$(hostname 2>/dev/null || echo raspberrypi)"
  say ""
  say "  ${B}On your phone or tablet (on the same Wi-Fi/network), open:${N}"
  if [[ -n "$ip" ]]; then say "      ${B}http://$ip:$port${N}"; fi
  say "      http://$host.local:$port   (also works on most phones)"
  if [[ -n "$token" ]]; then
    say ""
    say "  ${B}Access token:${N} $token"
    say "  Enter it when the page asks. Write it down — it is also stored in $CONFIG_FILE"
    say "  (see it again with:  sudo cat $CONFIG_FILE)."
  else
    say "  Your existing access token is unchanged (see it with:  sudo cat $CONFIG_FILE)."
  fi
  say ""
  say "  Keep the station server on your home network or VPN — do not forward this port on your router."
}

# ── Main ──────────────────────────────────────────────────────────────────────
main() {
  parse_args "$@"
  say "${B}SDS Studio setup${N} — Uniden SDS100 / SDS200 programming and control"
  [[ "$DRY_RUN" -eq 1 ]] && warn "Dry run: nothing will be changed."
  detect_tty
  check_root
  detect_platform

  WORK="$(mktemp -d)"
  trap 'rm -rf "$WORK"' EXIT

  if [[ -n "$LOCAL_PKG" ]]; then
    say "  Using the package file you gave: $LOCAL_PKG"
  else
    download_package
  fi
  install_package
  add_user_to_dialout
  setup_server

  step "All done"
  say "  Desktop app:  find \"SDS Studio\" in your applications menu, or type:  sdsstudio"
  say "  Command line: type  sds --help"
  say "  Installation Guide and help: https://github.com/$REPO"
}

main "$@"
