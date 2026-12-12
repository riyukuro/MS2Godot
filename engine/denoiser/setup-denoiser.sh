#!/bin/bash
# One-command setup of the optional DLSS Ray Reconstruction denoiser plugin (docs/dlss-ray-reconstruction.md).
#
#   setup-denoiser.sh [--game-dir <dir>] [--accept-nvidia-licence]
#   setup-denoiser.sh --uninstall [--game-dir <dir>]
#
# What it does, in this order, and it stops at the first thing that is not right:
#   1. checks the graphics card and driver (an NVIDIA RTX card, driver 580 or newer) before anything is downloaded;
#   2. checks for a C++ compiler and the Vulkan headers (names the packages of your distribution when they are missing);
#   3. downloads NVIDIA's LICENSE.txt of the DLSS SDK (github.com/NVIDIA/DLSS) and shows it; nothing else is downloaded
#      until you type "yes". --accept-nvidia-licence skips the question, for your own automation only;
#   4. downloads the SDK files the build needs (about 50 MB) from NVIDIA's repository and checks every file against the
#      SHA-256 in sdk-pin.txt next to this script;
#   5. builds the plugin (build.sh) and installs pt_denoiser.so and NVIDIA's Ray Reconstruction model library into
#      <game dir>/denoiser.
# This project distributes no NVIDIA file: the SDK is downloaded and the plugin built here, on your machine, under your own
# agreement with NVIDIA. The plugin you build is for your own install; do not share it.
# --uninstall removes exactly the files this script installed and the folder it keeps its download and build in.
# Running it again is safe: files that are already downloaded and match their SHA-256 are not fetched again.
#
# Game dir: the folder of the game executable (MS2Godot.x86_64); by default the folder above this script's folder.
# Download and build folder: <user data>/denoiser-setup (the game's user folder, ~/.local/share/godot/app_userdata/MS2Godot).
#
# Test hooks (the self-test, tools/release/test_setup_denoiser.py; not for players): MS2_SETUP_GPU_LIST (a file of
# "name, driver" lines instead of nvidia-smi), MS2_SETUP_BASE_URL (where the pinned files are fetched from),
# MS2_SETUP_PIN (the pin file), MS2_SETUP_DATA_DIR, MS2_SETUP_SKIP_TOOLCHAIN_CHECK=1, MS2_SETUP_ANY_DIR=1 (a game folder
# without the executable).
set -uo pipefail

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
# NVIDIA's DLSS-RR Integration Guide (doc/DLSS-RR Integration Guide.pdf in the pinned SDK commit, "Getting Started"): "At a
# minimum for running latest DLSS Ray Reconstruction (DLSS 4.5+), you must have NVIDIA driver that is version 580.00 or
# above." (The guide adds that the Linux driver no longer has a strict minimum the SDK can query; the plugin still asks NGX.)
MIN_DRIVER=580
game_dir=
accept=0
uninstall=0
while [ $# -gt 0 ]; do
    case "$1" in
        --game-dir) [ $# -ge 2 ] || { echo "setup-denoiser: --game-dir needs a folder" >&2; exit 2; }; game_dir=$2; shift 2 ;;
        --accept-nvidia-licence) accept=1; shift ;;
        --uninstall) uninstall=1; shift ;;
        -h|--help) sed -n '2,/^set -uo/p' "$0" | sed '$d' | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) echo "setup-denoiser: unknown option $1 (try --help)" >&2; exit 2 ;;
    esac
done

die() { echo "setup-denoiser: $*" >&2; exit 1; }

# --- where things are ------------------------------------------------------------------------------------------------
if [ -n "${MS2_SETUP_DATA_DIR:-}" ]; then
    work=$MS2_SETUP_DATA_DIR
else
    work=${XDG_DATA_HOME:-$HOME/.local/share}/godot/app_userdata/MS2Godot/denoiser-setup
fi
manifest=$work/installed.txt
pin=${MS2_SETUP_PIN:-$here/sdk-pin.txt}

