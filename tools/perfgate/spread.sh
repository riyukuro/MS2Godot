#!/bin/bash
# The spread of the frame times: how far the worst 1 % and the worst 0.1 % of the frames are over the median, held to the
# limits of tools/perfgate/spread.json. README.md, "The spread of the frame times", says how the limits were taken.
#
#   *** Times: it needs a quiet machine, and it opens a game window (1280x720) for about 30 s per case and round.
#
#   tools/perfgate/spread.sh -e EXPORT_DIR -o OUT_DIR [-r ROUNDS] [CASE...]
#     -e  a release export with the tests in it (tools/perfgate/census.sh without -e makes one in build/census/export)
#     -o  a new folder for the logs, the pictures and run.json
#     -r  rounds over the cases (default 3); a case's value is the median of its rounds
#     CASE: town50 mobs100 bosshits drops300 windows (the default: all five)
#   SPREAD_CPUS: the cores the game may use, as taskset takes them ("0-5"): the limits are per device and core count.
#   CENSUS_ARGS, CENSUS_DISPLAY_DRIVER, MS2_DATA, MS2_NIFXML: as census.sh takes them (e.g. CENSUS_ARGS="--gpu-index 1").
#   The game must present to a real display: the copy to a test X server takes most of a frame there.
# Exit codes: 0 within the limits; 1 a value over its limit; 2 an error, a machine without limits, or a busy machine.
set -u
root=$(cd "$(dirname "$0")/../.." && pwd)
exp= out= rounds=3
while getopts "e:o:r:" o; do
  case $o in e) exp=$OPTARG ;; o) out=$OPTARG ;; r) rounds=$OPTARG ;; *) sed -n 7,17p "$0" >&2; exit 2 ;; esac
done
shift $((OPTIND - 1))
[ -n "$exp" ] && [ -n "$out" ] || { sed -n 7,17p "$0" >&2; exit 2; }
[ -e "$out/run.json" ] || [ -e "$out/1" ] && { echo "spread: $out holds a run already" >&2; exit 2; }
mkdir -p "$out" && out=$(cd "$out" && pwd) || exit 2
[ $# -gt 0 ] || set -- town50 mobs100 bosshits drops300 windows
pin=(); [ -n "${SPREAD_CPUS:-}" ] && pin=(taskset -c "$SPREAD_CPUS")
dotnet build -nologo -v q "$root/tools/PerfGate" > "$out/build.log" 2>&1 || { echo "spread: the build failed ($out/build.log)" >&2; exit 2; }
gate=$root/tools/PerfGate/bin/Debug/net8.0/PerfGate.dll
# every run does the same work in the same frame (--fixed-fps); vsync is off, so the frames follow each other at once
export MS2_CENSUS_SPREAD=1 MS2_CENSUS_FRAMES=${MS2_CENSUS_FRAMES:-3000} CENSUS_ARGS="--fixed-fps 60 ${CENSUS_ARGS:-}"
dirs=()
for r in $(seq "$rounds"); do
  "${pin[@]}" "$root/tools/perfgate/census.sh" -e "$exp" -o "$out/$r" "$@" || { echo "spread: round $r failed" >&2; exit 2; }
  dirs+=("$out/$r")
done
dotnet "$gate" spread "$out/run.json" "${dirs[@]}" || exit 2
[ -n "${SPREAD_BASELINE-x}" ] || exit 0   # SPREAD_BASELINE= (empty): a run to make limits from
dotnet "$gate" spread-compare "${SPREAD_BASELINE:-$root/tools/perfgate/spread.json}" "$out/run.json"
