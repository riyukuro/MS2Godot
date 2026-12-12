#!/usr/bin/env python3
"""First-use stutter census table from MS2_FIRSTUSE rows (game/scripts/FirstUseCensus.cs).

    python3 -I tools/stall/firstuse-census.py RUN1.tsv [RUN2.tsv] [--factor 2] [--min-ms 8]

A spike is a frame over FACTOR times the median frame of its run (and over MIN-MS, so a 3 ms median does not make 7 ms a
spike). For each spike: the step it ran in, the frame ms, the pipeline compilations by source, the JIT methods and the JIT
ms (the jit_us column, main thread; older files lack it and count 0), the collections and the cause. With two runs (first, then second with the cache kept) the table puts the same step side by side.
The cause is the first that holds: pipelines (a draw or surface or mesh compile) > specialization > canvas > JIT > GC > load
(objects or video memory grew) > other.
"""
import argparse, csv, statistics, collections

def load(path):
    rows = []
    with open(path, newline='') as f:
        for r in csv.DictReader(f, delimiter='\t'):
            rows.append({k: (v if k == 'step' else float(v)) for k, v in r.items()})
    return rows

def cause(r):
    if r['draw'] or r['surface'] or r['mesh']: return 'pipeline(' + ','.join(k for k in ('draw', 'surface', 'mesh') if r[k]) + ')'
    if r['spec']: return 'pipeline(spec)'
    if r['canvas']: return 'pipeline(canvas)'
    if r['jit'] > 20: return 'jit'
    if r['gc2'] or r['gc0']: return 'gc'
    if r['objects'] > 200 or r['alloc_kb'] > 4000: return 'load'
    return 'other'

def spikes(rows, factor, min_ms):
    med = statistics.median(r['ms'] for r in rows)
    return med, [r for r in rows if r['ms'] > max(med * factor, min_ms)]

def step_key(s):
    return s if s else '-'

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('runs', nargs='+')
    ap.add_argument('--factor', type=float, default=2.0)
    ap.add_argument('--min-ms', type=float, default=8.0)
    a = ap.parse_args()
    data = []
    for p in a.runs:
        rows = load(p)
        med, sp = spikes(rows, a.factor, a.min_ms)
        data.append((p, rows, med, sp))
        print(f'{p}: {len(rows)} frames, median {med:.2f} ms, {len(sp)} spikes, worst {max(r["ms"] for r in rows):.1f} ms, '
              f'pipeline compiles total {int(sum(r["canvas"]+r["mesh"]+r["surface"]+r["draw"]+r["spec"] for r in rows))}')
    # per step: worst spike ms, sum of spike ms, pipelines in the step, cause of the worst
    def per_step(rows, sp):
        by = collections.OrderedDict()
        for r in rows:
            e = by.setdefault(step_key(r['step']), {'n': 0, 'worst': 0.0, 'worst_row': None, 'pipes': 0, 'jit_ms': 0.0, 'spikes': 0, 'spike_ms': 0.0})
            e['n'] += 1
            e['pipes'] += int(r['canvas'] + r['mesh'] + r['surface'] + r['draw'] + r['spec'])
            e['jit_ms'] += r.get('jit_us', 0.0) / 1000.0
            if r['ms'] > e['worst']: e['worst'], e['worst_row'] = r['ms'], r
        for r in sp:
            e = by[step_key(r['step'])]; e['spikes'] += 1; e['spike_ms'] += r['ms']
        return by
    tables = [per_step(rows, sp) for _, rows, _, sp in data]
    steps = list(tables[0].keys())
    for t in tables[1:]:
        steps += [s for s in t if s not in steps]
    hdr = 'step'.ljust(34) + ''.join(f' | run{i+1}: worst ms  spikes  pipes  jit ms  cause'.ljust(54) for i in range(len(tables)))
    print(); print(hdr)
    for s in steps:
        line = s.ljust(34)
        for t in tables:
            e = t.get(s)
            if not e: line += ' | ' + '-'.ljust(51); continue
            c = cause(e['worst_row']) if e['worst_row'] and e['spikes'] else '-'
            line += f' | {e["worst"]:10.1f} {e["spikes"]:7d} {e["pipes"]:6d} {e["jit_ms"]:7.1f}  {c}'.ljust(54)
        print(line)
    print('\ncause groups (spike frames, summed ms over the median), run by run:')
    for p, rows, med, sp in data:
        g = collections.defaultdict(lambda: [0, 0.0])
        for r in sp:
            c = cause(r); g[c][0] += 1; g[c][1] += r['ms'] - med
        print(' ', p)
        for c, (n, ms) in sorted(g.items(), key=lambda kv: -kv[1][1]):
            print(f'    {c:22s} {n:4d} frames {ms:9.1f} ms')

main()
