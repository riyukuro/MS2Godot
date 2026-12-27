#!/bin/bash
# Compares exports of different commits side by side: first start, second start, login, map changes, memory, frame times and
# the first open of the windows. Every export must be built with Ms2TestHooks=true and hold the same game/tests/BeforeAfter.cs
# (it prints the "ba ..." lines; tools/perf/before-after.py turns a run folder into the tables).
#
#   BA_OLD=<export dir> BA_NEW=<export dir> [BA_MID=<export dir>] MS2_DATA=<Data> MS2_NIFXML=<nif.xml> \
#     tools/perf/before-after.sh <out dir> <step> [<step> ...]
#
# A step is <kind>:<build>[:<variant>], run one after the other in the order given:
#   first:new      an empty user folder and an empty driver cache, to the start page; the folder stays in <out dir>/user-first-<build>
#   cold:new       the same, and the play run goes on in it; the folder is kept for the
#                  warm steps of this build (BA_COLD_SCENES: other scenes than all, BA_COLD_WALK: seconds on foot per map)
#   play:new       the play run (login twice, three map changes, memory, all scenes) in the kept folder
#   plain:new      the kept folder, one login, then BA_PLAIN_SCENES (default plain,field)
#   windows:new    the kept folder, every window opened twice (HudScene.FirstUse)
#   gpu:new        the kept folder, one login, the graphics card's time by pass in the first town, HUD shown and hidden (gpuprof)
#   options:new    the same place, each graphics option switched alone (gpuprof)
#   mem:new        the kept folder, login twice, three map changes, memory, no scenes
# Variants (joined with +): 4core = held to four cores with their eight threads; tables0 = MS2_DRAW_TABLES=0;
#   poses0 = MS2_NATIVE_PLAYER_POSES=0; classic = the movie windows; global = MS2_DATA_GLOBAL in English, a folder of its own;
#   60 = the crowd of 60 comes first; gpuprof = the engine's --gpu-profile, which the "ba pass" lines need.
# Somebody at the machine: every measured part says whether the game's window kept the focus and got mouse or keys. With
#   BA_WATCH=1 a plain step with such a part runs again (at most twice); before-after.py leaves these parts out.
# BA_ACTIVATE=<script>: called once per game start with the display and the game's own window, to ask for the focus.
# BA_LAST_START_S: no step starts later than this many seconds after the first one.
# Card: BA_GPU_INDEX=<n> runs on that card (the engine's --gpu-index; numbers from vulkaninfo --summary); BA_GPU_SYSFS=
#   <its /sys/class/drm/cardN/device> logs an AMD card's clocks (MHz, busy %).
# Display: BA_DISPLAY=:N uses that display as it is; without it an Xvnc of its own (its frame lengths hold the copy of the
# picture: compare only the parts of the frame there). BA_SIZE (default 1920x1080). BA_CORES (default 0-3,16-19).
set -uo pipefail
here=$(cd "$(dirname "$0")" && pwd)
mkdir -p "${1:?out dir}" || exit 2
out=$(cd "$1" && pwd); shift
[ $# -gt 0 ] || { echo "before-after.sh: no steps" >&2; exit 2; }
: "${MS2_DATA:?}" "${MS2_NIFXML:?}"
size=${BA_SIZE:-1920x1080}; w=${size%x*}; h=${size#*x}
printf '%s\n' '<?xml version="1.0" encoding="utf-8"?><ms2><graphic quality="3" resolution="0" fullScreen="2" brightness="1" showFramerate="false" effectStep="3" resolutionWidth="'$w'" resolutionHeight="'$h'" displayHdr="false" displayShimmer="false" multisamplingIdx="0" shadowLevel="2" vsync="false" showEnchantEffect="true" /><option version="21" /></ms2>' > "$out/options.xml"
xp=
stop() { [ -n "$xp" ] && kill "$xp" 2>/dev/null; }
trap stop EXIT
disp=${BA_DISPLAY:-}
if [ -z "$disp" ]; then
  d=${BA_XVNC:-1716}
  [ -e "/tmp/.X11-unix/X$d" ] && { echo "before-after.sh: display $d is taken" >&2; exit 2; }
  (cd "$out" && exec Xvnc ":$d" -geometry "$size" -depth 24 -SecurityTypes None -rfbport -1 -rfbunixpath "vnc$d.sock") > "$out/xvnc.log" 2>&1 & xp=$!
  for _ in $(seq 50); do [ -e "/tmp/.X11-unix/X$d" ] && break; sleep 0.1; done
  disp=:$d
fi
{ date -u +%FT%TZ; echo "display $disp ${BA_DISPLAY:+(given)}"; nvidia-smi --query-gpu=name,driver_version --format=csv,noheader; } >> "$out/machine.txt"

run() {   # run <label> <export dir> <user folder> <limit s> <env ...>
  local label=$1 exe=$2/MS2Godot.x86_64 x=$3 limit=$4; shift 4
  local data=$MS2_DATA pin=() args=() kv=() engine=()
  for a in "$@"; do case $a in --*) args+=("$a") ;; GPUPROF) engine+=(--gpu-profile) ;; PIN) pin=(taskset -c "${BA_CORES:-0-3,16-19}") ;; GLOBAL) data=${MS2_DATA_GLOBAL:?}; args+=(--language en) ;; *) kv+=("$a") ;; esac; done
  mkdir -p "$x/data" "$x/cfg" "$x/cache" "$x/gl"
  cp "$out/options.xml" "$out/$label.options.xml"   # the game writes its options back when it ends
  local t0; t0=$(date +%s.%N)
  if [ -n "${BA_GPU_SYSFS:-}" ]; then
    while sleep 0.5; do echo "$(sed -n 's/^.*: \([0-9]*\)Mhz \*.*/\1/p' "$BA_GPU_SYSFS/pp_dpm_sclk"), $(cat "$BA_GPU_SYSFS/gpu_busy_percent")"; done > "$out/$label.clocks" 2>/dev/null &
  else
    nvidia-smi --query-gpu=clocks.gr,clocks.mem,pstate,utilization.gpu,power.draw --format=csv,noheader,nounits -lms 500 > "$out/$label.clocks" 2>/dev/null &
  fi
  local smi=$!
  [ -n "${BA_GPU_INDEX:-}" ] && engine+=(--gpu-index "$BA_GPU_INDEX")
  echo "== $(date +%T) $label load $(cut -d' ' -f1 /proc/loadavg)"
  cut -d' ' -f1-3 /proc/loadavg > "$out/$label.load"
  { timeout -k 10 "$limit" "${pin[@]}" dbus-run-session -- env -u WAYLAND_DISPLAY XDG_SESSION_TYPE=x11 DISPLAY="$disp" \
    XDG_DATA_HOME="$x/data" XDG_CONFIG_HOME="$x/cfg" XDG_CACHE_HOME="$x/cache" __GL_SHADER_DISK_CACHE=1 __GL_SHADER_DISK_CACHE_PATH="$x/gl" \
    MS2_DATA="$data" MS2_NIFXML="$MS2_NIFXML" MS2_PIPELINE_WARMUP=1 MS2_SHELL_OPEN_LOG="$out/shell-open.log" "${kv[@]}" \
    stdbuf -oL "$exe" --log-file "$out/$label.godot.log" --display-driver x11 --rendering-driver vulkan --audio-driver Dummy \
    --resolution "$size" --position 0,0 --disable-vsync "${engine[@]}" -- --options-file "$out/$label.options.xml" "${args[@]}" 2>&1; echo $? > "$out/$label.rc"; } \
    | python3 -I "$here/stamp.py" "$t0" > "$out/$label.log" & local job=$! win=
  if [ -n "${BA_ACTIVATE:-}" ]; then   # the game itself prints its window; nothing else on the display is looked at
    while kill -0 "$job" 2>/dev/null; do
      win=$(sed -n 's/^.* ba xwindow \([0-9]*\)$/\1/p' "$out/$label.log" | head -n 1)
      [ -n "$win" ] && { python3 -I "$BA_ACTIVATE" "$disp" "$win" > "$out/$label.activate" 2>&1; echo "window $win rc $?" >> "$out/$label.activate"; break; }
      sleep 0.2
    done
  fi
  wait "$job"; kill "$smi" 2>/dev/null; local rc; rc=$(cat "$out/$label.rc" 2>/dev/null || echo 99)
  echo "rc $rc whole_s $(python3 -c "import time;print(round(time.time()-$t0,1))")" | tee -a "$out/$label.load"
  cut -d' ' -f1-3 /proc/loadavg >> "$out/$label.load"
  du -sm "$x/data" "$x/data"/*/*/* "$x/gl" 2>/dev/null > "$out/$label.space"
  return "$rc"
}

