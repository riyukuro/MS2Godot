using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/field_rows.tscn) of what the effect preload reads of the skill, buff and npc tables as a field loads
/// (<see cref="EffectPreload.AddFieldNpcs"/>, <see cref="EffectPreload.AddBook"/>): their files are up to 3 MB each and are inflated from
/// their start for a row whose file is not held, so the rows of all the npcs are read together. No more than <see cref="Npcs"/> passes
/// over a file for a field's npcs, and <see cref="Own"/> for the own skills. <c>-- --fields 2000062,2000023</c>: these fields instead.
/// Quits with 0 when that holds, else 1.
/// </summary>
public partial class FieldRowsCheck : Node
{
    const int Npcs = 24, Own = 4;
    static readonly PropertyInfo passes = typeof(RowFiles).GetProperty("Passes", BindingFlags.Static | BindingFlags.NonPublic);
    static readonly FieldInfo reads = typeof(PackSet).GetField("EncodedReads", BindingFlags.Static | BindingFlags.NonPublic);
    readonly List<string> fails = new();

    static int Passes => passes == null ? 0 : (int)passes.GetValue(null);
    static long Reads => (long)reads.GetValue(null);

    public override void _Ready()
    {
        try { Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        try { NifCache.Clear(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "field rows: ok" : $"field rows: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run()
    {
        var args = OS.GetCmdlineUserArgs();
        int at = Array.IndexOf(args, "--fields");
        int[] fields = (at >= 0 ? args[at + 1] : "2000350,3000017,2000062").Split(',').Select(int.Parse).ToArray();
        var maps = PackSet.Shared(Settings.DataDir);
        var flats = new FlatLibrary(maps);
        foreach (int id in fields)
        {
            if (FieldData.FindById(maps, id) is not { XBlock.Length: > 0 } field) { fails.Add($"field {id} is not in the data"); continue; }
            var map = FieldMap.Load(maps, flats, field.XBlock);
            using var packs = new PackSet(Settings.DataDir);         // its tables have none of their rows
            var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
            using var lease = new NifCache.Lease();
            var regions = World.FieldContents.Regions(packs);
            var pre = new EffectPreload(packs, builder, lease);
            AddChild(pre);
            pre.SetProcess(false);
            pre.AddBuff(1, 1, Ms2.Audio.SoundMusicEffectState.CasterNpc);   // the tables are open
            pre.AddSkill(1, 1, Ms2.Audio.SoundMusicEffectState.CasterNpc);
            _ = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).Skills.Skills.GetSkillData(1);      // and the skills' own, which reads every file once
            // the files' bytes that finding the rows left are gone, as in the middle of a load
            for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            Count(id, "its npcs", Npcs, () => pre.AddFieldNpcs(map, regions, id));
            var job = Ms2.Ui.Skills.JobTable.Load(maps).AllJobs.First();
            var book = new SkillBook { JobGroup = (int)job.JobGroupId, Skills = job.Skills.Select(s => new BookSkill((int)s.SkillId, 1, false, true, false)).ToList() };
            for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            Count(id, "the own skills", Own, () => pre.AddBook(book));
            GD.Print($"field rows: field {id}: {pre.NpcFiles.Count} files and {pre.NpcSkills.Count} skills of npcs, {pre.OwnFiles.Count} files and {pre.OwnSkills.Count} skills of the own PC");
            pre.Free();
        }
    }

    void Count(int field, string what, int most, Action list)
    {
        int p = Passes;
        long r = Reads, b = GC.GetTotalAllocatedBytes(true), t = Stopwatch.GetTimestamp();
        list();
        double ms = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        b = GC.GetTotalAllocatedBytes(true) - b; r = Reads - r; p = Passes - p;
        GD.Print($"field rows: field {field}, {what}: {p} passes over a table file, {r} reads of a pack, {b >> 10} KB of objects, {ms:0} ms");
        if (p > most) fails.Add($"field {field}: {p} passes over the tables' files for {what}, want at most {most}");
    }
}
