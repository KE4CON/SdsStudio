#!/usr/bin/env bash
# ============================================================
# SDS Studio — Linux .deb and .rpm packages
#
# No signing required for Linux distribution.
#
# Usage:
#   bash scripts/make-linux-packages.sh [linux-x64|linux-arm64] [version]
#
# Requirements:
#   .deb: dpkg-dev   (sudo apt install dpkg-dev)
#   .rpm: rpm-build  (sudo dnf install rpm-build)
#
# The installed package puts everything in /opt/sdsstudio and adds:
#   /usr/bin/sdsstudio            desktop app launcher (also a desktop-menu entry)
#   /usr/bin/sds                  command-line tool
#   /usr/bin/sdsstudio-server     headless station server (only if SdsStudio.Server exists)
#   /usr/lib/udev/rules.d/60-sdsstudio-uniden.rules   dialout access to the scanner's USB serial port
#   /usr/lib/systemd/system/sdsstudio-server.service  DISABLED until configured
#   /usr/share/doc/sdsstudio/server.example.json      example /etc/sdsstudio/server.json
# and creates the no-login system user "sdsstudio" (member of dialout) that runs the server.
# The one-command Pi/Linux setup (scripts/sdsstudio-setup.sh) installs this package, writes
# /etc/sdsstudio/server.json, and enables the service.
#
# Launchers go in /usr/bin (not /usr/local/bin as in IcomRigControl): Debian policy reserves
# /usr/local for the local administrator, never for packages.
# ============================================================
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
RID="${1:-linux-x64}"
VERSION="${2:-$(git -C "$REPO_ROOT" describe --tags --abbrev=0 2>/dev/null | sed 's/^v//' || true)}"
VERSION="${VERSION:-0.0.0}"
APP_EXE="SdsStudio"
CLI_EXE="sds"
SERVER_EXE="sdsstudio-server"
PKG="sdsstudio"
LINUX_DIR="$REPO_ROOT/build/linux"

if [[ "$RID" != "linux-x64" && "$RID" != "linux-arm64" ]]; then
  echo "Usage: $0 [linux-x64|linux-arm64] [version]" >&2; exit 2
fi

DEB_ARCH="$( [[ "$RID" == "linux-x64" ]] && echo "amd64" || echo "arm64" )"
RPM_ARCH="$( [[ "$RID" == "linux-x64" ]] && echo "x86_64" || echo "aarch64" )"
# Debian/RPM versions may not contain "-" in the upstream part: 1.0.0-beta.1 -> 1.0.0~beta.1
# ("~" sorts BEFORE the release, matching semver pre-release ordering).
PKG_VERSION="${VERSION//-/\~}"
PUBLISH_DIR="$REPO_ROOT/artifacts/publish/$RID"
INSTALLER_DIR="$REPO_ROOT/artifacts/installers"
mkdir -p "$INSTALLER_DIR"

# ── 1. Publish ────────────────────────────────────────────────────────────────
if [[ ! -f "$PUBLISH_DIR/$APP_EXE" || ! -f "$PUBLISH_DIR/$CLI_EXE" ]]; then
  bash "$SCRIPT_DIR/publish-all.sh" "$RID" "$VERSION"
fi

HAS_SERVER=0
if [[ -f "$PUBLISH_DIR/$SERVER_EXE" ]]; then
  HAS_SERVER=1
else
  echo "NOTE: $SERVER_EXE not in $PUBLISH_DIR — packaging without the station server and its service."
fi

DESCRIPTION_SHORT="Programming and control for Uniden SDS100 and SDS200 scanners"
read -r -d '' DESCRIPTION_LONG << 'DESC' || true
SDS Studio programs and controls the Uniden SDS100 and SDS200 scanners:
edit favorites lists on the microSD card (always backed up first), control
the scanner live over USB or (SDS200) the network, and log every hit.
Includes the "sds" command-line tool and, on Linux / Raspberry Pi, the
headless station server with a phone/tablet web remote.
Built with .NET 10 and Avalonia UI.
DESC

