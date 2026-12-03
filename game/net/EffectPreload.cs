using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;

namespace Ms2Godot.Net;

/// <summary>
/// Builds a field's skill effects before they first play, so a first attack or a monster's first skill does not pay the
/// effect's parse and build in its own frame. The list is the skill effect files SkillDataTableCli::PreloadSkill walks
/// (<see cref="SkillFiles"/>), for:
/// <list type="bullet">
/// <item>the npcs the field can spawn, with their own spawn, keep, regen, damage and dead effects: its npc spawn points
/// (all of them, the ones a trigger spawns later too) and the npcs its region spawn rows can pick
/// (<see cref="AddFieldNpcs"/>);</item>
/// <item>the own PC's skill book (<see cref="AddBook"/>);</item>
/// <item>an npc that arrives without having been listed (<see cref="AddNpc"/>).</item>
/// </list>
/// The field's load works the list through behind the loading screen (<see cref="Step"/>); what comes later is worked
/// through a few milliseconds per frame (<see cref="CoveredBudgetMs"/> while the loading screen is still up and not fading,
/// <see cref="FrameBudgetMs"/> after). One step is one effect file: its nif parts' scenes
/// are read and parsed into the process's model cache (<see cref="CombatLayer.SharedScene"/>, held by the field's lease at
/// the caster's class) and an effect is made from each new scene once: that builds the meshes (kept per scene), the
/// materials and the textures, which every later play takes from those caches. The effect stays in the tree, hidden and
/// not processed, until a frame has drawn the field's camera with it (<see cref="Sweep"/>): the renderer compiles a mesh's
/// shader and pipelines when its instance is first drawn with a camera, hidden or not, so that compile happens behind the
/// loading screen and not in the frame the effect first plays.
/// </summary>
public sealed partial class EffectPreload : Node
{
    readonly PackSet packs;
    readonly ModelBuilder mb;
    readonly EffectTable table;
    readonly NifCache.Lease lease;
    readonly SkillTable skills;
    readonly NpcTable npcTable;
    readonly Queue<(string Xml, int Kind)> queue = new();
    readonly HashSet<string> listed = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<(int, int)> listedSkills = new();
    readonly HashSet<int> listedNpcs = new();
    /// <summary>The scene entries this preload's lease holds (the lease adds a hold on every call).</summary>
    readonly Dictionary<string, EffectScene> held = new();
    /// <summary>The scenes an effect was made from once in this process (their meshes are built and kept per scene).</summary>
    static readonly ConditionalWeakTable<EffectScene, object> built = new();
    /// <summary>The effects made by the steps, kept in the tree (hidden, not processed) until a frame has drawn the field's
    /// camera with them, with the frame count they were added at.</summary>
    readonly List<(EffectInstance Fx, long Frame)> warming = new();
    /// <summary>The frame count from which the viewport has had a current camera while effects wait (-1 while it has none,
    /// or none wait: a frame without a camera draws no 3D and compiles nothing).</summary>
    long cameraSince = -1;

    /// <summary>The time a frame after the load gives the list, and while the loading screen still covers the field (the
    /// own PC's skill book comes with its FieldAddUser, after the build and before the loading screen closes).</summary>
    public double FrameBudgetMs = 3, CoveredBudgetMs = 10;
    /// <summary>The time a frame gives the list while the loading screen waits for it to empty (FieldContents'
    /// settle, <see cref="Queued"/>): the screen shows the full bar then, and that wait is the time these steps take.</summary>
    public const double HeldBudgetMs = 50;
    /// <summary>Effect files worked through, scenes parsed or taken from the cache, effects made from a new scene, and the
    /// time those steps took (and the longest one).</summary>
    public int Files, Scenes, Built;
    public double Ms, MaxStepMs;
    public int Pending => queue.Count;
    /// <summary>The files and time the frames after the field's load worked through (<see cref="_Process"/>): while the
    /// loading screen covered the field, and in frames of play, with the longest step of play.</summary>
    public int LateFiles;
    public double LateCoveredMs, LatePlayMs, LatePlayMaxStepMs;
    /// <summary>The files queued in every preload in the tree: the field's loading screen stays up while some are
    /// (FieldContents' settle, one hold with the npc bakes' wait, at most its SettleHoldMs), so the effects of what arrives
    /// with the field's entry (the own PC's skill book with its FieldAddUser, the server's npcs) are built behind it and
    /// not in the first frames of play.</summary>
    public static int Queued
    {
        get { int n = 0; for (int i = 0; i < inTree.Count; i++) n += inTree[i].queue.Count; return n; }
    }
    /// <summary>The preloads in the tree, whose lists <see cref="Queued"/> counts: read from the lists themselves, so a
    /// preload freed, or given files while out of the tree, cannot leave a count behind that holds every later settle.</summary>
    static readonly List<EffectPreload> inTree = new();

