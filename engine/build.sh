#!/bin/bash
# Builds Godot 4.8-stable (mono) with the patches in engine/patches: the separate render thread model fixes
# (docs/render-thread.md, 0001-0006) and the path tracer (0007 on; raster unchanged while it is off). Same scons options
# as the official .NET editor and export templates (godotengine/godot-build-scripts: build-linux/build.sh and
# build-windows/build.sh: production=yes, debug symbols in separate files, AccessKit, module_mono_enabled=yes;
# Windows also ANGLE and Direct3D 12). The compiler is the one on
# the build machine, not the official build SDK. This one script is used on a desktop and in .github/workflows/engine.yml.
#
#   engine/build.sh <work dir> [editor|glue|templates|all]   (default: all)
#
# Environment:
#   PLATFORM         linuxbsd (default), windows (cross-built on Linux with MinGW-w64, as the official builds are) or android
#                    (export templates only: the editor and the C# glue are the Linux build's)
#   ANDROID_SDK      android only: the folder engine/android-sdk.sh <folder> build has filled (default: <work dir>/android-sdk,
#                    filled here when it is missing); ANDROID_ARCHS the processors (default: arm64; x86_64 is for emulators)
#   TEMPLATES        export templates to build (default: "template_release template_debug")
#   JOBS             scons -j (default: number of cores)
#   SCONS_CACHE_DIR  scons cache directory (default: none); SCONS_CACHE_LIMIT its size in GiB (default: 4)
#   GLUE_DIR         windows only: the C# glue made by the Linux editor (GodotSharp/Generated and
#                    GodotSharpEditor/Generated below it). Without it the glue already in the work dir is used.
#
# <work dir> gets the Godot source (godot/, the release's commit fetched from godotengine/godot) and the outputs in godot/bin:
#   linuxbsd: godot.linuxbsd.editor.x86_64.mono (+ GodotSharp/ next to it), godot.linuxbsd.template_release.x86_64.mono,
#             godot.linuxbsd.template_debug.x86_64.mono
#   android:  android_release.apk, android_debug.apk (the .NET templates), and the libraries with their debug symbols in
#             platform/android/java/lib/libs/<release|debug>/<abi>/libgodot_android.so of the source
#   windows:  godot.windows.editor.x86_64.mono.exe (+ .console.exe, GodotSharp/), godot.windows.template_*.x86_64.mono.exe
# Needs: git, python3 with the zstandard module (pip install zstandard; Python 3.14+ has it built in), scons 4 (pip install scons),
# a C++ toolchain, the .NET 10 SDK (GodotSharp 4.8 targets net10.0), the X11/Wayland/ALSA/Pulse/udev development
# headers Godot's Linux build needs; for windows a UCRT MinGW-w64 (posix threads) with gendef and dlltool, its tools named
# x86_64-w64-mingw32-* on PATH or under $MINGW_PREFIX/bin: the prebuilt ANGLE of 4.8 does not link with an msvcrt one such
# as Ubuntu 24.04's or Fedora's mingw64-* (engine.yml uses Fedora 43's ucrt64-* toolchain).
# The full LTO link of the editor needs about 16 GB of RAM.
set -euo pipefail

here=$(cd "$(dirname "$0")" && pwd)
work=${1:?usage: engine/build.sh <work dir> [editor|glue|templates|all]}
what=${2:-all}
platform=${PLATFORM:-linuxbsd}
read -r -a templates <<< "${TEMPLATES:-template_release template_debug}"
# The release and the godotengine/godot commit its tag names. The source is fetched by commit, not by tag, so a moved
# tag cannot change what is built. GODOT_VERSION_STATUS is the release's own (version.py says stable: version
# 4.8.stable.mono, GodotSharp 4.8.0); set here so a status left in the environment cannot rename the build.
tag=4.8-stable
tag_commit=6b1d9928daae3867beddb1110a99468b4b09cf34
export GODOT_VERSION_STATUS=stable
# The C# assemblies build in processes of their own: no shared compiler server, MSBuild node or MSBuild server left
# running from another build, which may see a different source tree (a build in a sandbox or another work dir) and
# then fails with CS2001 or waits on it forever.
export UseSharedCompilation=false MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0
jobs=${JOBS:-$(nproc)}
case "$what" in editor|glue|templates|all) ;; *) echo "build.sh: unknown step $what" >&2; exit 2 ;; esac
case "$platform" in linuxbsd|windows|android) ;; *) echo "build.sh: unknown PLATFORM $platform" >&2; exit 2 ;; esac
[ "$platform" != android ] || [ "$what" = templates ] || { echo "build.sh: PLATFORM=android builds templates only" >&2; exit 2; }

