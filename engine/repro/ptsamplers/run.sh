#!/bin/bash
# engine/repro/ptsamplers/run.sh <godot> <out dir> [display]
# Path tracer test for sampler2DArray / sampler3D custom shader uniforms and textureQueryLod in hit shaders (see
# main.gd). Needs an NVIDIA RTX GPU and an X11 display (default $DISPLAY; Vulkan, Forward+). Runs once from a fresh
# copy of the project in <out dir> (user data, such as dumps of failed shaders, under <out dir>/data), keeps
# raster.png / traced.png there, prints the PTS lines and exits non-zero
# unless the run prints "PTSAMPLERS PASS".
set -u
[ $# -ge 2 ] || { echo "usage: run.sh <godot> <out dir> [display]" >&2; exit 2; }
godot=$1 out=$2 disp=${3:-${DISPLAY:-}}
here=$(cd "$(dirname "$0")" && pwd)
mkdir -p "$out/proj"; out=$(cd "$out" && pwd)
cp "$here/project.godot" "$here/main.tscn" "$here/main.gd" "$out/proj/"
timeout -s KILL 180 env -u WAYLAND_DISPLAY -u DBUS_SESSION_BUS_ADDRESS XDG_SESSION_TYPE=x11 DISPLAY="$disp" \
    PTSAMPLERS_OUT="$out" XDG_DATA_HOME="$out/data" "$godot" --display-driver x11 --audio-driver Dummy --resolution 1280x720 \
    --log-file "$out/godot.log" --path "$out/proj" > "$out/out.txt" 2>&1
rc=$?
grep "^PTS" "$out/out.txt"
echo "rc=$rc"
# Without ray tracing the engine draws raster frames, which pass the colour checks without testing anything.
if grep -q "drawing with the rasterizer" "$out/out.txt"; then echo "no path tracing on this device"; exit 1; fi
grep -q "^PTSAMPLERS PASS" "$out/out.txt"
