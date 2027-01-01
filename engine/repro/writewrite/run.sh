#!/bin/bash
# engine/repro/writewrite/run.sh <editor> <out dir> [gpu index] [kind ...]
# One run per kind (default: bufclear buffer texclear image slices color depth; see main.gd) on the X11 display $DISPLAY under the Vulkan
# validation layer with its synchronisation check, which must be installed. Prints a line per kind with the count of the layer's
# write-after-write reports and of all its errors; the exit code is 1 when a run failed, had an error or ran without the layer.
# An engine without the barrier has about one report a frame (199 in 200 frames). <editor> is an editor binary (a release
# template takes no --path). Mesa's drivers on a display without DRI3: MESA_VK_WSI_DEBUG=sw,noshm.
set -u
[ $# -ge 2 ] || { echo "usage: run.sh <editor> <out dir> [gpu index] [kind ...]" >&2; exit 2; }
editor=$1 out=$2 gpu=${3:-0}; shift 2; [ $# -gt 0 ] && shift
[ $# -gt 0 ] || set -- bufclear buffer texclear image slices color depth
here=$(cd "$(dirname "$0")" && pwd)
mkdir -p "$out"; out=$(cd "$out" && pwd)
bad=0
for kind in "$@"; do
    p="$out/$kind-gpu$gpu"; mkdir -p "$p/proj"; : > "$p/validation.txt"
    cp "$here/project.godot" "$here/main.tscn" "$here/main.gd" "$p/proj/"
    # both are off by default and read from a file: writes of a shader, and a render pass that clears what an earlier one stored
    printf 'khronos_validation.%s = true\n' syncval_shader_accesses_heuristic syncval_load_op_after_store_op_validation > "$p/vk_layer_settings.txt"
    timeout -s KILL 60 env -u WAYLAND_DISPLAY -u DBUS_SESSION_BUS_ADDRESS XDG_SESSION_TYPE=x11 XDG_DATA_HOME="$p/user" \
        VK_INSTANCE_LAYERS=VK_LAYER_KHRONOS_validation VK_LAYER_VALIDATE_SYNC=1 VK_LAYER_DUPLICATE_MESSAGE_LIMIT=1000 \
        VK_LAYER_DEBUG_ACTION=VK_DBG_LAYER_ACTION_LOG_MSG VK_LAYER_LOG_FILENAME="$p/validation.txt" VK_LAYER_SETTINGS_PATH="$p/vk_layer_settings.txt" \
        "$editor" --display-driver x11 --rendering-driver vulkan --audio-driver Dummy --gpu-index "$gpu" \
        --log-file "$p/godot.log" --path "$p/proj" -- "$kind" > "$p/out.txt" 2>&1
    rc=$?
    waw=$(grep -ac '^Validation Error: \[ SYNC-HAZARD-WRITE-AFTER-WRITE' "$p/validation.txt")
    all=$(grep -ac '^Validation Error' "$p/validation.txt")
    done=$(grep -ac "^WRITEWRITE $kind " "$p/out.txt") layer=$(grep -ac 'Validation Layer Info' "$p/out.txt") errors=$(grep -ac '^ERROR\|^SCRIPT ERROR' "$p/out.txt")
    echo "$kind rc=$rc finished=$done layer=$layer write_after_write=$waw validation_errors=$all engine_errors=$errors"
    [ "$rc" = 0 ] && [ "$done" = 1 ] && [ "$layer" -ge 1 ] && [ "$all" = 0 ] && [ "$errors" = 0 ] || bad=$((bad + 1))
done
echo "TOTAL writewrite gpu=$gpu kinds=$# failed=$bad"
[ $bad = 0 ]
