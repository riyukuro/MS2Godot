#!/bin/bash
# Downloads the engine release main runs on (engine/release.txt) instead of building it:
#
#   engine/fetch.sh <dir> <linux|windows|android>
#
# The archive must match its SHA-256 in engine/release.txt; it is then unpacked into <dir> (the .NET editor with its
# GodotSharp folder and the release export template), and <dir>/._sc_ is made so the editor keeps its settings, export
# logs and build logs in <dir>/editor_data instead of the user's Godot folder (self-contained mode). Prints the editor
# and template paths as `editor=<path>` and `template=<path>` lines. The android archive holds only the export template (arm64): it
# goes into the folder of the linux one, whose editor exports with it. An engine release without one has no android line.
# Exit code: 0 when the archive matches; 3 when it was downloaded and does not match or does not unpack; 1 when it
# cannot be downloaded.
#
# Environment:
#   MS2_ENGINE_RELEASE_URL  the folder the release files are downloaded from (default: the release in engine/release.txt)
#   MS2_ENGINE_ARCHIVE      a local copy of the archive to check and unpack instead of downloading it
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
dest=${1:?usage: engine/fetch.sh <dir> <linux|windows|android>}
platform=${2:?usage: engine/fetch.sh <dir> <linux|windows|android>}
case "$platform" in
    linux) editor=godot.linuxbsd.editor.x86_64.mono; template=godot.linuxbsd.template_release.x86_64.mono ;;
    windows) editor=godot.windows.editor.x86_64.mono.console.exe; template=godot.windows.template_release.x86_64.mono.exe ;;
    android) editor=; template=android_release.apk ;;
    *) echo "fetch.sh: unknown platform $platform" >&2; exit 2 ;;
esac
field() { awk -v f="$1" '$1 == f { print $2 }' "$here/release.txt"; }
tag=$(field tag) repository=$(field repository)
read -r archive pin < <(awk -v p="$platform" '$1 == p { print $2, $3 }' "$here/release.txt") || true    # no line: said below
[ -n "$repository" ] && [ -n "$tag" ] && [ -n "${archive:-}" ] && [ -n "${pin:-}" ] || { echo "fetch.sh: engine/release.txt names no $platform archive, or no release" >&2; exit 2; }
url=${MS2_ENGINE_RELEASE_URL:-$repository/releases/download/$tag}

mkdir -p "$dest"
dest=$(cd "$dest" && pwd)
dl=$(mktemp -d "$dest/.fetch.XXXXXX")
trap 'rm -rf -- "$dl"' EXIT
if [ -n "${MS2_ENGINE_ARCHIVE:-}" ]; then
    cp "$MS2_ENGINE_ARCHIVE" "$dl/$archive"
else
    curl -fsSL --retry 3 --connect-timeout 20 -o "$dl/$archive" "$url/$archive" \
        || { echo "fetch.sh: cannot download $url/$archive" >&2; exit 1; }
fi
got=$(sha256sum "$dl/$archive" | cut -d' ' -f1)
[ "$got" = "$pin" ] || { echo "fetch.sh: $archive: engine/release.txt pins $pin, the download is $got" >&2; exit 3; }
case "$archive" in
    *.zip) "$here/unpack-zip.sh" "$dl/$archive" "$dest" || exit 3 ;;
    *) tar -xJf "$dl/$archive" -C "$dest" --no-same-owner || exit 3 ;;
esac
[ -f "$dest/${editor:-$template}" ] && [ -f "$dest/$template" ] || { echo "fetch.sh: $archive has no ${editor:+$editor or }$template" >&2; exit 3; }
[ "$platform" = android ] || chmod +x "$dest/$editor" "$dest/$template"
: > "$dest/._sc_"
echo "fetch.sh: $tag $archive matches engine/release.txt"
[ -z "$editor" ] || echo "editor=$dest/$editor"
echo "template=$dest/$template"
