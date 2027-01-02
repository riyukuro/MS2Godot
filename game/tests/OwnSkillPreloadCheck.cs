using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/own_skill_preload.tscn, game data) of what the own PC's skill book has made ready in a field
/// (EffectPreload.AddBook), for the whole book of each job:
/// - every skill a cast of the book can turn into (the later parts of a combo, the skill an effect swaps in) is in the list;
/// - once the list is worked off, no model of a listed effect is parsed by its caller any more, a swoosh's or ribbon's among them,
///   and no texture a strip draws is decoded on the main thread; the icons of the buffs its skills put on are read ahead.
/// - another weapon put on in the field brings its normal attack in, the worn swim gem its rings and sequences, before anybody knows more of the own PC
///   than its data; and a strip's nif listed for the own PC after somebody else's is kept as the own PC's.
/// - the textures of a listed effect are still there when nothing has shown it for longer than the cache keeps a texture, and there again
///   in the next field, which finds the scene in the cache but not the textures.
/// -- --job &lt;group&gt; for one job. Quits with 0 when all hold, else 1.
/// </summary>
public partial class OwnSkillPreloadCheck : Node3D
{
    readonly List<string> fails = new();
    int frames;

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Process(double delta)
    {
        if (++frames != 3) return;
        SetProcess(false);
        foreach (var part in new Action[] { Run, Worn, Kept, Held })
            try { part(); }
            catch (Exception e) { fails.Add(e.ToString()); }
        try { NifCache.Clear(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "own skill preload: ok" : $"own skill preload: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    void Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var data = Ms2.Ui.GameTables.Shared(packs, GameOptions.StringLanguage).Skills.Skills;
        var effects = EffectTable.For(packs);
        var args = OS.GetCmdlineUserArgs();
        int only = Array.IndexOf(args, "--job") is var at and >= 0 ? int.Parse(args[at + 1]) : 0, follow = 0, strips = 0, icons = 0;
        foreach (var job in Ms2.Ui.Skills.JobTable.Load(packs).AllJobs)
        {
            if (only > 0 && (int)job.JobGroupId != only) continue;
            var ids = job.Skills.Select(s => s.SkillId).Concat(job.Skills.SelectMany(s => s.SubSkillIds)).Distinct().ToList();
            var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs) { TextureArchives = [.. FieldBuilder.FieldTextureArchives] };
            using var lease = new NifCache.Lease();
            var pre = new EffectPreload(packs, builder, lease);
            AddChild(pre);       // in the tree, as the field's: an effect loads some of its textures when it enters it
            pre.AddBook(new SkillBook { JobGroup = (int)job.JobGroupId, Skills = ids.Select(id => new BookSkill((int)id, 1, false, true, false)).ToList() });

            var reached = new HashSet<uint>();
            foreach (uint id in ids) Reach(id);
            void Reach(uint id)
            {
                if (id == 0 || !reached.Add(id) || data.GetSkillData(id) is not { } s) return;
                foreach (var level in s.Levels)
                {
                    Reach(level.Combo.OutputSkill);
                    foreach (uint to in level.Change.ChangeSkillId) Reach(to);
                }
            }
            var listed = pre.OwnSkills.Select(s => (uint)s.Skill).ToHashSet();
            var missing = reached.Where(id => !listed.Contains(id)).ToList();
            Expect(missing.Count == 0, $"job {job.JobGroupId}: {missing.Count} skills a cast turns into are not listed: {string.Join(", ", missing.Take(10))}");
            follow += reached.Count(id => !ids.Contains(id));

            pre.IconReads.Wait();
            icons += ids.Count(id => pre.IconsRead.Any(i => i.EndsWith($"/{id}_buff.png", StringComparison.OrdinalIgnoreCase)));
            long from = Stopwatch.GetTimestamp();
            while (pre.Step()) { }
            double ms = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
            int parses = CombatLayer.CallerParses, decodes = builder.Decodes, models = 0, own = 0;
            foreach (var part in pre.OwnFiles.SelectMany(f => effects.Get(f) ?? []))
            {
                if (part.Type == "nif" && part.FilePath is { } file && file.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)) { Scene(file); models++; }
                if (part.Strip is not { } strip) continue;
                own++;
                if (strip.NifPath.Length == 0)
                    foreach (var name in strip.TexturesA.Concat(strip.TexturesB).Concat(strip.TexturesC).Append(strip.TexturePath))
                        builder.TextureEntry(CombatLayer.EffectArchive, EffectStripParam.TextureEntry(name));
                else if (Scene(strip.NifPath)?.WalkedMesh is { } look)
                    foreach (string map in new[] { "base", "detail", "glow" })
                        if (look.Textures.TryGetValue(map, out var name) && !string.IsNullOrEmpty(name)) builder.Texture(name);
            }
            strips += own;
            GD.Print($"own skill preload: job {job.JobGroupId}, {ids.Count} skills in the book, {listed.Count} listed, {pre.OwnFiles.Count} files, {models} model parts, {own} strips, worked off in {ms:0} ms");
            Expect(CombatLayer.CallerParses == parses, $"job {job.JobGroupId}: {CombatLayer.CallerParses - parses} models were parsed by their caller");
            Expect(builder.Decodes == decodes, $"job {job.JobGroupId}: {builder.Decodes - decodes} textures of strips were decoded on the main thread");
            pre.Free();
            NextField(job, builder, lease, true);
            NextField(job, builder, lease, false);

            EffectScene Scene(string file)
            {
                string entry = file.Replace('\\', '/').ToLowerInvariant();
                int before = CombatLayer.CallerParses;
                var scene = CombatLayer.SharedScene(packs, builder, entry, NifCache.CacheClass.DependTime, lease, "effect scene");
                if (CombatLayer.CallerParses > before) GD.Print($"parsed by its caller: {entry}");
                return scene;
            }
        }
        Expect(only > 0 || icons > 0, "no icon of a skill's own buff was read ahead");
        Expect(only > 0 || follow > 0 && strips > 0, $"{follow} follow-ups, {strips} strips (the check sees nothing)");
    }

