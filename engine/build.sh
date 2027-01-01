#!/bin/bash
# Builds our Godot 4.8-stable (mono), the commit of our fork that engine/source.txt names: Godot's release with the fixes of the
# separate render thread model (docs/render-thread.md), the path tracer (raster unchanged while it is off) and what
# docs/engine-changes.md lists. Same scons options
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
#   GLUE_DIR         windows only: the C# glue made by the Linux editor (GodotSharp/Generated, GodotSharpEditor/Generated
#                    and extension_api.json below it). Without it the glue already in the work dir is used.
#   MS2_ENGINE_SRC   a checkout of the fork to build as it stands, with its local changes, in place of the commit in
#                    engine/source.txt; nothing is fetched, and the outputs go to its bin folder
#
# <work dir> gets the source (godot/, the commit fetched from our fork) and the outputs in godot/bin:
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
# GODOT_VERSION_STATUS is the release's own (version.py says stable: version 4.8.stable.mono, GodotSharp 4.8.0); set here so a
# status left in the environment cannot rename the build.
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
# The source is fetched by commit, not by tag, so a moved tag cannot change what is built. The version hash names this commit.
source_field() { awk -v f="$1" '$1 == f { print $2 }' "$here/source.txt"; }
repository=$(source_field repository) commit=$(source_field commit) start=$(source_field start)
[[ -n "$repository" && "$commit" =~ ^[0-9a-f]{40}$ && "$start" =~ ^[0-9a-f]{40}$ ]] ||
    { echo "build.sh: engine/source.txt needs a repository and the full hashes of commit and start" >&2; exit 2; }
if [ -n "${MS2_ENGINE_SRC:-}" ]; then
    src=$(cd "$MS2_ENGINE_SRC" && pwd)
    cd "$src"
    [ -f SConstruct ] && [ -f version.py ] || { echo "build.sh: MS2_ENGINE_SRC=$src is no Godot source" >&2; exit 2; }
    echo "build.sh: $src at $(git rev-parse HEAD), $(git status --porcelain --untracked-files=no | wc -l) files with local changes"
else
    src="$work/godot"
    [ -d "$src/.git" ] || git init -q "$src"
    cd "$src"
    for c in "$start" "$commit"; do    # start: what our changes are compared with
        git cat-file -e "$c^{commit}" 2> /dev/null || git fetch -q --depth 1 "$repository" "$c"
    done
    changed=$(git status --porcelain --untracked-files=no)
    [ -z "$changed" ] || { echo "build.sh: $src has local changes; build your own work with MS2_ENGINE_SRC" >&2; exit 1; }
    [ "$(git rev-parse -q --verify HEAD || true)" = "$commit" ] || git checkout -q --detach "$commit"
    echo "build.sh: $repository $(source_field tag) $commit"
fi
python3 -I "$here/check-notices.py" "$src" "$start"
# the plugins are built with the header here, the engine with its own
python3 -I -c 'import filecmp, sys; sys.exit(not filecmp.cmp(sys.argv[1], sys.argv[2], False))' \
    "$here/denoiser/pt_denoiser_api.h" servers/rendering/pt_denoiser_api.h ||
    { echo "build.sh: engine/denoiser/pt_denoiser_api.h is not the engine's" >&2; exit 1; }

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
    # The C# glue is generated by our own Linux editor. The path tracer adds API on top of stock 4.8-stable and
    # change none of it (RTProceduralInstance3D, path tracing properties of Environment and Viewport, RenderingServer
    # methods), so the game still builds against the stock Godot.NET.Sdk 4.8.0 packages, which leave the
    # additions out. An export takes the GodotSharp.dll built here instead (bin/GodotSharp/Api/Release;
    # engine/godotsharp.targets): the C# half of patch 0096 is only in it. A Windows editor
    # cannot run here, so the Windows build takes the Linux editor's glue, as the official builds do.
    glue=modules/mono/glue/GodotSharp
    if [ "$platform" = linuxbsd ]; then
        bin/godot.linuxbsd.editor.x86_64.mono --headless --generate-mono-glue modules/mono/glue
        # what this editor knows, for the check below; it goes to the Windows build with the glue
        (cd "$glue" && rm -f extension_api.json && "$src/bin/godot.linuxbsd.editor.x86_64.mono" --headless --dump-extension-api)
    elif [ -n "${GLUE_DIR:-}" ]; then
        cp -rT "$GLUE_DIR/GodotSharp/Generated" "$glue/GodotSharp/Generated"
        cp -rT "$GLUE_DIR/GodotSharpEditor/Generated" "$glue/GodotSharpEditor/Generated"
        cp "$GLUE_DIR/extension_api.json" "$glue/extension_api.json"
    fi
    [ -d "$glue/GodotSharp/Generated" ] && [ -d "$glue/GodotSharpEditor/Generated" ] ||
        { echo "build.sh: no C# glue; build PLATFORM=linuxbsd first or set GLUE_DIR" >&2; exit 1; }
    ./modules/mono/build_scripts/build_assemblies.py --godot-output-dir=./bin --godot-platform="$platform"
    for c in Debug Release; do python3 -I "$here/check-sharp.py" "$glue/extension_api.json" "bin/GodotSharp/Api/$c" AudioStreamMPEGFrames; done
fi
if [ "$what" = templates ] || [ "$what" = all ]; then
    for t in "${templates[@]}"; do
        scons_run target="$t"
    done
fi
ls -la bin/godot."$platform".*
