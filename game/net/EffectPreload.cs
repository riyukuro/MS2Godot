using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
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
/// <item>the own PC's skill book (<see cref="AddBook"/>), its level-up and exp orb effects (<see cref="AddOwnCommon"/>) and its steps' on the field's grounds (<see cref="AddGrounds"/>);</item>
/// <item>an npc that arrives without having been listed (<see cref="AddNpc"/>).</item>
/// </list>
/// The field's load works the list through behind the loading screen (<see cref="Step"/>); what comes later is worked
/// through a few milliseconds per frame (<see cref="CoveredBudgetMs"/> while the loading screen is still up and not fading,
/// <see cref="FrameBudgetMs"/> after). Before a file's steps, workers do the part of its work that makes no engine object
/// for the files at the head of the list (<see cref="FilePrep"/>): its parts' list, its nif parts' scenes read and parsed,
/// and the texture pixels of the new scenes decoded. A step then puts a file's scenes into the process's model cache
/// (<see cref="CombatLayer.SharedScene"/>, held by the field's lease at the caster's class) and makes one effect from a new
/// scene: that builds the meshes (kept per scene), the materials and the textures (from the decoded pixels), which every
/// later play takes from those caches. A file of several new scenes takes a step for each. The effect stays in the tree, hidden and
/// not processed, until a frame has drawn the field's camera with it (<see cref="Sweep"/>): the renderer compiles a mesh's
/// shader and pipelines when its instance is first drawn with a camera, hidden or not, so that compile happens behind the
/// loading screen and not in the frame the effect first plays.
/// </summary>
public sealed partial class EffectPreload : Node
{
    readonly PackSet packs;
    readonly ModelBuilder mb;
    readonly EffectTable table;
    /// <summary>The effect table its files are read from (shared per pack set, <see cref="EffectTable.For"/>).</summary>
    public EffectTable Table => table;
    readonly NifCache.Lease lease;
    readonly SkillTable skills;
    readonly NpcTable npcTable;
    readonly Queue<FilePrep> queue = new();
    /// <summary>Each listed file's strongest class so far, and its prep (also after its steps). A file listed again at a
    /// stronger class takes it, as the client's preload lowers a cached file's class on every ask (FindCachedNif,
    /// nifeffectparam.cpp:2376-2428): <see cref="AddFile"/>.</summary>
    readonly Dictionary<string, (NifCache.CacheClass Class, FilePrep Prep)> listed = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Each listed skill and level, and additional effect and level (<see cref="listedBuffs"/>), with the strongest
    /// class it was walked at: a stronger one walks it again, so its chains take that class too.</summary>
    readonly Dictionary<(int, int), NifCache.CacheClass> listedSkills = new();
    readonly HashSet<int> listedNpcs = new();
    /// <summary>The npcs the field can spawn that the list named (its spawn points' and region spawns' npcs).</summary>
    public IEnumerable<int> Npcs => listedNpcs;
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
    /// <summary>While the loading screen waits for the list, a frame waits for the head's prep within its budget. Else each stage of a prep
    /// (<see cref="FilePrep"/>) costs a whole frame, which on a phone is 50 ms and more: 50 files with nothing left to read or decode kept
    /// the loading screen up for 1.4 seconds. A desktop's frames are short enough to come back for it.</summary>
    internal bool WaitsWhenHeld = OperatingSystem.IsAndroid();
    /// <summary>Effect files worked through, scenes parsed or taken from the cache, effects made from a new scene, and the
    /// time those steps took (and the longest one).</summary>
    public int Files, Scenes, Built;
    /// <summary>The scenes a worker parsed and the textures it decoded for the steps, and the scenes and textures a step
    /// still read and decoded itself in its frame (a worker's prep that failed, or a texture the cache dropped since).</summary>
    public int ParsedOff, DecodedOff, ParsedInStep, DecodedInStep;
    public double Ms, MaxStepMs;
    public int Steps;
    public int Pending => queue.Count;
    /// <summary>The files and time the frames after the field's load worked through (<see cref="_Process"/>): while the
    /// loading screen covered the field, and in frames of play, with the longest step of play.</summary>
    public int LateFiles;
    public double LateCoveredMs, LatePlayMs, LatePlayMaxStepMs;
    /// <summary>The files queued in every preload in the tree: the field's loading screen stays up while some are
    /// (FieldContents' settle, one hold with the npc models' wait, at most its SettleHoldMs), so the effects of what arrives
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

