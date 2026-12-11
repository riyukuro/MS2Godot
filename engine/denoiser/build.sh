#!/bin/bash
# Builds an optional path tracing denoiser plugin for the patched engine (engine/patches, the plugin interface is
# engine/denoiser/pt_denoiser_api.h). The engine loads <executable dir>/denoiser/pt_denoiser.so (.dll on Windows) at start
# when path tracing is on and runs unchanged without it. Nothing built here is part of the repository or a release.
#
#   engine/denoiser/build.sh --mock [--out <dir>]
#
#   --mock            the mock plugin (engine/denoiser/mock): copies the colour to the output; for tests
#   --out <dir>       where the plugin goes (default: engine/denoiser/out, ignored by git)
#
# Environment: CC (default cc), PLATFORM linuxbsd (default) or windows. Windows: the mock builds with MinGW-w64
# (x86_64-w64-mingw32-gcc).
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
what=
out="$here/out"
while [ $# -gt 0 ]; do
    case "$1" in
        --mock) what=mock; shift ;;
        --out) out=${2:?--out needs a folder}; shift 2 ;;
        *) echo "build.sh: unknown option $1" >&2; exit 2 ;;
    esac
done
[ -n "$what" ] || { echo "usage: engine/denoiser/build.sh --mock [--out <dir>]" >&2; exit 2; }
platform=${PLATFORM:-linuxbsd}
case "$platform" in
    linuxbsd) cc=${CC:-cc}; lib=pt_denoiser.so; link=(-shared -fPIC -fvisibility=hidden) ;;
    windows) cc=${CC:-x86_64-w64-mingw32-gcc}; lib=pt_denoiser.dll; link=(-shared -static-libgcc) ;;
    *) echo "build.sh: unknown PLATFORM $platform" >&2; exit 2 ;;
esac
mkdir -p "$out"
case "$what" in
    mock)
        "$cc" -std=c99 -O2 -Wall -Wextra -Werror "${link[@]}" -o "$out/$lib" "$here/mock/pt_denoiser_mock.c"
        ;;
esac
echo "built $out/$lib: copy the contents of $out into a folder named denoiser next to the game executable"
