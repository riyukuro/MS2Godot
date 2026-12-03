#!/bin/bash
# engine/repro/run.sh <godot binary> <txtrace|quit|matstress> <safe|separate> <runs> <out dir> [display]
# Runs one repro project <runs> times on an X11 display (default $DISPLAY; Vulkan, Forward+), each run from a fresh
# copy of the project in <out dir>, and prints one line per run plus a total:
#   rc, glyph upload errors (_texture_2d_update / Required size for texture update), quit errors (finalize),
#   material list errors (self_list.h), and "hang" when the run did not end within its timeout. A broken material
#   list makes the render thread log the same errors in an endless loop: once a run's output passes 64 MB it is
#   stopped and counted as a hang (the counts then cover that first 64 MB).
set -u
godot=$1 repro=$2 mode=$3 runs=$4 out=$5 disp=${6:-${DISPLAY:-}}
here=$(cd "$(dirname "$0")" && pwd)
case $repro in txtrace) secs=120 ;; quit) secs=60 ;; matstress) secs=180 ;; *) echo "unknown repro $repro" >&2; exit 2 ;; esac
mkdir -p "$out"; out=$(cd "$out" && pwd)
tot_bad=0 tot_glyph=0 tot_fin=0 tot_list=0 tot_hang=0
for i in $(seq 1 "$runs"); do
    p="$out/$repro-$mode-$i"
    mkdir -p "$p/proj"
    cp "$here/$repro/project.godot" "$here/$repro/main.tscn" "$here/$repro/main.gd" "$p/proj/"
    timeout -s KILL "$secs" env -u WAYLAND_DISPLAY -u DBUS_SESSION_BUS_ADDRESS XDG_SESSION_TYPE=x11 DISPLAY="$disp" \
        "$godot" --display-driver x11 --audio-driver Dummy --resolution 1280x720 --render-thread "$mode" \
        --log-file "$p/godot.log" --path "$p/proj" > "$p/out.txt" 2>&1 &
    tpid=$!
    flood=0
    while kill -0 "$tpid" 2> /dev/null; do
        if [ "$(stat -c %s "$p/out.txt")" -gt 67108864 ]; then
            flood=1
            kill -TERM "$tpid" # timeout passes it on to Godot
            break
        fi
        sleep 1
    done
    wait "$tpid"
    rc=$?
    if [ $flood = 1 ]; then
        truncate -s 64M "$p/out.txt" "$p/godot.log"
    fi
    glyph=$(grep -c "_texture_2d_update\|Required size for texture update" "$p/out.txt")
    fin=$(grep -c "(finalize) can only be called from the render thread" "$p/out.txt")
    list=$(grep -c "self_list.h" "$p/out.txt")
    hang=$flood; [ $rc = 137 ] && hang=1
    echo "run $i rc=$rc glyph_errors=$glyph finalize_errors=$fin list_errors=$list hang=$hang"
    [ $rc = 0 ] || tot_bad=$((tot_bad + 1))
    tot_glyph=$((tot_glyph + glyph)) tot_fin=$((tot_fin + fin)) tot_list=$((tot_list + list)) tot_hang=$((tot_hang + hang))
done
echo "TOTAL $repro $mode runs=$runs nonzero_rc=$tot_bad glyph_errors=$tot_glyph finalize_errors=$tot_fin list_errors=$tot_list hangs=$tot_hang"
