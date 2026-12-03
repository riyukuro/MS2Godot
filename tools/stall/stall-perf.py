#!/usr/bin/env python3
"""Puts a perf recording of the game under the long frames the stall recorder wrote (game/scripts/StallRecorder.cs).

Record the game with the clock the recorder's rows use and with switch events:
    MS2_STALL=<out>/stalls.tsv DOTNET_PerfMapEnabled=1 DOTNET_PerfMapJitDumpPath=<out>/map ./MS2Godot.x86_64 ...
    perf record -k CLOCK_MONOTONIC --switch-events -F 499 --user-callchains -g -p <game pid> -o <out>/perf.data
then
    tools/stall/stall-perf.py <out>/stalls.tsv <out>/perf.data --maps <out>/map [--perf perf] [--min-ms 100] [--top 8]

For each stall row it prints the main thread's time on a CPU as perf saw it (samples, the hottest leaf functions and the hottest
functions with the stack under them), and its time off a CPU from the switch events: each switch-out with its length, whether the
kernel took the CPU away (preempted: the thread was runnable, so another thread or process had the CPU) or the thread gave it up
(blocked or sleeping: see the row's wchan/syscall columns), and the stack of the last sample before it. JIT-compiled .NET frames
are named from the runtime's perf map (perf-<pid>.map), which perf itself only looks for in /tmp.
"""
import argparse
import bisect
import collections
import csv
import glob
import os
import re
import subprocess
import sys

HEAD = re.compile(r"^\s*(\d+)/(\d+)\s+(\d+)\.(\d+):\s+(.*)$")
FRAME = re.compile(r"^\s+([0-9a-f]+)\s+(.*?)\s+\((.*)\)\s*$")


class Maps:
    """The .NET perf maps: start, size, name per JIT-compiled method or stub."""

    def __init__(self, paths):
        rows = []
        for p in paths:
            with open(p, errors="replace") as f:
                for line in f:
                    parts = line.rstrip("\n").split(" ", 2)
                    if len(parts) == 3:
                        try:
                            rows.append((int(parts[0], 16), int(parts[1], 16), parts[2]))
                        except ValueError:
                            pass
        rows.sort()
        self.starts = [r[0] for r in rows]
        self.rows = rows

    def name(self, ip):
        i = bisect.bisect_right(self.starts, ip) - 1
        if i >= 0:
            s, n, name = self.rows[i]
            if ip < s + n:
                return name
        return None


def frame_name(ip, sym, dso, maps):
    if sym and sym != "[unknown]":
        sym = re.sub(r"\+0x[0-9a-f]+$", "", sym)
        return sym
    named = maps.name(int(ip, 16)) if maps else None
    if named:
        return "[jit] " + named
    return "[unknown " + os.path.basename(dso) + "]"