mkdir -p "$work"
work=$(cd "$work" && pwd)
src="$work/godot"
if [ ! -d "$src/.git" ]; then
    git init -q "$src"
    git -C "$src" remote add origin https://github.com/godotengine/godot.git
fi
cd "$src"
if ! git cat-file -e "$tag_commit^{commit}" 2> /dev/null; then
    git fetch -q --depth 1 origin "$tag_commit"
fi
base=$(git rev-parse "$tag_commit^{commit}")
[ "$base" = "$tag_commit" ] || { echo "build.sh: $tag is $base, expected $tag_commit" >&2; exit 1; }

# Apply the patches as commits on a local branch (the version hash then names the patched tree). The branch is made
# again from the tag whenever its changes differ from engine/patches, so an edited patch never builds a stale tree.
patch_ids() { git patch-id --stable | cut -d' ' -f1; }
want=$(cat "$here"/patches/*.patch | patch_ids)
have() { git log --reverse -p --format='commit %H' "$tag_commit"..ms2-patches | patch_ids; }
if ! git rev-parse -q --verify refs/heads/ms2-patches > /dev/null || [ "$(have)" != "$want" ]; then
    git checkout -q -B ms2-patches "$tag_commit"
    git -c user.name=build -c user.email=build@localhost -c commit.gpgsign=false am -q --committer-date-is-author-date \
        "$here"/patches/*.patch
fi
[ "$(git rev-parse --abbrev-ref HEAD)" = ms2-patches ] || git checkout -q ms2-patches
[ "$(have)" = "$want" ] || { echo "build.sh: ms2-patches does not match engine/patches" >&2; exit 1; }

# Prebuilt libraries as in the official builds, into bin/build_deps (LOCALAPPDATA unset: the scripts then use bin/):
# AccessKit (screen reader support) for both; ANGLE, the Direct3D 12 SDK and Mesa NIR for Windows (4.8 needs no WinRT headers).
deps() { env -u LOCALAPPDATA -u MSYSTEM python3 "misc/scripts/$1" "${@:2}"; }
[ "$platform" = android ] || [ -d bin/build_deps/accesskit ] || deps install_accesskit.py
if [ "$platform" = windows ]; then
    [ -d bin/build_deps/angle-x86_64-gcc ] || deps install_angle.py
    [ -d bin/build_deps/agility_sdk ] || deps install_d3d12_sdk_windows.py
fi

if [ "$platform" = android ]; then
    # every download of this build has its SHA-256 in engine/: the tools in android-sdk.txt, what Gradle loads from the Maven
    # repositories in gradle-verification.xml (gradle stops at a file that is not in it)
    tools=${ANDROID_SDK:-$work/android-sdk}
    "$here/android-sdk.sh" "$tools" build
    tools=$(cd "$tools" && pwd)
    export ANDROID_HOME=$tools/sdk JAVA_HOME=$tools/jdk PATH=$tools/jdk/bin:$PATH
    for abi in arm64-v8a armeabi-v7a x86 x86_64; do    # scons looks for all four
        mkdir -p "thirdparty/swappy-frame-pacing/$abi"
        cp "$tools/swappy/$abi/libswappy_static.a" "thirdparty/swappy-frame-pacing/$abi/"
    done
    cp "$here/gradle-verification.xml" platform/android/java/gradle/verification-metadata.xml
    read -r -a archs <<< "${ANDROID_ARCHS:-arm64}"
    # etcpak: textures the game converts on the phone (docs/android.md). The symbols stay in the library gradle strips a copy of
    opts=(platform=android production=yes debug_symbols=yes debug_paths_relative=yes module_mono_enabled=yes
          etcpak_export_templates=yes swappy=yes accesskit_sdk_path="$tools/accesskit")
    [ -n "${SCONS_CACHE_DIR:-}" ] && opts+=(cache_path="$SCONS_CACHE_DIR" cache_limit="${SCONS_CACHE_LIMIT:-4}")
    for t in "${templates[@]}"; do
        for a in "${archs[@]}"; do
            scons -j"$jobs" verbose=no warnings=no progress=no "${opts[@]}" arch="$a" target="$t"
        done
    done
    export GRADLE_USER_HOME=${GRADLE_USER_HOME:-$work/gradle}
    # Android 10 and newer (API 29), as Godot's own gradle builds with Vulkan: an exported APK keeps the number of its template, and
    # the template's own default (24, Android 7) lets phones install it that have no Vulkan 1.1
    (cd platform/android/java && "$tools/gradle/bin/gradle" --no-daemon --console=plain -Pexport_version_min_sdk=29 generateGodotMonoTemplates)
    for t in "${templates[@]}"; do
        n=${t#template_}
        mv "bin/android_mono${n^}.apk" "bin/android_$n.apk"
    done
    ls -la bin/android_*.apk
    exit 0
fi

opts=(platform="$platform" arch=x86_64 production=yes debug_symbols=yes separate_debug_symbols=yes
      debug_paths_relative=yes module_mono_enabled=yes)
[ "$platform" = windows ] && opts+=(use_mingw=yes d3d12=yes)
[ -n "${SCONS_CACHE_DIR:-}" ] && opts+=(cache_path="$SCONS_CACHE_DIR" cache_limit="${SCONS_CACHE_LIMIT:-4}")
scons_run() { scons -j"$jobs" verbose=no warnings=no progress=no redirect_build_objects=no "${opts[@]}" "$@"; }

if [ "$what" = editor ] || [ "$what" = all ]; then
    scons_run target=editor
fi
if [ "$what" = glue ] || [ "$what" = all ]; then
    # The C# glue is generated by the patched Linux editor. The path tracer patches add API on top of stock 4.8-stable and
    # change none of it (RTProceduralInstance3D, path tracing properties of Environment and Viewport, RenderingServer
    # methods), so the game still builds against the stock Godot.NET.Sdk 4.8.0 packages, which leave the
    # additions out. An export takes the GodotSharp.dll built here instead (bin/GodotSharp/Api/Release;
    # engine/godotsharp.targets): the C# half of patch 0096 is only in it. A Windows editor
    # cannot run here, so the Windows build takes the Linux editor's glue, as the official builds do.
    glue=modules/mono/glue/GodotSharp
    if [ "$platform" = linuxbsd ]; then
        bin/godot.linuxbsd.editor.x86_64.mono --headless --generate-mono-glue modules/mono/glue
    elif [ -n "${GLUE_DIR:-}" ]; then
        cp -rT "$GLUE_DIR/GodotSharp/Generated" "$glue/GodotSharp/Generated"
        cp -rT "$GLUE_DIR/GodotSharpEditor/Generated" "$glue/GodotSharpEditor/Generated"
    fi
    [ -d "$glue/GodotSharp/Generated" ] && [ -d "$glue/GodotSharpEditor/Generated" ] ||
        { echo "build.sh: no C# glue; build PLATFORM=linuxbsd first or set GLUE_DIR" >&2; exit 1; }
    ./modules/mono/build_scripts/build_assemblies.py --godot-output-dir=./bin --godot-platform="$platform"
fi
if [ "$what" = templates ] || [ "$what" = all ]; then
    for t in "${templates[@]}"; do
        scons_run target="$t"
    done
fi
ls -la bin/godot."$platform".*
