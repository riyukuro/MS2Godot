#!/bin/bash
# Exports the game for one platform with the engine release (engine/fetch.sh), as the client workflow does:
#
#   tools/release/export.sh <linux|windows|android> <engine dir> <out dir> [log dir]
#
# <engine dir> is what engine/fetch.sh unpacked (editor, release template, GodotSharp, ._sc_). The export preset of the
# platform gets the release template for the run (game/export_presets.cfg is put back afterwards), the C# project is built once
# (the import needs it), the editor imports the project and exports the release build into <out dir>, which must be empty or missing. The logs (Godot's, and the
# MSBuild log of the C# publish) go to <log dir> (default: <out dir>.logs). Fails when the import or the C# build failed, when
# the executable is missing, when the publish did not name the GC asked for (Satori unless MS2_GC=stock; docs/satori-gc.md), or
# when the C# library in <engine dir> was made for another engine build (engine/check-sharp.py), or when the GodotSharp.dll in the
# export is not the one of <engine dir> (godotsharp-check.py; engine/godotsharp.targets).
# Run the Windows export on Windows (Git Bash): the per-install UI code compiler the export ships (crossgen2/) is the
# one of the machine that exports.
#
# Android (docs/android.md): <engine dir> holds the Linux editor and the Android .NET template of the engine release
# (android_release.apk; android_debug.apk for a debug build), both from engine/fetch.sh or from engine/build.sh. The tools are the ones
# ANDROID_HOME and JAVA_HOME name (engine/android-sdk.sh); paths of an editor_data/editor_settings-4.8.tres that lead to
# such tools stay. The preset is tools/release/android-preset.cfg, added for the run. MS2_ANDROID_MODE=release (the client workflow)
# makes an APK without a signature, for tools/release/sign-apk.sh, or a signed one when the GODOT_ANDROID_KEYSTORE_RELEASE_* variables
# name a key; debug (default) signs with the debug keystore and keeps the test hooks. The APK holds the processors the template has.
# Its version name is the number in tools/release/version.txt at HEAD, its version code the number of commits in the history of HEAD
# (tools/release/version-code.sh),
# for every build: MS2_ANDROID_VERSION_CODE sets another. The game data is never in the APK (Settings.cs: the app's external files
# folder).
#
# An Android release export compiles its C# ahead of time (tools/android/aot; the NDK of engine/android-sdk.txt) and stops when that did not
# happen or the template's engine cannot use it; MS2_ANDROID_AOT=0 leaves it out.
# Environment: MS2_GC, MS2_SATORI_DIR (the Satori files, engine/satori/fetch.sh), passed on to the publish; MS2_ANDROID_MODE,
# MS2_ANDROID_VERSION_CODE.
set -uo pipefail
root=$(cd "$(dirname "$0")/../.." && pwd)
platform=${1:?usage: export.sh <linux|windows|android> <engine dir> <out dir> [log dir]}
mode=release
eng=$(cd "${2:?engine dir}" && pwd) || exit 2
out=${3:?out dir}
logs=${4:-$out.logs}
case "$platform" in
    linux) preset=Linux; section=preset.0; editor=godot.linuxbsd.editor.x86_64.mono; template=godot.linuxbsd.template_release.x86_64.mono; exe=MS2Godot.x86_64 ;;
    windows) preset=Windows; section=preset.1; editor=godot.windows.editor.x86_64.mono.console.exe; template=godot.windows.template_release.x86_64.mono.exe; exe=MS2Godot.exe ;;
    android) mode=${MS2_ANDROID_MODE:-debug}; [ "$mode" = debug ] || [ "$mode" = release ] || { echo "export.sh: MS2_ANDROID_MODE is debug or release" >&2; exit 2; }
        preset=Android; section=preset.2; editor=godot.linuxbsd.editor.x86_64.mono; template=android_$mode.apk; exe=MS2Godot.apk ;;
    *) echo "export.sh: unknown platform $platform" >&2; exit 2 ;;
