#!/bin/bash
# Downloads the pinned Satori runtime files (docs/satori-gc.md) from the project's release instead of building them:
#
#   engine/satori/fetch.sh <dir> [rid...]      (default rids: linux-x64 win-x64)
#
# The release satori-<Ms2SatoriVersion> holds one archive per rid (satori-<version>-linux-x64.tar.gz,
# satori-<version>-win-x64.zip) and SHA256SUMS, all made by `engine/satori/build.sh <work dir> package`. Every file is
# checked against its SHA-256 pinned in satori.props, both in SHA256SUMS and as extracted, and only the pinned files
# are kept: they land in <dir>/<rid>, the layout the export reads (MS2_SATORI_DIR=<dir>). A failed rid leaves <dir>/<rid>
# as it was. Exit code: 0 when every rid asked for is complete and matches the pins; 3 when a downloaded file does not
# match or is missing from the release (a hash, a listing, an archive that is not there or does not unpack: the release
# differs from satori.props); 1 when the release cannot be downloaded at all (no SHA256SUMS).
#
# Environment:
#   MS2_SATORI_RELEASE_URL  the folder the release files are downloaded from (default: the project's GitHub release)
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
dest=${1:?usage: engine/satori/fetch.sh <dir> [rid...]}
shift
rids=("$@")
[ ${#rids[@]} -gt 0 ] || rids=(linux-x64 win-x64)
version=$(sed -n 's:.*<Ms2SatoriVersion>\(.*\)</Ms2SatoriVersion>.*:\1:p' "$here/satori.props")
url=${MS2_SATORI_RELEASE_URL:-https://github.com/riyukuro/MS2Godot/releases/download/satori-$version}

mkdir -p "$dest"
dest=$(cd "$dest" && pwd)
dl=$(mktemp -d "$dest/.fetch.XXXXXX")
trap 'rm -rf -- "$dl"' EXIT

get() { curl -fsSL --retry 3 --connect-timeout 20 -o "$dl/$1" "$url/$1"; }
pins() { # rid: "name sha256" per pinned file
    sed -n "s:.*Include=\"\([^\"]*\)\" Rid=\"$1\" Sha256=\"\([0-9a-f]*\)\".*:\1 \2:p" "$here/satori.props"
}

get SHA256SUMS || { echo "fetch.sh: no SHA256SUMS at $url" >&2; exit 1; }
failed=0 differs=0
for rid in "${rids[@]}"; do
    case "$rid" in
        win-*) archive=satori-$version-$rid.zip ;;
        *) archive=satori-$version-$rid.tar.gz ;;
    esac
    [ -n "$(pins "$rid")" ] || { echo "fetch.sh: satori.props pins nothing for $rid" >&2; failed=1; continue; }
    # the release is there (SHA256SUMS came) but not this archive: the release differs from satori.props
    get "$archive" || { echo "fetch.sh: cannot download $url/$archive" >&2; differs=1; continue; }
    mkdir "$dl/$rid.x"
    unpacked=1
    case "$archive" in
        *.zip) "$here/../unpack-zip.sh" "$dl/$archive" "$dl/$rid.x" || unpacked=0 ;;
        *) tar -xzf "$dl/$archive" -C "$dl/$rid.x" --no-same-owner --no-same-permissions || unpacked=0 ;;
    esac
    [ "$unpacked" = 1 ] || { echo "fetch.sh: $archive does not unpack" >&2; differs=1; continue; }
    ok=1
    while read -r name pin; do
        listed=$(awk -v p="$rid/$name" '$2 == p { print $1 }' "$dl/SHA256SUMS")
        got=$( [ -f "$dl/$rid.x/$rid/$name" ] && sha256sum "$dl/$rid.x/$rid/$name" | cut -d' ' -f1 || true)
        if [ "$listed" != "$pin" ] || [ "$got" != "$pin" ]; then
            echo "fetch.sh: $rid/$name: satori.props pins $pin, SHA256SUMS lists ${listed:-nothing}, the archive has ${got:-nothing}" >&2
            ok=0
        fi
    done < <(pins "$rid")
    [ "$ok" = 1 ] || { differs=1; continue; }
    mkdir -p "$dest/$rid"
    while read -r name _; do cp "$dl/$rid.x/$rid/$name" "$dest/$rid/$name"; done < <(pins "$rid")
    echo "fetch.sh: $rid: Satori $version, $(pins "$rid" | wc -l) files match satori.props"
done
[ "$differs" = 0 ] || exit 3
exit "$failed"
