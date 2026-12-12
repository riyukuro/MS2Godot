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
/// Perf probe (res://tests/effect_first_load.tscn, on a display, game data) of a skill effect's first play against its
/// repeat. MS2_FXLOAD_SKILLS (comma separated skill ids, a ":level" suffix picks the level, default 1) names the skills;
/// each one's effect files (its motions' motionEffect, tag effects, end / loop effects and hit effects, SkillTable) play
/// one at a time through CombatLayer.PlayEffect in front of one camera, MS2_FXLOAD_GAP frames apart (default 20), with
/// vsync off and no fps cap. The whole list plays twice: the first round loads, the second repeats. For each effect it
/// records the Play call's own time, the worst frame of the gap, the pipelines the renderer compiled and the textures the
/// model cache gained; one "fx first load:" line per skill and round, a "fx first load total:" line per round, then quits 0.
/// With MS2_FXLOAD_FIELDCHANGE=1 a third round comes first after the first: a field change (the old field's lease released,
/// a new field node, effect layer and model builder), so it measures what a field change pays again.
/// With MS2_FXLOAD_PRELOAD=1 the field load's effect preload (Net.EffectPreload) works the same files through before the
/// first round and prints its time ("fx first load preload:"), so the first round measures a preloaded first play.
/// </summary>
public partial class EffectFirstLoadCheck : Node3D
{
    /// <summary>Called with the step label at each play (and "" between): a profiler can split its frames by it.</summary>
    public static Action<string> OnStep;

    sealed class Item { public int Skill; public string Xml; }
    sealed class Rec { public double PlayMs, WorstMs, SumMs; public long Pipes; public int Tex, Frames; }

    readonly List<Item> items = new();
    Rec[,] recs;
    CombatLayer combat;
    PackSet packs;
    NifCache.Lease lease;
    ModelBuilder builder;
    Node3D field;
    int rounds = 2;
    static readonly string[] RoundNames = { "first", "repeat" }, FieldChangeNames = { "first", "fieldchange", "repeat" };
    readonly Stopwatch sw = new();
    int frame, gap, slot = -1, round;
    long pipes0; int tex0;
    double settleWorst, settleSum;
    Rid vp;

    static readonly RenderingServer.RenderingInfo[] PipeKinds = {
        RenderingServer.RenderingInfo.PipelineCompilationsCanvas, RenderingServer.RenderingInfo.PipelineCompilationsMesh,
        RenderingServer.RenderingInfo.PipelineCompilationsSurface, RenderingServer.RenderingInfo.PipelineCompilationsDraw,
        RenderingServer.RenderingInfo.PipelineCompilationsSpecialization };

    static long Pipes()
    {
        long n = 0;
        foreach (var k in PipeKinds) n += (long)RenderingServer.GetRenderingInfo(k);
        return n;
    }

    /// <summary>The pipeline compilations so far by source (canvas, mesh, surface, draw, specialization).</summary>
    static string PipeSplit() => string.Join("/", PipeKinds.Select(k => RenderingServer.GetRenderingInfo(k)));

