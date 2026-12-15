#!/bin/bash
# Linux installer for the UPS monitor
# Run as root: sudo ./install.sh
#
# Installs the monitor to /opt/$SERVICE and sets up a systemd service.
# If the configuration file already exists at the destination, it will NOT be overwritten.
#
# TESTED ON: Debian 12, Raspberry Pi OS (Debian-based)
#
# SHOULD WORK ON any systemd-based Linux distro:
#   Debian, Ubuntu, Raspberry Pi OS, RHEL, CentOS, Fedora, Rocky, Alma,
#   openSUSE, Arch — the script only uses systemctl and standard FHS paths.
#
# NOTES FOR NON-DEBIAN DISTROS:
#
#   RHEL / CentOS / Fedora / Rocky / Alma:
#     - SELinux may block the shutdown script execution. If the service fails
#       to start or run the shutdown command, check with: sudo ausearch -m avc
#       To temporarily allow: sudo setenforce 0 (test only, not for production).
#       For a permanent fix, create an SELinux policy module.
#     - If the log directory /var/log is locked down, set LogFile in
#       the configuration file to a writable path.
#
#   Synology DSM:
#     - Synology has its own init system and pre-installed NUT. This script
#       won't work as-is. Manual install: copy the monitor to /usr/local/bin,
#       create an upstart/systemd unit, or use Task Scheduler to start it.
#
#   Alpine / OpenRC-based distros:
#     - This script requires systemd. Alpine and other OpenRC distros need
#       a manual install: copy binary + config, create an OpenRC init script.
#
#   Void / runit:
#     - Similar to Alpine — needs a manual runit service directory setup.

set -e

SOURCE_DIR="$(cd "$(dirname "$0")" && pwd)"
shopt -s nullglob
units=("$SOURCE_DIR"/*.service)
templates=("$SOURCE_DIR"/*.json.linux-example)
if (( ${#units[@]} != 1 || ${#templates[@]} != 1 )); then
    echo "Expected one service unit and one Linux configuration template." >&2
    exit 1
fi
SERVICE=$(basename "${units[0]}" .service)
SERVICE_FILE="/etc/systemd/system/$SERVICE.service"
INSTALL_DIR="/opt/$SERVICE"
BINARY=$(sed -n 's/^ExecStart=//p' "${units[0]}")
if ! grep -Fxq "WorkingDirectory=$INSTALL_DIR" "${units[0]}" ||
   [[ "$BINARY" != "$INSTALL_DIR/${BINARY##*/}" || ! -f "$SOURCE_DIR/${BINARY##*/}" ]]; then
    echo "The service unit must point to the packaged binary in its working directory." >&2
    exit 1
fi
SCRIPT_DIR="$INSTALL_DIR/scripts"
CONFIG="$INSTALL_DIR/$(basename "${templates[0]}" .linux-example)"
NEEDS_CONFIG=false

if [ "$EUID" -ne 0 ]; then
    echo "Please run as root: sudo ./install.sh"
    exit 1
fi

if ! command -v systemctl >/dev/null 2>&1; then
    echo "ERROR: systemctl not found — this script requires systemd."
    echo ""
    echo "For non-systemd distros (Alpine, Void, Synology, old Gentoo, etc.)"
    echo "you'll need to install manually. See the header of this script for notes."
    exit 1
fi

echo "Installing $SERVICE to $INSTALL_DIR..."

# Stop existing service if running
if systemctl is-active --quiet "$SERVICE" 2>/dev/null; then
    echo "Stopping existing $SERVICE service..."
    systemctl stop "$SERVICE"
fi

# Create directories
mkdir -p "$INSTALL_DIR"
mkdir -p "$SCRIPT_DIR"

# Copy binary
cp "$SOURCE_DIR/${BINARY##*/}" "$BINARY"
chmod +x "$BINARY"

# Copy config — don't overwrite existing
if [ ! -f "$CONFIG" ]; then
    cp "${templates[0]}" "$CONFIG"
    echo "Created $CONFIG from template."
    echo ""
    echo "*** IMPORTANT: Edit $CONFIG before starting the service ***"
    echo "    Set your NUT server host, UPS name, and credentials."
    echo ""
    NEEDS_CONFIG=true
else
    echo "Keeping existing $CONFIG"
fi

# SECURITY: lock down config file permissions — it contains the NUT password
# in plaintext. Only root should be able to read it.
# Applied unconditionally so upgrading from an older install also fixes perms.
chown root:root "$CONFIG"
chmod 600 "$CONFIG"

# Copy shutdown script — don't overwrite existing
if [ ! -f "$SCRIPT_DIR/graceful-shutdown.sh" ]; then
    cp "$SOURCE_DIR/scripts/graceful-shutdown.sh" "$SCRIPT_DIR/graceful-shutdown.sh"
    chmod +x "$SCRIPT_DIR/graceful-shutdown.sh"
    echo "Installed example shutdown script to $SCRIPT_DIR/graceful-shutdown.sh"
else
    echo "Keeping existing $SCRIPT_DIR/graceful-shutdown.sh"
fi

# Install systemd service
cp "${units[0]}" "$SERVICE_FILE"
systemctl daemon-reload
systemctl enable "$SERVICE"

echo ""
echo "Installation complete."
echo ""
echo "  Binary:  $BINARY"
echo "  Config:  $CONFIG"
echo "  Script:  $SCRIPT_DIR/graceful-shutdown.sh"
echo "  Service: $SERVICE.service"
echo ""

if [ "$NEEDS_CONFIG" = true ]; then
    echo "Edit the config first, then start the service:"
    echo "  sudo nano $CONFIG"
    echo "  sudo systemctl start $SERVICE"
else
    echo "Starting service..."
    systemctl start "$SERVICE"
    systemctl status "$SERVICE" --no-pager
fi

echo ""
echo "Commands:"
echo "  sudo systemctl status $SERVICE    # check status"
echo "  sudo systemctl restart $SERVICE   # restart"
echo "  journalctl -u $SERVICE -f         # view logs"
echo "  cat /var/log/${SERVICE}-status.json # quick status"
