#!/bin/bash
# Publishes the client archives of one commit as a GitHub release (the release job of .github/workflows/client.yml):
#
#   tools/release/publish.sh <dist dir>
#   tools/release/publish.sh check         only says whether the commit may be published (exit code 0): the workflow asks before it builds
#
# How the release and its files are named: tools/release/release_name.py and version.txt beside it ("<name>" below: the number, or the
# short commit). <dist dir> holds MS2Godot-<name>-linux-x86_64.tar.xz, MS2Godot-<name>-windows-x86_64.zip and, per platform,
# gc-<platform>.txt (satori or stock: the GC the export ran with). The signed MS2Godot-<short sha>-android-arm64.apk is
# published too, under the name of the others, when it is there; without it the notes say that this build has none (an unsigned one is
# never published).
# Beside the APK go the two scripts that copy a player's own game files onto the phone, copy-game-files.bat and .sh (package.py
# copy-scripts takes them from tools/android). When they do not pass package-check.py the release goes out without them.
# The two files with the tool for server data (package-tool.py) are published too, each when it is there and passes that script's check:
# no release waits for them, and the signed text of sign-update.sh does not name them.
# Nothing is published when a build of a newer commit is out already, and the run fails when GitHub does not say which are out.
# It fails too when a release of another commit has the same number or a higher one: raise it in version.txt. A build that was never
# published took no number.
# The release is on that commit and marked Latest: .../releases/latest leads players to the newest client, never to an engine
# release. The assets are the archives, the scripts and SHA256SUMS.txt. The notes list the commits since the previous client
# release. Only the newest 5 client releases are kept: older ones are deleted with their tags. Other releases (engine-*, satori-*)
# are never changed. A draft is what a broken off upload left: it is no build that is out and does not count.
#
# Games from before the numbers know only the tag client-<short sha>. The newest release with such a tag is their way to the newer
# ones, so it is never deleted (docs/client-builds.md), and a release with a number in its tag waits until that one is there, knows the
# numbers and is signed. Those games read no more than 100 releases: a warning comes when 80 stand before it.
#
# Environment: SHA (the full commit), GITHUB_REPOSITORY (owner/name), GH_TOKEN. DRY_RUN=1 writes the notes and prints
# the gh commands that would change anything, without running them. Run from the repository (it reads git history).
set -euo pipefail
only_check=
if [ "${1:?usage: tools/release/publish.sh <dist dir> | check}" = check ]; then
    only_check=1; dist=$(mktemp -d); trap 'rm -r "$dist"' EXIT
else
    dist=$(cd "$1" && pwd)