    public EffectPreload(PackSet packs, ModelBuilder mb, NifCache.Lease lease)
    {
        this.packs = packs; this.mb = mb; this.lease = lease;
        table = EffectTable.For(packs);
        skills = SkillTable.For(packs);
        npcTable = World.FieldContents.Npcs(packs);
        Name = "EffectPreload";
    }

    /// <summary>The effect files SkillDataTableCli::PreloadSkill walks for a skill's level (its motions' motion, splash, loop
    /// and end effects, the tag effects and the attack points' hit effects), each once.</summary>
    public static IEnumerable<string> SkillFiles(SkillTable skills, int id, int level)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0, n = skills.MotionCount(id, level); i < n; i++)
        {
            var mo = skills.Motion(id, level, i);
            if (mo == null) continue;
            foreach (var f in new[] { mo.MotionEffect, mo.SplashInvokeEffect, mo.LoopEffect, mo.EndEffect, mo.SplashEndEffect,
                         mo.SplashDurationCastEffect, mo.LoopKeepEffect, mo.LoopEndEffect })
                if (!string.IsNullOrEmpty(f) && seen.Add(f)) yield return f;
            if (mo.TagEffects != null)
                foreach (var f in mo.TagEffects.Values)
                    if (!string.IsNullOrEmpty(f) && seen.Add(f)) yield return f;
            foreach (var f in mo.HitEffects)
                if (!string.IsNullOrEmpty(f) && seen.Add(f)) yield return f;
        }
    }

    public void AddSkill(int id, int level, int casterKind)
    {
        if (id <= 0 || !listedSkills.Add((id, level))) return;
        foreach (var f in SkillFiles(skills, id, Math.Max(1, level))) AddFile(f, casterKind);
    }

    public void AddFile(string xml, int casterKind)
    {
        if (!string.IsNullOrEmpty(xml) && listed.Add(xml)) queue.Enqueue((xml, casterKind));
    }

    /// <summary>An npc's own effects as NpcLayer plays them (its keep and create effects at the spawn, its regen effect, the
    /// damage effect of a hit and the dead effect), then its skills at the row's levels (the &lt;skill ids&gt; and
    /// &lt;skill levels&gt; pairs PreloadNpcData @0x1410917a0 hands to PreloadSkill), as a boss's or an npc's effects.</summary>
    public void AddNpc(int npcId)
    {
        if (!listedNpcs.Add(npcId) || npcTable.Find(npcId) is not { } row) return;
        int kind = row.IsBoss ? Ms2.Audio.SoundMusicEffectState.CasterBoss : Ms2.Audio.SoundMusicEffectState.CasterNpc;
        AddFile(row.KeepEffect, kind);
        AddFile(row.CreateEffect, kind);
        AddFile(row.RegenEffect, Ms2.Audio.SoundMusicEffectState.CasterSystem);
        AddFile(row.DamageEffect, kind);
        AddFile(row.DeadEffect, kind);
        for (int i = 0; i < row.SkillIds.Length; i++) AddSkill(row.SkillIds[i], row.SkillLevel(i), kind);
    }

    /// <summary>The npcs a field can spawn: every npc spawn point's npc list (a trigger spawns some of them later), and the
    /// npcs the field's region spawn rows pick (FindSpawnResult, <see cref="RegionSpawnTable.Candidates"/>).</summary>
    public void AddFieldNpcs(FieldMap map, RegionSpawnTable regions, int fieldId)
    {
        foreach (var e in map.Entities)
        {
            if (e.HasMixin("SpawnPointNPC"))
                foreach (int id in World.FieldNpcs.NpcIds(e)) AddNpc(id);
            else if (regions != null && fieldId != 0 && e.HasMixin("MS2RegionSpawnBase") && int.TryParse(e.Get("SpawnPointID"), out int sp)
                     && regions.Find(fieldId, sp) is { Population: > 0 } r)
                foreach (var (id, _) in regions.Candidates(r)) AddNpc(id);
        }
    }

    /// <summary>The own PC's learned skills at their levels.</summary>
    public void AddBook(SkillBook book)
    {
        if (book == null) return;
        foreach (var s in book.Skills)
            if (s.Level > 0) AddSkill(s.SkillId, s.Level, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
    }

    /// <summary>Works through one effect file; false when the list is empty.</summary>
    public bool Step()
    {
        if (queue.Count == 0) return false;
        long t0 = Stopwatch.GetTimestamp();
        var (xml, kind) = queue.Dequeue();
        Files++;
        if (table.Get(xml) is { } parts)
        {
            var cls = CombatLayer.ClassOf(kind);
            foreach (var part in parts)
            {
                if (part.Type != "nif" || string.IsNullOrEmpty(part.FilePath) || !part.FilePath.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)) continue;
                string entry = part.FilePath.Replace('\\', '/').ToLowerInvariant();
                if (!held.TryGetValue(entry, out var sc))
                {
                    sc = held[entry] = CombatLayer.SharedScene(packs, mb, entry, cls, lease, "effect scene");
                    if (sc != null) Scenes++;
                }
                if (sc == null || built.TryGetValue(sc, out _)) continue;
                built.Add(sc, null);
                var inst = new EffectInstance(sc, mb, 1f, 0, part.UseLighting, true, part.Duration <= 0)
                    { Visible = false, ProcessMode = ProcessModeEnum.Disabled };
                AddChild(inst);
                warming.Add((inst, Engine.GetFramesDrawn()));
                Built++;
            }
        }
        double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        Ms += ms;
        MaxStepMs = Math.Max(MaxStepMs, ms);
        return true;
    }

    /// <summary>Effects still waiting for their frame (<see cref="warming"/>).</summary>
    public int Warming => warming.Count;

    /// <summary>Frees the effects a frame has drawn the viewport's camera with since they were made.</summary>
    void Sweep()
    {
        long now = Engine.GetFramesDrawn();
        if (GetViewport()?.GetCamera3D() == null) { cameraSince = -1; return; }
        if (cameraSince < 0) cameraSince = now;
        int keep = 0;
        for (int i = 0; i < warming.Count; i++)   // by index: the compaction writes into the list it walks
        {
            var w = warming[i];
            if (Math.Max(w.Frame, cameraSince) < now) w.Fx.Free();
            else warming[keep++] = w;
        }
        warming.RemoveRange(keep, warming.Count - keep);
        if (warming.Count > 0) return;
        cameraSince = -1;
        GD.Print($"MS2Godot effect preload: made effects drawn with the camera and freed (frame {now})");
    }

    public override void _Process(double delta)
    {
        if (warming.Count > 0) Sweep();
        if (queue.Count == 0) return;
        long t0 = Stopwatch.GetTimestamp();
        // the loading screen's fade-out shows the field: its frames get the in-play budget and count as play
        // (FieldContents.CoverOpaque, as the npc bakes' covered share)
        bool covered = World.FieldContents.CoverOpaque;
        double budget = World.FieldContents.SettleHeldForPreload ? HeldBudgetMs : covered ? CoveredBudgetMs : FrameBudgetMs;
        while (Stopwatch.GetElapsedTime(t0).TotalMilliseconds < budget)
        {
            long s0 = Stopwatch.GetTimestamp();
            if (!Step()) break;
            double ms = Stopwatch.GetElapsedTime(s0).TotalMilliseconds;
            LateFiles++;
            if (covered) LateCoveredMs += ms;
            else { LatePlayMs += ms; LatePlayMaxStepMs = Math.Max(LatePlayMaxStepMs, ms); }
        }
        if (queue.Count == 0)
            GD.Print($"MS2Godot effect preload after the load: {LateFiles} effect files, {Built} built in all, {LateCoveredMs:0} ms covered, {LatePlayMs:0} ms in frames of play (longest step {LatePlayMaxStepMs:0} ms)");
    }

    public override void _EnterTree() => inTree.Add(this);
    public override void _ExitTree() => inTree.Remove(this);
}