    /// <summary>The effect files SkillDataTableCli::PreloadSkill (@0x140aae720, skilldatatablecli.cpp:102-190) walks for a
    /// skill's level, each once: per motion its motion, splash, loop and end effects, the tag effects, then per attack the
    /// arrow's effect, effectRemain, effectDestroy and targetKeepEffect and the damage's effectHit and effectRemain
    /// (<see cref="SkillMotion.AttackEffects"/>). The skills and additional effects it hands on are <see cref="AddSkill"/>'s.
    /// Two files per motion are deliberate extras PreloadSkill does not load: the loop keep and loop end effects
    /// (loopKeepEffect, loopEndEffect), which a cast plays too; listed here they are built before the cast at the preload's
    /// class instead of in the cast's frame.</summary>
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
            foreach (var f in mo.AttackEffects)
                if (seen.Add(f)) yield return f;
            foreach (var f in mo.HitEffects)
                if (!string.IsNullOrEmpty(f) && seen.Add(f)) yield return f;
        }
    }

    /// <summary>
    /// A skill's level at <paramref name="casterKind"/>'s class: its files (<see cref="SkillFiles"/>), then what PreloadSkill
    /// hands on: each attack's &lt;actionSkill&gt; skills but the skill itself, queued for their own preload
    /// (CFilePreload::FUN_141210540, skilldatatablecli.cpp:163-174), each attack's &lt;actionAdditional&gt; effects (:175-180) and
    /// the level's (:184-185) through <see cref="AddBuff"/>. Each skill and level once, so a chain that comes back ends.
    /// </summary>

    public void AddSkill(int id, int level, int casterKind)
    {
        if (id <= 0) return;
        // the own pc's and the npcs' skills are kept for their hit sounds (FieldAudio.PredecodeHitSounds); another player's
        // (RemoteLayer's cast prefetch) are listed for their effects only
        if (casterKind == Ms2.Audio.SoundMusicEffectState.CasterMyPc) { if (ownSkillSet.Add((id, level))) ownSkills.Add((id, level)); }
        else if (casterKind != Ms2.Audio.SoundMusicEffectState.CasterOtherPc && npcSkillSet.Add((id, level))) npcSkills.Add((id, level));
        if (!Stronger(listedSkills, (id, level), casterKind)) return;
        int lv = Math.Max(1, level);
        foreach (var f in SkillFiles(skills, id, lv)) AddFile(f, casterKind);
        for (int i = 0, n = skills.MotionCount(id, lv); i < n; i++)
        {
            if (skills.Motion(id, lv, i) is not { } mo) continue;
            foreach (var f in mo.HitEffects) Turn(f);
            foreach (var f in mo.DestroyEffects) Turn(f);
            foreach (var (skill, skillLevel) in mo.ActionSkills)
                if (skill != id) AddSkill(skill, skillLevel, casterKind);
            foreach (var (buff, buffLevel) in mo.ActionAdditionals) AddBuff(buff, buffLevel, casterKind);
        }
        foreach (var (buff, buffLevel) in skills.LevelAdditionals(id, lv)) AddBuff(buff, buffLevel, casterKind);
    }

    /// <summary>Reads what <see cref="AddSkill"/> walks of a skill (its row, the skills it chains to and the additional effects they
    /// give) into the shared tables: for a worker, before the main thread's walk. No list and no engine object is made.</summary>
    public static void ReadChain(PackSet packs, SkillTable skills, IEnumerable<(int Id, int Level)> casts) =>
        ReadChain(packs, skills, new List<(int Id, int Level)>(casts), new List<(int Id, int Level)>());

    /// <summary>The same for all that npcs bring (<see cref="AddNpc"/>): their spawn buffs and their skills.</summary>
    public static void ReadChain(PackSet packs, SkillTable skills, params IEnumerable<NpcRow> npcs)
    {
        List<(int, int)> own = new(), gives = new();
        foreach (var npc in npcs)
        {
            for (int i = 0; i < npc.SkillIds.Length; i++) own.Add((npc.SkillIds[i], npc.SkillLevel(i)));
            for (int i = 0; i < npc.BuffIds.Length; i++) gives.Add((npc.BuffIds[i], npc.BuffLevel(i)));
        }
        ReadChain(packs, skills, own, gives);
    }

    // link by link: the rows one link of the chains names stand in few files, and each file is read once for all of them.
    // Loops, not Select and Where: over pairs those are about thirty methods the runtime has to compile first.
    static void ReadChain(PackSet packs, SkillTable skills, List<(int Id, int Level)> skillsNow, List<(int Id, int Level)> buffsNow)
    {
        var buffs = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).Additional;
        HashSet<(int, int)> skillsSeen = new(), buffsSeen = new();
        while (skillsNow.Count > 0 || buffsNow.Count > 0)
        {
            List<(int Id, int Level)> skillsNext = new(), buffsNext = new();
            var skillIds = new List<int>(skillsNow.Count);
            var buffIds = new List<uint>(buffsNow.Count);
            foreach (var (id, _) in skillsNow) skillIds.Add(id);
            foreach (var (id, _) in buffsNow) if (id > 0) buffIds.Add((uint)id);
            skills.Ahead(skillIds);
            buffs.Ahead(buffIds);
            foreach (var (id, level) in skillsNow)
            {
                int lv = Math.Max(1, level);
                if (id <= 0 || !skillsSeen.Add((id, lv))) continue;
                for (int i = 0, n = skills.MotionCount(id, lv); i < n; i++)
                {
                    if (skills.Motion(id, lv, i) is not { } mo) continue;
                    foreach (var (next, nextLevel) in mo.ActionSkills) skillsNext.Add((next, nextLevel));
                    foreach (var (buff, buffLevel) in mo.ActionAdditionals) buffsNext.Add((buff, buffLevel));
                }
                foreach (var (buff, buffLevel) in skills.LevelAdditionals(id, lv)) buffsNext.Add((buff, buffLevel));
            }
            foreach (var (id, level) in buffsNow)
            {
                int lv = Math.Max(1, level);
                if (id <= 0 || !buffsSeen.Add((id, lv)) || buffs.GetLevel((uint)id, (ushort)lv) is not { } data) continue;
                foreach (var (skill, skillLevel) in data.Skills) skillsNext.Add(((int)skill, skillLevel));
                foreach (var (next, nextLevel) in data.Additionals) buffsNext.Add(((int)next, nextLevel));
            }
            (skillsNow, buffsNow) = (skillsNext, buffsNext);
        }
    }

    /// <summary>A listed file that plays turned along a hit's or a missile's direction (<see cref="SkillMotion.HitEffects"/>,
    /// <see cref="SkillMotion.DestroyEffects"/>; OwnTagMagics.AlongAxes): about half of all directions mirror it, and a mirrored
    /// effect draws with the forms of the other cull side. Its workers have those compiled too.</summary>
    void Turn(string xml)
    {
        if (!listed.TryGetValue(xml, out var l) || l.Prep.Turned) return;
        l.Prep.Turned = true;
        // its scenes are read already: once more through the steps, for these forms alone
        if (l.Prep.Stage > 1) queue.Enqueue(new FilePrep(xml, l.Prep.Kind) { Holds = l.Prep.Holds, Turned = true });
    }

    /// <summary>Whether a listed file can play mirrored (checks).</summary>
    internal bool Turned(string xml) => listed.TryGetValue(xml, out var l) && l.Prep.Turned;

    /// <summary>The nifs whose mirrored forms a file of this field asked for.</summary>
    readonly HashSet<string> turned = new();

    public void AddFile(string xml, int casterKind)
    {
        if (string.IsNullOrEmpty(xml)) return;
        if (casterKind == Ms2.Audio.SoundMusicEffectState.CasterMyPc && ownFileSet.Add(xml)) ownFiles.Add(xml);
        var cls = CombatLayer.ClassOf(casterKind);
        bool holds = HoldsTextures(casterKind);
        if (listed.TryGetValue(xml, out var was))
        {
            // once more through the steps, for its textures (Hold), when nobody before asked for them to stay; the file itself stays as ready as it was
            if (holds && !was.Prep.Holds)
            {
                was.Prep.Holds = true;
                if (was.Prep.Stage > 0) queue.Enqueue(new FilePrep(xml, cls < was.Class ? casterKind : was.Prep.Kind) { Holds = true });
            }
            if (cls >= was.Class) return;
            // listed again at a stronger class: the steps still to come take it, the scenes already held take it now
            listed[xml] = (cls, was.Prep);
            was.Prep.Kind = casterKind;
            if (was.Prep.Part > 0 && table.Get(xml) is { } parts)   // steps ran: a step to come touches its held parts itself
                foreach (var part in parts)
                    if ((NifEntry(part) ?? StripEntry(part)) is { } entry && held.TryGetValue(entry, out var sc) && sc != null)
                        NifCache.Touch(packs, CombatLayer.SceneKey(entry), cls);
            return;
        }
        var prep = new FilePrep(xml, casterKind) { Holds = holds };
        listed[xml] = (cls, prep);
        queue.Enqueue(prep);
        if (casterKind != Ms2.Audio.SoundMusicEffectState.CasterMyPc) npcFiles.Add(xml);
    }

    /// <summary>Whether the textures of an effect listed for this caster stay as long as the field: the own PC's, the npcs' and the
    /// field's own. A boss's skill may come minutes after the load, when the cache has let go what nothing showed since
    /// (<see cref="NifCache.LifetimeSec"/>). Other players come and go, and theirs with them.</summary>
    static bool HoldsTextures(int casterKind) => casterKind is not (Ms2.Audio.SoundMusicEffectState.CasterOtherPc or Ms2.Audio.SoundMusicEffectState.CasterOther
        or Ms2.Audio.SoundMusicEffectState.CasterPet);

    /// <summary>Textures of the own PC that no effect names (a face's frames), made ready and held as its effects' are.</summary>
    public void AddTextures(IEnumerable<(string Archive, string Entry)> files)
    {
        var textures = new List<(string, string, string)>();
        foreach (var (archive, entry) in files)
            if (mb.TextureKey(archive, entry) is var key && looseListed.Add(key) && packs.Exists(archive, entry)) textures.Add((key, archive, entry));
        if (textures.Count > 0) queue.Enqueue(new FilePrep(textures));
    }
    readonly HashSet<string> looseListed = new();

    /// <summary>A nif of the effect pack that no effect file names but the field shows (the quest beam), made ready as the own PC's
    /// are. <paramref name="builder"/>: the one that draws it, whose texture archives and their order say which archive's file
    /// a name is; another builder's order can make another archive's texture ready, and the drawing one then loads its own.</summary>
    public void AddScene(string entry, ModelBuilder builder) => queue.Enqueue(new FilePrep(entry, builder));

    /// <summary>The field's builder, which draws what plays in the field.</summary>
    internal ModelBuilder Builder => mb;
    /// <summary>The nifs whose textures a file has made ready and held (the first one that lists it, <see cref="HoldsTextures"/>).</summary>
    readonly HashSet<string> textured = new();
    /// <summary>The nifs whose textures another player's file has made ready: not held, they stay as long as after a first use.</summary>
    readonly HashSet<string> texturedFor = new();

    /// <summary>No effect waits for its files (a field where players fight each other): another player's plays in the frame that asks.</summary>
    internal bool AtOnce;
    /// <summary>Files an effect waits for (<see cref="Urgent"/>), in the order of their asks: their steps come before the list's.</summary>
    readonly Queue<FilePrep> urgent = new();
    /// <summary>Files never listed that need no step: every scene of theirs is kept (<see cref="Ready"/>).</summary>
    readonly HashSet<string> played = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A replayed gate run: no effect waits for its files either, its frames must not depend on the machine. The frame that asks
    /// waits for the workers and makes the file's steps, so what it counts on the main thread is what play leaves there.</summary>
    internal bool InFrame;

    /// <summary>Whether an effect's files are there (<see cref="Ready"/>). Else they are asked for (<see cref="Urgent"/>), and the effect
    /// comes when they are; <see cref="InFrame"/> they are there on return.</summary>
    internal bool Here(string xml, int casterKind)
    {
        if (Ready(xml)) return true;
        Urgent(xml, casterKind);
        if (!InFrame) return false;
        while (!Ready(xml) && Step()) { }
        return true;
    }

    /// <summary>Lists a file whose effect waits for it, before the files listed so far.</summary>
    public void Urgent(string xml, int casterKind)
    {
        AddFile(xml, casterKind);
        if (listed.TryGetValue(xml, out var l)) Hurry(l.Prep);
    }

    void Hurry(FilePrep f)
    {
        if (f.Done || f.Urgent) return;
        f.Urgent = true;
        urgent.Enqueue(f);
    }

    /// <summary>An npc in play waits for the effects its spawn plays (<see cref="SpawnReady"/>): their files come before the list's.</summary>
    public void UrgentSpawn(int npcId)
    {
        if (Reading(npcId)) urgentSpawns.Add(npcId);
        if (spawnFiles.TryGetValue(npcId, out var files)) foreach (var f in files) Hurry(f);
    }

    /// <summary>The first file an effect waits for whose workers are done; null when there is none.</summary>
    FilePrep UrgentHere(bool wait)
    {
        int ahead = 0;
        foreach (var q in urgent)
        {
            if (++ahead > PrepAhead) break;
            if (!q.Done && Prepare(q, wait)) return q;
        }
        return null;
    }

    /// <summary>Whether playing an effect file reads nothing: its steps all ran, or the process keeps its parts' list and every scene of it.
    /// A swoosh, a ribbon and a texture override draw textures of their own, which stay only as long as a field holds them: never without
    /// their steps.</summary>
    public bool Ready(string xml)
    {
        if (listed.TryGetValue(xml, out var l)) return l.Prep.Done;
        if (played.Contains(xml)) return true;
        if (!table.Known(xml, out var parts)) return false;
        if (parts != null)
            foreach (var part in parts)
                if (EffectObjectKfm(part) != null || StripEntry(part) != null || LooseTextures(part).Count > 0
                    || NifEntry(part) is { } entry && !NifCache.HasModel(packs, CombatLayer.SceneKey(entry))) return false;
        played.Add(xml);
        return true;
    }

    /// <summary>Records <paramref name="key"/> at <paramref name="casterKind"/>'s class: true when it was not listed or only
    /// at a weaker class (a walk to do).</summary>
    static bool Stronger(Dictionary<(int, int), NifCache.CacheClass> seen, (int, int) key, int casterKind)
    {
        var cls = CombatLayer.ClassOf(casterKind);
        if (seen.TryGetValue(key, out var was) && was <= cls) return false;
        seen[key] = cls;
        return true;
    }

    readonly HashSet<(int, int)> ownSkillSet = new(), npcSkillSet = new();
    readonly List<(int Skill, int Level)> ownSkills = new(), npcSkills = new();
    readonly List<int> npcDefences = new();
    /// <summary>The own PC's listed skills and levels (<see cref="AddBook"/>), in listing order: the field's audio decodes the
    /// hit sounds of their attacks ahead (<see cref="FieldAudio.PredecodeHitSounds"/>).</summary>
    public IReadOnlyList<(int Skill, int Level)> OwnSkills => ownSkills;
    /// <summary>The listed skills and levels of the field's npcs, in listing order (their attacks' hit sounds on the own PC).</summary>
    public IReadOnlyList<(int Skill, int Level)> NpcSkills => npcSkills;
    /// <summary>The distinct defenceMaterial of the listed npcs, in listing order (the hit sounds of the own PC's attacks on them).</summary>
    public IReadOnlyList<int> NpcDefences => npcDefences;

    readonly HashSet<string> ownFileSet = new();
    readonly List<string> ownFiles = new();
    /// <summary>The listed effect files of the own PC's skills, in listing order, also those an npc listed first: the field's
    /// audio decodes their sounds ahead with the PC's job (<see cref="FieldAudio.PredecodeOwnSounds"/>).</summary>
    public IReadOnlyList<string> OwnFiles => ownFiles;

    readonly List<string> npcFiles = new();
    /// <summary>The listed effect files of the field's npcs (every caster but the own PC), in listing order: the field's
    /// audio decodes their sounds ahead (<see cref="FieldAudio.PredecodeEffectSounds"/>).</summary>
    public IReadOnlyList<string> NpcFiles => npcFiles;

    /// <summary>An npc's own effects as NpcLayer plays them, as a boss's or an npc's effects: first those its spawn plays (its
    /// keep and create effects, and the effects of the additional effects it has from its spawn, &lt;additionalEffect&gt;,
    /// npcdata.cpp:1571-1577: the server applies them as the npc spawns and the npc's buff list plays their start and keep
    /// effects in that frame), then its regen effect, the damage effect of a hit and the dead effect, then its skills at the
    /// row's levels (the &lt;skill ids&gt; and &lt;skill levels&gt; pairs PreloadNpcData @0x1410917a0 hands to PreloadSkill).
    /// The spawn's files come first so an npc arriving in play has them built before its body shows (<see cref="SpawnReady"/>).</summary>
    /// <param name="inPlay">The npc arrives in play and the field's list did not name it: a worker reads its buffs' and skills' rows
    /// first (<see cref="ReadChain(PackSet, SkillTable, IEnumerable{NpcRow})"/>; a boss's are some megabytes of objects) and the frame after
    /// lists them (<see cref="ListRead"/>). The work is the same, beside the frames.</param>
    public void AddNpc(int npcId, bool inPlay = false)
    {
        if (!listedNpcs.Add(npcId) || npcTable.Find(npcId) is not { } row) return;
        if (!npcDefences.Contains(row.DefenceMaterial)) npcDefences.Add(row.DefenceMaterial);
        int kind = KindOf(row);
        AddFile(row.KeepEffect, kind); AddSpawnFile(npcId, row.KeepEffect);
        AddFile(row.CreateEffect, kind); AddSpawnFile(npcId, row.CreateEffect);
        if (inPlay && row.SkillIds.Length + row.BuffIds.Length > 0) reading.Add((row, Task.Run(() => ReadChain(packs, skills, row))));
        else ListChain(row);
    }

    static int KindOf(NpcRow row) => row.IsBoss ? Ms2.Audio.SoundMusicEffectState.CasterBoss : Ms2.Audio.SoundMusicEffectState.CasterNpc;

    void AddSpawnFile(int npcId, string xml)
    {
        if (string.IsNullOrEmpty(xml) || !listed.TryGetValue(xml, out var l) || l.Prep.Done) return;
        if (!spawnFiles.TryGetValue(npcId, out var files)) spawnFiles[npcId] = files = new();
        files.Add(l.Prep);
    }

    /// <summary>The rest of <see cref="AddNpc"/>: what its row's buffs and skills name.</summary>
    void ListChain(NpcRow row)
    {
        int kind = KindOf(row);
        for (int i = 0; i < row.BuffIds.Length; i++)
        {
            AddBuff(row.BuffIds[i], row.BuffLevel(i), kind);
            foreach (var f in BuffFiles(BuffLevel(row.BuffIds[i], row.BuffLevel(i)))) AddSpawnFile(row.Id, f);
        }
        AddFile(row.RegenEffect, Ms2.Audio.SoundMusicEffectState.CasterSystem);
        AddFile(row.DamageEffect, kind);
        AddFile(row.DeadEffect, kind);
        for (int i = 0; i < row.SkillIds.Length; i++) AddSkill(row.SkillIds[i], row.SkillLevel(i), kind);
    }

    /// <summary>The npcs of play whose rows a worker still reads (<see cref="AddNpc"/>).</summary>
    readonly List<(NpcRow Row, Task Read)> reading = new();

    /// <summary>Whether a worker still reads an npc's rows, or they wait for their list.</summary>
    internal bool ReadingRows => reading.Count > 0;

    bool Reading(int npcId)
    {
        foreach (var r in reading) if (r.Row.Id == npcId) return true;
        return false;
    }

    /// <summary>Lists the first npc whose rows are read, one a frame, and hands on the sounds it adds.</summary>
    internal void ListRead()
    {
        for (int i = 0; i < reading.Count; i++)
        {
            var (row, read) = reading[i];
            if (!read.IsCompleted) continue;
            reading.RemoveAt(i);
            if (read.IsFaulted) GD.PushWarning($"npc {row.Id} skills: {read.Exception?.InnerException?.Message}");
            long t0 = Stopwatch.GetTimestamp();
            ListChain(row);
            if (urgentSpawns.Remove(row.Id)) UrgentSpawn(row.Id);
            FieldAudio.Instance?.PredecodeNpcSounds(this);
            FieldAudio.Instance?.PredecodeHitSounds(this);
            ArrivalTime.Add(t0);
            return;
        }
    }

    /// <summary>The npcs whose body waited (<see cref="UrgentSpawn"/>) before their buffs' files were listed.</summary>
    readonly HashSet<int> urgentSpawns = new();

    /// <summary>Each listed npc's spawn files (<see cref="AddNpc"/>) whose steps had not run when it was listed.</summary>
    readonly Dictionary<int, List<FilePrep>> spawnFiles = new();

    /// <summary>Whether the effects an npc's spawn plays (its keep and create effects, its spawn buffs' effects) are built:
    /// true when the npc was never listed here or its files are listed and their steps all ran, so playing them parses and decodes nothing.</summary>
    public bool SpawnReady(int npcId)
    {
        foreach (var r in reading) if (r.Row.Id == npcId && r.Row.BuffIds.Length > 0) return false;     // its buffs' files are not listed yet
        if (!spawnFiles.TryGetValue(npcId, out var files)) return true;
        files.RemoveAll(static f => f.Done);
        if (files.Count > 0) return false;
        spawnFiles.Remove(npcId);
        return true;
    }

    Ms2.Ui.Skills.AdditionalLevelData BuffLevel(int id, int level)
    {
        if (id <= 0) return null;
        buffs ??= Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).Additional;
        return buffs.GetLevel((uint)id, (ushort)Math.Max(1, level));
    }

    Ms2.Ui.Skills.AdditionalTable buffs;

    /// <summary>The effect files an additional effect's level plays (its start, keep, stop and invoke effects and its
    /// overlap keep rows), each once. The overlap keep rows' start, keep and end effects are deliberate extras
    /// PreloadAdditional does not load: the buff list plays them as the stack count changes, so listed here they are built
    /// before that frame, at the preload's class.</summary>
    public static IEnumerable<string> BuffFiles(Ms2.Ui.Skills.AdditionalLevelData lv)
    {
        if (lv == null) yield break;
        foreach (var f in new[] { lv.StartEffect, lv.KeepEffect, lv.StopEffect, lv.InvokeEffect })
            if (!string.IsNullOrEmpty(f)) yield return f;
        if (lv.OverlapKeep is { } o)
            foreach (var rows in new[] { o.Start, o.Keep, o.End })
                if (rows != null)
                    foreach (var (_, f) in rows)
                        if (!string.IsNullOrEmpty(f)) yield return f;
    }

    readonly Dictionary<(int, int), NifCache.CacheClass> listedBuffs = new();

    /// <summary>
    /// An additional effect's level at <paramref name="casterKind"/>'s class, as SkillDataTableCli::PreloadAdditional
    /// (@0x140aaf190, skilldatatablecli.cpp:194-232): its files (<see cref="BuffFiles"/>), its &lt;Skill&gt; skills queued for their
    /// own preload (:215-221, <see cref="AddSkill"/>) and its &lt;Additional&gt; effects but itself (:222-231). Each effect and level
    /// once, so a chain that comes back ends.
    /// </summary>
    public void AddBuff(int id, int level, int casterKind)
    {
        if (id <= 0) return;
        int lv = Math.Max(1, level);
        if (!Stronger(listedBuffs, (id, lv), casterKind)) return;
        var data = BuffLevel(id, lv);
        if (data == null) return;
        foreach (var f in BuffFiles(data)) AddFile(f, casterKind);
        if (casterKind == Ms2.Audio.SoundMusicEffectState.CasterMyPc && data.Icon.Length > 0) ReadIcon(data.Icon);
        foreach (var (skill, skillLevel) in data.Skills) AddSkill((int)skill, skillLevel, casterKind);
        foreach (var (buff, buffLevel) in data.Additionals)
            if (buff != (uint)id) AddBuff((int)buff, buffLevel, casterKind);
    }

    /// <summary>The icon a buff of the own PC's skills puts on its row, read once on a worker: the first cast otherwise waits for the
    /// drive as the row draws it.</summary>
    void ReadIcon(string icon)
    {
        if (!icons.Add(icon)) return;
        string language = GameOptions.StringLanguage;
        IconReads = IconReads.ContinueWith(_ =>
        {
            if (dropped) return;
            try { if (Ui.UiAssets.TouchImage(packs, icon, language) is { } name) lock (IconsRead) IconsRead.Add(name); }
            catch (Exception) { }   // the row's own read reports it
        }, TaskScheduler.Default);
    }
    readonly HashSet<string> icons = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The icon files read ahead, and the end of the reads asked for so far (the test's view).</summary>
    internal readonly List<string> IconsRead = new();
    internal Task IconReads = Task.CompletedTask;

    /// <summary>The npcs a field can spawn: every npc spawn point's npc list (a trigger spawns some of them later), and the
    /// npcs the field's region spawn rows pick (FindSpawnResult, <see cref="RegionSpawnTable.Candidates"/>).</summary>
    public void AddFieldNpcs(FieldMap map, RegionSpawnTable regions, int fieldId)
    {
        var ids = new List<int>();
        foreach (var e in map.Entities)
        {
            if (e.HasMixin("SpawnPointNPC")) ids.AddRange(World.FieldNpcs.NpcIds(e));
            else if (regions != null && fieldId != 0 && e.HasMixin("MS2RegionSpawnBase") && int.TryParse(e.Get("SpawnPointID"), out int sp)
                     && regions.Find(fieldId, sp) is { Population: > 0 } r)
                foreach (var (id, _) in regions.Candidates(r)) ids.Add(id);
        }
        npcTable.Ahead(ids);                                   // their rows in one pass over each file, not one for every npc
        var rows = new List<NpcRow>();
        foreach (int id in ids.Distinct()) if (!listedNpcs.Contains(id) && npcTable.Find(id) is { } row) rows.Add(row);
        ReadTogether(() => ReadChain(packs, skills, rows));    // and those of their skills and buffs: 250 passes otherwise in a field of 47 npcs
        foreach (int id in ids) AddNpc(id);
    }

    /// <summary>A read of many rows together before the walk that asks for them: a row that cannot be read stops that walk where it
    /// always did, and nothing before it.</summary>
    static void ReadTogether(Action read)
    {
        try { read(); }
        catch (Exception) { }   // the walk's own read of the row reports it
    }

    readonly Ms2.Ui.Skills.ListedBook listedBook = new();

    /// <summary>The own PC's learned skills at their levels, and those their casts turn into (<see cref="CastPrefetch.AddFollowUps"/>).</summary>
    public void AddBook(SkillBook book)
    {
        if (book == null || listedBook.Same(book, this)) return;   // a level up's book: nothing learned in it
        var casts = new List<(int Id, int Level)>();
        foreach (var s in book.Skills)
            if (s.Level > 0) casts.Add((s.SkillId, s.Level));
        CastPrefetch.AddFollowUps(packs, casts);
        ReadTogether(() => ReadChain(packs, skills, casts));
        foreach (var (id, level) in casts) AddSkill(id, level, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
    }

    /// <summary>The commonResource.xml keys of the effects the own PC plays without a skill: OnLevelUp's and OnPrestige kind
    /// 2's (<see cref="LiveSession.LevelUpEffectKey"/>, <see cref="LiveSession.AdventureLevelUpEffectKey"/>) and the Job
    /// packet mode 2's (<see cref="LiveSession.JobChangeEffectKey"/>, which otherwise reads and builds EFF_ChangeJobs.xml in
    /// the frame the job changes), and the exp orb's flight and arrival (<see cref="ExpOrbLayer"/>: the first kill's frame).</summary>
    public static readonly string[] OwnCommonEffectKeys = { LiveSession.LevelUpEffectKey, LiveSession.AdventureLevelUpEffectKey, LiveSession.JobChangeEffectKey,
        LiveSession.GetExpEffectKey, LiveSession.GetExpEndEffectKey, LiveSession.DeathEffectInPlaceKey, LiveSession.DeathEffectKey, LiveSession.RevivalPenaltyEndKey,
        LiveSession.RideOnEffectKey, LiveSession.RideOffEffectKey };

    /// <summary>The own PC's common effects (<see cref="OwnCommonEffectKeys"/>, their paths from
    /// <paramref name="commonResource"/>), as the own PC's: a level-up plays the effect in the frame its packet comes, which
    /// otherwise reads and builds the effect and compiles its pipelines there.</summary>
    public void AddOwnCommon(Func<string, string> commonResource)
    {
        if (commonResource == null) return;
        foreach (var key in OwnCommonEffectKeys) AddFile(commonResource(key), Ms2.Audio.SoundMusicEffectState.CasterMyPc);
    }

    /// <summary>The own PC's step, jump and landing effects on <paramref name="grounds"/>, every action's
    /// (<see cref="World.GroundEffects"/>): the first step on a ground otherwise reads and builds its effect in that frame.</summary>
    public void AddGrounds(Ms2.Audio.GroundEffectTable steps, IEnumerable<string> grounds)
    {
        foreach (string ground in grounds)
            foreach (var (_, blocks) in steps.Actions(ground))
                foreach (var files in blocks)
                    foreach (string f in files)
                        AddFile(f, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
    }

    /// <summary>
    /// The own PC's effects that the text keys of its body's sequences play (PCBase::TextKeyEvent, pcbase.cpp:1009-1039, as
    /// Player.BodyTextKeys hands them on), as the own PC's: an emo_ key's emotion effect files in <paramref name="group"/>
    /// (the face item's group, <see cref="Ms2.Ui.FaceEmotion.TextKey"/> then Play) and an effect_ or ani_eff_ key's file
    /// (<see cref="Ms2.Net.Replay.PcEffectKeys"/>). The field lists its idle bore's, its death's and its revival's keys
    /// (ActionAnims.ActTextKeys, Field.OwnKeyActs): the first bore otherwise reads, builds and voices Bore_A's emotion effect in its
    /// frame (the voice from the Emotion bank). The frames the face shows for an emotion are made ready with it. Only the own body's
    /// group: no other emotion group is listed.
    /// </summary>
    public void AddOwnBodyKeys(IEnumerable<string> keys, EmotionGroup group)
    {
        if (keys == null) return;
        // the rest faces, in a fight and out of it (FaceEmotion.SetBattle), which no key plays
        foreach (var key in keys.Append("emo_defaultBattle").Append("emo_default"))
        {
            if (string.IsNullOrEmpty(key)) continue;
            if (key.Length > 4 && key.StartsWith("emo_", StringComparison.Ordinal))
            {
                if (group?.Find(key[4..]) is not { } emotion) continue;
                foreach (var file in emotion.Effects) AddFile(file, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
                if (emotion.Texture is { } face)
                    AddTextures(face.Frames.SelectMany(f => new[] { f.BaseEntry(group.ItemCode ?? ""), f.ControlEntry(group.ItemCode ?? "") })
                        .Where(static e => e.Length > 0).Select(static e => (EmotionTextureFrame.Archive, e)));
            }
            else AddKeyEffect(key, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
        }
    }

    /// <summary>
    /// An npc body's effects that its sequences' text keys play (PCBase::TextKeyEvent on the npc, NpcLayer.StepNpcKeys): an
    /// effect_ or ani_eff_ key's file at <paramref name="casterKind"/>, for every sequence's keys of a model the npc layer's
    /// workers read (its regen pillar, body effects and dead effects among them). Without them the first death or regen of
    /// a row read the effect's parts list from the pack, parsed its scenes and decoded its sound in that frame.
    /// </summary>
    public void AddBodyKeys(List<(double time, string text)> keys, int casterKind)
    {
        if (keys == null) return;
        foreach (var (_, key) in keys)
            if (!string.IsNullOrEmpty(key)) AddKeyEffect(key, casterKind);
    }

    /// <summary>The effects a playing sequence's keys play soon, those not ready yet, before the files listed so far
    /// (<see cref="Urgent"/>), in the keys' order. No key waits for its effect: one that comes first still plays in its frame.</summary>
    public void UrgentBodyKeys(List<(double time, string text)> keys, int casterKind)
    {
        if (keys == null) return;
        foreach (var (_, key) in keys)
            if (KeyFile(key) is { Length: > 0 } file && !Ready(file)) Urgent(file, casterKind);
    }

    /// <summary>An "effect_&lt;xml&gt;" or "ani_eff_&lt;xml&gt;" key's file (<see cref="Ms2.Net.Replay.PcEffectKeys"/>); null for
    /// any other key.</summary>
    static string KeyFile(string key) =>
        key == null ? null
        : key.StartsWith(Ms2.Net.Replay.PcEffectKeys.EffectPrefix, StringComparison.Ordinal) ? key[Ms2.Net.Replay.PcEffectKeys.EffectPrefix.Length..]
        : key.StartsWith(Ms2.Net.Replay.PcEffectKeys.KeptPrefix, StringComparison.Ordinal) ? key[Ms2.Net.Replay.PcEffectKeys.KeptPrefix.Length..]
        : null;

    /// <summary>Lists a key's effect file at <paramref name="casterKind"/>; a key of another kind lists nothing.</summary>
    void AddKeyEffect(string key, int casterKind) => AddFile(KeyFile(key), casterKind);

    /// <summary>
    /// A listed effect file and the work workers do for it before its steps, none of which makes an engine object but the
    /// decoded pixels (under <see cref="EngineCalls.Gate"/>): its parts' list (EffectTable takes its lock), then the scenes
    /// of its nif parts that neither this preload nor the model cache holds, read and parsed with their texture names looked
    /// up, then the pixels of those textures the texture cache lacks, decoded. Each stage starts from the main thread, which
    /// reads the caches (they are the main thread's) between them.
    /// </summary>
    sealed class FilePrep
    {
        public readonly string Xml;
        /// <summary>The caster kind of the strongest class the file was listed at (a later listing may lower it).</summary>
        public int Kind;
        /// <summary>Its textures stay as long as the field (<see cref="HoldsTextures"/>).</summary>
        public bool Holds;
        /// <summary>It can play mirrored (<see cref="Turn"/>).</summary>
        public bool Turned;
        public FilePrep(string xml, int kind) { Xml = xml; Kind = kind; }
        /// <summary>Textures alone, without an effect file.</summary>
        public FilePrep(List<(string, string, string)> textures) : this("", Ms2.Audio.SoundMusicEffectState.CasterMyPc) { Parts = []; Textures = textures; Stage = 2; Holds = true; }
        /// <summary>One nif, without an effect file.</summary>
        public FilePrep(string nif, ModelBuilder builder) : this("", Ms2.Audio.SoundMusicEffectState.CasterMyPc) { Parts = [new EffectPart { Type = "nif", FilePath = nif }]; Stage = 1; Holds = true; Builder = builder; }
        /// <summary>The builder that draws it when that is not the field's (<see cref="AddScene"/>).</summary>
        public readonly ModelBuilder Builder;
        /// <summary>0 nothing started, 1 the parts' list, 2 the scenes, 3 the pixels; the stage's work runs in Work.</summary>
        public int Stage;
        public Task Work;
        public List<EffectPart> Parts;
        public List<string> Entries;
        /// <summary>The scenes that are there already though no effect of this field had them: their textures may be gone.</summary>
        public List<EffectScene> Known;
        /// <summary>The scenes that are there already whose mirrored forms nobody asked for.</summary>
        public List<EffectScene> ToTurn;
        public Dictionary<string, EffectScene> Parsed;
        public List<(string Key, string Archive, string Entry)> Textures, ToDecode;
        public List<(string Key, Image Img)> Images;
        /// <summary>The flipbooks whose frames go into an array, those of them that are not in the cache, and what the worker made.</summary>
        public List<(string Key, List<(string Key, string Archive, string Entry)> Frames, int[] Layer)> Books, ToMake;
        public List<(string Key, ModelBuilder.FlipBook Book, int Frames)> Made;
        /// <summary>The next part a step looks at, and whether the pixels went to the builder (<see cref="ModelBuilder.Stage"/>).</summary>
        public int Part;
        public bool Staged;
        /// <summary>The next texture a step makes from the staged pixels, and the next mesh of the scene whose effect comes next.</summary>
        public int Texture = int.MaxValue, Mesh;
        /// <summary>The meshes of that scene whose effect a step made already (<see cref="MeshesAStep"/>).</summary>
        public int Shown;
        public EffectScene Meshing;
        /// <summary>Its steps all ran (taken off the list, or leaves it at the head).</summary>
        public bool Done;
        /// <summary>An effect waits for it (<see cref="EffectPreload.Urgent"/>).</summary>
        public bool Urgent;
    }

    /// <summary>The most meshes of an effect one step puts on the made one, each with its materials (a mount's or a boss's has dozens).</summary>
    public const int MeshesAStep = 4;

    /// <summary>How many files at the head of the list have their prep running ahead of their steps.</summary>
    const int PrepAhead = 6;
    /// <summary>The field left: a worker lets its decoded pixels go (read under <see cref="EngineCalls.Gate"/>).</summary>
    volatile bool dropped;

    /// <summary>Waits for the running stage of the file the next step takes: true when it ended within <paramref name="ms"/>.</summary>
    bool WaitForPrep(double ms)
    {
        if (queue.Count == 0 || ms < 1) return false;
        if (queue.Peek().Work is not { } work) return false;
        try { return work.Wait((int)ms); } catch (AggregateException) { return true; }   // Prepare says what failed
    }

    /// <summary>Starts or moves on the prep of a file: false while a stage runs (<paramref name="wait"/> waits for it).</summary>
    bool Prepare(FilePrep f, bool wait)
    {
        for (;;)
        {
            if (f.Work != null)
            {
                if (!f.Work.IsCompleted)
                {
                    if (!wait) return false;
                    try { f.Work.Wait(); } catch (AggregateException) { }
                }
                if (f.Work.IsFaulted)
                {
                    // the steps do what the prep left undone themselves
                    GD.PushWarning($"effect preload {f.Xml}: {f.Work.Exception?.InnerException?.Message}");
                    f.Stage = 3;
                }
                f.Work = null;
            }
            switch (f.Stage)
            {
                case 0:
                    f.Stage = 1;
                    f.Work = Task.Run(() => f.Parts = table.Get(f.Xml));
                    break;
                case 1:
                    f.Stage = 2;
                    if (f.Parts == null) continue;
                    var entries = new List<string>();
                    foreach (var part in f.Parts)
                        if ((NifEntry(part) ?? StripEntry(part)) is { } entry && !held.ContainsKey(entry) && !entries.Contains(entry)
                            && !NifCache.HasModel(packs, CombatLayer.SceneKey(entry)))
                            entries.Add(entry);
                    var known = new List<EffectScene>();
                    foreach (var part in f.Parts)
                        if ((NifEntry(part) ?? StripEntry(part)) is { } entry && (f.Holds ? textured.Add(entry) : !textured.Contains(entry) && texturedFor.Add(entry))
                            && !entries.Contains(entry) && NifCache.Peek<EffectScene>(packs, CombatLayer.SceneKey(entry)) is { } there)
                            known.Add(there);
                    var toTurn = new List<EffectScene>();
                    if (f.Turned)
                        foreach (var part in f.Parts)
                            if (NifEntry(part) is { } entry && turned.Add(entry) && !entries.Contains(entry)
                                && ((held.TryGetValue(entry, out var sc) ? sc : null) ?? NifCache.Peek<EffectScene>(packs, CombatLayer.SceneKey(entry))) is { } there)
                                toTurn.Add(there);
                    if (entries.Count == 0 && known.Count == 0 && toTurn.Count == 0 && !f.Parts.Exists(static part => LooseTextures(part).Count > 0)) continue;
                    f.Entries = entries;
                    f.Known = known;
                    f.ToTurn = toTurn;
                    f.Work = Task.Run(() => ParseScenes(f));
                    break;
                case 2:
                    f.Stage = 3;
                    if (f.Textures == null) continue;
                    var make = new List<(string, List<(string, string, string)>, int[])>();
                    foreach (var b in f.Books ?? [])
                    {
                        if (!NifCache.HasModel(packs, b.Key)) { make.Add(b); continue; }
                        NifCache.Touch(packs, b.Key, NifCache.CacheClass.DependTime, f.Holds ? lease : null);
                        // known as no array: its frames are textures of their own, which may be gone again
                        if (NifCache.Peek<ModelBuilder.FlipBook>(packs, b.Key) is { Array: null }) AddTextures(f.Textures, b.Frames);
                    }
                    var decode = new List<(string, string, string)>();
                    foreach (var t in f.Textures)
                        if (!NifCache.HasTexture(packs, t.Key)) decode.Add(t);
                    if (decode.Count == 0 && make.Count == 0) continue;
                    f.ToDecode = decode;
                    f.ToMake = make;
                    f.Work = Task.Run(() => DecodeTextures(f));
                    break;
                default:
                    return true;
            }
        }
    }

    /// <summary>The kfm of an effect object part (a nif part with an effectObjectKfmName), else null.</summary>
    static string EffectObjectKfm(EffectPart part) =>
        part.Type == "nif" && !string.IsNullOrEmpty(part.EffectObjectKfm) ? part.EffectObjectKfm : null;

    /// <summary>The effect object models a step loaded (<see cref="EffectObjectModel"/>), each once.</summary>
    readonly HashSet<string> objectModels = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>How many effect object models the preload built.</summary>
    public int ObjectModels;

    /// <summary>The textures of an effect file part that are no nif's: a textureoverride part's that makes an effect on an owner
    /// (<see cref="EffectTextureOverride.Makes"/>, <see cref="EffectTextureOverride.Resolve"/>), and those a strip (swoosh, ribbon,
    /// lightning, beam) names itself. None for any other part.</summary>
    static List<(string Archive, string Entry)> LooseTextures(EffectPart part)
    {
        bool made = EffectTextureOverride.Makes(part, true);
        if (!made && part.Strip is not { NifPath: "" }) return NoTextures;
        var list = new List<(string, string)>();
        if (made) { if (EffectTextureOverride.Resolve(part.OverrideTexture) is { } ov) list.Add(ov); }
        else if (part.Strip is { NifPath: "" } strip)
        {
            void Add(string name) { if (EffectStripParam.TextureEntry(name) is { } entry) list.Add((CombatLayer.EffectArchive, entry)); }
            Add(strip.TexturePath);
            foreach (var n in strip.TexturesA) Add(n);
            foreach (var n in strip.TexturesB) Add(n);
            foreach (var n in strip.TexturesC) Add(n);
        }
        return list;
    }
    static readonly List<(string Archive, string Entry)> NoTextures = [];
    /// <summary>How many textureoverride and strip parts' textures the steps made.</summary>
    public int Overrides;
    /// <summary>The textures the steps made for the effects of the own PC, the npcs and the field, and any file's textureoverride and strip textures, held while the
    /// field is in the tree: no material holds one between two casts, so the cache's sweep would drop it after its lifetime
    /// (NifCache.LifetimeSec, the texture's DependTime class) or at the next field load, and a cast after that decoded it in its frame
    /// again. In the client a kept nif holds its textures. The Godot array holds a reference the
    /// sweep sees (a managed list does not); let go in <see cref="_ExitTree"/>.</summary>
    readonly Godot.Collections.Array<Texture2D> overrideTextures = new();
    readonly HashSet<string> overrideKeys = new();
    /// <summary>The maps of its nif's mesh a swoosh or ribbon draws (<see cref="SwooshEffect.MultiMap"/>).</summary>
    static readonly string[] StripMaps = { "base", "detail", "glow" };
    /// <summary>Makes a texture and holds it for the field.</summary>
    void Hold(string archive, string entry)
    {
        if (mb.TextureEntry(archive, entry) is { } tex && overrideKeys.Add(mb.TextureKey(archive, entry))) overrideTextures.Add(tex);
    }
    /// <summary>The cache keys of the textures held (the test's view).</summary>
    public IReadOnlyCollection<string> OverrideKeys => overrideKeys;

    /// <summary>The lower-case entry of a part's nif (null for another kind of part).</summary>
    static string NifEntry(EffectPart part) =>
        part.Type != "nif" || string.IsNullOrEmpty(part.FilePath) || !part.FilePath.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)
            ? null : part.FilePath.Replace('\\', '/').ToLowerInvariant();

    /// <summary>The nif a swoosh or ribbon part takes its strip's look from; null for any other part.</summary>
    static string StripEntry(EffectPart part) =>
        part.Strip?.NifPath is { Length: > 0 } nif && nif.EndsWith(".nif", StringComparison.OrdinalIgnoreCase) ? nif.Replace('\\', '/').ToLowerInvariant() : null;

    /// <summary>The worker's scenes: read and parsed, their texture names looked up and their shaders translated.</summary>
    void ParseScenes(FilePrep f)
    {
        var mb = f.Builder ?? this.mb;
        var parsed = new Dictionary<string, EffectScene>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool casts = f.Parts.Exists(static p => p.UseShadow), leads = f.Parts is [{ Loop: true }];   // OneLoop
        var flips = mb.Keeps ? null : new List<string[]>();
        foreach (var entry in f.Entries)
        {
            var sc = parsed[entry] = CombatLayer.ParseScene(packs, mb.Spec, entry, "effect scene");
            if (sc == null) continue;
            TextureNames(sc, names, flips, mb, casts, leads);
            EffectInstance.ReadyShaders(sc, casts, turned: f.Turned, leads: leads);
        }
        foreach (var sc in f.ToTurn) EffectInstance.ReadyShaders(sc, casts, straight: false, turned: true, leads: leads);
        foreach (var sc in f.Known) TextureNames(sc, names, flips, mb, casts, leads);
        var books = new List<(string, List<(string, string, string)>, int[])>();
        var bookKeys = new HashSet<string>();
        foreach (var sources in flips ?? [])
            if (mb.FlipKey(sources, out var frames, out var layer) is not { } key) names.UnionWith(sources);
            else if (bookKeys.Add(key)) books.Add((key, frames, layer));
        f.Books = books;
        var textures = new List<(string, string, string)>();
        var keys = new HashSet<string>();
        foreach (var n in names)
            if (mb.FindQuiet(n) is { Entry: not null } at && keys.Add(mb.TextureKey(at.Archive, at.Entry)))
                textures.Add((mb.TextureKey(at.Archive, at.Entry), at.Archive, at.Entry));
        foreach (var part in f.Parts)
            foreach (var (archive, file) in LooseTextures(part))
                if (keys.Add(mb.TextureKey(archive, file))) textures.Add((mb.TextureKey(archive, file), archive, file));
        f.Parsed = parsed;
        f.Textures = textures;
    }

    /// <summary>Every texture file a scene's effect can load (EffectInstance's texture loads: the meshes' and the systems'
    /// maps, the lent maps, the flipbooks' frames and the systems' textures); a name it does not load costs only a decode.
    /// With <paramref name="flips"/> the flipbooks an array is asked for go there, and their frames are named only for a draw that
    /// still sets textures: a particle system's, an alpha-tested shadow twin's, or a leader's in a form of its own.
    /// With <paramref name="masters"/> only those of the mesh-particle systems' clones, whose frames are textures of their own.</summary>
    internal static void TextureNames(EffectScene sc, HashSet<string> names, List<string[]> flips = null, ModelBuilder mb = null, bool casts = false, bool leads = false,
        bool masters = false)
    {
        void Mesh(EffectMesh em, bool system = false)
        {
            if (em?.Mesh == null) return;
            foreach (var t in em.Mesh.Textures.Values) if (!string.IsNullOrEmpty(t)) names.Add(t);
            if (em.Lent != null) foreach (var t in em.Lent.Values) if (!string.IsNullOrEmpty(t)) names.Add(t);
            bool form = flips != null && !system && EffectInstance.FlipForm(em), swaps = casts && EffectInstance.Casts(em) || leads && EffectInstance.LeaderSwaps(sc, em);
            foreach (var fl in em.Flips)
                if (form && EffectInstance.ArrayFlip(em, fl))
                {
                    flips.Add(fl.Sources);
                    // a map with no file of its own takes its first frame as a texture (EffectInstance.MapTexture)
                    if (swaps) names.UnionWith(fl.Sources);
                    else if (!em.Mesh.Textures.TryGetValue(fl.Slot, out var own) || string.IsNullOrEmpty(own) || mb.FindQuiet(own).Entry == null) names.Add(fl.Sources[0]);
                }
                else if (fl.Sources != null) foreach (var t in fl.Sources) if (!string.IsNullOrEmpty(t)) names.Add(t);
        }
        foreach (var em in sc.Meshes) if (!masters || em.Master) Mesh(em);
        if (masters) return;
        foreach (var d in sc.Systems)
        {
            if (!string.IsNullOrEmpty(d.Texture)) names.Add(d.Texture);
            Mesh(d.Material, true);
            if (d.Material?.Mesh != null)
                foreach (var m in d.Material.Mesh.Maps.Values) if (!string.IsNullOrEmpty(m.File)) names.Add(m.File);
        }
    }

    static void AddTextures(List<(string Key, string, string)> textures, List<(string Key, string, string)> frames)
    {
        foreach (var t in frames)
            if (!textures.Exists(x => x.Key == t.Key)) textures.Add(t);
    }

    /// <summary>The worker's pixels (<see cref="ModelBuilder.DecodeOffThread"/>), let go when the field left meanwhile.</summary>
    void DecodeTextures(FilePrep f)
    {
        var mb = f.Builder ?? this.mb;
        var images = new List<(string, Image)>();
        foreach (var (key, archive, entry) in f.ToDecode)
        {
            if (dropped) break;
            if (mb.DecodeOffThread(archive, entry, true) is { } img) images.Add((key, img));   // a flipbook's frame is a texture of its own here too
        }
        var made = new List<(string, ModelBuilder.FlipBook, int)>();
        foreach (var (key, frames, layer) in f.ToMake ?? [])
        {
            if (dropped) break;
            int had = images.Count;
            var arr = mb.FlipsOffThread(frames, images);
            made.Add((key, new ModelBuilder.FlipBook { Array = arr, Layer = layer }, arr == null ? 0 : frames.Count));
            if (arr != null) continue;
            // no array: textures of their own after all
            for (int i = had; i < images.Count; i++) f.ToDecode.Add(frames[i - had]);
            AddTextures(f.Textures, frames);
        }
        lock (EngineCalls.Gate)
        {
            if (dropped || EngineCalls.Closed)
            {
                if (EngineCalls.Closed) return;
                foreach (var (_, img) in images) img.Dispose();
                foreach (var (_, book, _) in made) book.Array?.Dispose();
                return;
            }
            f.Images = images;
            f.Made = made;
        }
    }

    static void DropImages(FilePrep f)
    {
        if (f.Made != null) foreach (var (_, book, _) in f.Made) book.Array?.Dispose();
        f.Made = null;
        if (f.Images == null) return;
        foreach (var (_, img) in f.Images) img.Dispose();
        f.Images = null;
    }

    /// <summary>Works through the list's head: puts its file's scenes into the cache and makes one effect from a new scene,
    /// waiting for the file's prep first; false when the list is empty.</summary>
    public bool Step() => Step(true);

    /// <summary><see cref="Step()"/>; without <paramref name="wait"/> also false while the head's prep still runs.</summary>
    bool Step(bool wait)
    {
        if (queue.Count == 0) return false;
        int ahead = 0;
        foreach (var q in urgent)
        {
            if (++ahead > PrepAhead) break;
            if (!q.Done) Prepare(q, false);
        }
        ahead = 0;
        foreach (var q in queue)
        {
            if (++ahead > PrepAhead) break;
            if (!q.Done) Prepare(q, false);
        }
        // the first an effect waits for, else the list's head (also while the waited one's prep runs); a file begun goes on after it
        var f = UrgentHere(wait) ?? queue.Peek();
        if (!Prepare(f, wait)) return false;
        var mb = f.Builder ?? this.mb;
        long t0 = Stopwatch.GetTimestamp();
        if (!f.Staged)
        {
            f.Staged = true;
            if (f.Images != null) { foreach (var (key, img) in f.Images) mb.Stage(key, img); f.Images = null; DecodedOff += f.ToDecode.Count; f.Texture = 0; }
            if (f.Made != null)
                foreach (var (key, book, frames) in f.Made)
                {
                    // another file's worker, or an effect played meanwhile, may have made the same one: that one is drawn
                    if (NifCache.Model(packs, key, NifCache.CacheClass.DependTime, f.Holds ? lease : null, () => book) != book) book.Array?.Dispose();
                    DecodedOff += frames;
                }
            f.Made = null;
            if (f.Parsed != null) ParsedOff += f.Parsed.Count;
        }
        // one texture a step, before the effect that would make them all in one
        if (f.Texture < (f.ToDecode?.Count ?? 0))
        {
            var (_, archive, texture) = f.ToDecode[f.Texture++];
            mb.MakeStaged(archive, texture);
            Took(t0);
            return true;
        }
        var parts = f.Parts ?? table.Get(f.Xml);   // a prep that failed read no list
        var cls = CombatLayer.ClassOf(f.Kind);
        int decodes0 = mb.Decodes;
        while (parts != null && f.Part < parts.Count)
        {
            var part = parts[f.Part++];
            // an effect object part: its kfm model, every sequence and the meshes, so the cast builds none; a part with a nif
            // file of its own comes again on the next step for that
            if (EffectObjectKfm(part) is { } kfm && !objectModels.Contains(kfm))
            {
                var model = EffectObjectModel.Get(packs, mb, kfm);
                if (model != null)
                {
                    if (model.BuildNext(packs, mb)) { f.Part--; break; }   // one sequence a step, then the meshes
                    mb.Build(model.Data, "EffectObjectWarm", model.Meshes).Free();
                    ObjectModels++;
                }
                objectModels.Add(kfm);
                f.Part--;
                if (model != null) break;
                continue;
            }
            // a textureoverride part's or a strip's own textures, made from the worker's pixels (TextureOverrideEffect.Make and the strips
            // take them from the cache at the cast), held for the field (overrideTextures)
            if (LooseTextures(part) is { Count: > 0 } loose)
            {
                foreach (var (archive, file) in loose) Hold(archive, file);
                Overrides++;
                continue;
            }
            string strip = NifEntry(part) == null ? StripEntry(part) : null;
            if ((strip ?? NifEntry(part)) is not { } entry) continue;
            if (!held.TryGetValue(entry, out var sc))
            {
                if (f.Parsed != null && f.Parsed.TryGetValue(entry, out var parsed))
                    sc = CombatLayer.SharedScene(packs, mb, entry, cls, lease, "effect scene", () => parsed);
                else
                {
                    bool cached = NifCache.HasModel(packs, CombatLayer.SceneKey(entry));
                    sc = CombatLayer.SharedScene(packs, mb, entry, cls, lease, "effect scene");
                    if (!cached && sc != null) ParsedInStep++;
                }
                held[entry] = sc;
                if (sc != null) Scenes++;
            }
            else if (sc != null) NifCache.Touch(packs, CombatLayer.SceneKey(entry), cls);   // another file's part: this one's class too
            if (strip != null)
            {
                // a strip draws no mesh of the nif, only the maps of its first one on a strip of its own: held for the field
                if (sc?.WalkedMesh is { } look)
                    foreach (string map in StripMaps)
                        if (look.Textures.TryGetValue(map, out var name) && !string.IsNullOrEmpty(name) && mb.FindQuiet(name) is { Entry: not null } at)
                            Hold(at.Archive, at.Entry);
                continue;
            }
            if (sc == null || built.TryGetValue(sc, out _)) continue;
            if (sc != f.Meshing) { f.Meshing = sc; f.Mesh = 0; f.Shown = 0; }
            if (EffectInstance.BuildNextMesh(sc, mb, ref f.Mesh)) { f.Part--; break; }   // one mesh a step, then the effect
            if (f.Builder != null) break;              // AddScene: whoever asked makes the one the field keeps, a second would only be freed
            var range = (f.Shown, f.Shown += MeshesAStep);
            if (f.Shown < sc.Meshes.Count) f.Part--;   // an effect of many meshes is made in parts, one a step
            else built.Add(sc, null);
            var inst = new EffectInstance(sc, mb, 1f, 0, part.UseLighting, true, part.Duration <= 0, only: range)
                { Visible = false, ProcessMode = ProcessModeEnum.Disabled };
            AddChild(inst);
            warming.Add((inst, Engine.GetFramesDrawn()));
            Built++;
            break;                                     // one effect a step: the next part takes the next step
        }
        DecodedInStep += mb.Decodes - decodes0;
        if (parts == null || f.Part >= parts.Count)
        {
            // every texture its effects can load is there by now (the steps above), and stays, but for another player's
            if (f.Textures != null && f.Holds)
                foreach (var (key, archive, texture) in f.Textures)
                    if (NifCache.HasTexture(packs, key)) Hold(archive, texture);
            f.Done = true;
            while (urgent.Count > 0 && urgent.Peek().Done) urgent.Dequeue();
            while (queue.Count > 0 && queue.Peek().Done) queue.Dequeue();   // one done before its turn leaves the list here
            Files++;
            // the file's own pixels no load took (the cache had their textures): the others are a half made body's, or another file's
            for (int i = 0; i < (f.ToDecode?.Count ?? 0); i++) mb.DropStaged(f.ToDecode[i].Key);
        }
        Took(t0);
        return true;
    }

    void Took(long t0)
    {
        double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds;
        Steps++;
        Ms += ms;
        MaxStepMs = Math.Max(MaxStepMs, ms);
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

    /// <summary>The frames in a row that leave no time for a step before one makes it all the same.</summary>
    const int PassedFrames = 5, PassedForPlayers = 30;
    int passed;
    /// <summary>The time every frame of play gives while something in play waits for a file (<see cref="urgent"/>: another player's hit,
    /// which is not played when it comes too late, or an npc that is not shown before its spawn effects are here), whatever else came.</summary>
    const double UrgentMs = 1;

    public override void _Process(double delta)
    {
        if (warming.Count > 0) Sweep();
        if (reading.Count > 0) ListRead();
        if (queue.Count == 0) return;
        using var part = SpawnCost.In(SpawnCost.Part.Preload);
        long t0 = Stopwatch.GetTimestamp();
        // the loading screen's fade-out shows the field: its frames get the in-play budget and count as play
        // (FieldContents.CoverOpaque)
        bool covered = World.FieldContents.CoverOpaque;
        double budget = World.FieldContents.SettleHeldForPreload ? HeldBudgetMs : covered ? CoveredBudgetMs : FrameBudgetMs;
        // in play the players and npcs who come share the frame's time with it: with none left it makes one step every few frames
        bool shares = !covered && !World.FieldContents.SettleHeldForPreload && !World.FieldContents.CoverUp;
        if (shares)
        {
            if (urgent.Count > 0) { budget = Math.Max(UrgentMs, Math.Min(budget, ArrivalTime.FrameMs - ArrivalTime.Ms)); passed = 0; }
            else budget = ArrivalTime.PlayersWait ? 0 : Math.Min(budget, ArrivalTime.FrameMs - ArrivalTime.Ms);
            if (budget <= 0 && ++passed < (ArrivalTime.PlayersWait ? PassedForPlayers : PassedFrames)) return;
            budget = Math.Max(budget, 0.001);   // one step
            passed = 0;
        }
        while (Stopwatch.GetElapsedTime(t0).TotalMilliseconds < budget)
        {
            long s0 = Stopwatch.GetTimestamp();
            int files0 = Files;
            if (!Step(false))              // the list is empty, or its head's prep still runs: the next frame goes on
            {
                if (WaitsWhenHeld && World.FieldContents.SettleHeldForPreload && WaitForPrep(budget - Stopwatch.GetElapsedTime(t0).TotalMilliseconds)) continue;
                break;
            }
            double ms = Stopwatch.GetElapsedTime(s0).TotalMilliseconds;
            if (shares) ArrivalTime.Add(s0);
            LateFiles += Files - files0;
            if (covered) LateCoveredMs += ms;
            else { LatePlayMs += ms; LatePlayMaxStepMs = Math.Max(LatePlayMaxStepMs, ms); }
        }
        if (queue.Count == 0)
            GD.Print($"MS2Godot effect preload after the load: {LateFiles} effect files, {Built} built in all, {LateCoveredMs:0} ms covered, {LatePlayMs:0} ms in frames of play (longest step {LatePlayMaxStepMs:0} ms); workers parsed {ParsedOff} scenes and decoded {DecodedOff} textures, the steps {ParsedInStep} and {DecodedInStep}");
    }

    public override void _EnterTree()
    {
        inTree.Add(this);
        dropped = false;
    }

    public override void _ExitTree()
    {
        inTree.Remove(this);
        // the decoded pixels no step took: a worker still decoding sees the drop under the gate and lets its own go
        lock (EngineCalls.Gate)
        {
            dropped = true;
            foreach (var f in queue) DropImages(f);
        }
        foreach (var f in queue) f.Builder?.DropStaged();
        mb.DropStaged();
        overrideTextures.Clear();
        overrideKeys.Clear();
    }
}
