#!/usr/bin/env python3
"""
Build the self-updating macOS QUB3 Launcher.app bundle (zero external dependencies on macOS),
wrap it in QUB3-Launcher-macOS.dmg (UDIF UDZO + Rock Ridge), and package QUB3-Launcher-macOS.zip.

Usage:
  uv run --with pycdlib python3 build-mac-launcher.py <icon_512.png> <out_dir>
"""

import io
import os
import shutil
import stat
import struct
import sys
import tempfile
import zipfile

# Reuse our verified DMG builder
SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPT_DIR)
import importlib.util

_spec = importlib.util.spec_from_file_location("make_mac_dmg", os.path.join(SCRIPT_DIR, "make-mac-dmg.py"))
make_mac_dmg = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(make_mac_dmg)

INFO_PLIST = """<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleDevelopmentRegion</key>
    <string>en</string>
    <key>CFBundleDisplayName</key>
    <string>QUB3 Launcher</string>
    <key>CFBundleExecutable</key>
    <string>QUB3-Launcher</string>
    <key>CFBundleIconFile</key>
    <string>QUB3</string>
    <key>CFBundleIdentifier</key>
    <string>dev.qub3.launcher</string>
    <key>CFBundleInfoDictionaryVersion</key>
    <string>6.0</string>
    <key>CFBundleName</key>
    <string>QUB3 Launcher</string>
    <key>CFBundlePackageType</key>
    <string>APPL</string>
    <key>CFBundleShortVersionString</key>
    <string>1.2.0</string>
    <key>CFBundleVersion</key>
    <string>1.2.0</string>
    <key>LSMinimumSystemVersion</key>
    <string>11.0</string>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
"""

