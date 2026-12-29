#!/bin/bash
# Unpacks a .zip with whatever the computer has, so that nobody has to install a program for it:
#
#   engine/unpack-zip.sh <archive.zip> <dir>
#
# In this order: unzip; 7-Zip (on the PATH, or installed in its usual folder on Windows); the tar.exe Windows 10 and 11
# come with; PowerShell; Python. The next one is tried when one fails. Files that are there already are replaced.
# Exit code: 0 when it is unpacked, 1 when nothing could unpack it, 2 for a wrong call.
#
# Environment:
#   MS2_UNZIP_WITH   only this way: unzip, 7z, tar, powershell or python (for the tests)
set -uo pipefail

[ $# -eq 2 ] && [ -f "$1" ] || { echo "usage: engine/unpack-zip.sh <archive.zip> <dir>" >&2; exit 2; }
mkdir -p "$2" || exit 2
zip=$(cd "$(dirname "$1")" && pwd)/$(basename "$1")
dir=$(cd "$2" && pwd)
# programs of Windows take C:/... and not Git Bash's /c/...
if command -v cygpath > /dev/null; then zip=$(cygpath -m "$zip") dir=$(cygpath -m "$dir"); fi
# a folder Windows names (C:\Windows) as this shell writes it; nothing elsewhere
folder() { [ -n "$1" ] && command -v cygpath > /dev/null && cygpath -u "$1"; }

# the first of these programs that is there
first() { local p; for p in "$@"; do command -v "$p" 2> /dev/null && return; done; return 1; }

with_unzip() { local p; p=$(first unzip) || return 127; "$p" -q -o "$zip" -d "$dir"; }
with_7z() {
    local p
    p=$(first 7z 7zz 7za "$(folder "${PROGRAMFILES:-}")/7-Zip/7z.exe" "$(folder "${ProgramW6432:-}")/7-Zip/7z.exe") || return 127
    "$p" x -y -bd -o"$dir" "$zip" > /dev/null
}
# Git Bash's own tar is GNU tar, which reads no .zip
with_tar() { local p; p=$(first bsdtar "$(folder "${SYSTEMROOT:-}")/System32/tar.exe") || return 127; "$p" -xf "$zip" -C "$dir"; }
with_powershell() {
    local p
    p=$(first powershell.exe "$(folder "${SYSTEMROOT:-}")/System32/WindowsPowerShell/v1.0/powershell.exe" pwsh) || return 127
    MS2_ZIP=$zip MS2_DIR=$dir "$p" -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \
        '$ErrorActionPreference = "Stop"; $ProgressPreference = "SilentlyContinue"; try { Expand-Archive -LiteralPath $env:MS2_ZIP -DestinationPath $env:MS2_DIR -Force } catch { [Console]::Error.WriteLine($_); exit 1 }'
}
# "python3" may be the Windows store's stand-in, which only prints a hint
with_python() {
    local p
    for p in python3 python py; do
        "$p" -I -c '' 2> /dev/null || continue
        "$p" -I -c 'import sys, zipfile; zipfile.ZipFile(sys.argv[1]).extractall(sys.argv[2])' "$zip" "$dir"
        return
    done
    return 127
}

tried=
for way in ${MS2_UNZIP_WITH:-unzip 7z tar powershell python}; do
    case "$way" in unzip|7z|tar|powershell|python) ;; *) echo "unpack-zip.sh: MS2_UNZIP_WITH: no way is called $way" >&2; exit 2 ;; esac
    "with_$way"
    rc=$?
    [ "$rc" != 0 ] || exit 0
    [ "$rc" = 127 ] || { tried="$tried $way"; echo "unpack-zip.sh: $way could not unpack $(basename "$zip") (rc $rc)" >&2; }
done
if [ -n "$tried" ]; then echo "unpack-zip.sh: $(basename "$zip") does not unpack: the file is damaged or the disk is full (tried:$tried)" >&2
else echo "unpack-zip.sh: nothing here can unpack a .zip: install unzip or 7-Zip" >&2; fi
exit 1
