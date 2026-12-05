#!/bin/bash
# engine/repro/calls/run.sh <editor> <out dir> <template> [template ...]
# Exports the C# calls repro once with <editor> (a .NET editor in its build directory, with the dotnet SDK) as a
# release build against the first template, then runs it headless with each template binary in turn (the export's
# data folder holds the assemblies and the .NET runtime, so only the executable is swapped). Prints each template's
# CALLS line: wrong answers (must be 0) and the mean ns per notification sent to a C# node without _Notification and
# per Object.call of a native method on it, and per notification sent to a plain Node (bare_ns, the floor). Exits
# non-zero when any template fails.
set -u
[ $# -ge 3 ] || { echo "usage: run.sh <editor> <out dir> <template> [template ...]" >&2; exit 2; }
editor=$1 out=$2; shift 2
here=$(cd "$(dirname "$0")" && pwd)
mkdir -p "$out/proj" "$out/exp"; out=$(cd "$out" && pwd)
cp "$here/project.godot" "$here/main.tscn" "$here/Main.cs" "$here/calls.csproj" "$here/export_presets.cfg" "$out/proj/"
printf 'custom_template/release="%s"\n' "$1" >> "$out/proj/export_presets.cfg"
# The editor's export wants a solution next to the project.
(cd "$out/proj" && dotnet new sln -n calls --format sln > /dev/null && dotnet sln calls.sln add calls.csproj > /dev/null &&
    dotnet build -nologo -v q > "$out/build.txt" 2>&1) || { echo "dotnet build failed, see $out/build.txt"; exit 2; }
env -u WAYLAND_DISPLAY -u DISPLAY -u DBUS_SESSION_BUS_ADDRESS "$editor" --headless --path "$out/proj" \
    --log-file "$out/export.log" --export-release Linux "$out/exp/calls.x86_64" > "$out/export.out" 2>&1
[ -d "$out/exp/data_calls_linuxbsd_x86_64" ] || { echo "export failed, see $out/export.out"; exit 2; }
i=0 bad=0
for t in "$@"; do
    i=$((i + 1))
    cp "$t" "$out/exp/calls.x86_64"
    timeout -s KILL 300 env -u WAYLAND_DISPLAY -u DISPLAY -u DBUS_SESSION_BUS_ADDRESS "$out/exp/calls.x86_64" --headless \
        --log-file "$out/t$i.log" > "$out/t$i.txt" 2>&1
    rc=$?
    echo "template $t"
    grep "^CALLS\|^wrong" "$out/t$i.txt" | sed 's/^/  /'
    echo "  rc=$rc"
    [ $rc = 0 ] && grep -q "^CALLS .* wrong=0 " "$out/t$i.txt" || bad=$((bad + 1))
done
echo "TOTAL calls templates=$i failed=$bad"
[ $bad = 0 ]