    const System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

    /// <summary>What the own PC wears, changed in a field: a session without a server, its field's list never worked off.</summary>
    void Worn()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        using var lease = new NifCache.Lease();
        var pre = new EffectPreload(packs, builder, lease);
        var field = new FieldStub(packs);
        typeof(Field).GetProperty("EffectPreloader", Any)!.SetValue(field, pre);
        var session = new LiveSession();
        Player pc = null;
        try
        {
            typeof(LiveSession).GetField("triggerField", Any)!.SetValue(session, field);
            List<EquipItem> Starter(int job) => Look.StarterLook.Build(packs, 0, job, new Dictionary<string, int>(), 0).Item1;
            void Call(string name, params object[] args) => typeof(LiveSession).GetMethod(name, Any)!.Invoke(session, args);
            List<int> Attacks() => CastPrefetch.Casts(packs, session.Me.Equips, null).Select(c => c.Id).ToList();

            session.Me.Equips = Starter(10);
            var first = Attacks();
            Call("PrefetchOwnCasts", field);
            session.Me.Equips = Starter(30);
            var then = Attacks().Except(first).ToList();
            Expect(then.Count > 0 && !pre.OwnSkills.Any(s => then.Contains(s.Skill)), "another weapon has another normal attack, not listed yet (the check sees nothing)");
            Call("RedressOwn", new object[] { null });
            Expect(then.All(id => pre.OwnSkills.Any(s => s.Skill == id)), $"the normal attack of a weapon put on in the field is not listed: {string.Join(", ", then)}");

            var gems = Ms2.Ui.SwimGems.Load(packs);
            var gem = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", "table/itemgemproperty_swim.xml")).Root!.Elements("swim").Select(e => gems.Find((int)e.Attribute("id"))).First(g => g is { IdleEffect.Length: > 0, RunEffect.Length: > 0 });
            session.Me.Gems = [new EquipItem { GemType = Ms2.Ui.SwimGems.GemType, GemId = gem.Id }];
            var bodies = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
            bodies.TextureArchives = [ModelBuilder.ModelArchive, .. bodies.TextureArchives];
            var (visual, anim, md, bodyDir) = Look.PlayerLook.Build(bodies, packs);
            pc = Player.Create(visual, anim, new Movement.NxController.FaceGrids());
            pc.Anims = Movement.ActionAnims.Load(packs, bodies, md, anim, bodyDir);
            pc.Weapons = EquipApplier.RigOf(visual);
            typeof(LiveSession).GetField("player", Any)!.SetValue(session, pc);
            Call("PrefetchOwnCasts", field);
            string weapon = pc.Weapons?.Prefix ?? "";
            int leap = pc.Anims.Prefetch([weapon + "Jump_Fall_A", weapon + "Jump_Land_A"]);
            Expect(weapon.Length > 0 && leap == 0, $"{leap} sequences of a leap's end with the weapon in hand ({weapon}) are not read ahead");
            int unread = pc.Anims.Prefetch(["SwimIdle_" + gem.Kf, "SwimRun_" + gem.Kf, "SwimDash_" + gem.Kf]);
            SetBook();
            Call("PrefetchOwnCasts", field);
            pre.AddBook(session.SkillBook);
            SetBook();                                          // as a level up brings it: the same skills in a new book
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            pre.AddBook(session.SkillBook);
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            int prefetched = session.OwnCastSeqsPrefetched;
            Expect(bytes < 1024, $"a level up's book is listed again: {bytes} bytes");
            bytes = GC.GetAllocatedBytesForCurrentThread();
            Call("PrefetchOwnCasts", field);
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            Expect(bytes < 4096 && session.OwnCastSeqsPrefetched == prefetched, $"a level up's book is made ready again: {bytes} bytes");
            void SetBook() => typeof(LiveSession).GetProperty("SkillBook", Any)!.SetValue(session, new SkillBook
            {
                JobGroup = 30,
                Skills = Ms2.Ui.Skills.JobTable.Load(packs).AllJobs.First(j => (int)j.JobGroupId == 30).Skills.Select(s => new BookSkill((int)s.SkillId, 1, false, true, false)).ToList(),
            });
            Expect(unread == 0, $"{unread} sequences of the worn swim gem {gem.Id} are not read ahead");
            foreach (var ring in new[] { gem.IdleEffect, gem.RunEffect, gem.DashEffect }.Where(e => e.Length > 0))
                Expect(pre.OwnFiles.Contains(ring, StringComparer.OrdinalIgnoreCase), $"the ring of the worn swim gem {gem.Id} is not listed: {ring}");
            Tomb(packs, bodies, session, field, pre, Call);
        }
        finally { session.Free(); field.Free(); pre.Free(); pc?.Free(); }
    }

    /// <summary>A tomb gem put on in the field: its tomb is read ahead as the load reads the one worn there, and its effect is listed. Of two
    /// put on at once the later one's stays.</summary>
    void Tomb(PackSet packs, ModelBuilder builder, LiveSession session, FieldStub field, EffectPreload pre, Action<string, object[]> call)
    {
        var gems = Ms2.Ui.TombGems.Load(packs);
        var worn = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", "table/itemgemproperty_tomb.xml")).Root!.Elements("tomb").Select(e => gems.Find((int)e.Attribute("id")))
            .Where(g => g?.Normal is { RegenEffect.Length: > 0 } row && Movement.PlayerTombstone.GemKfm(packs, row.Kfm).Archive != null).DistinctBy(g => g.Normal.RegenEffect).Take(2).ToList();
        if (worn.Count == 0) { GD.Print("own skill preload: no tomb gem with an effect in the data"); return; }
        typeof(LiveSession).GetField("fieldBuilder", Any)!.SetValue(session, builder);
        typeof(LiveSession).GetField("gemTombFeature", Any)!.SetValue(session, true);
        void PutOn(Ms2.Ui.TombGems.Gem gem)
        {
            session.Me.Gems = [new EquipItem { GemType = Ms2.Ui.TombGems.GemType, GemId = gem.Id }];
            call("ListOwnGems", [field]);
        }
        typeof(Field).GetField("ownTomb", Any)!.SetValue(field, 0);     // as the load left it: no gem worn
        foreach (var gem in worn) PutOn(gem);
        var context = SynchronizationContext.Current as GodotSynchronizationContext;
        for (int i = 0; i < 3000 && !worn.All(g => pre.OwnFiles.Contains(g.Normal.RegenEffect)); i++) { Thread.Sleep(10); context?.ExecutePendingContinuations(); }
        foreach (var gem in worn) Expect(pre.OwnFiles.Contains(gem.Normal.RegenEffect), $"the effect {gem.Normal.RegenEffect} of a tomb gem put on in the field is not listed");
        int parsed = Movement.TombModels.Parsed;
        Movement.PlayerTombstone.Build(this, packs, builder, this, static () => true, false, true, new(worn[^1].Id, worn[^1]))?.Free();
        Expect(Movement.TombModels.Parsed == parsed, $"the tomb of the gem put on in the field was parsed {Movement.TombModels.Parsed - parsed} times at the death");
        // two under way, the earlier one ends last
        var models = Movement.TombModels.For(packs);
        var own = Own();
        models.Own([], 0);
        Expect(own.Length == 2 && Own().SequenceEqual(own), "the tombs of an earlier gem took the place of the ones worn now");
        Movement.TombModel[] Own() => (Movement.TombModel[])typeof(Movement.TombModels).GetField("own", Any)!.GetValue(models)!;
    }

    /// <summary>A file of strips listed for another PC, worked off, then listed for the own one: its nif stays as long as the own PC's do.</summary>
    void Kept()
    {
        NifCache.Clear();
        var packs = PackSet.Shared(Settings.DataDir);
        var effects = EffectTable.For(packs);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var lease = new NifCache.Lease();
        var pre = new EffectPreload(packs, builder, lease);
        var clock = NifCache.Clock;
        double now = clock();
        NifCache.Clock = () => now;
        try
        {
            string file = packs.List("Xml").Where(e => e.StartsWith("effect/", StringComparison.OrdinalIgnoreCase) && e.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).Select(e => e["effect/".Length..])
                .First(f => effects.Get(f) is { Count: > 0 } parts && parts.All(p => p.Strip is { NifPath.Length: > 0 } && p.Type != "nif"));
            string key = CombatLayer.SceneKey(effects.Get(file)[0].Strip.NifPath.Replace('\\', '/').ToLowerInvariant());
            pre.AddFile(file, Ms2.Audio.SoundMusicEffectState.CasterOtherPc);
            while (pre.Step()) { }
            Expect(NifCache.HasModel(packs, key), $"{file}: its nif is not there");
            now += NifCache.LifetimeSec * 0.75;
            pre.AddFile(file, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
            var listed = (System.Collections.IDictionary)typeof(EffectPreload).GetField("listed", Any)!.GetValue(pre)!;
            object prep = listed[file]!.GetType().GetField("Item2")!.GetValue(listed[file])!;
            Expect((bool)prep.GetType().GetField("Done", Any)!.GetValue(prep)!, $"{file}, made ready and then listed for the own PC too, counts as not ready again");
            lease.Dispose();
            NifCache.Sweep(now + NifCache.LifetimeSec * 0.5);
            Expect(NifCache.HasModel(packs, key), $"{file}, listed for the own PC too, is let go as somebody else's");
        }
        finally { NifCache.Clock = clock; pre.Free(); }
    }

    /// <summary>An own effect made ready and not shown for a long time: its textures stay while the field does, and the next field has them
    /// again though its scene never left the cache.</summary>
    void Held()
    {
        NifCache.Clear();
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var clock = NifCache.Clock;
        double now = clock();
        NifCache.Clock = () => now;
        const string file = "ch/common/eff_resurrection_cast.xml";
        var textures = new HashSet<string>();
        var flips = new List<string[]>();   // the flipbooks whose frames are one array
        try
        {
            var first = Field();
            foreach (var part in EffectTable.For(packs).Get(file))
                if (part.Type == "nif" && NifCache.Peek<EffectScene>(packs, CombatLayer.SceneKey(part.FilePath.Replace('\\', '/').ToLowerInvariant())) is { } scene)
                    EffectPreload.TextureNames(scene, textures, flips, builder);
            var arrays = new List<string>();
            foreach (var sources in flips)
                if (builder.FlipKey(sources, out _, out _) is { } key) arrays.Add(key); else textures.UnionWith(sources);   // a file is missing: textures of their own
            textures = textures.Select(builder.FindQuiet).Where(t => t.Entry != null).Select(t => builder.TextureKey(t.Archive, t.Entry)).Concat(arrays).ToHashSet();
            Expect(textures.Count > 0 && Gone() == 0, $"{file}: {Gone()} of {textures.Count} textures are not made ready");
            Later();
            Expect(Gone() == 0, $"{file}: {Gone()} of {textures.Count} textures are gone while the field still stands");
            first.Free();
            Later();
            Expect(Gone() > 0, $"{file}: its textures stay for good (the check sees nothing)");
            var next = Field();
            Expect(Gone() == 0, $"{file}: {Gone()} of {textures.Count} textures are not there in the next field");
            next.Free();
        }
        finally { NifCache.Clock = clock; }

        int Gone() => textures.Count(key => !(key.StartsWith("flip:") ? NifCache.HasModel(packs, key) : NifCache.HasTexture(packs, key)));
        void Later()
        {
            for (int i = 0; i < 2; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            now += NifCache.LifetimeSec * 2;
            NifCache.Sweep(now);
        }
        // the list of one field, worked off; what it built is let go, as after its first frame
        EffectPreload Field()
        {
            var pre = new EffectPreload(packs, builder, new NifCache.Lease());
            AddChild(pre);
            pre.AddFile(file, Ms2.Audio.SoundMusicEffectState.CasterMyPc);
            while (pre.Step()) { }
            foreach (var made in pre.GetChildren()) made.Free();
            return pre;
        }
    }

    /// <summary>The next field's preload of the same book, or of its files for another player, then every effect of it made as at its cast.</summary>
    void NextField(Ms2.Ui.Skills.JobData job, ModelBuilder before, NifCache.Lease lease, bool mine)
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var effects = EffectTable.For(packs);
        // the models are leased, the textures go: also those a freed effect's material still holds until its wrapper is finalized
        GC.Collect(); GC.WaitForPendingFinalizers();
        NifCache.LetGoUnused();
        var kept = NifCache.TextureKeys(packs).ToHashSet();
        var builder = new ModelBuilder(before.Spec, packs) { TextureArchives = [.. FieldBuilder.FieldTextureArchives] };
        var pre = new EffectPreload(packs, builder, lease);
        AddChild(pre);
        pre.AddBook(new SkillBook { JobGroup = (int)job.JobGroupId, Skills = job.Skills.Select(s => s.SkillId).Concat(job.Skills.SelectMany(s => s.SubSkillIds)).Distinct()
            .Select(id => new BookSkill((int)id, 1, false, true, false)).ToList() });
        var files = pre.OwnFiles.ToList();
        if (!mine)
        {
            pre.Free();
            pre = new EffectPreload(packs, builder, lease);
            AddChild(pre);
            foreach (var f in files) pre.AddFile(f, Ms2.Audio.SoundMusicEffectState.CasterOtherPc);
        }
        long from = Stopwatch.GetTimestamp();
        while (pre.Step()) { }
        double ms = Stopwatch.GetElapsedTime(from).TotalMilliseconds;
        int decodes = builder.Decodes, made = 0;
        long bytes = 0;
        foreach (string key in NifCache.TextureKeys(packs))
            if (!kept.Contains(key) && NifCache.Texture(packs, key, NifCache.CacheClass.DependTime, () => null)?.GetImage() is { } img) { bytes += img.GetDataSize(); img.Dispose(); }
        Expect(decodes == 0, $"job {job.JobGroupId}: the next field's preload decoded {decodes} textures in its steps");
        builder.DecodedKeys = new List<string>();
        foreach (var part in files.SelectMany(f => effects.Get(f) ?? []))
        {
            if (part.Type != "nif" || part.FilePath is not { } file || !file.EndsWith(".nif", StringComparison.OrdinalIgnoreCase)) continue;
            if (CombatLayer.SharedScene(packs, builder, file.Replace('\\', '/').ToLowerInvariant(), NifCache.CacheClass.DependTime, lease, "effect scene") is not { } scene) continue;
            var fx = new EffectInstance(scene, builder, 1f, 0, part.UseLighting, true, part.Duration <= 0) { Visible = false, ProcessMode = ProcessModeEnum.Disabled };
            AddChild(fx);
            fx.Free();
            made++;
        }
        var late = builder.DecodedKeys;
        GD.Print($"own skill preload: job {job.JobGroupId}, next field, {(mine ? "own" : "another player's")}: {pre.Built} built, {pre.OverrideKeys.Count} textures held, {pre.DecodedOff} decoded by workers ({bytes / 1048576.0:0.0} MB), worked off in {ms:0} ms, longest step {pre.MaxStepMs:0.0} ms; {made} effects made, {late.Count} textures decoded then");
        Expect(pre.DecodedOff > 0, $"job {job.JobGroupId}: every texture was still in the cache (the check sees nothing)");
        Expect(late.Count == 0, $"job {job.JobGroupId}: {late.Count} textures were decoded when the next field's effects were made: {string.Join(' ', late.Take(5))}");
        pre.Free();
    }
}
