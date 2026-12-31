#!/bin/bash
# Publishes the client archives of one commit as a GitHub release (the release job of .github/workflows/client.yml):
#
#   tools/release/publish.sh <dist dir>
#
# <dist dir> holds MS2Godot-<short sha>-linux-x86_64.tar.xz, MS2Godot-<short sha>-windows-x86_64.zip and, per platform,
# gc-<platform>.txt (satori or stock: the GC the export ran with). The signed MS2Godot-<short sha>-android-arm64.apk is
# published too when it is there; without it the notes say that this build has none (an unsigned one is never published).
# Beside the APK go the two scripts that copy a player's own game files onto the phone, copy-game-files.bat and .sh (package.py
# copy-scripts takes them from tools/android). When they do not pass package-check.py the release goes out without them.
# Nothing is published when a build of a newer commit is out already, and the run fails when GitHub does not say which are out.
# The release is client-<short sha> on that commit, marked Latest: .../releases/latest leads players to the newest client, never to
# an engine release. The assets are the archives, the scripts and SHA256SUMS.txt. The notes list the commits since the previous
# client release. Only the newest 5 client-<short sha> releases are kept: older ones are deleted with their tags. Other releases
# (engine-*, satori-*) are never changed. A draft is what a broken off upload left: it is no build that is out and does not count.
#
# Environment: SHA (the full commit), GITHUB_REPOSITORY (owner/name), GH_TOKEN. DRY_RUN=1 writes the notes and prints
# the gh commands that would change anything, without running them. Run from the repository (it reads git history).
set -euo pipefail
dist=$(cd "${1:?usage: tools/release/publish.sh <dist dir>}" && pwd)
repo=${GITHUB_REPOSITORY:?GITHUB_REPOSITORY (owner/name)}
sha=${SHA:?SHA (the full commit)}
root=$(cd "$(dirname "$0")/../.." && pwd)
short=${sha:0:9}
tag=client-$short
keep=5
engine_tag=$(awk '$1 == "tag" { print $2 }' "$root/engine/release.txt")
engine_ver=${engine_tag#engine-}; engine_ver=${engine_ver%-ms*}    # engine-4.8-stable-ms1 -> 4.8-stable
[[ "$sha" =~ ^[0-9a-f]{40}$ ]] || { echo "publish.sh: SHA must be a full commit id: $sha" >&2; exit 2; }
[[ "$engine_tag" =~ ^engine- ]] || { echo "publish.sh: engine/release.txt names no engine tag" >&2; exit 2; }
change() { if [ "${DRY_RUN:-}" = 1 ]; then printf 'dry-run:'; printf ' %q' "$@"; echo; else "$@"; fi; }

archives=("MS2Godot-$short-linux-x86_64.tar.xz" "MS2Godot-$short-windows-x86_64.zip")
for a in "${archives[@]}"; do [ -f "$dist/$a" ] || { echo "publish.sh: $dist/$a missing" >&2; exit 1; }; done
apk=MS2Godot-$short-android-arm64.apk
scripts=()
if [ -f "$dist/$apk" ]; then archives+=("$apk"); else apk=; fi
draft=$(gh release view "$tag" --repo "$repo" --json isDraft --jq .isDraft 2> /dev/null || true)
if [ "$draft" = false ]; then
    echo "publish.sh: $tag is already published"
    exit 0
fi
if [ -n "$apk" ]; then
    if python3 -I "$root/tools/release/package.py" copy-scripts "$dist" &&
        python3 -I "$root/tools/release/package-check.py" --platform android "$dist/copy-game-files.bat" "$dist/copy-game-files.sh"; then
        scripts=(copy-game-files.bat copy-game-files.sh)
    else
        echo "::error title=Android::The copy scripts do not pass the package check: this release has none."
    fi
fi
archives+=("${scripts[@]}")
(cd "$dist" && sha256sum "${archives[@]}" > SHA256SUMS.txt && cat SHA256SUMS.txt)

# what is out, the newest first
client_builds() {
    gh release list --repo "$repo" --limit 200 --exclude-drafts --json tagName,createdAt \
        --jq '[.[] | select(.tagName | test("^client-[0-9a-f]{7,40}$"))] | sort_by(.createdAt) | reverse | .[].tagName'
}

# the commit of a release, there in the repository here too; nothing for a release without its tag. It fails when GitHub cannot be asked
commit_of() {
    local c try
    for try in 1 2 3; do
        [ "$try" = 1 ] || sleep $((try * 5))
        if c=$(gh api "repos/$repo/commits/$1" --jq .sha 2> "$dist/gh-error.txt"); then
            if git -C "$root" cat-file -e "$c^{commit}" 2> /dev/null || git -C "$root" fetch -q origin "$c"; then echo "$c"; return 0; fi
        elif grep -qE 'HTTP (404|422)' "$dist/gh-error.txt"; then
            return 0
        fi
    done
    cat "$dist/gh-error.txt" >&2
    return 1
}

# the previous client release: the newest client-* release whose commit comes before this one. Every release is looked at: they are
# listed by the date of their commit, which a commit made on another clock can have wrong
releases=$(client_builds)
prev=
for t in $releases; do
    c=$(commit_of "$t") || { echo "::error title=Client::The commit of $t cannot be read, so it is not known whether it is newer: nothing is published."; exit 1; }
    [ -n "$c" ] && [ "$c" != "$sha" ] || continue
    # a run of an older commit that comes late (its CI took longer, or an old run was started again): Android refuses its APK over
    # the newer one, and it would push a newer build out of the ones that are kept
    if git -C "$root" merge-base --is-ancestor "$sha" "$c"; then
        echo "::notice title=Client::$t is a build of a newer commit and is out already: nothing is published."
        exit 0
    fi
    if git -C "$root" merge-base --is-ancestor "$c" "$sha" && { [ -z "$prev" ] || git -C "$root" merge-base --is-ancestor "$prev_sha" "$c"; }; then
        prev=$t; prev_sha=$c
    fi
done

gc_line() {
    local l w
    l=$(cat "$dist/gc-linux.txt" 2> /dev/null || echo satori)
    w=$(cat "$dist/gc-windows.txt" 2> /dev/null || echo satori)
    if [ "$l" = satori ] && [ "$w" = satori ]; then
        echo "The Linux and Windows builds run on the Satori garbage collector. The GC is chosen when a build is made: these builds have no switch to the stock .NET GC, and no stock-GC build is published. Build from source with \`MS2_GC=stock\` for one ([docs/satori-gc.md](https://github.com/$repo/blob/$sha/docs/satori-gc.md))."
    else
        echo "GC: Linux build $l, Windows build $w. The Satori GC files could not be fetched for the stock build; the GC is chosen when a build is made ([docs/satori-gc.md](https://github.com/$repo/blob/$sha/docs/satori-gc.md))."
    fi
}

android_lines() {
    local guide=https://github.com/$repo/blob/$sha/docs/android.md
    if [ -n "$apk" ]; then
        echo "**Android (test build):** \`$apk\` is for phones and tablets with Android 10 or newer, a 64-bit ARM processor and Vulkan 1.1. It holds no game files either: you copy your own to the phone, about 14 GB. What is needed and how to set it up: [docs/android.md]($guide). Its licences: \`assets/licences\` in the APK, and [THIRD-PARTY-NOTICES.txt](https://github.com/$repo/blob/$sha/tools/release/THIRD-PARTY-NOTICES.txt)."
        if [ "${#scripts[@]}" -gt 0 ]; then
            echo
            echo "The app's first page tells how to bring your game files onto the phone. Over a USB cable a script can do it too: \`copy-game-files.bat\` (Windows) or \`copy-game-files.sh\` (Linux, Mac), both below. It needs adb and copies only from your own client ([steps]($guide#put-it-on-the-phone-with-your-own-game-data))."
        fi
    else
        echo "**Android:** this build has no APK; it could not be made. An earlier build may have one ([docs/android.md]($guide))."
    fi
}

# the newest two versions of the players' notes, for the update banner of the clients that are out (UpdateCheck.NotesIn): in a
# comment, which the release's page does not show. Notes that could end it are left out. About 8 KB at most, and no more than 100
# commits above: the clients from before the Update button read ten releases at once and give up at 256 KB
players_notes() {
    local text
    text=$(tr -d '\r' < "$root/docs/whats-new.txt" | awk '/^\[/ { n++ } n > 2 || /^(en: |\[)/ && size > 7000 { full = 1 } n > 0 && NF && !full { print; size += length + 1 }') || text=
    case $text in ''|*--*|*'<'*) echo "publish.sh: no notes for the players in the release" >&2; return 0;; esac
    printf '\n<!-- whats-new\n%s\n-->\n' "$text"
}