# --- uninstall -------------------------------------------------------------------------------------------------------
if [ "$uninstall" = 1 ]; then
    if [ ! -f "$manifest" ]; then
        # a refused licence or a failed build leaves the download folder with its marker and no list of installed files
        if [ -f "$work/.made-by-setup-denoiser" ]; then
            rm -rf -- "$work" && echo "removed $work"
            echo "Uninstalled. This script had installed no plugin files."
            exit 0
        fi
        echo "Nothing to remove: this script has not installed anything for this user (no $manifest)."
        exit 0
    fi
    while IFS= read -r f; do
        [ -n "$f" ] || continue
        # "$f.tmp" is the half-written copy a Ctrl-C during the install can leave beside the target
        if [ -f "$f.tmp" ]; then rm -f -- "$f.tmp" && echo "removed $f.tmp"; fi
        if [ -f "$f" ]; then rm -f -- "$f" && echo "removed $f"; fi
        rmdir -- "$(dirname "$f")" 2>/dev/null && echo "removed $(dirname "$f")"
    done < "$manifest"
    # the download and build folder: only when it is the folder this script made (it holds the manifest and a marker)
    if [ -f "$work/.made-by-setup-denoiser" ]; then
        rm -rf -- "$work" && echo "removed $work"
    fi
    echo "Uninstalled. The plugin's own log folder in the game's user folder (denoiser) is left alone; delete it if you like."
    exit 0
fi

# --- the game folder (not needed to uninstall) ----------------------------------------------------------------------
if [ -z "$game_dir" ]; then
    game_dir=$(cd "$here/.." && pwd)
    [ -f "$game_dir/MS2Godot.x86_64" ] || [ "${MS2_SETUP_ANY_DIR:-}" = 1 ] || die "no MS2Godot.x86_64 in $game_dir: run this from the release package's denoiser-setup folder, or pass --game-dir <the folder of MS2Godot.x86_64>"
fi
[ -d "$game_dir" ] || die "$game_dir is not a folder"
game_dir=$(cd "$game_dir" && pwd)
[ -f "$game_dir/MS2Godot.x86_64" ] || [ "${MS2_SETUP_ANY_DIR:-}" = 1 ] || die "no MS2Godot.x86_64 in $game_dir: the game never loads a denoiser folder from there. Pass --game-dir <the folder of MS2Godot.x86_64>"

# --- 1. card and driver ----------------------------------------------------------------------------------------------
gpus=
if [ -n "${MS2_SETUP_GPU_LIST:-}" ]; then
    [ -f "$MS2_SETUP_GPU_LIST" ] || die "MS2_SETUP_GPU_LIST: no such file"
    gpus=$(cat "$MS2_SETUP_GPU_LIST")
elif command -v nvidia-smi >/dev/null 2>&1; then
    gpus=$(nvidia-smi --query-gpu=name,driver_version --format=csv,noheader 2>/dev/null) || gpus=
elif command -v vulkaninfo >/dev/null 2>&1; then
    drv=$(sed -n 's/.*Kernel Module  *\([0-9][0-9.]*\).*/\1/p' /proc/driver/nvidia/version 2>/dev/null | head -n 1)
    gpus=$(vulkaninfo --summary 2>/dev/null | sed -n 's/^ *deviceName *= *\(.*NVIDIA.*\)$/\1/p' | sed "s/\$/, ${drv:-0}/")
