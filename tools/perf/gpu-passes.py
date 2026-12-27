#!/usr/bin/env python3
"""The graphics card's time split by pass, from the `ba pass` lines of BeforeAfter's gpu and options scenes.

  gpu-passes.py <run.log>...            the gpu scene: every pass with the HUD shown and hidden (median of the windows)
  gpu-passes.py --options <run.log>...  the options scene: each option against the two untouched windows around it
  gpu-passes.py --lowest <run.log>...   the options scene on a busy machine: the lowest window of every pass, per option

The first two print the median of the windows' medians. An option's price is also given as a share of the untouched frame, which a
change of the card's clock between two runs does not move.

A card that is kept half busy lowers its memory clock, and every pass then takes longer. before-after.sh logs the clocks twice
a second beside the run (NAME.clocks): a window in which the memory clock (AMD: the core clock) left its highest step is
dropped, and the number of dropped windows is printed.
"""
import collections, os, re, statistics as st, sys

LINE = re.compile(r'ba pass (\S+) frames (\d+) p50 (\S+) p25 (\S+) name (.*)')
GROUPS = [('Shadows', 'sun map drawn'), ('Depth Pre-Pass', 'depth pre-pass'), ('Opaque Pass', 'opaque pass'),
          ('Post Transparent', 'post effect'), ('8-bit Transparent', 'see-through copies'), ('Transparent', 'see-through draws'),
          ('CanvasItems', 'user interface'), ('Tonemap', 'tonemap')]


def group(name):
    if name == 'TOTAL':
        return 'total'
    for key, to in GROUPS:
        if key in name:
            return to
    return 'other'


WINDOW = re.compile(r'^\s*([\d.]+) ba window (\S+) frames (\d+) fps ([\d.]+)')


def unsteady(path):
    """The windows of a run in which the clock moved."""
    clocks = re.sub(r'\.log$', '.clocks', path)
    if not os.path.exists(clocks):
        return set()
    rows = [[float(x) if x.strip().replace('.', '').isdigit() else 0.0 for x in line.split(',')[:2]] for line in open(clocks)]
    rows = [r if len(r) == 2 else [0.0, 0.0] for r in rows]
    amd = max((r[1] for r in rows), default=0) <= 100   # core clock, busy %
    values = [r[0] if amd else r[1] for r in rows]
    floor = max(values, default=0) * (0.95 if amd else 1)
    bad = set()
    for line in open(path, errors='replace'):
        if m := WINDOW.search(line):
            end, length = float(m[1]), int(m[3]) / max(float(m[4]), 1e-3)
            if any(v < floor for v in values[max(int((end - length) * 2), 0):int(end * 2) + 1]):
                bad.add(m[2])
    return bad


def read(path):
    d = collections.defaultdict(lambda: collections.Counter())
    for line in open(path, errors='replace'):
        if m := LINE.search(line):
            d[m[1]][group(m[5])] += float(m[3])
    bad = unsteady(path) & d.keys()
    if bad:
        print(f'{path}: {len(bad)} of {len(d)} windows dropped, the clock moved')
    return collections.defaultdict(collections.Counter, {n: w for n, w in d.items() if n not in bad})


def lowest(runs, order):
    """Work beside the game only ever adds time: with a few windows of each option the lowest is the steadiest figure."""
    rows = collections.defaultdict(list)
    for r in runs:
        for name, w in r.items():
            rows['untouched' if name.startswith('base') else re.sub(r'^opt_\d+_', '', name)].append(w)
    print(f"{'option':28}{'n':>3}{'sum':>8}   " + ' '.join(f'{g[:13]:>13}' for g in order[1:]))
    for name, l in rows.items():
        low = [min(w[g] for w in l) for g in order[1:]]
        print(f'{name:28}{len(l):3}{sum(low):8.2f}   ' + ' '.join(f'{v:13.2f}' for v in low))


def main(args):
    options = '--options' in args
    order = ['total', 'opaque pass', 'sun map drawn', 'depth pre-pass', 'see-through copies', 'see-through draws', 'post effect', 'user interface', 'tonemap', 'other']
    runs = [read(p) for p in args if not p.startswith('--')]
    if '--lowest' in args:
        return lowest(runs, order)
    if not options:
        sides = {s: [w for r in runs for n, w in r.items() if n.startswith(s)] for s in ('hud_shown', 'hud_hidden')}
        print(f"windows {len(sides['hud_shown'])} + {len(sides['hud_hidden'])}\n{'pass':28}{'shown':>8}{'hidden':>8}{'HUD':>8}")
        for g in order:
            a, b = (st.median(w[g] for w in sides[s]) for s in ('hud_shown', 'hud_hidden'))
            print(f'{g:28}{a:8.2f}{b:8.2f}{a - b:+8.2f}')
        return
    rows = collections.defaultdict(list)
    for r in runs:
        for name, w in r.items():
            if m := re.match(r'opt_(\d+)_(.*)', name):
                before, after = r.get(f'base_{m[1]}a'), r.get(f'base_{m[1]}b')
                if before and after:
                    rows[m[2]].append((w, {g: (before[g] + after[g]) / 2 for g in order}))
    print(f"{'option':28}{'n':>3}{'untouched':>10}{'with it':>9}{'price':>8}{'share':>8}   " + ' '.join(f'{g[:13]:>13}' for g in order[1:]))
    for name, l in rows.items():
        base = st.median(b['total'] for _, b in l)
        price = st.median(w['total'] - b['total'] for w, b in l)
        share = st.median(w['total'] / b['total'] - 1 for w, b in l)
        print(f"{name:28}{len(l):3}{base:10.2f}{base + price:9.2f}{price:+8.2f}{share * 100:+7.0f}%   "
              + ' '.join(f"{st.median(w[g] - b[g] for w, b in l):+13.2f}" for g in order[1:]))


main(sys.argv[1:])