write_launchers() {  # <bin dir>
  local bin="$1"
  mkdir -p "$bin"
  printf '#!/bin/sh\nexec /opt/%s/%s "$@"\n' "$PKG" "$APP_EXE" > "$bin/sdsstudio"
  printf '#!/bin/sh\nexec /opt/%s/%s "$@"\n' "$PKG" "$CLI_EXE" > "$bin/sds"
  chmod 755 "$bin/sdsstudio" "$bin/sds"
  if [[ "$HAS_SERVER" -eq 1 ]]; then
    printf '#!/bin/sh\nexec /opt/%s/%s "$@"\n' "$PKG" "$SERVER_EXE" > "$bin/sdsstudio-server"
    chmod 755 "$bin/sdsstudio-server"
  fi
}

write_desktop_entry() {  # <file>
  # No Icon= line: the project has no artwork yet (the Avalonia placeholder is not ours to ship).
  cat > "$1" << DESKTOP
[Desktop Entry]
Name=SDS Studio
Comment=$DESCRIPTION_SHORT
Exec=/opt/$PKG/$APP_EXE
Terminal=false
Type=Application
Categories=HamRadio;Network;
Keywords=Uniden;SDS100;SDS200;scanner;favorites;
DESKTOP
}

# Shared by .deb postinst and .rpm %post. Idempotent. Single-quoted: expands at install time.
# shellcheck disable=SC2016
POSTINST_BODY='
chmod 755 /opt/sdsstudio/SdsStudio /opt/sdsstudio/sds 2>/dev/null || true
[ -f /opt/sdsstudio/sdsstudio-server ] && chmod 755 /opt/sdsstudio/sdsstudio-server
if ! getent passwd sdsstudio >/dev/null 2>&1; then
  NOLOGIN="$(command -v nologin 2>/dev/null || echo /usr/sbin/nologin)"
  useradd --system --user-group --home-dir /var/lib/sdsstudio --no-create-home \
    --shell "$NOLOGIN" --comment "SDS Studio station server" sdsstudio || true
fi
getent group dialout >/dev/null 2>&1 || groupadd --system dialout || true
usermod -a -G dialout sdsstudio 2>/dev/null || true
mkdir -p /etc/sdsstudio /var/lib/sdsstudio
chown sdsstudio:sdsstudio /var/lib/sdsstudio 2>/dev/null || true
chmod 750 /var/lib/sdsstudio
if command -v udevadm >/dev/null 2>&1; then
  udevadm control --reload-rules 2>/dev/null || true
  udevadm trigger --subsystem-match=tty 2>/dev/null || true
fi
if [ -d /run/systemd/system ]; then
  systemctl daemon-reload 2>/dev/null || true
  # On upgrade, restart the server only if the user had enabled it.
  if systemctl is-active --quiet sdsstudio-server 2>/dev/null; then
    systemctl try-restart sdsstudio-server 2>/dev/null || true
  fi
fi
'

PREREMOVE_BODY='
if [ -d /run/systemd/system ]; then
  systemctl stop sdsstudio-server 2>/dev/null || true
  systemctl disable sdsstudio-server 2>/dev/null || true
fi
'

