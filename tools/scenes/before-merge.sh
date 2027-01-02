#!/bin/bash
# tools/scenes/before-merge.sh [scene ...]: the short check scenes every merge has to pass, on both data sets at once.
# With scenes named it runs just those (one wave). With none it runs two waves, never more than four Godot processes at once:
#   wave 1  seamless_sweep and seamless_effects, alone on the machine (they are sensitive to time), about 40 s. They read the
#           game's own code by reflection (fields of the kept channel change), so a merge that adds state turns them red with
#           nothing else failing.
#   wave 2  small_hud_windows on each data set (about 4.5 minutes), and beside each one chain: the bag of window_behaviour
#           (its run `--window bag`, picked with SCENES_PHASE), then dialog_close_all (about 3.5 minutes together).
#           Each process has a display of its own (run-all makes an Xvnc for every scene that needs a bare one; the close-all
#           check is headless), never the caller's.
# The run lasts about 5.5 minutes on a quiet machine (8 to 11 on one with a load of 13 to 30). The game project must be built first (dotnet build game).
# Memory: the four Godots of wave 2 peaked at 11.0 GB together (three measured runs: 11.0 to 11.2 GB) (measured in the scope of the heavy slot); run it as
# HEAVY_MEM=14G bash heavy-slot.sh tools/scenes/before-merge.sh (the slot's default cap, 12G, is too near).
# Exit 0 when every scene passed, 1 when one failed, 2 when they could not run.
#   MS2_DATA, MS2_GMS2_DATA   the two data folders (both required)
#   MS2_NIFXML                nif.xml (default: external/nifxml/nif.xml of this tree)
#   DISPLAY                   an X display to draw on; unset: the script starts its own Xvnc and stops it again
#   SCENES_OUT                the folder for the logs (default: tmp/before-merge under the tree's parent folder)
#   SCENES_TIMEOUT            seconds a scene may run (default 300; a loaded machine runs the seamless scenes up to ten times slower)
set -u
tree=$(cd "$(dirname "$0")/../.." && pwd)
extra=0
[ $# -gt 0 ] || { set -- seamless_sweep seamless_effects; extra=1; }
[ -n "${MS2_DATA:-}" ] && [ -n "${MS2_GMS2_DATA:-}" ] || { echo "before-merge: set MS2_DATA and MS2_GMS2_DATA" >&2; exit 2; }
out=${SCENES_OUT:-$(dirname "$tree")/tmp/before-merge}
mkdir -p "$out"
export SCENES_TIMEOUT=${SCENES_TIMEOUT:-300} XDG_SESSION_TYPE=x11
unset WAYLAND_DISPLAY DBUS_SESSION_BUS_ADDRESS
xpids=()
trap 'kill "${xpids[@]}" 2>/dev/null' EXIT
trap 'exit 143' TERM INT
# small_display: a 1280x720 Xvnc of our own, its display in $small_display (it is stopped when the script ends)
small_display() {
  local n xp
  small_display=
  for n in $(seq 5140 5159); do
    [ ! -e "/tmp/.X11-unix/X$n" ] && [ ! -e "/tmp/.X$n-lock" ] || continue
    Xvnc ":$n" -geometry 1280x720 -depth 24 -SecurityTypes None -localhost -nolisten tcp > "$out/xvnc$n.log" 2>&1 < /dev/null &
    xp=$!
    for _ in $(seq 100); do
      kill -0 "$xp" 2>/dev/null || break
      xdpyinfo -display ":$n" > /dev/null 2>&1 && { small_display=":$n"; xpids+=("$xp"); return 0; }
      sleep 0.1
    done
    kill "$xp" 2>/dev/null
  done
  return 1
}
if [ -z "${DISPLAY:-}" ]; then
  small_display || { echo "before-merge: no display and no Xvnc could be started" >&2; exit 2; }
  export DISPLAY=$small_display
fi
# the extra scenes must not share the caller's display (a desktop may be big and bare enough for them): their DISPLAY is a
# small one of our own, so that run-all gives each scene its own Xvnc
xdisp=$DISPLAY
if [ "$extra" = 1 ] && [ "$DISPLAY" != "${small_display:-}" ]; then
  small_display || { echo "before-merge: no Xvnc could be started" >&2; exit 2; }
  xdisp=$small_display
fi
start=$(date +%s)
# one NAME DATA PHASE DISPLAY SCENE...: run-all on one data set, its result in NAME.rc; PHASE (may be empty) is SCENES_PHASE, the
# runs of the scene that are run; DISPLAY empty: the caller's
one() { MS2_DATA=$2 SCENES_PHASE=$3 DISPLAY=${4:-$DISPLAY} SCENES_OUT=$out/$1 XDG_DATA_HOME=$out/$1/xdg bash "$tree/tools/scenes/run-all.sh" "${@:5}" > "$out/$1.log" 2>&1; echo $? > "$out/$1.rc"; }
names=(); pids=()
rc=0
# wave_wait: wait for the jobs of one wave (pids), then show the log tail of each of names that failed
wave_wait() {
  local i
  for i in "${!pids[@]}"; do wait "${pids[$i]}"; done
  for i in "${!names[@]}"; do
    [ "$(cat "$out/${names[$i]}.rc" 2>/dev/null)" = 0 ] && continue
    rc=1
    echo "before-merge: ${names[$i]}, rc $(cat "$out/${names[$i]}.rc" 2>/dev/null || echo '?'):"
    tail -n 20 "$out/${names[$i]}.log"
  done
  names=(); pids=()
}
add() { names+=("$1"); }
# wave 1 (the scenes named, or the two seamless ones)
one first "$MS2_DATA" "" "" "$@" & pids+=($!); add first
one second "$MS2_GMS2_DATA" "" "" "$@" & pids+=($!); add second
wave_wait
if [ "$extra" = 1 ]; then
  # wave 2: small_hud_windows on each data set, beside each a chain bag -> dialog_close_all
  chain() { one "bag-$1" "$2" '--window bag$' "$xdisp" window_behaviour; one "closeall-$1" "$2" "" "$xdisp" dialog_close_all; }
  one "smallhud-restore" "$MS2_DATA" "" "$xdisp" small_hud_windows & pids+=($!); add smallhud-restore
  one "smallhud-gms2" "$MS2_GMS2_DATA" "" "$xdisp" small_hud_windows & pids+=($!); add smallhud-gms2
  chain restore "$MS2_DATA" & pids+=($!); add bag-restore; add closeall-restore
  chain gms2 "$MS2_GMS2_DATA" & pids+=($!); add bag-gms2; add closeall-gms2
  wave_wait
fi
echo "before-merge: rc=$rc, $(( $(date +%s) - start )) s, logs $out"
exit "$rc"
