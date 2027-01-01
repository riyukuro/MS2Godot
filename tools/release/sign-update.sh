#!/bin/bash
# Signs a client release, so that the Update button of the clients that are out appears for it (docs/client-builds.md, "The signature"):
#
#   MS2_UPDATE_KEY=<private key file> tools/release/sign-update.sh <the release's tag> [<full commit>]
#
# With <full commit>, the 40 digits of the commit that was pushed, a release of any other commit is refused. Take it from the checkout
# the push came from, not from GitHub. A tag with a number (version-0.826) does not say which commit it is of: it is signed only with
# <full commit>, and only when tools/release/version.txt has this number at that commit.
#
# Runs on the machine that keeps the key, after GitHub made the release, in a checkout whose "origin" is the repository on GitHub. It
# downloads the release and signs only when all of this is so: the release is out and has no signature, the tag's commit is on
# origin/main, SHA256SUMS.txt and the files agree, the packages name this tag, repository and commit time, they pass package-check.py,
# and their game has no test hook. Then it adds MS2Godot-update.txt to the release. A signature that is there is never replaced.
# The tool for server data (server-data-...) is not the client's: when the release has it, it has to agree with SHA256SUMS.txt like every
# file, and is then named as "in the release, not in the signed text". Any other file that no release has stops the signing.
# It signs what GitHub's machines built; it does not prove that they built it from the commit.
#
# Environment: MS2_UPDATE_KEY  the path of the private key (ECDSA P-256, PEM). openssl alone opens it, and asks for its password if
#              it has one. Neither the key nor its path is printed.
#              DRY_RUN=1  signs and prints the text, but uploads nothing
#              MS2_UPDATE_PUBLIC  with DRY_RUN=1 only: a public key file to check with instead of the game's two, for a test key
set -euo pipefail
set +x
umask 077
key=${MS2_UPDATE_KEY:-} public=${MS2_UPDATE_PUBLIC:-} dry=${DRY_RUN:-}
unset MS2_UPDATE_KEY MS2_UPDATE_PUBLIC
export -n key public        # a variable of that name in the caller's environment would hand them on
[[ "$dry" =~ ^[01]?$ ]] || { echo "sign-update.sh: DRY_RUN is 1 or nothing" >&2; exit 2; }
stop() { echo "sign-update.sh: $*" >&2; exit 1; }
tag=${1:-} pushed=${2:-}
# a second word that is empty is a mistake of the caller, not a call without one
[[ $# = [12] && ( "$tag" =~ ^client-[0-9a-f]{7,40}$ || $# = 2 && "$tag" =~ ^version-[0-9.]+$ ) && ( $# = 1 || "$pushed" =~ ^[0-9a-f]{40}$ ) ]] || { echo "usage: MS2_UPDATE_KEY=<file> tools/release/sign-update.sh client-<short sha> [<full commit, 40 digits>] | version-<number> <full commit>" >&2; exit 2; }
[ -n "$key" ] && [ -f "$key" ] && [ -r "$key" ] || { echo "sign-update.sh: MS2_UPDATE_KEY names no file that can be read" >&2; exit 2; }
[ -z "$public" ] || [ "$dry" = 1 ] || { echo "sign-update.sh: MS2_UPDATE_PUBLIC is for DRY_RUN=1 only" >&2; exit 2; }
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
url=$(git -C "$root" config remote.origin.url || true)
[[ "$url" =~ ^(https://github\.com/|git@github\.com:|ssh://git@github\.com/)([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)$ ]] || stop "origin is no repository on GitHub"
repo=${BASH_REMATCH[2]%.git}

tmp=$(mktemp -d "${TMPDIR:-/tmp}/sign-update.XXXXXX")
trap 'rm -rf -- "$tmp"' EXIT
mkdir "$tmp/release" "$tmp/work"

# the release: out, whole, not signed
about() { gh release view "$tag" --repo "$repo" --json isDraft,assets --jq '(.isDraft | tostring), (.assets[] | .state + " " + .name)'; }
about > "$tmp/about" || stop "GitHub names no release $tag"
[ "$(head -n 1 "$tmp/about")" = false ] || stop "$tag is a draft"
if grep -qx '[a-z]* MS2Godot-update\.txt' "$tmp/about"; then stop "$tag is signed already"; fi
if tail -n +2 "$tmp/about" | grep -qv '^uploaded '; then stop "a file of $tag is not whole"; fi

# its commit: the tag itself is asked, not what the release says of it
git -C "$root" fetch -q --no-tags origin '+refs/heads/main:refs/remotes/origin/main' || stop "main cannot be fetched"
git -C "$root" fetch -q --no-tags origin "refs/tags/$tag" || stop "the tag $tag cannot be fetched"
commit=$(git -C "$root" rev-parse --verify 'FETCH_HEAD^{commit}')
[ -z "$pushed" ] || [ "$commit" = "$pushed" ] || stop "the tag $tag is on $commit, not on the commit that was named"
if [[ "$tag" = client-* ]]; then
    [[ "$commit" = "${tag#client-}"* ]] || stop "the tag $tag is on another commit, $commit"
else
    [ "$(python3 -IB "$here/release_name.py" tag "$commit")" = "$tag" ] || stop "the client of $commit is not $tag"
fi
git -C "$root" merge-base --is-ancestor "$commit" refs/remotes/origin/main || stop "$commit is not on main"
time=$(git -C "$root" show -s --format=%ct "$commit")
# a client takes only what is later than itself: one release from the future, and it never takes another
[ "$time" -le "$(($(date +%s) + 86400))" ] || stop "$commit is dated in the future"

gh release download "$tag" --repo "$repo" --dir "$tmp/release" || stop "the release cannot be downloaded"
[ "$(tail -n +2 "$tmp/about" | sed 's/^uploaded //' | LC_ALL=C sort)" = "$(cd "$tmp/release" && LC_ALL=C ls -A)" ] || stop "not every file of $tag was downloaded"
python3 -IB "$here/update_text.py" write "$tmp/release" "$repo" "$tag" "$commit" "$time" "$tmp/work" > "$tmp/work/beside" || stop "nothing is signed"
# the packages are held against the source of their own commit, whatever is checked out here
source=$tmp/source
# its files are only read: no setting of this computer may start a hook or a filter for them, and a link in them is a plain file
plain() { GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1 git -c core.hooksPath=/dev/null "$@"; }
{ plain clone -q -s --no-checkout -c core.symlinks=false "$root" "$source" && plain -C "$source" checkout -q --detach "$commit"; } || stop "the source of $commit cannot be checked out"
name=MS2Godot-${tag#*-}
check() { python3 -IB "$here/package-check.py" --platform "$1" --package --repo "$source" "${@:2}" || stop "nothing is signed: $1 does not pass the package check"; }
check linux "$tmp/release/$name-linux-x86_64.tar.xz"
check windows "$tmp/release/$name-windows-x86_64.zip"
if [ -f "$tmp/release/$name-android-arm64.apk" ]; then check android "$tmp/release/$name-android-arm64.apk"; fi
# a build with the test hooks takes a key from its environment: it is for our tests, never for players
for p in linux windows; do
    python3 -IB "$root/tools/hooks/scan-assembly.py" --quiet --repo "$source" "$tmp/work/$p.dll" || stop "nothing is signed: the $p game has test hooks"
done

# the keys the released game itself has
if [ -n "$public" ]; then
    public=("$public")
else
    git -C "$root" show "$commit:src/Ms2.Formats/Update/UpdateKeys.cs" > "$tmp/work/UpdateKeys.cs" || stop "the game of $tag has no keys"
    python3 -IB "$here/update_text.py" keys "$tmp/work/UpdateKeys.cs" "$tmp/work" || stop "the game of $tag has no keys"
    public=("$tmp/work/key-1.pem" "$tmp/work/key-2.pem")
fi
# the last words before the key is used: above the lines of the package checks nobody would see them
cat "$tmp/work/beside"
openssl dgst -sha256 -sign "$key" -out "$tmp/work/signature" "$tmp/work/body" 2> /dev/null || stop "openssl cannot sign with this key"
signed=$tmp/work/MS2Godot-update.txt
{ cat "$tmp/work/body"; printf 'signature %s\n' "$(base64 -w 0 "$tmp/work/signature")"; } > "$signed"
python3 -IB "$here/update_text.py" check "$signed" "$repo" "$tag" "${public[@]}" || stop "nothing is uploaded: the game would refuse this signature"
cat "$signed"
if [ "$dry" = 1 ]; then echo "sign-update.sh: dry run, nothing is uploaded"; exit 0; fi
# without --clobber: gh refuses when somebody was faster
gh release upload "$tag" "$signed" --repo "$repo" || stop "the upload failed: look at the release, and start again if it has no MS2Godot-update.txt"
echo "sign-update.sh: $tag is signed"