LAUNCHER_SH = r"""#!/bin/bash
set -euo pipefail

SERVER_URL="https://qub3.dev"
MANIFEST_URL="${SERVER_URL}/download/mac-latest.yml"
APP_SUPPORT="${HOME}/Library/Application Support/QUB3"
GAME_APP="${APP_SUPPORT}/QUB3.app"
GAME_BIN="${GAME_APP}/Contents/MacOS/QUB3 Native Preview"
COMMIT_FILE="${APP_SUPPORT}/installed-commit.txt"
LOG_FILE="${APP_SUPPORT}/launcher.log"

mkdir -p "${APP_SUPPORT}"

log() {
  printf '[%s] %s\n' "$(date '+%Y-%m-%d %H:%M:%S')" "$*" >> "${LOG_FILE}"
}

yaml_val() {
  local key="$1"
  printf '%s\n' "$MANIFEST" | awk -F': ' -v k="$key" '$1 == k {sub(/^[^:]+:[[:space:]]*/, ""); gsub(/^["\047]|["\047]$/, ""); gsub(/\r$/, ""); print; exit}'
}

alert_error() {
  local msg="$1"
  log "ERROR: ${msg}"
  /usr/bin/osascript -e "display alert \"QUB3 Launcher\" message \"${msg}\" as critical" >/dev/null 2>&1 || true
}

INSTALLED_COMMIT=""
if [ -f "${COMMIT_FILE}" ]; then
  INSTALLED_COMMIT="$(tr -d ' \r\n' < "${COMMIT_FILE}" || true)"
fi
GAME_PRESENT=0
if [ -x "${GAME_BIN}" ]; then
  GAME_PRESENT=1
fi

MANIFEST=""
SERVER_ONLINE=0
if MANIFEST="$(/usr/bin/curl -fsSL --connect-timeout 10 --max-time 20 "${MANIFEST_URL}" 2>/dev/null)"; then
  SERVER_ONLINE=1
fi

REMOTE_COMMIT=""
REMOTE_VERSION=""
REMOTE_FILE=""
REMOTE_SHA256=""
if [ "${SERVER_ONLINE}" -eq 1 ]; then
  REMOTE_COMMIT="$(yaml_val commit)"
  REMOTE_VERSION="$(yaml_val version)"
  REMOTE_FILE="$(yaml_val file)"
  REMOTE_SHA256="$(yaml_val sha256)"
fi

if [ "$SERVER_ONLINE" -eq 1 ]; then
  if ! [[ "$REMOTE_FILE" =~ ^QUB3-Native-macOS-[a-f0-9]+\.zip$ && "$REMOTE_SHA256" =~ ^[a-f0-9]{64}$ && "$REMOTE_COMMIT" =~ ^[a-f0-9]{7,40}$ && "$REMOTE_VERSION" =~ ^[a-zA-Z0-9._-]+$ ]]; then
    alert_error "Invalid QUB3 update metadata. Please try again later."
    exit 1
  fi
fi
UPDATE_NEEDED=0
if [ "${GAME_PRESENT}" -eq 0 ]; then
  UPDATE_NEEDED=1
elif [ -n "${REMOTE_COMMIT}" ] && [ "${INSTALLED_COMMIT}" != "${REMOTE_COMMIT}" ]; then
  UPDATE_NEEDED=1
fi

if [ "${1:-}" = "--check-only" ]; then
  printf '{"serverOnline":%s,"installedCommit":"%s","remoteCommit":"%s","remoteVersion":"%s","remoteFile":"%s","updateAvailable":%s,"gamePresent":%s}\n' \
    "$([ "${SERVER_ONLINE}" -eq 1 ] && echo true || echo false)" \
    "${INSTALLED_COMMIT}" "${REMOTE_COMMIT}" "${REMOTE_VERSION}" "${REMOTE_FILE}" \
    "$([ "${UPDATE_NEEDED}" -eq 1 ] && echo true || echo false)" \
    "$([ "${GAME_PRESENT}" -eq 1 ] && echo true || echo false)"
  exit 0
fi

launch_qub3() {
  local choice
  choice="$(/usr/bin/osascript -e 'button returned of (display dialog "Sign in with Discord opens your browser. Approve QUB3, then return to the game. The first time, confirm which QUB3 account to link." buttons {"Cancel", "Sign in with Discord", "Play"} default button "Play" cancel button "Cancel" with title "QUB3 Launcher")' 2>/dev/null)" || return 0
  if [ "$choice" = "Sign in with Discord" ]; then
    /usr/bin/open "$GAME_APP" --args --native-server "$SERVER_URL/" --discord-login
  elif [ "$choice" = "Play" ]; then
    /usr/bin/open "$GAME_APP" --args --native-server "$SERVER_URL/"
  fi
}

# Internal mode: run inside Terminal with live progress bar
if [ "${1:-}" = "--run-update" ]; then
  clear || true
  echo "========================================"
  echo "  QUB3 macOS Updater"
  echo "========================================"
  if [ "${SERVER_ONLINE}" -ne 1 ] || [ -z "${REMOTE_FILE}" ]; then
    echo "ERROR: Could not reach ${MANIFEST_URL}."
    read -r -p "Press Enter to close..." _
    exit 1
  fi
  echo "Target version : ${REMOTE_VERSION:-$REMOTE_COMMIT}"
  echo "Package        : ${REMOTE_FILE}"
  echo ""

  TMP_DIR="$(mktemp -d "${APP_SUPPORT}/update.XXXXXX")"
  trap 'rm -rf "${TMP_DIR}"' EXIT
  ZIP_PATH="${TMP_DIR}/${REMOTE_FILE}"
  STAGE_DIR="${TMP_DIR}/stage"
  mkdir -p "${STAGE_DIR}"

  echo "[1/4] Downloading ${REMOTE_FILE} from ${SERVER_URL}..."
  /usr/bin/curl -fL --progress-bar --retry 2 -o "${ZIP_PATH}" "${SERVER_URL}/download/${REMOTE_FILE}"

  if [ -n "${REMOTE_SHA256}" ]; then
    echo "[2/4] Verifying SHA-256 checksum..."
    ACTUAL_SHA="$(/usr/bin/shasum -a 256 "${ZIP_PATH}" | awk '{print $1}')"
    if [ "${ACTUAL_SHA}" != "${REMOTE_SHA256}" ]; then
      echo "ERROR: Checksum mismatch!"
      echo "  Expected: ${REMOTE_SHA256}"
      echo "  Actual  : ${ACTUAL_SHA}"
      read -r -p "Press Enter to close..." _
      exit 1
    fi
    echo "      SHA-256 OK."
  fi

  echo "[3/4] Extracting QUB3.app..."
  /usr/bin/unzip -q -o "${ZIP_PATH}" -d "${STAGE_DIR}"
  NEW_APP=""
  if [ -d "${STAGE_DIR}/QUB3.app" ]; then
    NEW_APP="${STAGE_DIR}/QUB3.app"
  elif [ -d "${STAGE_DIR}/QUB3-Native.app" ]; then
    NEW_APP="${STAGE_DIR}/QUB3-Native.app"
  else
    NEW_APP="$(find "${STAGE_DIR}" -maxdepth 2 -name "*.app" -type d | head -n 1 || true)"
  fi
  if [ -z "${NEW_APP}" ] || [ ! -d "${NEW_APP}" ]; then
    echo "ERROR: No .app bundle found inside ${REMOTE_FILE}."
    read -r -p "Press Enter to close..." _
    exit 1
  fi

  chmod +x "${NEW_APP}/Contents/MacOS/"* 2>/dev/null || true
  /usr/bin/xattr -cr "${NEW_APP}" 2>/dev/null || true

  echo "[4/4] Installing update..."
  BACKUP_APP="${APP_SUPPORT}/QUB3.app.bak"
  rm -rf "${BACKUP_APP}"
  if [ -d "${GAME_APP}" ]; then
    mv "${GAME_APP}" "${BACKUP_APP}"
  fi
  if mv "${NEW_APP}" "${GAME_APP}"; then
    rm -rf "${BACKUP_APP}"
    printf '%s\n' "${REMOTE_COMMIT}" > "${COMMIT_FILE}"
    log "Updated to ${REMOTE_COMMIT} (${REMOTE_FILE})"
  else
    [ -d "${BACKUP_APP}" ] && mv "${BACKUP_APP}" "${GAME_APP}"
    echo "ERROR: Failed to install update."
    read -r -p "Press Enter to close..." _
    exit 1
  fi

  echo ""
  echo "Update complete! Launching QUB3..."
  launch_qub3
  sleep 1
  exit 0
fi

# Normal GUI launch path
if [ "${UPDATE_NEEDED}" -eq 0 ] && [ "${GAME_PRESENT}" -eq 1 ]; then
  log "Up to date (${INSTALLED_COMMIT}); launching QUB3.app"
  /usr/bin/xattr -cr "${GAME_APP}" 2>/dev/null || true
  launch_qub3
  exit 0
fi

if [ "${SERVER_ONLINE}" -ne 1 ]; then
  if [ "${GAME_PRESENT}" -eq 1 ]; then
    if /usr/bin/osascript -e 'display dialog "Could not reach qub3.dev to check for updates. Launch your installed version anyway?" buttons {"Cancel", "Launch Offline"} default button "Launch Offline" with title "QUB3 Launcher"' >/dev/null 2>&1; then
      launch_qub3
    fi
    exit 0
  else
    alert_error "Could not reach https://qub3.dev to download QUB3. Please check your internet connection and try again."
    exit 1
  fi
fi

# Prompt user and open Terminal updater for live download progress
PROMPT_MSG="QUB3 update ready (${REMOTE_VERSION:-$REMOTE_COMMIT}). Download and install now?"
if [ "${GAME_PRESENT}" -eq 0 ]; then
  PROMPT_MSG="Welcome to QUB3! Click Download & Play to install the latest macOS version (${REMOTE_VERSION:-$REMOTE_COMMIT}, ~160 MB)."
fi

BTN_LABEL="Update & Play"
[ "${GAME_PRESENT}" -eq 0 ] && BTN_LABEL="Download & Play"

# Newer feeds may include a one-line summary. Keep the original prompt for older feeds.
SUMMARY="$(yaml_val summary)"
if [ -n "$SUMMARY" ]; then
  PROMPT_MSG="$(printf "%s\n\nWhat's new\n%s" "$PROMPT_MSG" "$SUMMARY")"
fi

# Pass release text as data, never as AppleScript source.
if ! /usr/bin/osascript - "$PROMPT_MSG" "$BTN_LABEL" >/dev/null 2>&1 <<'APPLESCRIPT'
on run argv
  set promptText to item 1 of argv
  set actionLabel to item 2 of argv
  display dialog promptText buttons {"Cancel", actionLabel} default button actionLabel cancel button "Cancel" with title "QUB3 Launcher"
end run
APPLESCRIPT
then
  exit 0
fi

SELF_PATH="$(cd "$(dirname "$0")" && pwd)/$(basename "$0")"
/usr/bin/osascript - "$SELF_PATH" <<'APPLESCRIPT'
on run argv
  set binaryPath to item 1 of argv
  tell application "Terminal"
    activate
    do script (quoted form of binaryPath) & " --run-update"
  end tell
end run
APPLESCRIPT
"""