# ── 2. .deb ───────────────────────────────────────────────────────────────────
build_deb() {
  # File name keeps the semver spelling (GitHub renames "~" in release asset names).
  local DEB_NAME="${PKG}_${VERSION}_${DEB_ARCH}.deb"
  local STAGING
  STAGING="$(mktemp -d)"
  # shellcheck disable=SC2064  # expand now: the local path must be captured at this point
  trap "rm -rf '$STAGING'" RETURN
  chmod 755 "$STAGING"   # mktemp makes it 0700; it becomes "/" in the package

  local APP_DIR="$STAGING/opt/$PKG"
  mkdir -p "$APP_DIR" \
    "$STAGING/usr/share/applications" \
    "$STAGING/usr/share/doc/$PKG" \
    "$STAGING/usr/lib/udev/rules.d" \
    "$STAGING/DEBIAN"

  cp -R "$PUBLISH_DIR"/. "$APP_DIR/"
  chmod 755 "$APP_DIR/$APP_EXE" "$APP_DIR/$CLI_EXE"

  write_launchers "$STAGING/usr/bin"
  write_desktop_entry "$STAGING/usr/share/applications/sdsstudio.desktop"
  install -m 644 "$LINUX_DIR/60-sdsstudio-uniden.rules" "$STAGING/usr/lib/udev/rules.d/"
  install -m 644 "$LINUX_DIR/server.example.json" "$STAGING/usr/share/doc/$PKG/"
  install -m 644 "$REPO_ROOT/LICENSE" "$STAGING/usr/share/doc/$PKG/copyright"
  if [[ "$HAS_SERVER" -eq 1 ]]; then
    mkdir -p "$STAGING/usr/lib/systemd/system"
    install -m 644 "$LINUX_DIR/sdsstudio-server.service" "$STAGING/usr/lib/systemd/system/"
  fi

  # Self-contained .NET still needs ICU, OpenSSL and CA certificates from the OS. The ICU
  # alternatives cover Debian 11–13, Ubuntu 20.04–25.x and Raspberry Pi OS. The desktop GUI's
  # X11/font libraries are only Recommended so a headless Pi (Lite) install stays small.
  cat > "$STAGING/DEBIAN/control" << CONTROL
Package: $PKG
Version: $PKG_VERSION
Architecture: $DEB_ARCH
Maintainer: KE4CON <ke4con@users.noreply.github.com>
Installed-Size: $(du -sk "$STAGING" | awk '{print $1}')
Depends: libc6, ca-certificates, libssl3 | libssl3t64 | libssl1.1, libicu78 | libicu77 | libicu76 | libicu75 | libicu74 | libicu73 | libicu72 | libicu71 | libicu70 | libicu69 | libicu68 | libicu67 | libicu66
Recommends: libx11-6, libice6, libsm6, libfontconfig1
Description: $DESCRIPTION_SHORT
$(printf '%s\n' "$DESCRIPTION_LONG" | sed 's/^/ /')
Homepage: https://github.com/KE4CON/SdsStudio
Section: hamradio
Priority: optional
CONTROL

  printf '#!/bin/sh\nset -e\n%s\nexit 0\n' "$POSTINST_BODY" > "$STAGING/DEBIAN/postinst"
  # shellcheck disable=SC2016  # $1 belongs to the maintainer script, not to this one
  printf '#!/bin/sh\nset -e\nif [ "$1" = "remove" ] || [ "$1" = "deconfigure" ]; then\n%s\nfi\nexit 0\n' \
    "$PREREMOVE_BODY" > "$STAGING/DEBIAN/prerm"
  cat > "$STAGING/DEBIAN/postrm" << 'POSTRM'
#!/bin/sh
set -e
if [ "$1" = "purge" ]; then
  rm -rf /etc/sdsstudio
fi
if [ -d /run/systemd/system ]; then systemctl daemon-reload 2>/dev/null || true; fi
if command -v udevadm >/dev/null 2>&1; then udevadm control --reload-rules 2>/dev/null || true; fi
exit 0
POSTRM
  chmod 755 "$STAGING/DEBIAN/postinst" "$STAGING/DEBIAN/prerm" "$STAGING/DEBIAN/postrm"

  dpkg-deb --build --root-owner-group "$STAGING" "$INSTALLER_DIR/$DEB_NAME"
  echo "  -> $INSTALLER_DIR/$DEB_NAME"
}