# a measured part of the run during which the window was not in front, or the mouse or a key came in
disturbed() { grep -E " ba window " "$out/$1.log" | grep -vqE " focus 1 focus_lost 0 input 0( |$)"; }

[ "${BA_WATCH:-}" = 1 ] && : > "$out/watched"
declare -A nr
began=$SECONDS
steps=("$@")
for ((i = 0; i < ${#steps[@]}; i++)); do
  step=${steps[i]}; again=${step##*@}; [ "$again" = "$step" ] && again=0; step=${step%@*}
  if [ -n "${BA_LAST_START_S:-}" ] && [ $((SECONDS - began)) -gt "$BA_LAST_START_S" ]; then echo "== $(date +%T) left out for time: ${steps[*]:i}"; break; fi
  IFS=: read -r kind build variant <<< "$step"
  case $build in old) dir=${BA_OLD:?} ;; new) dir=${BA_NEW:?} ;; mid) dir=${BA_MID:?} ;; a5) dir=${BA_A5:?} ;; *) echo "before-after.sh: no build $build" >&2; exit 2 ;; esac
  key=$kind-$build${variant:+-$variant}; nr[$key]=$(( ${nr[$key]:-0} + 1 )); label=$key-${nr[$key]}
  extra=(); keep=$out/user-$build; order=30
  for v in ${variant//+/ }; do
    case $v in
      4core) extra+=(PIN) ;; tables0) extra+=(MS2_DRAW_TABLES=0) ;; poses0) extra+=(MS2_NATIVE_PLAYER_POSES=0) ;;
      classic) extra+=(--window-ui=classic) ;; gpuprof) extra+=(GPUPROF) ;; global) extra+=(GLOBAL); keep=$out/user-$build-global ;; 60) order=60 ;;
      *) echo "before-after.sh: no variant $v" >&2; exit 2 ;;
    esac
  done
  case $kind in
    first) x=$out/user-first-$build; [ -e "$x" ] && { echo "before-after.sh: $x is there already" >&2; exit 2; }
      run "$label" "$dir" "$x" 600 MS2_BA=start "${extra[@]}" ;;
    cold) [ -e "$keep" ] && { echo "before-after.sh: $keep is there already" >&2; exit 2; }
      run "$label" "$dir" "$keep" 900 MS2_BA=play MS2_BA_WALK="${BA_COLD_WALK:-15}" ${BA_COLD_SCENES:+MS2_BA_SCENES="$BA_COLD_SCENES"} MS2_BA_ORDER=$order "${extra[@]}" ;;
    play) run "$label" "$dir" "$keep" 480 MS2_BA=play MS2_BA_ORDER=$order "${extra[@]}" ;;
    plain) run "$label" "$dir" "$keep" 300 MS2_BA=play MS2_BA_LOGIN=0 MS2_BA_SCENES="${BA_PLAIN_SCENES:-plain,field}" MS2_BA_ORDER=$order "${extra[@]}" ;;
    gpu|options) mkdir -p "$out/$label.shots"
      run "$label" "$dir" "$keep" "${BA_LIMIT_S:-900}" MS2_BA=play MS2_BA_LOGIN=0 MS2_BA_SCENES="$kind" MS2_BA_SHOTS="$out/$label.shots" GPUPROF "${extra[@]}" ;;
    mem) run "$label" "$dir" "$keep" 600 MS2_BA=play MS2_BA_SCENES=none "${extra[@]}" ;;
    windows) run "$label" "$dir" "$keep" 300 MS2_BA=windows MS2_FIRSTUSE="$out/$label.tsv" MS2_FIRSTUSE_STEPS=windows "${extra[@]}" ;;
    *) echo "before-after.sh: no step kind $kind" >&2; exit 2 ;;
  esac
  if [ "${BA_WATCH:-}" = 1 ] && disturbed "$label"; then
    echo "== $label DISTURBED: $(grep -E " ba window " "$out/$label.log" | grep -vE " focus 1 focus_lost 0 input 0( |$)" | sed 's/.* ba window \([^ ]*\).*\( focus .*\)/\1\2;/' | tr '\n' ' ')"
    [ "$kind" = plain ] && [ "$again" -lt 2 ] && steps+=("$step@$((again + 1))")
  fi
done
echo "== $(date +%T) end"
