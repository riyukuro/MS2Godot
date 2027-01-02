#!/bin/bash
# tools/scenes/run-all.sh [scene ...]: runs the check scenes under game/tests (every res://tests/*.tscn, or the named ones) on
# the display in $DISPLAY, each in its own Godot process, with the setup scenes.tsv names for it, and prints one result line per
# scene and a table at the end. Exit 0 when no scene failed (skipped scenes are listed with their reason, not counted failed).
#   MS2_DATA           the data folder to run on (required)
#   MS2_GMS2_DATA      optional, handed on for the GMS2-only cases
#   MS2_NIFXML         nif.xml (default: external/nifxml/nif.xml of this tree)
#   SCENES_OUT         the folder for logs and results.tsv (default: tmp/scenes-<time> under the tree's parent folder)
#   SCENES_TIMEOUT     seconds a scene may run (default 600)
#   SCENES_WRAP        a command put in front of each Godot run (e.g. the machine's heavy-slot script)
#   XDG_DATA_HOME      where Godot's user:// folder lives. A run never uses the player's own profile (user://settings.cfg, saved
#                      options): with this unset, relative (Godot takes no such path) or the account's default one, each scene gets
#                      a profile of its own in its folder under SCENES_OUT, removed again when the scene passed; any other folder
#                      you set is used as given (a scene row's own XDG_DATA_HOME still wins)
#   SCENES_UIGEN_SEED  a script that fills a profile with the windows' cache, called as "fill FOLDER": the profiles made here
#                      start from it, not cold. It also answers "seed -" with the folder of the shared cache (no answer: the
#                      steps below that need it are left out). The cache is linked into a profile on the same disk and
#                      copied (about 4.5 GB a run) onto another, so the profiles of the scenes that start from it are made on
#                      the seed's disk (below SCENES_PROFILE_ROOT, or beside the seed folder when that is another disk than
#                      the logs'), and a profile is deleted as soon as its run has been read. Files of the seed that a run
#                      changed fail the list: a linked file must be replaced by a new one, never written in place.
#   SCENES_PROFILE_ROOT  the folder for those profiles (used even on the disk of the logs)
#   MS2_PERF_SYNCCHECK when set (here or in a scene's row), a scene whose full syncs logged differences fails (rc 3)
#   SCENES_PHASE       a regular expression: of a scene's runs (the phases of its row, split by ;;) only those that match it run
#                      (before-merge.sh runs the one window of window_behaviour that way); a scene without a match fails
#   MS2_SCENES_SERVER  ip:port of a login server, with MS2_RETRY_ACCOUNT=user:password: runs the live scenes; else skipped
# Needs an X display below 2560x1440 (window_row), on your own Xvnc with x11, and a window manager on it (e.g. openbox) for the
# full screen steps of native_res_ui and screen_mode; without one those are skipped. hud_resize needs the opposite, a display of
# at least 1920x1080 without a window manager: where $DISPLAY is not one, it gets an Xvnc of its own for its run.
set -u
tree=$(cd "$(dirname "$0")/../.." && pwd)
game=$tree/game
[ -n "${MS2_DATA:-}" ] || { echo "run-all: set MS2_DATA" >&2; exit 2; }
[ -n "${DISPLAY:-}" ] || { echo "run-all: set DISPLAY to your own Xvnc" >&2; exit 2; }
export MS2_NIFXML=${MS2_NIFXML:-$tree/external/nifxml/nif.xml}
# each scene gets a session bus of its own: without one libdbus falls back to the user's bus, and a native file dialog
# opens on the user's desktop
command -v dbus-run-session >/dev/null || { echo "run-all: dbus-run-session is needed (package dbus)" >&2; exit 2; }
# the player's own profile is where Godot looks with no XDG_DATA_HOME set
own_profile=${XDG_DATA_HOME:-}
[[ $own_profile == /* ]] && [ "$(realpath -m "$own_profile")" != "$(realpath -m "${HOME:-/nonexistent}/.local/share")" ] || own_profile=
out=${SCENES_OUT:-$(dirname "$tree")/tmp/scenes-$(date +%H%M%S)}
tmo=${SCENES_TIMEOUT:-600}
mkdir -p "$out" && out=$(cd "$out" && pwd) || exit 2   # a full path: Godot takes no other as XDG_DATA_HOME, and would use the player's profile
# profiles on the disk of the client cache seed (the linked cache costs nothing there, a copy on another disk 4.5 GB a run, all kept
# until the scene ended): proot is the folder of this list's profiles, empty when they stay in the scenes' folders under $out
proot=; seed_dir=
if [ -n "${SCENES_UIGEN_SEED:-}" ]; then
  seed_dir=$(bash "$SCENES_UIGEN_SEED" seed - 2>/dev/null | head -1)
  [ -d "$seed_dir/files" ] || seed_dir=
  base=${SCENES_PROFILE_ROOT:-${seed_dir:+$(dirname "$seed_dir")/scenes-profiles}}
  if [ -n "$base" ] && mkdir -p "$base/$$" 2>/dev/null; then
    if [ -n "${SCENES_PROFILE_ROOT:-}" ] || [ "$(stat -c %d "$base")" != "$(stat -c %d "$out")" ]; then proot=$(cd "$base/$$" && pwd)
    else rmdir "$base/$$"; fi
  fi
fi
# the seed's files as they are before the first run: name, size and time (a hard link shares them with the profile's file, so a
# write in place shows here)
seed_snap() { [ -z "$seed_dir" ] || find "$seed_dir/files" -type f -printf '%p\t%s\t%T@\n' 2>/dev/null | LC_ALL=C sort; }
[ -z "$seed_dir" ] || seed_snap > "$out/seed-before.tsv"
size=$(xdpyinfo -display "$DISPLAY" 2>/dev/null | awk '/dimensions:/{print $2; exit}')
dw=${size%x*}; dh=${size#*x}; [ -n "$size" ] || { dw=0; dh=0; size=unknown; }
echo "run-all: display $DISPLAY $size, data $MS2_DATA, out $out"
: > "$out/results.tsv"

has_wm() { command -v xprop >/dev/null && xprop -display "$1" -root _NET_SUPPORTING_WM_CHECK 2>/dev/null | grep -q 'window id'; }
# with a window manager on the display, full screen must work: the checks then fail where they would skip its steps
unset MS2_SCENES_WM
if has_wm "$DISPLAY"; then
  export MS2_SCENES_WM=1
fi

# a display of the given size with no window manager on it, for one scene: sets own_display and own_pid (stopped by own_stop)
own_pid=; own_display=
own_start() {
  own_display=; own_pid=
  local n
  for n in $(seq 5100 5139); do   # high numbers: the low ones belong to desktops
    [ ! -e "/tmp/.X11-unix/X$n" ] && [ ! -e "/tmp/.X$n-lock" ] || continue
    Xvnc ":$n" -geometry "$1" -depth 24 -SecurityTypes None -localhost -nolisten tcp > "$2/xvnc.log" 2>&1 < /dev/null &
    own_pid=$!
    for _ in $(seq 100); do
      kill -0 "$own_pid" 2>/dev/null || break   # another run took the number first: the next one
      if grep -q 'Listening for VNC connections' "$2/xvnc.log" && xdpyinfo -display ":$n" > /dev/null 2>&1; then own_display=:$n; return 0; fi
      sleep 0.1
    done
    own_stop
  done
  return 1
}
own_stop() { [ -z "$own_pid" ] || { kill "$own_pid" 2>/dev/null; wait "$own_pid" 2>/dev/null; own_pid=; }; }
# the profiles are gone with their runs; this removes what an interrupted list left
trap 'own_stop; [ -z "$proot" ] || rm -rf -- "$proot"' EXIT

# the scenes.tsv row of a scene: sets need, env, args, limit, engine (empty when the scene has no row)
row() {
  need=-; env=; args=; limit=; engine=
  local line; line=$(awk -F'\t' -v s="$1" '$1==s' "$tree/tools/scenes/scenes.tsv" | head -1)
  [ -n "$line" ] || return 0
  need=$(printf '%s' "$line" | awk -F'\t' '{print $2}')
  env=$(printf '%s' "$line" | awk -F'\t' '{print $3}')
  args=$(printf '%s' "$line" | awk -F'\t' '{print $4}')
  limit=$(printf '%s' "$line" | awk -F'\t' '{print $5}')
  engine=$(printf '%s' "$line" | awk -F'\t' '{print $6}')
}
# true when $DISPLAY is at least WxH and has no window manager
bare_ok() { [ "$dw" -ge "${1%x*}" ] && [ "$dh" -ge "${1#*x}" ] && ! has_wm "$DISPLAY"; }
# why a scene is not run here (prints the reason), or nothing
skip_reason() {
  case $1 in
    wm) if command -v xprop >/dev/null && ! xprop -display "$DISPLAY" -root _NET_SUPPORTING_WM_CHECK 2>/dev/null | grep -q 'window id'; then
            echo "the display has no window manager, so it has no full screen"; fi; return;;
    live-script) echo "live: needs a server and its own script beside it (servers stopped between steps, or keys typed from outside), so it does not run in the list"; return;;
    live) if [ -z "${MS2_SCENES_SERVER:-}" ] || [ -z "${MS2_RETRY_ACCOUNT:-}" ]; then
            echo "live: needs a login server (MS2_SCENES_SERVER=ip:port, MS2_RETRY_ACCOUNT=user:password), none given"; fi; return;;
    bare\>=*) if ! command -v Xvnc >/dev/null && ! bare_ok "${1#bare>=}"; then
            echo "needs a display of at least ${1#bare>=} without a window manager, and there is no Xvnc to make one"; fi; return;;
    display\>=*) local w=${1#display>=}; local mw=${w%x*} mh=${w#*x}
            if [ "$dw" -lt "$mw" ] || [ "$dh" -lt "$mh" ]; then echo "the display is $size; needs at least $w"; fi; return;;
    display\<*) local w=${1#display<}; local mw=${w%x*} mh=${w#*x}
            if [ "$dw" -ge "$mw" ] && [ "$dh" -ge "$mh" ]; then echo "the display is $size; needs one smaller than $w"; fi; return;;
  esac
}

# one answer for all: an engine without the patches the game needs would fail every scene that plays an animation
( cd "$game" && ${SCENES_WRAP:-} timeout 120 env -u WAYLAND_DISPLAY -u DBUS_SESSION_BUS_ADDRESS godot-mono --headless --audio-driver Dummy --path . -- --engine-check ) > "$out/engine.log" 2>&1 \
  || { grep -a -m1 '^engine: ' "$out/engine.log" >&2; echo "run-all: godot-mono is not the engine this tree needs ($out/engine.log)" >&2; exit 2; }

scenes=("$@")
if [ ${#scenes[@]} = 0 ]; then
  for f in "$game"/tests/*.tscn; do b=$(basename "$f" .tscn); scenes+=("$b"); done
fi
fails=0
for s in "${scenes[@]}"; do
  row "$s"
  why=$(skip_reason "$need")
  if [ -n "$why" ]; then
    printf 'SKIP\t%s\t-\t0\t%s\n' "$s" "$why" | tee -a "$out/results.tsv"; continue
  fi
  tmp=$out/$s.d; mkdir -p "$tmp"
  pdir=$tmp; [ -z "$proot" ] || { pdir=$proot/$s; mkdir -p "$pdir"; }   # where this scene's profiles are made
  denv=
  if [ -z "$own_profile" ]; then
    denv="XDG_DATA_HOME=$pdir/profile"
    [ -z "${SCENES_UIGEN_SEED:-}" ] || [[ " $env " == *" XDG_DATA_HOME="* ]] || bash "$SCENES_UIGEN_SEED" fill "$pdir/profile" > "$tmp/seed.log" 2>&1
  fi
  if [[ $need == bare\>=* ]] && ! bare_ok "${need#bare>=}"; then
    if ! own_start "${need#bare>=}" "$tmp"; then
      printf 'FAIL\t%s\t-\t0\t%s\n' "$s" "no display of its own: $(tail -1 "$tmp/xvnc.log" | cut -c1-160)" | tee -a "$out/results.tsv"
      fails=$((fails + 1)); continue
    fi
    denv="-u MS2_SCENES_WM DISPLAY=$own_display $denv"
  fi
  start=$(date +%s); rc=0; run=0
  opts=$tmp/opts-$start.xml   # a new option file for every run of the scene
  lim=${limit:-$tmo}; [ "$lim" -ge "$tmo" ] || lim=$tmo
  IFS=$'\n' read -r -d '' -a phases < <(printf '%s' "$args" | sed 's/ ;; /\n/g'; printf '\0')
  if [ -n "${SCENES_PHASE:-}" ]; then
    kept=(); for ph in "${phases[@]}"; do [[ $ph =~ $SCENES_PHASE ]] && kept+=("$ph"); done
    if [ ${#kept[@]} = 0 ]; then
      printf 'FAIL\t%s\t-\t0\tno run of the scene matches SCENES_PHASE=%s\n' "$s" "$SCENES_PHASE" | tee -a "$out/results.tsv"
      fails=$((fails + 1)); own_stop; continue
    fi
    phases=("${kept[@]}")
  fi
  [ ${#phases[@]} -gt 0 ] || phases=("")
  for ph in "${phases[@]}"; do
    run=$((run + 1))
    a=${ph//@OPTS@/$opts}; a=${a//@TMP@/$tmp}
    # the launcher's form: LauncherArgs reads only --ip=HOST and --port=PORT (a value after a space is skipped)
    # and an address alone is not the live mode: it takes a ticket or MS2_LIVE_ACCOUNT (LiveSession.CommandLineLogin), else the
    # scene logs in to the offline list and passes with no server
    e=${env//@TMP@/$tmp}; e=${e//@RUN@/$run}
    # a profile of the row's own that starts from the cache is made on the seed's disk too
    if [ -n "$proot" ] && [[ " $e " == *" SEED_UIGEN=1 "* ]]; then e=${e//"XDG_DATA_HOME=$tmp/"/"XDG_DATA_HOME=$pdir/"}; fi
    # SEED_UIGEN=1 in a scene's env, with its own XDG_DATA_HOME: the run starts from the shared client cache (the script named by
    # SCENES_UIGEN_SEED, called as "fill FOLDER"), not from a cold profile whose windows run interpreted
    if [[ " $e " == *" SEED_UIGEN=1 "* && -n "${SCENES_UIGEN_SEED:-}" ]]; then
      for w in $e; do [[ $w == XDG_DATA_HOME=* ]] && bash "$SCENES_UIGEN_SEED" fill "${w#XDG_DATA_HOME=}"; done
    fi
    drv="--display-driver x11"; [ "$need" != headless ] || drv=--headless
    if [ "$need" = live ]; then a="$a --ip=${MS2_SCENES_SERVER%:*} --port=${MS2_SCENES_SERVER#*:}"; e="MS2_LIVE_ACCOUNT=$MS2_RETRY_ACCOUNT $e"; fi
    # the wrapper goes outside the limit: a wait for a heavy slot is not the scene's run time
    # shellcheck disable=SC2086
    ( cd "$game" && ${SCENES_WRAP:-} timeout "$lim" dbus-run-session -- env -u WAYLAND_DISPLAY $denv XDG_SESSION_TYPE=x11 \
        DOTNET_ROLL_FORWARD=Major DRI_PRIME=0 $e godot-mono $drv $engine --audio-driver Dummy --resolution 1280x720 \
        --position 0,0 --log-file "$tmp/godot-$run.log" --path . "res://tests/$s.tscn" ${a:+-- $a} > "$tmp/run-$run.out" 2>&1 )
    rc=$?
    # NO_LOAD_ERRORS=1 in a scene's env: an engine "Failed loading resource" line in its log fails the scene, even when the
    # scene itself passed (a font or texture it asked for was not loadable and it fell back without noticing)
    if [ $rc = 0 ] && [[ " $e " == *" NO_LOAD_ERRORS=1 "* ]] && grep -a -q 'Failed loading resource' "$tmp/godot-$run.log" "$tmp/run-$run.out" 2>/dev/null; then
      echo "FAIL: engine 'Failed loading resource' in the scene log: $(grep -a -h -m1 'Failed loading resource' "$tmp/godot-$run.log" "$tmp/run-$run.out" | cut -c1-160)" >> "$tmp/run-$run.out"; rc=1
    fi
    # NO_MESHES_LEFT=1: the engine's line at the quit about meshes nobody gave back fails the scene
    if [ $rc = 0 ] && [[ " $e " == *" NO_MESHES_LEFT=1 "* ]] && grep -a -q 'MeshStorage.*leaked at exit' "$tmp/godot-$run.log" "$tmp/run-$run.out" 2>/dev/null; then
      echo "FAIL: $(grep -a -h -m1 'MeshStorage.*leaked at exit' "$tmp/godot-$run.log" "$tmp/run-$run.out" | head -1 | cut -c1-160)" >> "$tmp/run-$run.out"; rc=1
    fi
    # a check that would have written the player's settings, options or keys: nothing was written, and its row needs a folder of its own
    if [ $rc = 0 ] && grep -a -q '^check profile: REFUSED' "$tmp/godot-$run.log" "$tmp/run-$run.out" 2>/dev/null; then
      echo "FAIL: $(grep -a -h -m1 '^check profile: REFUSED' "$tmp/godot-$run.log" "$tmp/run-$run.out" | head -1 | cut -c1-200)" >> "$tmp/run-$run.out"; rc=1
    fi
    # under the sync check (the scene's row or the caller's env) a scene that passed but whose full syncs found differences
    # fails: As3View logs one line per difference (the first 200), so any line means the scene ended with CheckDiffs > 0
    if [ $rc = 0 ] && [ -n "$(env $e sh -c 'printf %s "${MS2_PERF_SYNCCHECK:-}"')" ]; then
      diffs=$(grep -a -c -E '^MS2_PERF_SYNCCHECK [^:]*: ' "$tmp/run-$run.out")
      [ "$diffs" = 0 ] || { rc=3; echo "FAIL: the sync check logged $diffs differences (MS2_PERF_SYNCCHECK lines)" >> "$tmp/run-$run.out"; }
    fi
    # a profile of its own for every run (@RUN@ in the row): nothing reads it again, and it is a copy of the cache
    if [ -n "$proot" ] && [[ "$env" == *@RUN@* ]]; then
      for w in $e; do [[ $w == XDG_DATA_HOME="$pdir"/* ]] && rm -rf -- "${w#XDG_DATA_HOME=}"; done
    fi
    [ $rc = 0 ] || break
  done
  own_stop
  # the profile made for this scene holds nothing to look at once it passed, and a run of all scenes would keep a hundred of them;
  # those on the seed's disk go whatever the result (the log is in the scene's folder), each is 4.5 GB there
  if [ -n "$proot" ]; then rm -rf -- "$pdir"
  elif [ $rc = 0 ] && [ -z "$own_profile" ] && [ -d "$out/$s.d/profile" ]; then rm -rf -- "$out/$s.d/profile"; fi
  secs=$(( $(date +%s) - start ))
  # rc 2 with a "<check>: SKIP <reason>" line: the scene cannot run in this setup (e.g. path tracing is off in the engine settings),
  # unless it printed a failure as well
  why=; [ $rc != 2 ] || grep -a -q -E ': FAIL' "$tmp/run-$run.out" || why=$(grep -a -m1 -o -E ': SKIP .*' "$tmp/run-$run.out" | cut -c8-200)
  if [ -n "$why" ]; then
    printf 'SKIP\t%s\trc=2\t%s s\t%s\n' "$s" "$secs" "$why" | tee -a "$out/results.tsv"; continue
  fi
  if [ $rc = 0 ]; then st=PASS; elif [ $rc = 124 ]; then st=TIMEOUT; fails=$((fails + 1)); else st=FAIL; fails=$((fails + 1)); fi
  note=
  # the scene's own FAIL line; without one the first line that names an error (the trace of a warning can match that too)
  [ $rc = 0 ] || note=$(grep -a -m1 -E '(^|: )FAIL' "$tmp/run-$run.out" | cut -c1-200)
  [ $rc = 0 ] || [ -n "$note" ] || note=$(grep -a -m1 -i -E 'FAIL|Exception|error' "$tmp/run-$run.out" | cut -c1-200)
  [ $rc != 3 ] || note=$(tail -1 "$tmp/run-$run.out")
  printf '%s\t%s\trc=%s\t%s s\t%s\n' "$st" "$s" "$rc" "$secs" "$note" | tee -a "$out/results.tsv"
done
# a run that wrote into the shared cache (a linked file changed in place) fails the list: name, size and time of every file it had
if [ -n "$seed_dir" ]; then
  seed_snap > "$out/seed-after.tsv"
  changed=$(LC_ALL=C comm -23 "$out/seed-before.tsv" "$out/seed-after.tsv" | head -5 | cut -f1)
  if [ -n "$changed" ]; then
    printf 'FAIL\t-\t-\t0\tthe shared client cache changed during the run (%s ...)\n' "$(printf '%s' "$changed" | head -1)" | tee -a "$out/results.tsv"
    fails=$((fails + 1))
  fi
fi
echo "run-all: $(grep -c '^PASS' "$out/results.tsv") passed, $fails failed, $(grep -c '^SKIP' "$out/results.tsv") skipped of ${#scenes[@]}"
[ "$fails" = 0 ]
