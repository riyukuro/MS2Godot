using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_key_effect_urgent.tscn) of an npc that comes in play with its body on workers, its skills'
/// effects listed in the field's preload before its bodies' key effects (EffectPreload.AddNpc, then NpcLayer.ListKeyEffects):
/// - when one of its sequences starts, the effects of that sequence's text keys are built before the files listed earlier
///   (EffectPreload.UrgentBodyKeys), so a key a moment after the start parses no scene in its frame;
/// - no other file is put forward, and the list is still worked through to its end.
/// MS2_KEYFX_NPC (comma list, default bosses with many skills) names the rows; the first one of this data with a sequence whose key effects
/// are not ready while other files are listed before them is taken. Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcKeyEffectUrgentCheck : Node3D
{
    readonly List<string> fails = new();
    void Check(bool ok, string what) { if (!ok) fails.Add(what); }

    NpcLayer layer;
    EffectPreload pre;
    NifCache.Lease lease;
    Queue<int> ids;
    Func<bool> covered;
    long since;
    int npc, obj = 70;

    public override void _Ready()
    {
        covered = NpcLayer.Covered;
        NpcLayer.Covered = () => false;     // in play, after the loading screen
        var packs = PackSet.Shared(Settings.DataDir);
        var table = new NpcTable(packs);
        ids = new((System.Environment.GetEnvironmentVariable("MS2_KEYFX_NPC") ?? "23000033,23000101,23000080,23000088,24000409")
            .Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse)
            .Where(id => table.Find(id) is { } r && !string.IsNullOrEmpty(r.Kfm)));
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        lease = new NifCache.Lease();
        AddChild(pre = new EffectPreload(packs, builder, lease));
        pre.SetProcess(false);              // its steps are this check's
        var gate = new World.OffscreenAnimation();
        AddChild(gate);
        layer = new NpcLayer(packs, builder, table, this) { GateOf = () => gate, Preload = pre, BodiesOnWorkers = () => true };
        Next();
    }

    /// <summary>The next row's npc comes in play.</summary>
    void Next()
    {
        if (ids.Count == 0) { fails.Add("no row of this data has a sequence with key effects listed behind other files"); Finish(); return; }
        npc = ids.Dequeue();
        layer.Add(new NpcAddedEvent(0, new FieldAddNpc { ObjectId = ++obj, NpcId = npc }));
        since = Stopwatch.GetTimestamp();
    }

    public override void _Process(double delta)
    {
        if (layer == null) return;
        try
        {
            if (pre.ReadingRows) pre.ListRead();
            layer.Process((float)delta);
            if (layer.BodyPending(obj))
            {
                if (!pre.SpawnReady(npc)) pre.Step();   // the files its spawn waits for, as the frames do
                if (Stopwatch.GetElapsedTime(since).TotalSeconds < 120) return;
                fails.Add($"npc {npc} has no body after 120 s");
                Finish();
                return;
            }
            if (!Order()) { Next(); return; }
        }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        Finish();
    }

    /// <summary>False when the row has no sequence to see it on.</summary>
    bool Order()
    {
        // the files each sequence's keys play, as StepNpcKeys hands them on
        var files = new Dictionary<string, List<string>>();
        foreach (var (sequence, text) in layer.ModelSequenceKeys(npc))
        {
            if (string.IsNullOrEmpty(text)) continue;
            if (!files.TryGetValue(sequence, out var of)) files[sequence] = of = new();
            var sink = new PcEffectKeys { Insert = of.Add, Spawn = f => { of.Add(f); return 1; }, Remove = _ => { } };
            sink.Key(text, sequence);
        }
        var list = pre.NpcFiles.ToList();
        foreach (var (sequence, of) in files.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var want = of.Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !pre.Ready(f)).ToList();
            if (want.Count == 0) continue;
            int first = want.Min(f => list.FindIndex(l => l.Equals(f, StringComparison.OrdinalIgnoreCase)));
            var before = list.Take(Math.Max(first, 0)).Where(f => !pre.Ready(f)).ToList();
            if (before.Count < 5) continue;     // too few to tell the order by
            Check(layer.PlaySequence(obj, sequence) != null, $"npc {npc} did not play {sequence}");
            int steps = 0;
            long t0 = Stopwatch.GetTimestamp();
            while (want.Any(f => !pre.Ready(f)) && pre.Step() && Stopwatch.GetElapsedTime(t0).TotalSeconds < 120) steps++;
            int built = before.Count(pre.Ready);
            GD.Print($"npc key effect urgent: npc {npc} plays {sequence}: {string.Join(", ", want)} ready after {steps} steps, {built} of the {before.Count} files listed before ready too");
            Check(want.All(pre.Ready), $"{sequence}'s key effects are not ready after {steps} steps");
            Check(built == 0, $"{built} of the {before.Count} files listed before {sequence}'s key effects were built before them");
            while (pre.Step() && Stopwatch.GetElapsedTime(t0).TotalSeconds < 120) steps++;
            Check(EffectPreload.Queued == 0, $"{EffectPreload.Queued} listed files left after {steps} steps");
            return true;
        }
        return false;
    }

    void Finish()
    {
        SetProcess(false);
        try { layer?.DropModelPrep(); pre?.Free(); lease?.Dispose(); NifCache.Clear(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        if (covered != null) NpcLayer.Covered = covered;
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "npc key effect urgent: ok" : $"npc key effect urgent: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
