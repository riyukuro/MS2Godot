#!/usr/bin/env python3
"""before-after.py <run folder> [keys]: the medians of a tools/perf/before-after.sh folder, one line per measure, one column per
build and variant, "median (worst) n". keys: comma list of the window values to show (default: the ones a report needs)."""
import collections, csv, glob, os, re, statistics, sys

LOWER = {"fps", "low1_fps"}   # here the smallest value is the worst
KEYS = "fps,low1_fps,frame_p50,frame_max,over25,over50,main_cpu,other_cpu,render_p50,gpu_p50,draws,pipelines"


def number(v):
    try:
        return float(v)
    except ValueError:
        return None


def main():
    out = sys.argv[1]
    keys = (sys.argv[2] if len(sys.argv) > 2 else KEYS).split(",")
    got = collections.defaultdict(lambda: collections.defaultdict(list))   # measure -> column -> values
    watched = os.path.exists(os.path.join(out, "watched"))   # before-after.sh with BA_WATCH=1
    for path in sorted(glob.glob(os.path.join(out, "*.log"))):
        m = re.match(r"(first|cold|play|plain|mem|windows)-(old|new|mid|a5)(-.+?)?-(\d+)\.log$", os.path.basename(path))
        if not m:
            continue
        kind, build, variant = m.group(1), m.group(2), (m.group(3) or "").replace("-60", "")
        col = build + variant
        cold = kind in ("first", "cold")
        tag = "cold " if kind == "cold" else ""
        for line in open(path, encoding="utf-8", errors="replace"):
            b = re.match(r"\s*([\d.]+) ba (\w+) (.*)", line)
            if b:
                what, rest = b.group(2), b.group(3).split()
                if what == "FAIL":
                    print("FAILED", path, line.strip())
                elif what == "startpage":
                    got[("first start" if cold else "later start") + " s"][col].append(float(rest[1]))
                elif what == "login":
                    got[f"{tag}login {rest[1]} list s"][col].append(float(rest[3]))
                    got[f"{tag}login {rest[1]} map s"][col].append(float(rest[5]))
                elif rest[0] == "map":
                    got[f"{tag}{what} map s"][col].append(float(rest[3]))
                elif what == "window" and watched and not re.search(r" focus 1 focus_lost 0 input 0( |$)", line):
                    print("LEFT OUT, somebody was at the machine:", os.path.basename(path), rest[0])
                elif what in ("window", "memory", "gpumemory", "total"):
                    name = rest.pop(0) if what in ("window", "total") else ""
                    if what == "total":
                        head, _, load = " ".join(rest).partition(" | loading")
                        rest = head.split() + ["load_" + r if i % 2 == 0 else r for i, r in enumerate(load.split())]
                    for k, v in zip(rest[::2], rest[1::2]):
                        if number(v) is not None and (what != "window" or k in keys):
                            got[f"{tag}{what} {name} {k}".replace("  ", " ")][col].append(float(v))
                continue
            w = re.search(r"first use: (\w+) (first|repeat) open ([\d.]+) ms", line)
            if w:
                got[f"open {w.group(1)} {w.group(2)} call ms"][col].append(float(w.group(3)))
        tsv = path[:-4] + ".tsv"
        if os.path.exists(tsv):   # the whole frame a window opened in, and the longest frame while it was open
            rows = list(csv.DictReader(open(tsv), delimiter="\t"))
            by = collections.defaultdict(list)
            for r in rows:
                step = r.get("step") or ""
                if step.startswith("open:"):
                    by[step].append(float(r["ms"]))
            for step, ms in by.items():
                _, name, rnd = step.split(":")
                got[f"open {name} {rnd} longest frame ms"][col].append(max(ms))
        space = path[:-4] + ".space"
        if cold and os.path.exists(space):
            for line in open(space):
                mb, p = line.rstrip("\n").split("\t")
                got["space MB " + re.sub(r".*/user-[^/]*/", "", p)][col].append(float(mb))
    cols = sorted({c for v in got.values() for c in v}, key=lambda c: (c.count("-"), {"mid": 0, "a5": 1, "old": 2, "new": 3}[c.split("-")[0]], c))
    print("\t".join(["measure"] + cols))
    for name, v in got.items():
        cells = []
        for c in cols:
            x = v.get(c)
            low = name.split()[-1] in LOWER
            cells.append("-" if not x else f"{statistics.median(x):g} ({(min if low else max)(x):g}) {len(x)}")
        print("\t".join([name] + cells))


main()