# ── 3. .rpm ───────────────────────────────────────────────────────────────────
build_rpm() {
  local BUILD
  BUILD="$(mktemp -d)"
  # shellcheck disable=SC2064  # expand now: the local path must be captured at this point
  trap "rm -rf '$BUILD'" RETURN
  mkdir -p "$BUILD"/{BUILD,RPMS,SOURCES,SPECS,SRPMS}

  # Stage the complete file tree, then tar it as the source.
  local SRC="$PKG-$PKG_VERSION"
  local ROOT="$BUILD/BUILD/$SRC"
  mkdir -p "$ROOT/opt/$PKG" "$ROOT/usr/share/applications" "$ROOT/usr/share/doc/$PKG" \
           "$ROOT/usr/lib/udev/rules.d"
  cp -R "$PUBLISH_DIR"/. "$ROOT/opt/$PKG/"
  chmod 755 "$ROOT/opt/$PKG/$APP_EXE" "$ROOT/opt/$PKG/$CLI_EXE"
  write_launchers "$ROOT/usr/bin"
  write_desktop_entry "$ROOT/usr/share/applications/sdsstudio.desktop"
  install -m 644 "$LINUX_DIR/60-sdsstudio-uniden.rules" "$ROOT/usr/lib/udev/rules.d/"
  install -m 644 "$LINUX_DIR/server.example.json" "$ROOT/usr/share/doc/$PKG/"
  local SERVER_FILES=""
  if [[ "$HAS_SERVER" -eq 1 ]]; then
    mkdir -p "$ROOT/usr/lib/systemd/system"
    install -m 644 "$LINUX_DIR/sdsstudio-server.service" "$ROOT/usr/lib/systemd/system/"
    SERVER_FILES=$'/usr/bin/sdsstudio-server\n/usr/lib/systemd/system/sdsstudio-server.service'
  fi
  (cd "$BUILD/BUILD" && tar -czf "$BUILD/SOURCES/${SRC}.tar.gz" "$SRC")
  rm -rf "$ROOT"

  cat > "$BUILD/SPECS/$PKG.spec" << SPEC
Name:      $PKG
Version:   $PKG_VERSION
Release:   1%{?dist}
Summary:   $DESCRIPTION_SHORT
License:   GPLv3
URL:       https://github.com/KE4CON/SdsStudio
Source0:   %{name}-%{version}.tar.gz
AutoReqProv: no
Requires:  libicu, openssl-libs, ca-certificates
Requires(post): shadow-utils

%global debug_package %{nil}
%global __strip /bin/true
%global _build_id_links none

%description
$DESCRIPTION_LONG

%prep
%setup -q

%install
mkdir -p %{buildroot}
cp -a . %{buildroot}/

%post
$POSTINST_BODY

%preun
if [ "\$1" = "0" ]; then
$PREREMOVE_BODY
fi

%postun
# Never delete /etc/sdsstudio here: it holds the user's server.json (scanners + access token), and
# RPM has no "purge" step to tell a reinstall-later removal from a wipe. server.json is written by
# scripts/sdsstudio-setup.sh, not shipped in the package, so RPM itself never touches it (a packaged
# file would be marked config(noreplace) in files). Removing it is the user's choice: sudo rm -r /etc/sdsstudio
if [ -d /run/systemd/system ]; then systemctl daemon-reload 2>/dev/null || true; fi

%files
/opt/$PKG/
/usr/bin/sdsstudio
/usr/bin/sds
/usr/share/applications/sdsstudio.desktop
/usr/lib/udev/rules.d/60-sdsstudio-uniden.rules
%doc /usr/share/doc/$PKG/server.example.json
$SERVER_FILES

%changelog
* $(LC_ALL=C date '+%a %b %d %Y') KE4CON <ke4con@users.noreply.github.com> - $PKG_VERSION-1
- Release $VERSION
SPEC

  # No BuildArch in the spec: "--target" sets the architecture, which also lets the x64 runner
  # build the aarch64 package (BuildArch: aarch64 fails there with "No compatible architectures").
  rpmbuild --define "_topdir $BUILD" --target "$RPM_ARCH" -bb "$BUILD/SPECS/$PKG.spec" 2>&1
  local RPM
  RPM="$(find "$BUILD/RPMS" -name "*.rpm" | head -1)"
  if [[ -n "$RPM" ]]; then
    cp "$RPM" "$INSTALLER_DIR/${PKG}-${VERSION}-1.${RPM_ARCH}.rpm"
    echo "  -> $INSTALLER_DIR/${PKG}-${VERSION}-1.${RPM_ARCH}.rpm"
  fi
}

# ── Run ───────────────────────────────────────────────────────────────────────
echo "Building Linux packages for $RID (version $VERSION, package version $PKG_VERSION)..."

if command -v dpkg-deb >/dev/null 2>&1; then
  echo "Building .deb..."
  build_deb
else
  echo "dpkg-deb not found — skipping .deb (sudo apt install dpkg-dev)"
fi

if command -v rpmbuild >/dev/null 2>&1; then
  echo "Building .rpm..."
  build_rpm
else
  echo "rpmbuild not found — skipping .rpm (sudo dnf install rpm-build)"
fi

echo ""
echo "Packages written to: $INSTALLER_DIR"
echo "  Install .deb:  sudo apt install ./${PKG}_${VERSION}_${DEB_ARCH}.deb"
echo "  Install .rpm:  sudo dnf install ./${PKG}-${VERSION}-1.${RPM_ARCH}.rpm"
echo "  Or the one-command setup with this package:"
echo "    sudo bash scripts/sdsstudio-setup.sh artifacts/installers/${PKG}_${VERSION}_${DEB_ARCH}.deb"