fi
[ -n "$gpus" ] || die "no NVIDIA graphics card found (nvidia-smi lists none). Ray Reconstruction needs an NVIDIA RTX card with NVIDIA's own driver."
found_rtx=0; found_old=
while IFS= read -r line; do
    [ -n "$line" ] || continue
    name=${line%,*}; drv=${line##*,}
    name=$(echo "$name" | sed 's/^ *//;s/ *$//'); drv=$(echo "$drv" | sed 's/^ *//;s/ *$//')
    echo "graphics card: $name, driver $drv"
    if echo "$name" | grep -Eiq '(^|[^A-Za-z])RTX([^A-Za-z]|$)'; then
        major=${drv%%.*}
        if [[ "$major" =~ ^[0-9]+$ ]] && [ "$major" -ge "$MIN_DRIVER" ]; then found_rtx=1; break; fi
        found_old="$name (driver $drv)"
    fi
done <<< "$gpus"
if [ "$found_rtx" != 1 ]; then
    if [ -n "$found_old" ]; then
        die "the NVIDIA driver of $found_old is too old: Ray Reconstruction needs driver $MIN_DRIVER or newer. Update the NVIDIA driver and run this again."
    fi
    die "no NVIDIA RTX card found. Ray Reconstruction runs only on GeForce RTX / NVIDIA RTX cards. Nothing was downloaded."
fi

# --- 2. compiler and Vulkan headers ----------------------------------------------------------------------------------
cxx=${CXX:-c++}
if [ "${MS2_SETUP_SKIP_TOOLCHAIN_CHECK:-0}" != 1 ]; then
    id=; like=
    if [ -f /etc/os-release ]; then id=$(. /etc/os-release; echo "${ID:-}"); like=$(. /etc/os-release; echo "${ID_LIKE:-}"); fi
    case " $id $like " in
        *" arch "*|*" cachyos "*|*" manjaro "*) pk_cxx="gcc"; pk_vk="vulkan-headers"; inst="sudo pacman -S gcc vulkan-headers" ;;
        *" debian "*|*" ubuntu "*) pk_cxx="g++"; pk_vk="libvulkan-dev"; inst="sudo apt install g++ libvulkan-dev" ;;
        *" fedora "*|*" rhel "*) pk_cxx="gcc-c++"; pk_vk="vulkan-headers"; inst="sudo dnf install gcc-c++ vulkan-headers" ;;
        *" suse "*|*" opensuse "*) pk_cxx="gcc-c++"; pk_vk="vulkan-headers"; inst="sudo zypper install gcc-c++ vulkan-headers" ;;
        *) pk_cxx="g++ (or clang)"; pk_vk="the Vulkan headers (vulkan-headers / libvulkan-dev)"; inst="use your distribution's package manager" ;;
    esac
    command -v "$cxx" >/dev/null 2>&1 || die "no C++ compiler ($cxx). Install $pk_cxx and $pk_vk: $inst"
    vkinc=
    if ! echo '#include <vulkan/vulkan.h>' | "$cxx" -x c++ -fsyntax-only - >/dev/null 2>&1; then
        if [ -n "${VULKAN_SDK:-}" ] && [ -f "$VULKAN_SDK/include/vulkan/vulkan.h" ]; then
            vkinc=$VULKAN_SDK/include
        else
            die "the Vulkan headers (vulkan/vulkan.h) are missing. Install $pk_vk: $inst"
        fi
    fi
fi

