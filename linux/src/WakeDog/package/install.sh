#!/bin/sh
# Installs WakeDog for the current user, or removes it with --uninstall. It does not need root.
set -eu
from=$(cd "$(dirname "$0")" && pwd)
app="$HOME/.local/lib/wakedog"
command="$HOME/.local/bin/wakedog"
data="${XDG_DATA_HOME:-$HOME/.local/share}"
menu="$data/applications/wakedog.desktop"
icon="$data/icons/hicolor/256x256/apps/wakedog.png"
service="${XDG_CONFIG_HOME:-$HOME/.config}/systemd/user/wakedog.service"

case "${1:-}" in
  '') ;;
  --uninstall)
    if [ -f "$service" ]; then systemctl --user disable --now wakedog 2>/dev/null || true; fi
    rm -rf "$app"
    rm -f "$command" "$menu" "$icon" "$service"
    echo "Removed WakeDog. Your models and settings are still in $data/wakedog"
    exit ;;
  *) echo "Usage: $0 [--uninstall]" >&2; exit 2 ;;
esac

if [ "$from" = "$app" ]; then echo "WakeDog is already installed here" >&2; exit 1; fi
rm -rf "$app"
mkdir -p "$app" "$(dirname "$command")" "$(dirname "$menu")" "$(dirname "$icon")" "$(dirname "$service")"
cp -R "$from/." "$app"
ln -sf "$app/wakedog" "$command"
sed "s|^Exec=.*|Exec=\"$app/wakedog\"|" "$app/wakedog.desktop" > "$menu"
cp "$app/wakedog.png" "$icon"
cp "$app/wakedog.service" "$service"
echo "Installed WakeDog. Start it from the menu, or run $command"
