#!/usr/bin/env bash
set -euo pipefail
cd -- "$(dirname -- "$0")/.."
rid=${1:-linux-x64}
case "$rid" in
    win-x64|linux-x64) ;;
    *) echo "Выберите win-x64 или linux-x64." >&2; exit 2 ;;
esac

if ! command -v dotnet >/dev/null && [[ -x "$HOME/.dotnet/dotnet" ]]; then
    export PATH="$HOME/.dotnet:$PATH"
fi

out="$PWD/artifacts/ChatAtlas-$rid"
for app in Desktop Cli; do
    dotnet publish "src/ChatAtlas.$app" -c Release -r "$rid" --self-contained true \
        -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true \
        -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false \
        -o "$out"
done

if [[ "$rid" == win-x64 ]]; then
    test -f "$out/libvlc/win-x64/libvlc.dll"
    test -d "$out/libvlc/win-x64/plugins"
fi
cp docs/START.txt "$out/"
mkdir -p "$out/licenses"
cp docs/licenses/* "$out/licenses/"
cd "$out/.."
if [[ $rid == win-x64 ]]; then
    zip -qr -FS "ChatAtlas-$rid.zip" "ChatAtlas-$rid"
else
    tar -czf "ChatAtlas-$rid.tar.gz" "ChatAtlas-$rid"
fi
printf 'Приложения и архив собраны в %s\n' "$PWD"