# --- pins ------------------------------------------------------------------------------------------------------------
[ -f "$pin" ] || die "missing $pin (the file that names the SDK files and their SHA-256 sums)"
commit=$(sed -n 's/^commit  *//p' "$pin" | head -n 1)
version=$(sed -n 's/^version  *//p' "$pin" | head -n 1)
repo=$(sed -n 's/^repo  *//p' "$pin" | head -n 1)
base=${MS2_SETUP_BASE_URL:-https://raw.githubusercontent.com/$repo/$commit}
sdk=$work/sdk
mkdir -p "$work" || die "cannot make $work"
touch "$work/.made-by-setup-denoiser" || die "cannot write $work"

# fetch <platform-and-path line> : download one pinned file unless it is there and matches, then check it
fetch() {
    local sum=$1 path=$2 dest="$sdk/$2" got
    if [ -f "$dest" ] && [ "$(sha256sum "$dest" | cut -d' ' -f1)" = "$sum" ]; then return 0; fi
    mkdir -p "$(dirname "$dest")"
    echo "downloading $path"
    if command -v curl >/dev/null 2>&1; then
        curl -fL --retry 2 --progress-bar -o "$dest.part" "$base/$path" || { rm -f -- "$dest.part"; die "download failed: $base/$path"; }
    elif command -v wget >/dev/null 2>&1; then
        wget -q --show-progress -O "$dest.part" "$base/$path" || { rm -f -- "$dest.part"; die "download failed: $base/$path"; }
    else
        die "neither curl nor wget is installed"
    fi
    got=$(sha256sum "$dest.part" | cut -d' ' -f1)
    if [ "$got" != "$sum" ]; then
        rm -f -- "$dest.part"
        die "SHA-256 of $path does not match the pinned value (got $got, expected $sum). Nothing was built. NVIDIA may have changed the file: report this to the MS2Godot project."
    fi
    mv -f -- "$dest.part" "$dest"
}

# --- 3. licence ------------------------------------------------------------------------------------------------------
lic_sum=$(awk '$3=="LICENSE.txt"{print $1}' "$pin")
[ -n "$lic_sum" ] || die "$pin has no LICENSE.txt line"
fetch "$lic_sum" LICENSE.txt
echo
echo "The NVIDIA DLSS SDK $version comes under NVIDIA's licence, below. It is your own agreement with NVIDIA."
echo "Nothing else of NVIDIA's is downloaded until you accept it."
echo
if [ -t 1 ] && command -v less >/dev/null 2>&1; then less "$sdk/LICENSE.txt"; else cat "$sdk/LICENSE.txt"; fi
echo
if [ "$accept" = 1 ]; then
    echo "NVIDIA licence accepted with --accept-nvidia-licence."
else
    printf 'Do you accept the NVIDIA licence above? Type yes to download the SDK and build the plugin: '
    answer=
    read -r answer || true
    if [ "$answer" != yes ]; then
        echo
        die "the NVIDIA licence was not accepted; nothing was downloaded or built. (Run again and type yes to accept.)"
    fi
fi

# --- 4. SDK files ----------------------------------------------------------------------------------------------------
while read -r sum plat path; do
    case "$sum" in ''|'#'*|repo|commit|version) continue ;; esac
    case "$plat" in all|linux) ;; *) continue ;; esac
    [ "$path" = LICENSE.txt ] && continue
    fetch "$sum" "$path"
done < "$pin"

# --- 5. build and install --------------------------------------------------------------------------------------------
out=$work/out
rm -rf -- "$out"
echo "building the plugin..."
args=(--ngx-sdk "$sdk" --out "$out")
[ -z "${vkinc:-}" ] || args+=(--vulkan-include "$vkinc")
CXX=$cxx bash "$here/build.sh" "${args[@]}" > >(grep -v '^built ') || die "the build failed (see the compiler output above)"
[ -f "$out/pt_denoiser.so" ] || die "the build made no pt_denoiser.so"

mkdir -p "$game_dir/denoiser" || die "cannot make $game_dir/denoiser"
# the manifest lists every file this script installed, for every game folder it was run on (earlier entries are kept).
# A file is listed before it is copied, so a copy that stops half way is still removed by --uninstall.
[ -f "$manifest" ] || : > "$manifest" || die "cannot write $manifest"
for f in "$out"/*; do
    [ -f "$f" ] || continue
    dest=$game_dir/denoiser/$(basename "$f")
    grep -qxF -- "$dest" "$manifest" || echo "$dest" >> "$manifest" || die "cannot write $manifest"
    [ -e "$dest" ] && echo "replacing $dest"
    # copy beside the target and rename, so a running game's mapped library is not truncated in place
    cp -f -- "$f" "$dest.tmp" && mv -f -- "$dest.tmp" "$dest" || { rm -f -- "$dest.tmp"; die "cannot copy to $dest"; }
done
echo
echo "Installed into $game_dir/denoiser:"
for f in "$out"/*; do [ -f "$f" ] && echo "  $game_dir/denoiser/$(basename "$f")"; done
cat <<EOF

Start the game, turn on Options > Experimental > Path tracing, and look in the game log
(~/.local/share/godot/app_userdata/MS2Godot/logs/godot.log) for the line
    Path tracing denoiser plugin ready: DLSS Ray Reconstruction
Options > Experimental then shows the two Ray Reconstruction rows after a start with path tracing on.
A line that says the plugin is not used names the reason.

To remove it: run this script again with --uninstall (or delete the folder $game_dir/denoiser).
EOF
