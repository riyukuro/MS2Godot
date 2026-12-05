using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Godot;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/gc_recorder_finalize.tscn, run with MS2_GCLOG=&lt;tsv&gt;) that the GC recorder counts finalized
/// objects instead of writing a row for each: <see cref="Count"/> objects of one finalizable type are dropped and collected,
/// the next collections' rows count them and name their type first, the file holds no per-object row, and the process
/// allocates under <see cref="Bound"/> bytes for each (the row per object was a joined string and its boxed numbers on top of
/// the runtime's own event). Quits with 0 when all hold, else 1.
/// </summary>
public partial class GcRecorderFinalizeCheck : Node
{
    const int Count = 20000;
    const long Bound = 400;

    sealed class Dropped
    {
        public long Pad;
        ~Dropped() { Pad++; }
    }

    int frame;
    long before, after;
    readonly List<string> fails = new();

    public override void _Ready()
    {
        if (!GcRecorder.Enabled) { GD.PrintErr("gc recorder finalize: set MS2_GCLOG"); GetTree().Quit(1); return; }
        GcRecorder.Start();
        Settle();
    }

    static void Settle()
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
    }

    static void Drop()
    {
        for (int i = 0; i < Count; i++) _ = new Dropped();
    }

    public override void _Process(double delta)
    {
        frame++;
        if (frame == 10)
        {
            Thread.Sleep(500);   // the events of the settle collections are written before the measured part starts
            before = GC.GetTotalAllocatedBytes(true);
            Drop();
            Settle();
            Thread.Sleep(1500);   // the dispatch thread brings the finalize events
            GC.Collect();         // their row
            Thread.Sleep(1000);
            after = GC.GetTotalAllocatedBytes(true);
        }
        else if (frame == 12)
        {
            long per = (after - before) / Count;
            GD.Print($"gc recorder finalize: {per} B for each finalized object (objects and events included)");
            if (per >= Bound) fails.Add($"{per} B a finalized object, want under {Bound}");
            var lines = File.ReadAllLines(GcRecorder.OutPath).Where(l => !l.StartsWith('#')).ToArray();
            var hdr = lines[0].Split('\t');
            int fin = Array.IndexOf(hdr, "finalized"), top = Array.IndexOf(hdr, "top_finalized");
            if (fin < 0 || top < 0) fails.Add("no finalized columns");
            else
            {
                string name = typeof(Dropped).ToString();
                var rows = lines.Where(l => l.StartsWith("gc\t")).Select(l => l.Split('\t')).Where(r => r.Length > top).ToArray();
                long counted = rows.Sum(r => long.Parse(r[fin]));
                // The stock GC brings all the finalize events before one collection; Satori spreads them over the next few,
                // so the rows that name the type first add up to the count.
                var named = rows.Where(r => r[top].StartsWith(name + "=")).ToArray();
                long namedSum = named.Sum(r => long.Parse(r[top].Split(';')[0].Split('=')[1]));
                GD.Print($"gc recorder finalize: {counted} counted over {rows.Length} rows, {name} first in {named.Length} of them with {namedSum}");
                if (counted < Count) fails.Add($"{counted} finalized counted, want at least {Count}");
                if (namedSum < Count) fails.Add($"the rows that name {name} first count {namedSum}, want at least {Count}");
            }
            int perObject = lines.Count(l => l.StartsWith("ph\t") && l.Split('\t')[2] == "29");
            if (perObject > 0) fails.Add($"{perObject} rows for single finalized objects");
            foreach (var f in fails) GD.PrintErr("gc recorder finalize: " + f);
            GD.Print(fails.Count == 0 ? "gc recorder finalize: OK" : "gc recorder finalize: FAIL");
            GetTree().Quit(fails.Count == 0 ? 0 : 1);
        }
    }
}
