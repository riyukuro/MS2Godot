using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/npc_read_ahead.tscn) of the effect preload's list for a boss that arrives in play and is not in the
/// field's list (<see cref="EffectPreload.AddNpc"/>): the frame of its arrival makes less than 0.5 MB of objects, and so do the frames
/// that list it; its body waits till its spawn buffs are listed (<see cref="EffectPreload.SpawnReady"/>); and the files and skills
/// listed are those of a list made at once, in the same order. The bosses are those with the most skills, each of another skill file
/// where there are such, so the tables have none of their rows. Quits with 0 when all hold, else 1.
/// </summary>
public partial class NpcReadAheadCheck : Node
{
    const long Most = 512 << 10;
    const int Bosses = 4;
    readonly List<string> fails = new();
    PackSet packs;
    ModelBuilder builder;
    NifCache.Lease lease;
    EffectPreload pre;
    Queue<NpcRow> bosses;
    NpcRow boss;
    int before, waited;
    long since, most;

    EffectPreload Preload()
    {
        var p = new EffectPreload(packs, builder, lease);
        AddChild(p);
        p.SetProcess(false);        // its frames are this check's
        return p;
    }

    static List<string> Listed(EffectPreload p) => p.NpcFiles.Concat(p.NpcSkills.Select(s => $"{s}")).ToList();

    public override void _Ready()
    {
        packs = PackSet.Shared(Settings.DataDir);
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        lease = new NifCache.Lease();
        var rows = World.FieldContents.Npcs(packs).Rows.OrderBy(r => r.Id).ToList();
        pre = Preload();
        // the tables themselves are open in play: an ordinary monster with a skill and a buff came before
        if (rows.FirstOrDefault(r => !r.IsBoss && r.SkillIds.Length > 0 && r.BuffIds.Length > 0) is { } first) pre.AddNpc(first.Id);
        bosses = new(rows.Where(r => r.IsBoss && r.SkillIds.Length > 0 && r.BuffIds.Length > 0).OrderByDescending(r => r.SkillIds.Distinct().Count())
            .DistinctBy(r => r.SkillIds[0] / 100000).Take(Bosses));
        if (bosses.Count < Bosses) fails.Add($"{bosses.Count} bosses with skills and buffs, want {Bosses}");
    }

    public override void _Process(double delta)
    {
        try
        {
            if (boss == null)
            {
                if (!bosses.TryDequeue(out boss)) { Finish(); return; }
                before = Listed(pre).Count; waited = 0; most = 0;
                since = Stopwatch.GetTimestamp();
                Count(() => pre.AddNpc(boss.Id, true), "its arrival");
                if (Listed(pre).Count > before + 2) fails.Add($"npc {boss.Id}'s skills were listed in the frame of its arrival");
                if (pre.SpawnReady(boss.Id)) fails.Add($"npc {boss.Id}'s body does not wait for its spawn buffs' list");
                pre.UrgentSpawn(boss.Id);
                return;
            }
            waited++;
            Count(pre.ListRead, "a frame that lists it");
            if (pre.ReadingRows)
            {
                if (Stopwatch.GetElapsedTime(since).TotalSeconds < 60) return;
                fails.Add($"npc {boss.Id} is not listed after {waited} frames");
            }
            var got = Listed(pre).ToHashSet();
            // the same list made at once, by a preload of its own
            EffectPreload a = Preload(), b = Preload();
            a.AddNpc(boss.Id);
            b.AddNpc(boss.Id, true);
            while (b.ReadingRows) { System.Threading.Thread.Sleep(1); b.ListRead(); }
            List<string> once = Listed(a), later = Listed(b);
            if (once.Count < 5 || !once.SequenceEqual(later)) fails.Add($"npc {boss.Id}: {later.Count} listed after the read, {once.Count} at once, or in another order");
            if (once.Any(x => !got.Contains(x))) fails.Add($"npc {boss.Id}: {once.Count(x => !got.Contains(x))} of its files or skills not listed");
            a.Free(); b.Free();
            GD.Print($"npc read ahead: boss {boss.Id}, {boss.SkillIds.Length} skills, {boss.BuffIds.Length} buffs: {once.Count} listed after {waited} frames, at most {most >> 10} KB in a frame");
            boss = null;
        }
        catch (Exception e) { fails.Add(e.ToString()); Finish(); }
    }

    void Count(Action part, string what)
    {
        long b = GC.GetAllocatedBytesForCurrentThread();
        part();
        b = GC.GetAllocatedBytesForCurrentThread() - b;
        most = Math.Max(most, b);
        if (b > Most) fails.Add($"npc {boss.Id}: {b >> 10} KB of objects in {what}, want at most {Most >> 10}");
    }

    void Finish()
    {
        SetProcess(false);
        try { pre?.Free(); lease?.Dispose(); NifCache.Clear(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "npc read ahead: ok" : $"npc read ahead: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}