fi
repo=${GITHUB_REPOSITORY:?GITHUB_REPOSITORY (owner/name)}
sha=${SHA:?SHA (the full commit)}
root=$(cd "$(dirname "$0")/../.." && pwd)
short=${sha:0:9}
keep=5
engine_field() { awk -v f="$1" '$1 == f { print $2 }' "$root/engine/release.txt"; }
engine_tag=$(engine_field tag) engine_page=$(engine_field repository)
engine_ver=${engine_tag#engine-}; engine_ver=${engine_ver%-ms*}    # 4.8-stable-ms20 and engine-4.8-stable-ms1 -> 4.8-stable
[[ "$sha" =~ ^[0-9a-f]{40}$ ]] || { echo "publish.sh: SHA must be a full commit id: $sha" >&2; exit 2; }
[[ "$engine_tag" =~ ^(engine-)?[0-9.]+-stable-ms[0-9]+$ && "$engine_page" =~ ^https://github\.com/[^/]+/[^/]+$ ]] ||
    { echo "publish.sh: engine/release.txt names no engine release" >&2; exit 2; }
names() { python3 -IB "$root/tools/release/release_name.py" "$@"; }
tag=$(names tag "$sha"); name=$(names files "$sha"); title=$(names title "$sha"); number=$(names number "$sha")
stop() { echo "::error title=Client::$1 Nothing is published."; exit 1; }
change() { if [ "${DRY_RUN:-}" = 1 ]; then printf 'dry-run:'; printf ' %q' "$@"; echo; else "$@"; fi; }

archives=("MS2Godot-$name-linux-x86_64.tar.xz" "MS2Godot-$name-windows-x86_64.zip")
[ -n "$only_check" ] || for a in "${archives[@]}"; do [ -f "$dist/$a" ] || { echo "publish.sh: $dist/$a missing" >&2; exit 1; }; done

# "<day of its commit> <tag>" of every release that is out, the newest first
all_releases() {
    gh release list --repo "$repo" --limit 1000 --exclude-drafts --json tagName,createdAt \
        --jq 'sort_by(.createdAt) | reverse | .[] | .createdAt[0:10] + " " + .tagName'
}
# the tags of the client's
client_builds() {
    local all
    all=$(all_releases) && cut -d ' ' -f 2 <<< "$all" | names clients
}
# from the tags of client_builds: the one the games from before the numbers find
newest_by_commit() { grep -m 1 '^client-' <<< "$1" || true; }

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

draft=$(gh release view "$tag" --repo "$repo" --json isDraft --jq .isDraft 2> /dev/null || true)
if [[ "$tag" != client-* ]]; then
    c=$(commit_of "$tag") || stop "It is not known whether the tag $tag is there already."
    [ -z "$c" ] || [ "$c" = "$sha" ] || stop "The tag $tag is on another commit, $c: raise the number (python3 tools/release/release_name.py raise)."
fi
if [ "$draft" = false ]; then
    echo "publish.sh: $tag is already published"
    exit 0
fi

# the previous client release: the newest one whose commit comes before this one. Every release is looked at: they are
# listed by the date of their commit, which a commit made on another clock can have wrong
releases=$(client_builds)
prev=
out=
for t in $releases; do
    c=$(commit_of "$t") || stop "The commit of $t cannot be read, so it is not known whether it is newer."
    out+="$t${c:+ $c}"$'\n'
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
why=$(names check "$sha" <<< "$out" 2>&1) || stop "$why."

# the newest two versions of the players' notes, for the update banner of the clients that are out (UpdateCheck.NotesIn): in a
# comment, which the release's page does not show. Notes that could end it are left out. About 8 KB at most
players_text=$(tr -d '\r' < "$root/docs/whats-new.txt" | awk '/^\[/ { n++ } n > 2 || /^(en: |\[)/ && size > 7000 { full = 1 } n > 0 && NF && !full { print; size += length + 1 }') || players_text=
players_notes() {
    case $players_text in ''|*--*|*'<'*) echo "publish.sh: no notes for the players in the release" >&2; return 0;; esac
    printf '\n<!-- whats-new\n%s\n-->\n' "$players_text"
}

if [[ "$tag" = client-* ]]; then
    # a game from before the numbers cannot read notes with another heading. It offers the release all the same, without "What's new"
    odd=$(grep '^\[' <<< "$players_text" | grep -vE '^\[[0-9]{4}-[0-9]{2}-[0-9]{2}(\.[2-9])?\]$' || true)
    if [ -n "$odd" ]; then
        echo "::warning title=Client::docs/whats-new.txt has the heading ${odd//$'\n'/ }: the games that look for the tag $tag read only dates, so the release goes out without the notes for the banner."
        players_text=
    fi
else
    kept=$(newest_by_commit "$releases")
    if [ -z "$kept" ]; then
        # GitHub makes a release whose tag is deleted a draft, which no game sees
        lost=$(gh release list --repo "$repo" --limit 1000 --json tagName,isDraft --jq '.[] | select(.isDraft) | .tagName' | names clients) || lost=
        lost=$(newest_by_commit "$lost")
        [ -z "$lost" ] || echo "::error title=Client::$lost is a draft now, and no other release has a tag that games from before the numbers know: they find no update. docs/client-builds.md (\"When a step fails\") says how to bring it back."
    fi
    if [ -n "$kept" ]; then
        # the last kind of tag they know has to lead them to a game that knows this one
        c=$(commit_of "$kept") || stop "The commit of $kept cannot be read."
        [ -n "$c" ] && git -C "$root" cat-file -e "$c:tools/release/version.txt" 2> /dev/null ||
            stop "$kept is the last release that games from before the numbers see, and it does not know the numbers: publish one more with \"tag client\" in tools/release/version.txt."
        files=$(gh release view "$kept" --repo "$repo" --json assets --jq '.assets[].name') || stop "The files of $kept cannot be read."
        grep -qx MS2Godot-update.txt <<< "$files" || stop "$kept is not signed (tools/release/sign-update.sh): games from before the numbers could not come over."
    fi
fi
if [ -n "$only_check" ]; then echo "publish.sh: $tag ($title) can be published"; exit 0; fi

# the signing job names the APK by its commit
apk=MS2Godot-$name-android-arm64.apk
[ "$name" = "$short" ] || [ ! -f "$dist/MS2Godot-$short-android-arm64.apk" ] || mv "$dist/MS2Godot-$short-android-arm64.apk" "$dist/$apk"
scripts=()
if [ -f "$dist/$apk" ]; then archives+=("$apk"); else apk=; fi
if [ -n "$apk" ]; then
    if python3 -I "$root/tools/release/package.py" copy-scripts "$dist" &&
        python3 -I "$root/tools/release/package-check.py" --platform android "$dist/copy-game-files.bat" "$dist/copy-game-files.sh"; then
        scripts=(copy-game-files.bat copy-game-files.sh)
    else
        echo "::error title=Android::The copy scripts do not pass the package check: this release has none."
    fi
fi
archives+=("${scripts[@]}")
tools=()
for a in $(names tools "$sha"); do
    if [ ! -f "$dist/$a" ]; then
        echo "::warning title=Server data tool::$a is not there: this release goes out without it."
    elif python3 -I "$root/tools/release/package-tool.py" check "$sha" "$dist/$a"; then
        tools+=("$a")
    else
        echo "::error title=Server data tool::$a does not pass the check: this release goes out without it."
    fi
done
archives+=("${tools[@]}")
(cd "$dist" && sha256sum "${archives[@]}" > SHA256SUMS.txt && cat SHA256SUMS.txt)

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

tool_lines() {
    [ "${#tools[@]}" -gt 0 ] || return 0
    echo "**For owners of a server:** \`server-data-$name-...\` is a tool that makes and checks server data packs, for a command prompt. It needs no .NET, and players do not need it ([docs/server-data.md](https://github.com/$repo/blob/$sha/docs/server-data.md))."
    echo
}

# The clients from before the Update button read ten releases at once and give up, without a word, when that is more than 256 KB. The
# links of a client release take 17 KB there and an engine release 15 KB. Seven of the client's fit with this much text in each: the $keep
# that are kept, the one for the games from before the numbers, and the new one before an old one is deleted
max_text=13500
# how much of it a text takes, written as GitHub writes it
in_json() { LC_ALL=C awk '{ n += length + 2 + gsub(/["\\]/, "&") } END { print n + 0 }'; }

notes=$dist/notes.md
{
    echo "MS2Godot $number, a test build of the client at commit [$short](https://github.com/$repo/commit/$sha). Expect bugs."
    echo
    echo "**It needs your own KMS2 or GMS2 game install.** The archives hold no game files."
    echo
    echo "Unpack the archive for your system and start \`MS2Godot.x86_64\` (Linux) or \`MS2Godot.exe\` (Windows). On the first run a setup screen asks for the client's \`Data\` folder (the one that holds \`Xml.m2d\`) and saves it to \`settings.cfg\` in the game's user folder (\`~/.local/share/godot/app_userdata/MS2Godot\` on Linux, \`%APPDATA%\\Godot\\app_userdata\\MS2Godot\` on Windows). niftools \`nif.xml\` is bundled in the \`nifxml/\` folder next to the executable. The environment variables \`MS2_DATA\` (the Data folder) and \`MS2_NIFXML\` (a different nif.xml file) override them."
    echo
    android_lines
    echo
    echo "KMS2 data plays on the [riyukuro/Maple2](https://github.com/riyukuro/Maple2) kms2525 fork, GMS2 data on upstream Maple2."
    echo
    tool_lines
    gc_line
    echo
    echo "Engine: Godot $engine_ver with our patches (release [$engine_tag]($engine_page/releases/tag/$engine_tag)). Check the downloads against SHA256SUMS.txt. Licences: LICENSE.txt and THIRD-PARTY-NOTICES.txt in the Linux and Windows archives."
    echo
} > "$notes"
hidden=$(players_notes)
if [ -n "$prev" ]; then
    n=$(git -C "$root" rev-list --count --no-merges "$prev_sha..$sha")
    printf '## Changes since %s (%s commits)\n\n' "$(names number "$prev_sha")" "$n" >> "$notes"
    room=$((max_text - $(printf '%s\n' "$(cat "$notes")" "$hidden" | in_json) - 200))     # 200: the line for the rest
    commits=$(git -C "$root" log --no-merges --max-count=100 --format='- %h %s' "$prev_sha..$sha" |
        LC_ALL=C awk -v room="$room" '{ room -= length + 2 + gsub(/["\\]/, "&") } room >= 0')
    shown=$(grep -c . <<< "$commits" || true)
    [ "$shown" = 0 ] || echo "$commits" >> "$notes"
    [ "$n" -le "$shown" ] || echo "- ... and $((n - shown)) more: [full list](https://github.com/$repo/compare/$prev_sha...$sha)" >> "$notes"
else
    printf '## Latest changes\n\nThe first client release; its 30 newest commits:\n\n' >> "$notes"
    git -C "$root" log --no-merges --format='- %h %s' -n 30 "$sha" >> "$notes"
fi
[ -z "$hidden" ] || printf '%s\n' "$hidden" >> "$notes"
echo "publish.sh: notes in $notes ($(wc -l < "$notes") lines)"

if [ "$draft" = true ]; then
    echo "publish.sh: removing the draft an earlier run left of $tag"
    change gh release delete "$tag" --repo "$repo" --yes
fi
change gh release create "$tag" --repo "$repo" --target "$sha" --prerelease=false --latest \
    --title "$title" --notes-file "$notes" \
    "${archives[@]/#/$dist/}" "$dist/SHA256SUMS.txt"

# keep the newest $keep client builds (this one included), and the one the games from before the numbers find
others=$(client_builds | grep -vxF "$tag" || true)
kept=$tag
[[ "$tag" = client-* ]] || kept=$(newest_by_commit "$others")
old=$(tail -n +"$keep" <<< "$others")
for t in $old; do
    [ "$t" != "$kept" ] || continue
    echo "publish.sh: removing the old build $t"
    change gh release delete "$t" --repo "$repo" --cleanup-tag --yes
done
echo "publish.sh: published $tag"

# how many releases a game from before the numbers reads before it comes to the one it can take. Of the same day all count
if [ -n "$kept" ] && [ "$kept" != "$tag" ] && all=$(all_releases); then
    before=$(awk -v kept="$kept" -v own="$tag" '{ day[$2] = $1 } END { for (t in day) if (t != kept && t != own && day[t] >= day[kept]) n++; print n + 1 }' <<< "$all")
    [ "$before" -lt 80 ] || echo "::warning title=Client::$before releases stand before $kept, and games from before the numbers read only 100: with more they find no update (docs/client-builds.md)."
fi