    public override void _Ready()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        gap = int.TryParse(System.Environment.GetEnvironmentVariable("MS2_FXLOAD_GAP"), out var g) && g > 2 ? g : 20;
        packs = PackSet.Shared(Settings.DataDir);
        // the archives every field build opens (Field.Load's Prefetch): a skill plays in a loaded field, so they are open
        foreach (var a in new[] { "Resource/Exported", "Resource/Model/Map", "Resource/Model/Effect", "Resource/Model/Npc",
                     "Resource/Model/Textures", "Resource/Image", "Resource/Model/Character", "Resource/Model/Item" })
            packs.Exists(a, "");
        if (System.Environment.GetEnvironmentVariable("MS2_FXLOAD_FIELDCHANGE") == "1") rounds = 3;
        NewField();
        var skills = SkillTable.For(packs);
        string list = System.Environment.GetEnvironmentVariable("MS2_FXLOAD_SKILLS") ?? "300001";
        // a token "105*" names every skill whose id starts with 105 (a job's whole list), each at level 1
        var toks = new List<string>();
        foreach (var t in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (t.EndsWith('*')) toks.AddRange(skills.Ids.Where(i => i.ToString().StartsWith(t.TrimEnd('*'))).OrderBy(i => i).Select(i => i.ToString()));
            else toks.Add(t);
        foreach (var tok in toks)
        {
            var p = tok.Split(':');
            int id = int.Parse(p[0]), level = p.Length > 1 ? int.Parse(p[1]) : 1;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0, n = skills.MotionCount(id, level); i < n; i++)
            {
                var mo = skills.Motion(id, level, i);
                var files = new List<string> { mo.MotionEffect, mo.EndEffect, mo.LoopKeepEffect, mo.LoopEndEffect, mo.LoopEffect,
                    mo.SplashInvokeEffect, mo.SplashEndEffect, mo.SplashDurationCastEffect };
                if (mo.TagEffects != null) files.AddRange(mo.TagEffects.Values);
                files.AddRange(mo.HitEffects);
                foreach (var f in files)
                    if (!string.IsNullOrEmpty(f) && seen.Add(f)) items.Add(new Item { Skill = id, Xml = f });
            }
            if (seen.Count == 0) GD.Print($"fx first load: skill {id} level {level} names no effect file");
        }
        if (System.Environment.GetEnvironmentVariable("MS2_FXLOAD_PRELOAD") == "1")
        {
            // the field load's preload (Net.EffectPreload) over the same files before the first round
            var pre = new Net.EffectPreload(packs, builder, lease);
            foreach (var it in items) pre.AddFile(it.Xml, Ms2.Audio.SoundMusicEffectState.CasterNpc);
            while (pre.Step()) { }
            GD.Print($"fx first load preload: {pre.Files} effect files, {pre.Scenes} scenes, {pre.Built} built, {pre.Ms:0.0} ms, longest step {pre.MaxStepMs:0.0} ms");
            AddChild(pre);   // its effects draw once in the settle frames (the field load's frames behind the loading screen)
        }
        recs = new Rec[rounds, items.Count];
        var cam = new Camera3D { Far = 100000, Fov = 50 };
        AddChild(cam);
        cam.LookAtFromPosition(new Vector3(0, 500, 900), Vector3.Zero);
        cam.Current = true;
        vp = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(vp, true);
    }

    public override void _Process(double delta)
    {
        double ms = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        frame++;
        if (frame < 30)                               // the window and the first frames settle (and draw the preload's effects)
        {
            if (frame > 1) settleWorst = Math.Max(settleWorst, ms);
            settleSum += ms;
            if (frame == 29) GD.Print($"fx first load settle: 29 frames {settleSum:0.0} ms, worst {settleWorst:0.00} ms, pipelines {Pipes()} ({PipeSplit()})");
            return;
        }
        if (slot >= 0)
        {
            var r = recs[round, slot];
            r.Frames++; r.SumMs += ms; r.WorstMs = Math.Max(r.WorstMs, ms);
            if (r.Frames < gap) return;
            r.Pipes = Pipes() - pipes0;
            r.Tex = NifCache.Count.Textures - tex0;
            OnStep?.Invoke("");
        }
        if (++slot >= items.Count)
        {
            Report(round);
            slot = 0;
            if (++round == rounds) { GetTree().Quit(0); SetProcess(false); return; }
            if (rounds == 3 && round == 1) NewField();
        }
        var it = items[slot];
        OnStep?.Invoke($"r{round} {it.Skill} {it.Xml}");
        pipes0 = Pipes(); tex0 = NifCache.Count.Textures;
        long t0 = Stopwatch.GetTimestamp();
        combat.PlayEffect(it.Xml, new Vector3(0, 0, 0), 0f, Ms2.Audio.SoundMusicEffectState.CasterNpc);
        recs[round, slot] = new Rec { PlayMs = Stopwatch.GetElapsedTime(t0).TotalMilliseconds };
    }

    /// <summary>A field's effect layer as the live field makes one (RemoteLayer): its own model builder and node, the data
    /// set's effect table, the field's lease; the previous field's lease is released and its node freed.</summary>
    void NewField()
    {
        lease?.Dispose();
        field?.QueueFree();
        lease = new NifCache.Lease();
        builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        AddChild(field = new Node3D());
        var table = typeof(EffectTable).GetMethod("For")?.Invoke(null, new object[] { packs }) as EffectTable ?? new EffectTable(packs);
        combat = new CombatLayer(packs, builder, table, field);
        typeof(CombatLayer).GetField("Lease")?.SetValue(combat, lease);   // by name: the probe also measures the tree before the lease
    }

    void Report(int rd)
    {
        string name = (rounds == 3 ? FieldChangeNames : RoundNames)[rd];
        double tPlay = 0, tWorst = 0; long tPipes = 0; int tTex = 0;
        foreach (var grp in Enumerable.Range(0, items.Count).GroupBy(i => items[i].Skill))
        {
            double play = 0, worst = 0, sum = 0; long pipes = 0; int tex = 0, n = 0;
            foreach (int i in grp)
            {
                var r = recs[rd, i];
                play += r.PlayMs; worst = Math.Max(worst, r.WorstMs); sum += r.SumMs; pipes += r.Pipes; tex += r.Tex; n++;
            }
            GD.Print($"fx first load: {name} skill {grp.Key}: {n} effects, play {play:0.00} ms, worst frame {worst:0.00} ms, " +
                     $"pipelines {pipes}, textures {tex}");
            tPlay += play; tWorst = Math.Max(tWorst, worst); tPipes += pipes; tTex += tex;
        }
        for (int i = 0; i < items.Count; i++)
        {
            var r = recs[rd, i];
            GD.Print($"fx first load item: {name} {items[i].Skill} {items[i].Xml} play {r.PlayMs:0.00} worst {r.WorstMs:0.00} pipes {r.Pipes} tex {r.Tex}");
        }
        GD.Print($"fx first load total: {name} {items.Count} effects, play {tPlay:0.00} ms, worst frame {tWorst:0.00} ms, pipelines {tPipes}, textures {tTex}; pipelines so far {PipeSplit()}");
    }
}
