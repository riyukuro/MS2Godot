#!/bin/bash
# Builds an optional path tracing denoiser plugin for the patched engine (engine/patches, the plugin interface is
# engine/denoiser/pt_denoiser_api.h). The engine loads <executable dir>/denoiser/pt_denoiser.so (.dll on Windows) at start
# when path tracing is on and runs unchanged without it. Nothing built here is part of the repository or a release.
#
#   engine/denoiser/build.sh --mock [--out <dir>]
#   engine/denoiser/build.sh --ngx-sdk <DLSS SDK folder> [--vulkan-include <dir>] [--out <dir>]
#
#   --mock            the mock plugin (engine/denoiser/mock): copies the colour to the output; for tests
#   --ngx-sdk <dir>   DLSS Ray Reconstruction (engine/denoiser/ngx) against the NVIDIA DLSS SDK you downloaded
#                     (github.com/NVIDIA/DLSS, its licence is your own agreement with NVIDIA); see
#                     docs/dlss-ray-reconstruction.md. Also copies the SDK's DLSS-RR model library next to the plugin.
#   --vulkan-include  folder holding vulkan/vulkan.h (default: the system's)
#   --out <dir>       where the plugin goes (default: engine/denoiser/out, ignored by git)
#
# Environment: CC/CXX (default cc/c++), PLATFORM linuxbsd (default) or windows. Windows: the mock builds with
# MinGW-w64 (x86_64-w64-mingw32-gcc); the NGX plugin needs MSVC (run from an x64 Developer Command Prompt with
# Git Bash, CXX=cl) because the SDK ships MSVC libraries.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
what=
out="$here/out"
sdk=
vulkan_include=
while [ $# -gt 0 ]; do
    case "$1" in
        --mock) what=mock; shift ;;
        --ngx-sdk) what=ngx; sdk=${2:?--ngx-sdk needs the DLSS SDK folder}; shift 2 ;;
        --vulkan-include) vulkan_include=${2:?--vulkan-include needs a folder}; shift 2 ;;
        --out) out=${2:?--out needs a folder}; shift 2 ;;
        *) echo "build.sh: unknown option $1" >&2; exit 2 ;;
    esac
done
[ -n "$what" ] || { echo "usage: engine/denoiser/build.sh --mock | --ngx-sdk <dir> [--vulkan-include <dir>] [--out <dir>]" >&2; exit 2; }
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
    ngx)
        [ -f "$sdk/include/nvsdk_ngx_helpers_dlssd_vk.h" ] || { echo "build.sh: $sdk is not the DLSS SDK (no include/nvsdk_ngx_helpers_dlssd_vk.h)" >&2; exit 2; }
        inc=(-I "$sdk/include")
        [ -z "$vulkan_include" ] || inc+=(-I "$vulkan_include")
        case "$platform" in
            linuxbsd)
                ngx_lib="$sdk/lib/Linux_x86_64/libnvsdk_ngx.a"
                [ -f "$ngx_lib" ] || { echo "build.sh: missing $ngx_lib" >&2; exit 2; }
                "${CXX:-c++}" -std=c++17 -O2 -Wall -Wextra -Wno-unused-parameter -Wno-missing-field-initializers \
                    -shared -fPIC -fvisibility=hidden "${inc[@]}" -o "$out/$lib" "$here/ngx/pt_denoiser_ngx.cpp" \
                    "$ngx_lib" -ldl -Wl,--exclude-libs,ALL -Wl,-z,defs
                model=$(ls "$sdk"/lib/Linux_x86_64/rel/libnvidia-ngx-dlssd.so.* 2>/dev/null | head -n 1)
                ;;
            windows)
                ngx_lib="$sdk/lib/Windows_x86_64/x64/nvsdk_ngx_s.lib"
                [ -f "$ngx_lib" ] || { echo "build.sh: missing $ngx_lib" >&2; exit 2; }
                winc=("/I$sdk/include")
                [ -z "$vulkan_include" ] || winc+=("/I$vulkan_include")
                "${CXX:-cl}" /nologo /std:c++17 /O2 /EHsc /MT /LD "${winc[@]}" "$here/ngx/pt_denoiser_ngx.cpp" \
                    "/Fe$out/$lib" "/Fo$out/" /link "$ngx_lib"
                model="$sdk/lib/Windows_x86_64/rel/nvngx_dlssd.dll"
                ;;
        esac
        if [ -n "${model:-}" ] && [ -f "$model" ]; then
            cp -f "$model" "$out/"
            echo "copied the DLSS-RR model library $(basename "$model") next to the plugin"
        else
            echo "build.sh: no DLSS-RR model library found in the SDK; the driver's copy will be used if it has one" >&2
        fi
        ;;
esac
echo "built $out/$lib: copy the contents of $out into a folder named denoiser next to the game executable"