esac
[ -x "$eng/$editor" ] && [ -f "$eng/$template" ] || { echo "export.sh: no $editor / $template in $eng (engine/fetch.sh)" >&2; exit 2; }
[ -f "$eng/._sc_" ] || { echo "export.sh: $eng/._sc_ missing: the editor would write to the user's Godot folder" >&2; exit 2; }
# the stock package is a Release build too, whatever the export's own configuration
sharp=$eng/GodotSharp/Api/Release/GodotSharp.dll
[ -f "$sharp" ] || { echo "export.sh: no $sharp (engine/fetch.sh)" >&2; exit 2; }
mkdir -p "$out" "$logs" || exit 2
out=$(cd "$out" && pwd); logs=$(cd "$logs" && pwd)
[ -z "$(ls -A "$out")" ] || { echo "export.sh: $out is not empty" >&2; exit 2; }
# Godot on Windows takes mixed paths (C:/...), not Git Bash ones (/c/...)
native() { if command -v cygpath > /dev/null; then cygpath -m "$1"; else printf '%s\n' "$1"; fi; }

presets=$root/game/export_presets.cfg
git -C "$root" diff --quiet -- game/export_presets.cfg || { echo "export.sh: game/export_presets.cfg has local changes; commit or drop them first" >&2; exit 2; }
cp "$presets" "$logs/export_presets.cfg.saved" || exit 2
# the export writes a .uid file beside every script that has none: the ones it adds are taken back out
newuids() { git -C "$root" ls-files --others --exclude-standard -- 'game/*.uid' | sort; }
newuids > "$logs/uids.before"
restore() {
    cp "$logs/export_presets.cfg.saved" "$presets"
    newuids | comm -13 "$logs/uids.before" - | (cd "$root" && xargs -r -d '\n' rm -f --)
}
trap restore EXIT
# Python: python3, or python where only that answers (the Windows runner)
py=python3; "$py" -c '' 2> /dev/null || py=python
"$py" -c '' 2> /dev/null || { echo "export.sh: Python 3 is needed and neither python3 nor python runs (python.org; on Windows tick \"Add python.exe to PATH\")" >&2; exit 2; }
command -v dotnet > /dev/null || { echo "export.sh: the .NET SDK is needed: dotnet is not on the PATH (dot.net)" >&2; exit 2; }
# the Android preset is not in the shared list: there it turns off the editor's Export All for everyone without the Android SDK
[ "$platform" != android ] || { echo; grep -v '^;' "$root/tools/release/android-preset.cfg"; } >> "$presets" || exit 2
options=() aot=
if [ "$platform" = android ]; then
    code=${MS2_ANDROID_VERSION_CODE:-$("$root/tools/release/version-code.sh")} || exit 2
    [[ "$code" =~ ^[1-9][0-9]{0,8}$ ]] || { echo "export.sh: the version code must be a number above 0: $code" >&2; exit 2; }
    name=$("$py" -IB "$root/tools/release/release_name.py" number) || exit 2
    options=("version/code=$code" "version/name=\"$name\"")
    [ "$mode" = debug ] || [ -n "${GODOT_ANDROID_KEYSTORE_RELEASE_PATH:-}" ] || options+=("package/signed=false")
    # the processors the template was built for: the export stops at one the preset names and the template has not
    abis=$("$py" -I -c 'import re, sys, zipfile
print(*sorted({m[1] for n in zipfile.ZipFile(sys.argv[1]).namelist() if (m := re.fullmatch(r"lib/([^/]+)/libgodot_android\.so", n))}))' "$eng/$template") \
        && [ -n "$abis" ] || { echo "export.sh: $eng/$template is not an Android template" >&2; exit 2; }
    for a in armeabi-v7a arm64-v8a x86 x86_64; do
        case " $abis " in *" $a "*) options+=("architectures/$a=true") ;; *) options+=("architectures/$a=false") ;; esac
    done
    [ "$mode" = debug ] || [ "${MS2_ANDROID_AOT:-}" = 0 ] || aot=1
    # an engine without the change that finds the libraries ignores them: 100 MB for nothing
    [ -z "$aot" ] || "$py" -I -c 'import sys, zipfile
