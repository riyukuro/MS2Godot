#!/bin/bash
# held-threads.sh <empty folder>: the check of the kept threads (game/tests/HeldThreadsCheck.cs) on the display $DISPLAY. The first client starts the
# second, so this waits for the last one's word. MS2_DATA is the data folder; GODOT is the engine.
# exit 0 = right, 1 = wrong, 2 = no end within LIMIT seconds (180), 3 = a processor with one cache group, or both full: nothing checked.
out=${1:?folder}; mkdir -p "$out/xdg" || exit 2
export XDG_DATA_HOME=$out/xdg; report=$out/xdg/godot/app_userdata/MS2Godot/held-threads-check.txt
[ -e "$report" ] && { echo "$out is of another run"; exit 2; }
cd "$(dirname "$(realpath "$0")")/../../game" || exit 2
"${GODOT:-godot-mono}" --log-file "$out/godot.log" ${ENGINE_ARGS---display-driver x11 --audio-driver Dummy} res://tests/held_threads.tscn > "$out/out.log" 2>&1
for ((i = 0; i < ${LIMIT:-180}; i++)); do grep -q '^end: ' "$report" 2>/dev/null && break; sleep 1; done
cat "$report"; sleep 2
case $(grep '^end: ' "$report") in "end: ok") exit 0;; "end: failed") exit 1;; "end: no group") exit 3;; *) exit 2;; esac
