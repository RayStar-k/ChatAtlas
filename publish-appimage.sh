#!/usr/bin/env bash
# Package the self-contained Linux build, including the CLI and licenses.
set -euo pipefail
cd -- "$(dirname -- "$0")"
app=ChatAtlas
tool="${APPIMAGETOOL:-appimagetool}"
if ! command -v "$tool" >/dev/null; then
    echo "Установите appimagetool или задайте путь к нему в APPIMAGETOOL." >&2
    exit 1
fi

./scripts/publish.sh linux-x64
out="$PWD/artifacts"
tmp=$(mktemp -d "$out/.appimage.XXXXXX")
trap 'rm -rf -- "$tmp"' EXIT
dir="$tmp/$app.AppDir"
icons="usr/share/icons/hicolor/128x128/apps"
mkdir -p "$dir/usr/bin" "$dir/usr/share/applications" "$dir/$icons"
cp -R "$out/$app-linux-x64/." "$dir/usr/bin/"
install -m 644 "src/$app.Desktop/Assets/$app.png" "$dir/$icons/$app.png"
ln -s "$icons/$app.png" "$dir/$app.png"
ln -s "$app.png" "$dir/.DirIcon"

cat > "$dir/$app.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=$app
Name[ru]=ChatAtlas
Comment=Browse and search local WhatsApp exports
Exec=$app.Desktop %f
Icon=$app
Terminal=false
Categories=Utility;Viewer;
EOF
cp "$dir/$app.desktop" "$dir/usr/share/applications/"
cat > "$dir/AppRun" <<'EOF'
#!/bin/sh
set -eu
bin="$(dirname "$0")/usr/bin"
if [ "${1:-}" = --cli ]; then
    shift
    exec "$bin/ChatAtlas.Cli" "$@"
fi
exec "$bin/ChatAtlas.Desktop" "$@"
EOF
chmod +x "$dir/AppRun"

args=()
if [[ -n "${APPIMAGE_RUNTIME:-}" ]]; then
    args+=(--runtime-file "$APPIMAGE_RUNTIME")
fi
image="$app-x86_64.AppImage"
ARCH=x86_64 "$tool" "${args[@]}" "$dir" "$tmp/$image"
chmod +x "$tmp/$image"
mv -f "$tmp/$image" "$out/$image"
echo "$out/$image"