z = zipfile.ZipFile(sys.argv[1])
sys.exit(not all(b"mono_dl_fallback_register" in z.read(n) for n in z.namelist() if n.endswith("/libgodot_android.so")))' "$eng/$template" \
        || { echo "export.sh: the engine of $eng/$template does not find C# compiled ahead of time: take a newer one (engine/release.txt), or export without (MS2_ANDROID_AOT=0)" >&2; exit 2; }
    echo "export.sh: version $name ($code), $abis"
    mkdir -p "$eng/editor_data"
    # the editor makes the debug keystore itself when it is missing; an APK without a signature does not use it
    "$py" -I - "$eng/editor_data/editor_settings-4.8.tres" <<'PY' || exit 2
import os, re, sys
path = sys.argv[1]
s = open(path, encoding="utf-8").read() if os.path.exists(path) else '[gd_resource type="EditorSettings" format=3]\n\n[resource]\n'
for key, variable, part in (("android_sdk_path", "ANDROID_HOME", "build-tools"), ("java_sdk_path", "JAVA_HOME", "bin/java")):
    line = rf'(?m)^export/android/{key} = "(.*)"\n'
    have = re.search(line, s)
    if have and os.path.exists(os.path.join(have[1], part)):
        continue
    tool = os.environ.get(variable, "")
    if not tool or not os.path.exists(os.path.join(tool, part)):
        sys.exit("export.sh: ANDROID_HOME and JAVA_HOME must name the Android SDK and a JDK (engine/android-sdk.sh)")
    s = re.sub(line, "", s).replace("\n[resource]\n", f'\n[resource]\nexport/android/{key} = "{tool}"\n', 1)
if "export/android/shutdown_adb_on_exit" not in s:
    s = s.replace("\n[resource]\n", "\n[resource]\nexport/android/shutdown_adb_on_exit = false\n", 1)
with open(path, "w", encoding="utf-8") as f:
    f.write(s)
PY
fi
"$py" -I - "$presets" "[$section.options]" "$(native "$eng/$template")" "${options[@]}" <<'PY' || exit 2
import re, sys
path, head, tp = sys.argv[1:4]
s = open(path, newline="").read()
i = s.index(head + "\n") + len(head) + 1
j = s.find("\n[", i)
j = len(s) if j < 0 else j + 1
body = re.sub(r'(?m)^custom_template/(debug|release)=.*\n', "", s[i:j])
for option in sys.argv[4:]:
    key = option.split("=", 1)[0]
    body, n = re.subn(rf'(?m)^{re.escape(key)}=.*$', lambda m: option, body)
    if n != 1:
        sys.exit(f"export.sh: {n} lines of {key} in {head}")
s = s[:i] + f'custom_template/debug="{tp}"\ncustom_template/release="{tp}"\n' + body + s[j:]
open(path, "w", newline="").write(s)
PY

# the import reads the [GlobalClass] types from the Debug build: in a tree that was never built their list came out empty, and the export
# ships it (.godot/global_script_class_cache.cfg)
echo "export.sh: building the project for the import"
dotnet build "$(native "$root/game/MS2Godot.csproj")" -c Debug --nologo -v quiet > "$logs/debug-build.out" 2>&1 \
    || { echo "export.sh: the C# build failed ($logs/debug-build.out)" >&2; tail -n 30 "$logs/debug-build.out" >&2; exit 1; }
