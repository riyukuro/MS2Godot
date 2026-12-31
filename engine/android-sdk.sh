#!/bin/bash
# Fetches the Android tools at the versions and SHA-256 sums of engine/android-sdk.txt, without sdkmanager:
#
#   engine/android-sdk.sh <dir> [export|build]     (default: export)
#
# export: the JDK, build-tools (apksigner, zipalign), platform-tools, the platform and the NDK (its assembler and linker, for the C#
# compiled ahead of time): what tools/release/export.sh android needs.
# build: Gradle, Swappy and AccessKit too, for PLATFORM=android engine/build.sh.
# <dir> gets jdk/ and sdk/ (and gradle/, swappy/, accesskit/). What is there already is kept. Prints `ANDROID_HOME=<path>` and
# `JAVA_HOME=<path>` lines. Exit code 3 when a download does not match its sum, 1 when it cannot be downloaded or unpacked.
#
# Using it accepts the Android SDK licence (https://developer.android.com/studio/terms).
# Environment: MS2_ANDROID_ARCHIVES  a folder with archives that are already there (checked the same way)
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
dest=${1:?usage: engine/android-sdk.sh <dir> [export|build]}
set=${2:-export}
case "$set" in export|build) ;; *) echo "android-sdk.sh: unknown set $set" >&2; exit 2 ;; esac
mkdir -p "$dest"
dest=$(cd "$dest" && pwd)
tmp=$(mktemp -d "$dest/.fetch.XXXXXX")
trap 'rm -rf -- "$tmp"' EXIT
while read -r in name folder top url sum; do
    case "$in" in ''|'#'*) continue ;; esac
    [ "$in" = export ] || [ "$set" = build ] || continue
    file=$(basename "${url//%2B/+}")
    have=$dest/$folder/.sha256
    if [ -f "$have" ]; then
        [ "$(cat "$have")" != "$sum" ] || continue
        echo "android-sdk.sh: $dest/$folder holds another version of $name; remove it first" >&2; exit 2
    fi
    if [ -f "${MS2_ANDROID_ARCHIVES:-/nonexistent}/$file" ]; then
        cp "$MS2_ANDROID_ARCHIVES/$file" "$tmp/$file"
    else
        curl -fsSL --retry 3 --connect-timeout 20 -o "$tmp/$file" "$url" || { echo "android-sdk.sh: cannot download $url" >&2; exit 1; }
    fi
    got=$(sha256sum "$tmp/$file" | cut -d' ' -f1)
    [ "$got" = "$sum" ] || { echo "android-sdk.sh: $file: android-sdk.txt pins $sum, the download is $got" >&2; exit 3; }
    mkdir "$tmp/out"
    case "$file" in
        *.zip) unzip -q "$tmp/$file" -d "$tmp/out" ;;
        *) tar -xzf "$tmp/$file" -C "$tmp/out" --no-same-owner ;;
    esac || { echo "android-sdk.sh: $file does not unpack" >&2; exit 1; }
    [ "$top" = - ] && from=$tmp/out || from=$tmp/out/$top
    [ -d "$from" ] && [ ! -e "$dest/$folder" ] || { echo "android-sdk.sh: $file has no $top, or $dest/$folder is in the way" >&2; exit 1; }
    mkdir -p "$(dirname "$dest/$folder")"
    mv "$from" "$dest/$folder"
    echo "$sum" > "$dest/$folder/.sha256"
    rm -rf -- "$tmp/out" "$tmp/$file"
    echo "android-sdk.sh: $name: $file matches android-sdk.txt" >&2
done < "$here/android-sdk.txt"
mkdir -p "$dest/sdk/cmdline-tools/latest"    # Godot's exporter asks for the folder, not for anything in it
echo "ANDROID_HOME=$dest/sdk"
echo "JAVA_HOME=$dest/jdk"
