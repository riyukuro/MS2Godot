#!/bin/bash
# The Android version code of a commit: the number of commits in its history, itself included.
#
#   tools/release/version-code.sh [commit]      (default: HEAD)
#
# Android takes an update only when its code is not lower than the installed one's. main only moves forward, and a commit has always
# more history than any commit it comes after, so each publish has a higher code than the one before, and the same commit has the
# same code everywhere. The count along the first parents would not do: it falls when main moves to a merge made on a
# branch. A build of a branch follows the same rule; its code can be above that of the next publish until the branch is merged.
# Needs the whole history: a shallow clone would count what it has.
set -euo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
[ "$(git -C "$root" rev-parse --is-shallow-repository)" = false ] || { echo "version-code.sh: a shallow clone; fetch the whole history" >&2; exit 1; }
git -C "$root" rev-list --count "${1:-HEAD}" --
