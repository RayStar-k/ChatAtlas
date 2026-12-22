#!/usr/bin/env bash
# Build the standalone APK and keep signing credentials outside the checkout.
set -euo pipefail
cd "$(dirname "$0")"

export ANDROID_HOME="${ANDROID_HOME:-${ANDROID_SDK_ROOT:-$HOME/Android/Sdk}}"
if [[ -z "${JAVA_HOME:-}" && -x "$HOME/.local/share/mobile-jdk21/bin/javac" ]]; then
    export JAVA_HOME="$HOME/.local/share/mobile-jdk21"
fi
if [[ -x "$HOME/.local/share/mobile-dotnet/dotnet" && -z "${MOBILE_DOTNET:-}" ]]; then
    export DOTNET_ROOT="$HOME/.local/share/mobile-dotnet"
    export PATH="$DOTNET_ROOT:$PATH"
fi
tools="$ANDROID_HOME/build-tools/${ANDROID_BUILD_TOOLS:-36.0.0}"
export PATH="${JAVA_HOME:+$JAVA_HOME/bin:}$tools:$PATH"
out="${APK_OUTPUT_DIR:-$PWD/artifacts/android}"
keys="${APK_KEY_DIR:-${XDG_DATA_HOME:-$HOME/.local/share}/mobile-signing}"
mkdir -p "$out"
if [[ ! -x "$tools/apksigner" ]]; then
    echo "Не найден $tools/apksigner. Укажите ANDROID_HOME и ANDROID_BUILD_TOOLS." >&2
    exit 1
fi

build_apk() (
    set -e
    local app="$1" id="$2" project="src/$1.Android" key="$keys/$1.p12" password="$keys/$1.pass"
    local temp
    temp=$(mktemp -d "$out/.build-$app.XXXXXX")
    trap 'rm -rf -- "$temp"' EXIT
    if [[ ! -e "$key" && ! -e "$password" ]]; then
        (
            umask 077
            mkdir -p "$keys"
            openssl rand -hex 32 > "$password"
            keytool -genkeypair -storetype PKCS12 -keystore "$key" -alias "$id" \
                -keyalg RSA -keysize 3072 -validity 10000 -dname "CN=$app" \
                -storepass:file "$password" -keypass:file "$password"
        )
    fi
    if [[ ! -s "$key" || ! -s "$password" ]]; then
        echo "Проверьте файлы ключа и пароля для $app в $keys." >&2
        exit 1
    fi
    "${MOBILE_DOTNET:-dotnet}" build "$project/$app.Android.csproj" -c Release
    local apk="$project/bin/Release/net10.0-android/$id.apk"
    zipalign -P 16 -f 4 "$apk" "$temp/aligned.apk"
    apksigner sign --ks "$key" --ks-key-alias "$id" --ks-pass "file:$password" \
        --out "$temp/$app.apk" "$temp/aligned.apk"
    apksigner verify "$temp/$app.apk"
    zipalign -c -P 16 4 "$temp/$app.apk"
    mv -f "$temp/$app.apk" "$out/$app.apk"
    echo "$out/$app.apk"
)

build_apk ChatAtlas org.study.chatatlas
(cd "$out" && sha256sum ChatAtlas.apk > SHA256SUMS)