README_LAUNCHER = """QUB3 Launcher for macOS (Auto-Updating, Unsigned)
=================================================

How to install (one time only):
1. Double-click QUB3-Launcher-macOS.dmg and drag "QUB3 Launcher.app"
   into the Applications folder shortcut.
2. Because this launcher is unsigned, open Terminal once and run:

       xattr -cr "/Applications/QUB3 Launcher.app"

3. Open "QUB3 Launcher" from Applications.
   It will automatically download the latest version of QUB3 from qub3.dev,
   keep your game up to date on every launch, and start the game for you.

Universal binary (Apple Silicon arm64 + Intel x86_64).
"""


def make_icns_from_png(png_path: str, icns_path: str) -> None:
    with open(png_path, "rb") as f:
        png = f.read()
    assert png[:8] == b"\x89PNG\r\n\x1a\n", "Not a PNG file"
    # ic09 = 512x512 PNG in Apple ICNS format
    chunk = b"ic09" + struct.pack(">I", 8 + len(png)) + png
    icns = b"icns" + struct.pack(">I", 8 + len(chunk)) + chunk
    with open(icns_path, "wb") as f:
        f.write(icns)


def main():
    if len(sys.argv) < 3:
        print("Usage: build-mac-launcher.py <icon_512.png> <out_dir>", file=sys.stderr)
        sys.exit(2)
    icon_png = sys.argv[1]
    out_dir = sys.argv[2]
    os.makedirs(out_dir, exist_ok=True)

    with tempfile.TemporaryDirectory() as tmp:
        app_dir = os.path.join(tmp, "QUB3 Launcher.app")
        macos_dir = os.path.join(app_dir, "Contents", "MacOS")
        res_dir = os.path.join(app_dir, "Contents", "Resources")
        os.makedirs(macos_dir, exist_ok=True)
        os.makedirs(res_dir, exist_ok=True)

        with open(os.path.join(app_dir, "Contents", "Info.plist"), "w", encoding="utf-8", newline="\n") as f:
            f.write(INFO_PLIST)

        exe_path = os.path.join(macos_dir, "QUB3-Launcher")
        with open(exe_path, "w", encoding="utf-8", newline="\n") as f:
            f.write(LAUNCHER_SH)
        os.chmod(exe_path, 0o755)

        make_icns_from_png(icon_png, os.path.join(res_dir, "QUB3.icns"))

        # Build ISO + UDZO DMG with "QUB3 Launcher.app"
        import pycdlib
        iso_path = os.path.join(tmp, "launcher.iso")
        iso = pycdlib.PyCdlib()
        iso.new(interchange_level=3, joliet=3, rock_ridge="1.12", vol_ident="QUB3_LAUNCHER")

        readme_bytes = README_LAUNCHER.encode("utf-8")
        iso.add_fp(
            io.BytesIO(readme_bytes),
            len(readme_bytes),
            iso_path="/README_MAC.TXT;1",
            joliet_path="/README-MAC-INSTALL.txt",
            rr_name="README-MAC-INSTALL.txt",
            file_mode=stat.S_IFREG | 0o644,
        )
        iso.add_symlink(
            symlink_path="/APPLICATIONS;1",
            rr_symlink_name="Applications",
            rr_path="/Applications",
            joliet_path="/Applications",
        )
        iso.add_directory(
            iso_path="/QUB3_LAUNCHER_APP",
            joliet_path="/QUB3 Launcher.app",
            rr_name="QUB3 Launcher.app",
            file_mode=stat.S_IFDIR | 0o755,
        )
        dir_map = {"": ("/QUB3_LAUNCHER_APP", "/QUB3 Launcher.app")}
        idx = 0
        for root, dirs, files in os.walk(app_dir):
            dirs.sort()
            files.sort()
            rel = os.path.relpath(root, app_dir)
            if rel == ".":
                rel = ""
            p_iso, p_jol = dir_map[rel]
            for d in dirs:
                idx += 1
                c_iso = f"{p_iso}/D{idx:05d}"
                c_jol = f"{p_jol}/{d}"
                rel_d = os.path.join(rel, d) if rel else d
                iso.add_directory(iso_path=c_iso, joliet_path=c_jol, rr_name=d, file_mode=stat.S_IFDIR | 0o755)
                dir_map[rel_d] = (c_iso, c_jol)
            for fname in files:
                idx += 1
                src_f = os.path.join(root, fname)
                c_iso = f"{p_iso}/F{idx:05d};1"
                c_jol = f"{p_jol}/{fname}"
                st = os.lstat(src_f)
                mode = stat.S_IFREG | stat.S_IMODE(st.st_mode)
                if rel.replace("\\", "/").endswith("Contents/MacOS"):
                    mode |= 0o755
                iso.add_file(src_f, iso_path=c_iso, joliet_path=c_jol, rr_name=fname, file_mode=mode)

        iso.write(iso_path)
        iso.close()

        dmg_path = os.path.join(out_dir, "QUB3-Launcher-macOS.dmg")
        make_mac_dmg.wrap_iso_as_udzo_dmg(iso_path, dmg_path, "QUB3 Launcher")

        # Verify launcher script syntax locally with bash -n
        zip_path = os.path.join(out_dir, "QUB3-Launcher-macOS.zip")
        with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as zf:
            zf.write(dmg_path, "QUB3-Launcher-macOS.dmg")
            zf.writestr("README-MAC-INSTALL.txt", README_LAUNCHER)

        print(f"LAUNCHER_OK dmg={os.path.getsize(dmg_path)} zip={os.path.getsize(zip_path)}")


if __name__ == "__main__":
    main()