def read_perf(perf, data, maps, tid_filter=None):
    """Only the thread tid_filter (None: the recorded process's main thread, whose id is the process id). Yields ("sample", tid, ns, [frames leaf first]) and ("switch", tid, ns, "in"/"out", preempt) in time order."""
    cmd = [perf, "script", "-i", data, "--ns", "--show-switch-events", "-F", "pid,tid,time,event,ip,sym,dso"]
    p = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True, errors="replace")
    cur = None
    for line in p.stdout:
        m = HEAD.match(line)
        if m:
            if cur:
                yield cur
                cur = None
            pid, tid = int(m.group(1)), int(m.group(2))
            if tid_filter is None:
                tid_filter = pid
            ns = int(m.group(3)) * 1_000_000_000 + int(m.group(4).ljust(9, "0")[:9])
            rest = m.group(5)
            if tid_filter is not None and tid != tid_filter:
                continue
            if "PERF_RECORD_SWITCH" in rest:
                yield ("switch", tid, ns, "out" if " OUT" in rest else "in", "preempt" in rest)
            else:
                cur = ["sample", tid, ns, []]
            continue
        if cur is not None:
            f = FRAME.match(line)
            if f:
                cur[3].append(frame_name(f.group(1), f.group(2), f.group(3), maps))
    if cur:
        yield cur
    p.wait()


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("stalls")
    ap.add_argument("perfdata")
    ap.add_argument("--maps", help="folder with the runtime's perf-<pid>.map")
    ap.add_argument("--perf", default=os.environ.get("PERF", "perf"))
    ap.add_argument("--tid", type=int, help="the main thread (default: the recorded process id, which is its main thread)")
    ap.add_argument("--min-ms", type=float, default=0, help="only stalls at least this long")
    ap.add_argument("--top", type=int, default=8)
    a = ap.parse_args()

    with open(a.stalls, newline="") as f:
        rows = [r for r in csv.DictReader(f, delimiter="\t") if r["kind"] == "stall" and float(r["frame_ms"]) >= a.min_ms]
    rows.sort(key=lambda r: int(r["start_ns"]))
    if not rows:
        print("no stall rows")
        return 0
    maps = Maps(sorted(glob.glob(os.path.join(a.maps, "perf-*.map")))) if a.maps else None

    tid = a.tid
    windows = [(int(r["start_ns"]), int(r["end_ns"]), r) for r in rows]
    starts = [w[0] for w in windows]
    per = [{"samples": [], "off": []} for _ in windows]
    last_stack = None
    out_at = None
    out_preempt = False
    out_stack = None

    def window_of(ns):
        i = bisect.bisect_right(starts, ns) - 1
        return i if i >= 0 and ns <= windows[i][1] else None

    for ev in read_perf(a.perf, a.perfdata, maps, tid):
        if ev[0] == "sample":
            last_stack = ev[3]
            i = window_of(ev[2])
            if i is not None:
                per[i]["samples"].append(ev[3])
        else:
            _, _, ns, direction, preempt = ev
            if direction == "out":
                out_at, out_preempt, out_stack = ns, preempt, last_stack
            elif out_at is not None:
                # an off-CPU span counts in each window it overlaps
                for i in range(max(0, bisect.bisect_right(starts, out_at) - 1), len(windows)):
                    s, e, _ = windows[i]
                    if s > ns:
                        break
                    lo, hi = max(s, out_at), min(e, ns)
                    if hi > lo:
                        per[i]["off"].append((hi - lo, out_preempt, out_stack))
                out_at = None

    for (s, e, r), d in zip(windows, per):
        print(f"== {r['t_s']} s  frame {r['frame']}  {float(r['frame_ms']):.1f} ms  step {r['step'] or '-'}")
        print(f"   phases: input {r['input']}  phys {r['phys']}  gap {r['gap']}  proc {r['proc']}  post {r['post']}  draw {r['draw']}")
        print(f"   kernel: cpu {r['cpu_ms']}  runqueue {r['runq_ms']}  blocked {r['blocked_ms']}  faults {r['minflt']}/{r['majflt']}  "
              f"gc {r['gc0']}/{r['gc1']}/{r['gc2']} pause {r['gc_pause_ms']}  alloc {r['alloc_kb']} kB  jit {r['jit_n']} ({r['jit_ms']} ms)  pipelines {r['pipelines']}")
        print(f"   sampler: {r['samples']} samples  {r['states_by_phase']}  wchan {r['wchan']}  syscall {r['syscall']}")
        print(f"   machine: psi cpu {r['psi_cpu_ms']} mem {r['psi_mem_ms']} io {r['psi_io_ms']} ms  other cpus busy {r['other_cpus_busy']}")
        samples = d["samples"]
        if samples:
            leaf = collections.Counter(st[0] for st in samples if st)
            incl = collections.Counter()
            for st in samples:
                for fn in set(st):
                    incl[fn] += 1
            print(f"   on cpu: {len(samples)} samples; leaf:")
            for fn, n in leaf.most_common(a.top):
                print(f"      {n:5d}  {fn}")
            print("   inclusive:")
            for fn, n in incl.most_common(a.top * 2):
                print(f"      {n:5d}  {fn}")
        else:
            print("   on cpu: no samples")
        off = sorted(d["off"], key=lambda o: -o[0])
        if off:
            tot = sum(o[0] for o in off) / 1e6
            pre = sum(o[0] for o in off if o[1]) / 1e6
            print(f"   off cpu: {tot:.1f} ms in {len(off)} spans ({pre:.1f} ms preempted, {tot - pre:.1f} ms given up)")
            for ns, preempt, st in off[:3]:
                where = " <- ".join((st or ["?"])[:12])
                print(f"      {ns / 1e6:7.1f} ms {'preempted' if preempt else 'gave up'}  last stack: {where}")
        print()
    return 0


if __name__ == "__main__":
    sys.exit(main())
