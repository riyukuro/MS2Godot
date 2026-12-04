#!/bin/bash
# engine/repro/physics-into/run.sh <godot binary> <out dir>
# Runs the equivalence check of the non-allocating space state queries (Godot 4.8's API; on 4.7.2 a patch carried it)
# headless on a fresh copy of the project: every *_into result against the Dictionary/Array form on the same random 3D
# and 2D scenes, then the time per call of both. Prints the INTO3D / INTO2D / TIME lines; exits non-zero on any
# difference, a crash, or an engine without the *_into methods. Any build of the engine works (editor or template, .NET
# or not).
set -u
[ $# = 2 ] || { echo "usage: run.sh <godot binary> <out dir>" >&2; exit 2; }
godot=$1 out=$2
here=$(cd "$(dirname "$0")" && pwd)
mkdir -p "$out/proj"; out=$(cd "$out" && pwd)
cp "$here/project.godot" "$here/main.tscn" "$here/main.gd" "$out/proj/"
timeout -s KILL 300 env -u WAYLAND_DISPLAY -u DISPLAY -u DBUS_SESSION_BUS_ADDRESS "$godot" --headless --path "$out/proj" \
    --log-file "$out/godot.log" > "$out/out.txt" 2>&1
rc=$?
grep "^INTO\|^TIME\|^wrong\|SCRIPT ERROR" "$out/out.txt"
echo "rc=$rc"
[ $rc = 0 ] && grep -q "^INTO total .* wrong=0$" "$out/out.txt"