notes=$dist/notes.md
{
    echo "Test build of the MS2Godot client at commit [$short](https://github.com/$repo/commit/$sha). Expect bugs."
    echo
    echo "**It needs your own KMS2 or GMS2 game install.** The archives hold no game files."
    echo
    echo "Unpack the archive for your system and start \`MS2Godot.x86_64\` (Linux) or \`MS2Godot.exe\` (Windows). On the first run a setup screen asks for the client's \`Data\` folder (the one that holds \`Xml.m2d\`) and saves it to \`settings.cfg\` in the game's user folder (\`~/.local/share/godot/app_userdata/MS2Godot\` on Linux, \`%APPDATA%\\Godot\\app_userdata\\MS2Godot\` on Windows). niftools \`nif.xml\` is bundled in the \`nifxml/\` folder next to the executable. The environment variables \`MS2_DATA\` (the Data folder) and \`MS2_NIFXML\` (a different nif.xml file) override them."
    echo
    android_lines
    echo
    echo "KMS2 data plays on the [riyukuro/Maple2](https://github.com/riyukuro/Maple2) kms2525 fork, GMS2 data on upstream Maple2."
    echo
    gc_line
    echo
    echo "Engine: Godot $engine_ver with our patches (release [$engine_tag](https://github.com/$repo/releases/tag/$engine_tag)). Check the downloads against SHA256SUMS.txt. Licences: LICENSE.txt and THIRD-PARTY-NOTICES.txt in the Linux and Windows archives."
    echo
    if [ -n "$prev" ]; then
        n=$(git -C "$root" rev-list --count --no-merges "$prev_sha..$sha")
        echo "## Changes since $prev ($n commits)"
        echo
        git -C "$root" log --no-merges --max-count=100 --format='- %h %s' "$prev_sha..$sha"
        [ "$n" -le 100 ] || echo "- ... and $((n - 100)) more: [full list](https://github.com/$repo/compare/$prev_sha...$sha)"
    else
        echo "## Latest changes"
        echo
        echo "The first client release; its 30 newest commits:"
        echo
        git -C "$root" log --no-merges --format='- %h %s' -n 30 "$sha"
    fi
    players_notes
} > "$notes"
echo "publish.sh: notes in $notes ($(wc -l < "$notes") lines)"

if [ "$draft" = true ]; then
    echo "publish.sh: removing the draft an earlier run left of $tag"
    change gh release delete "$tag" --repo "$repo" --yes
fi
change gh release create "$tag" --repo "$repo" --target "$sha" --prerelease=false --latest \
    --title "MS2Godot client $short (test build)" --notes-file "$notes" \
    "${archives[@]/#/$dist/}" "$dist/SHA256SUMS.txt"

# keep the newest $keep client builds (this one included)
old=$(client_builds | grep -vx "$tag" | tail -n +"$keep" || true)
for t in $old; do
    [[ "$t" =~ ^client-[0-9a-f]{7,40}$ ]] || continue
    echo "publish.sh: removing the old build $t"
    change gh release delete "$t" --repo "$repo" --cleanup-tag --yes
done
echo "publish.sh: published $tag"
