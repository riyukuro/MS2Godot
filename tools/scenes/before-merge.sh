#!/bin/bash
# tools/scenes/before-merge.sh [scene ...]: the short check scenes every merge has to pass, on both data sets at once (under a
# minute), and, with no scene named, three more each beside them on a display of its own (or none, for the headless one):
# the bag of window_behaviour, dialog_close_all and small_hud_windows, so that the run lasts as long as the longest of them
# (small_hud_windows, about 4 minutes) and not the sum. The seamless two read the game's own code by reflection (fields of the
# kept channel change), so a merge that adds state turns them red with nothing else failing. The game project must be built first (dotnet build game).
# Exit 0 when every scene passed, 1 when one failed, 2 when they could not run.
#   MS2_DATA, MS2_GMS2_DATA   the two data folders (both required)
#   MS2_NIFXML                nif.xml (default: external/nifxml/nif.xml of this tree)
#   DISPLAY                   an X display to draw on; unset: the script starts its own Xvnc and stops it again
#   SCENES_OUT                the folder for the logs (default: tmp/before-merge under the tree's parent folder)
#   SCENES_TIMEOUT            seconds a scene may run (default 120)
set -u
tree=$(cd "$(dirname "$0")/../.." && pwd)
extra=0
[ $# -gt 0 ] || { set -- seamless_sweep seamless_effects; extra=1; }
[ -n "${MS2_DATA:-}" ] && [ -n "${MS2_GMS2_DATA:-}" ] || { echo "before-merge: set MS2_DATA and MS2_GMS2_DATA" >&2; exit 2; }
out=${SCENES_OUT:-$(dirname "$tree")/tmp/before-merge}
mkdir -p "$out"
export SCENES_TIMEOUT=${SCENES_TIMEOUT:-120} XDG_SESSION_TYPE=x11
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
# one NAME DATA PHASE DISPLAY SCENE...: run-all on one data set; PHASE (may be empty) is SCENES_PHASE, the runs of the scene that are run
one() { MS2_DATA=$2 SCENES_PHASE=$3 DISPLAY=${4:-$DISPLAY} SCENES_OUT=$out/$1 XDG_DATA_HOME=$out/$1/xdg bash "$tree/tools/scenes/run-all.sh" "${@:5}" > "$out/$1.log" 2>&1; }
names=(first second); pids=()
one first "$MS2_DATA" "" "" "$@" & pids+=($!)
one second "$MS2_GMS2_DATA" "" "" "$@" & pids+=($!)
if [ "$extra" = 1 ]; then
  # window_behaviour and small_hud_windows need a bare display of their own: run-all starts an Xvnc for each
  for job in "bag window_behaviour --window bag\$" "closeall dialog_close_all" "smallhud small_hud_windows"; do
    read -r n scene phase <<< "$job"
    names+=("$n-restore" "$n-gms2")
    one "$n-restore" "$MS2_DATA" "$phase" "$xdisp" "$scene" & pids+=($!)
    one "$n-gms2" "$MS2_GMS2_DATA" "$phase" "$xdisp" "$scene" & pids+=($!)
  done
fi
rc=0
for i in "${!pids[@]}"; do
  wait "${pids[$i]}"; r=$?
  [ "$r" = 0 ] && continue
  rc=1
  echo "before-merge: ${names[$i]}, rc $r:"
  tail -n 20 "$out/${names[$i]}.log"
done
echo "before-merge: rc=$rc, $(( $(date +%s) - start )) s, logs $out"
exit "$rc"
