#!/usr/bin/env python3
"""What the slow frames of a frame_share.tscn run (game/tests/FrameShareCheck.cs) have more of than the ordinary ones.

frame-share.py [--clean] RUN [part [entries]]    RUN.tsv and RUN.bin, as --out RUN wrote them
--clean: only the frames in which the main thread never stood ready without a core (0.03 ms at most), ordered by its time on a
core: on a machine with other work the longest entry is the one most often interrupted, and would be taken for the cause.

A frame's own work is its wall time without "engine: before the frame's first step", where a capped run sleeps. For each part: the
average, the median, the mean of the worst 1 % and 0.1 % of that work; then per entry its mean in the frames round the median, in the
worst 1 %, the difference (the entry's share of the gap), how many of the worst frames have it far over its own usual cost, and how
regular its dear frames are (the median time between them and the middle half's spread).
"""
import sys

import numpy as np


def load(path):
    head = open(path + ".tsv", encoding="utf-8").read().split("\n")
    off = next(l for l in head if l.startswith("#off "))[5:].split(";")
    cols = [l for l in head if l and not l.startswith("#off ")]
    return cols, off, np.fromfile(path + ".bin", dtype=np.float32).reshape(-1, len(cols))


def main():
    args = [x for x in sys.argv[1:] if x != "--clean"]
    clean = len(args) < len(sys.argv) - 1
    path = args[0]
    only = int(args[1]) if len(args) > 1 else None
    top = int(args[2]) if len(args) > 2 else 25
    cols, off, a = load(path)
    at = {c: i for i, c in enumerate(cols)}
    ms = [i for i, c in enumerate(cols) if c.startswith("ms ")]
    sleep = at["ms engine: before the frame's first step"]
    for p, name in enumerate(off):
        if only is not None and p != only:
            continue
        r = a[a[:, 0] == p]
        if clean:
            print(f"   clean frames: {(r[:, at['ready']] < 0.03).mean() * 100:.0f} %")
            r = r[r[:, at["ready"]] < 0.03]
        if len(r) < 200:
            continue
        work = r[:, at["on_core"]] if clean else r[:, ms].sum(1) - r[:, sleep]
        order = np.argsort(work)
        n = len(r)
        one, tenth = max(1, n // 100), max(1, n // 1000)
        slow, mid = order[-one:], order[n // 2 - n // 20:n // 2 + n // 20]
        med = work[order[n // 2]]
        print(f"## {name}: {n} frames; own work average {work.mean():.3f} median {med:.3f} "
              f"worst 1 % {work[slow].mean():.3f} (+{work[slow].mean() - med:.3f}) worst 0.1 % {work[order[-tenth:]].mean():.3f}")
        for c in ("wall", "on_core", "ready", "phys_steps", "gcs", "gc_pause", "bytes", "render_core", "render_ready", "ui_frames", "jit"):
            if c not in at:
                continue
            v = r[:, at[c]]
            print(f"   {c:11s} round the median {v[mid].mean():10.3f}   worst 1 % {v[slow].mean():10.3f}   all {v.mean():10.3f}")
        rows = []
        for i in ms:
            if i == sleep:
                continue
            v = r[:, i]
            q, spread = np.median(v), np.percentile(v, 99)
            dear = v > max(q * 2, q + 0.05)
            when = r[dear][:, at["at_s"]] + 1000 * r[dear][:, 1]
            gaps = np.diff(when) * 1000
            gaps = gaps[gaps < 100000]
            beat = f"{np.median(gaps):7.1f} [{np.percentile(gaps, 25):.0f}-{np.percentile(gaps, 75):.0f}]" if len(gaps) > 3 else "      -"
            b = r[:, at["bytes " + cols[i][3:]]]
            rows.append((v[slow].mean() - v[mid].mean(), cols[i][3:], v[mid].mean(), v[slow].mean(), v.mean(), spread, dear[slow].mean(), beat, b.mean(), b[slow].mean()))
        rows.sort(key=lambda x: -x[0])
        print(f"   {'entry':44s} {'median':>7s} {'worst':>7s} {'more':>7s} {'mean':>7s} {'p99':>7s} {'dear%':>6s}  {'every ms [middle half]':24s} {'bytes':>8s} {'worst':>8s}")
        for d, e, m, s, mean, sp, hit, beat, b, bs in rows[:top]:
            print(f"   {e[:44]:44s} {m:7.3f} {s:7.3f} {d:+7.3f} {mean:7.3f} {sp:7.3f} {hit * 100:6.0f}  {beat:24s} {b:8.0f} {bs:8.0f}")


main()