# a library made for another engine build lacks its newer classes, and the game then goes the slow way round without a word
(cd "$logs" && rm -f extension_api.json && "$eng/$editor" --headless --dump-extension-api) > "$logs/api.out" 2>&1
"$py" -I "$(native "$root/engine/check-sharp.py")" "$(native "$logs/extension_api.json")" "$(native "${sharp%/*}")" AudioStreamMPEGFrames \
    || { echo "export.sh: the engine in $eng is too old, or its C# library is not the one of its editor (engine/fetch.sh)" >&2; exit 1; }
godot=("$eng/$editor" --headless --path "$(native "$root/game")")
echo "export.sh: importing the project"
"${godot[@]}" --log-file "$(native "$logs/import.log")" --import > "$logs/import.out" 2>&1
rc=$?
echo "export.sh: import rc $rc"
# an export after a failed import leaves out what was not imported, and can still exit 0
[ "$rc" = 0 ] || { echo "export.sh: import failed (rc $rc; $logs/import.out)" >&2; tail -n 30 "$logs/import.out" >&2; exit 1; }
echo "export.sh: exporting $preset ($mode) to $out"
MS2_GODOTSHARP=$(native "$sharp") "${godot[@]}" --log-file "$(native "$logs/export.log")" --export-$mode "$preset" "$(native "$out/$exe")" > "$logs/export.out" 2>&1
rc=$?
[ "$mode" = debug ] && conf=ExportDebug || conf=ExportRelease
bl=$(ls -td "$eng"/editor_data/mono/build_logs/*"$conf"* 2> /dev/null | head -1)
[ -n "$bl" ] && cp "$bl/msbuild_log.txt" "$logs/msbuild_log.txt"
[ "$rc" = 0 ] && [ -f "$out/$exe" ] || { echo "export.sh: export failed (rc $rc; $logs/export.out)" >&2; tail -n 30 "$logs/export.out" >&2; exit 1; }
# a C# build error can still exit 0
! grep -qa "Failed to build project" "$logs/export.log" "$logs/export.out" || { echo "export.sh: the C# build failed ($logs/export.log)" >&2; exit 1; }
[ -f "$logs/msbuild_log.txt" ] || { echo "export.sh: no MSBuild log under $eng/editor_data/mono/build_logs" >&2; exit 1; }
# Satori is desktop only: the Android publish always names the stock runtime
case "$platform:${MS2_GC:-}" in android:*|*:stock) want="GC: stock " ;; *) want="GC: Satori " ;; esac
grep -a "GC: " "$logs/msbuild_log.txt" | head -1
if [ -n "$aot" ]; then
    grep -aoE -m1 "AOT: [0-9]+ methods.*" "$logs/msbuild_log.txt" \
        || { echo "export.sh: no C# was compiled ahead of time ($logs/msbuild_log.txt); MS2_ANDROID_AOT=0 exports without" >&2; exit 1; }
    # the recording has fallen behind the code (compile.py): on GitHub a note on the run's page
    old=$(grep -aoE -m1 "AOT profile: .*" "$logs/msbuild_log.txt") && echo "${GITHUB_ACTIONS:+::warning::}$old"
elif [ "$platform" = android ]; then
    echo "export.sh: no C# compiled ahead of time: the phone compiles it at every start"
fi
grep -qa "$want" "$logs/msbuild_log.txt" || { echo "export.sh: the publish did not name '$want' ($logs/msbuild_log.txt)" >&2; exit 1; }
[ "$platform" = android ] && ships=$out/$exe || ships=$out
"$py" -I "$(native "$root/tools/release/godotsharp-check.py")" "$(native "$sharp")" "$(native "$ships")" \
    || { echo "export.sh: the export does not ship the engine's GodotSharp.dll" >&2; exit 1; }
# the game that was built, on the engine it was built with: an engine release older than engine/release.txt asks for plays no animation
if [ "$platform" != android ]; then
    (cd "$out" && "./$exe" --headless --audio-driver Dummy --log-file "$(native "$logs/engine-check.log")" -- --engine-check) > "$logs/engine-check.out" 2>&1 \
        || { echo "export.sh: the client does not start on the engine it was exported with ($logs/engine-check.out)" >&2; tail -n 5 "$logs/engine-check.out" >&2; exit 1; }
    grep -a -h -m1 '^engine: ok' "$logs/engine-check.out" "$logs/engine-check.log" | head -1
fi
echo "export.sh: done: $out"
