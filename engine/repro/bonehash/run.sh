#!/bin/bash
# engine/repro/bonehash/run.sh <editor> <out dir> <template> [template ...]
# The bug shows only in release export templates, and a release template takes no --path or scene argument (production
# builds compile path overrides out), so the project is exported once as a .pck with <editor> and each template binary
# is copied next to a copy of it (a template loads <its own name>.pck). Each template runs the repro headless once and
# prints its BONEHASH line plus the count of disconnect errors in its output. A template fails when it exits non-zero or
# its output holds a disconnect error; the script exits non-zero when any template fails.
# <editor> is a .NET editor in its build directory (it loads the GodotSharp folder next to it).
set -u
[ $# -ge 3 ] || { echo "usage: run.sh <editor> <out dir> <template> [template ...]" >&2; exit 2; }
editor=$1 out=$2; shift 2
here=$(cd "$(dirname "$0")" && pwd)
mkdir -p "$out/proj"; out=$(cd "$out" && pwd)
cp "$here/project.godot" "$here/main.tscn" "$here/main.gd" "$here/export_presets.cfg" "$out/proj/"
env -u WAYLAND_DISPLAY -u DISPLAY -u DBUS_SESSION_BUS_ADDRESS "$editor" --headless --path "$out/proj" \
    --log-file "$out/export.log" --export-pack Linux "$out/bonehash.pck" > "$out/export.out" 2>&1
[ -s "$out/bonehash.pck" ] || { echo "export failed, see $out/export.out"; exit 2; }
i=0 bad=0
for t in "$@"; do
    i=$((i + 1))
    d="$out/t$i"; mkdir -p "$d"
    cp "$t" "$d/bonehash"; cp "$out/bonehash.pck" "$d/bonehash.pck"
    timeout -s KILL 120 env -u WAYLAND_DISPLAY -u DISPLAY -u DBUS_SESSION_BUS_ADDRESS "$d/bonehash" --headless \
        --log-file "$d/godot.log" > "$d/out.txt" 2>&1
    rc=$?
    errs=$(grep -c "Attempt to disconnect a nonexistent connection" "$d/out.txt")
    echo "template $t"
    grep "^case \|^BONEHASH" "$d/out.txt" | sed 's/^/  /'
    echo "  rc=$rc disconnect_errors_in_output=$errs"
    [ $rc = 0 ] && [ "$errs" = 0 ] || bad=$((bad + 1))
done
echo "TOTAL bonehash templates=$i failed=$bad"
[ $bad = 0 ]
