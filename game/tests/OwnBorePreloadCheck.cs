using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2Godot.Movement;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/own_bore_preload.tscn, game data; pass -- --gender m for the male body) of the effects the own PC's
/// body plays at an idle bore, a death, a revival and the rest of Field.OwnKeyActs, in the field's own preload (Field.ListOwnBodyEffects):
/// - the effects those sequences' text keys play on the own body (the emo_ keys through the face item's emotion group, PCBase::
///   TextKeyEvent pcbase.cpp:1009-1039, and the effect_/ani_eff_ keys) are all listed as own files
///   (EffectPreload.AddOwnBodyKeys with ActionAnims.ActTextKeys), so the first bore after BoreWaitingTickMs reads and
///   builds none of them, nor their sounds, in its frame; the textures the face shows with them are there too;
/// - nothing else is listed (only the own body's group, not every emotion of every character);
/// - the key read after the bore prefetch reads no kf again (ActionAnims.KfRead);
/// - what an own death reads is read ahead (OwnDeathAhead): the tombs' files, and the icons of the buffs a revival puts on. The tomb of a
///   death then reads no file, and a second one makes no clip.
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class OwnBorePreloadCheck : Node3D
{
    readonly NxController.FaceGrids faceGrids = new();
    readonly List<string> fails = new();
    int frames;

    void Expect(bool ok, string what) { if (!ok) fails.Add(what); }

    public override void _Process(double delta)
    {
        if (++frames != 3) return;
        SetProcess(false);
        NifCache.Lease lease = null;
        Net.EffectPreload pre = null;
        ActionAnims body = null;
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
            builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
            var (visual, anim, md, bodyDir) = Look.PlayerLook.Build(builder, packs);
            var pc = Player.Create(visual, anim, faceGrids);
            pc.Anims = body = ActionAnims.Load(packs, builder, md, anim, bodyDir);
            AddChild(pc);
            pc.SetProcess(false);
            pc.SetPhysicsProcess(false);
            pc.SetFace(Look.FaceTexture.For(visual, builder, packs, pc.Gender));
            Expect(pc.FaceEmotion?.Group != null, $"{bodyDir}: the face item has no emotion group");

            // as SpawnPlayer: the bore prefetch, then the keys read after it
            var bores = Enumerable.Range(0, pc.Anims.Count(ActionAnims.Act.Bore)).Select(i => pc.Anims.EntryName(ActionAnims.Act.Bore, i))
                .Where(n => n != null).ToList();
            Expect(bores.Count > 0, $"{bodyDir}: the body has no BORE entries");
            int read0 = ActionAnims.KfRead;
            pc.Anims.PrefetchAct(ActionAnims.Act.Bore);
            bores = Field.OwnKeyActs.SelectMany(a => Enumerable.Range(0, pc.Anims.Count(a)).Select(i => pc.Anims.EntryName(a, i))).Where(n => n != null).Distinct().ToList();
            var task = pc.Anims.ActTextKeys(Field.OwnKeyActs);
            if (!task.Wait(TimeSpan.FromSeconds(60))) throw new TimeoutException("the keys task did not finish");
            int reads = ActionAnims.KfRead - read0;
            int distinct = bores.Select(n => n.ToLowerInvariant()).Distinct().Count();
            Expect(reads <= distinct, $"{bodyDir}: {reads} kf reads for {distinct} sequences (the key read read them again)");

            // as ListOwnBodyEffects
            lease = new NifCache.Lease();
            pre = new Net.EffectPreload(packs, builder, lease);
            pre.AddOwnBodyKeys(task.Result, pc.FaceEmotion?.Group);
            var listed = new HashSet<string>(pre.OwnFiles, StringComparer.OrdinalIgnoreCase);

            while (pre.Step()) { }
            int decodes = builder.Decodes, emotions = 0;

            // what each sequence's keys play on the own body: the face's emotion effects and the body's effect keys
            var played = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int handle = 0;
            if (pc.FaceEmotion != null) pc.FaceEmotion.EffectHost = (f => { played.Add(f); return ++handle; }, _ => { });
            var bodyKeys = new Ms2.Net.Replay.PcEffectKeys { Insert = f => played.Add(f), Spawn = f => { played.Add(f); return ++handle; }, Remove = _ => { } };
            long now = 100_000;
            foreach (var bore in bores)
            {
                var kf = pc.Anims.KfOf(bore);
                if (kf == null) continue;
                foreach (var (_, text) in kf.TextKeys)
                {
                    now += 60_000;
                    if (pc.FaceEmotion?.TextKey(text, now) == true && pc.FaceEmotion.Group.Find(text[4..])?.Texture is { } face)
                    {
                        emotions++;
                        for (int f = 0, at = 0; f < face.Frames.Count; at += face.Frames[f++].Delay) pc.FaceEmotion.Tick(now + at + 1);
                    }
                    bodyKeys.Key(text, bore);
                }
            }
            // and the rest face of a fight, as the first stance change shows it
            if (pc.FaceEmotion?.Group.Find("defaultBattle")?.Texture is { } fight)
            {
                now += 60_000;
                pc.FaceEmotion.Play("default", false, now, effects: false);
                pc.FaceEmotion.SetBattle(true, now);
                for (int f = 0, at = 0; f < fight.Frames.Count; at += fight.Frames[f++].Delay) pc.FaceEmotion.Tick(now + at + 1);
            }
            // and the face it goes back to out of the fight, all the blink of it
            if (pc.FaceEmotion?.Group.Find("default")?.Texture is { } rest)
            {
                now += 60_000;
                pc.FaceEmotion.SetBattle(false, now);
                pc.FaceEmotion.Play("default", false, now, effects: false);
                for (int f = 0, at = 0; f < rest.Frames.Count; at += rest.Frames[f++].Delay) pc.FaceEmotion.Tick(now + at + 1);
            }
            GD.Print($"own bore preload: {bodyDir}, {bores.Count} sequences, {task.Result.Count} keys, {reads} kf reads, {played.Count} played, {listed.Count} listed: {string.Join(", ", listed)}");
            Expect(played.Count > 0 && emotions > 0, $"{bodyDir}: the sequences play {played.Count} effects and {emotions} emotions (the check sees nothing)");
            Expect(builder.Decodes == decodes, $"{bodyDir}: {builder.Decodes - decodes} textures of the face were decoded as it showed them");
            Expect(played.Any(static f => f.Contains("resurrection", StringComparison.OrdinalIgnoreCase)), $"{bodyDir}: a revival plays no effect");
            var missing = played.Where(f => !listed.Contains(f)).ToList();
            Expect(missing.Count == 0, $"{bodyDir}: effects not in the own preload: {string.Join(", ", missing)}");
            var extra = listed.Where(f => !played.Contains(f)).ToList();
            Death(packs, builder);
            Broken(packs, builder);
            Ended(packs, builder);
            Beam(packs);
            Expect(extra.Count == 0, $"{bodyDir}: listed effects no sequence plays: {string.Join(", ", extra)}");
        }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        try { pre?.Free(); lease?.Dispose(); NifCache.Clear(); body?.DropPrefetch(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "own bore preload: ok" : $"own bore preload: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>The entries read from the archives so far (PackSet.EncodedReads).</summary>
    static long PackReads() => (long)typeof(PackSet).GetField("EncodedReads", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;

    /// <summary>The store of the tombs' models keeps the own ones and the last used others: every tomb gem's model is asked for after them.</summary>
    void Store(PackSet packs, ModelBuilder builder, IEnumerable<int> ids)
    {
        var gems = Ms2.Ui.TombGems.Load(packs);
        Net.OwnDeathAhead.Run(packs, builder, null, GameOptions.StringLanguage);
        var models = TombModels.For(packs);
        int others = 0;
        foreach (int id in ids)
            if (gems.Find(id)?.Normal is { } row && PlayerTombstone.GemKfm(packs, row.Kfm) is { Archive: not null } at && models.Get(builder, at.Archive, at.Entry) is { } made)
            {
                others++;
                Expect(ReferenceEquals(models.Get(builder, at.Archive, at.Entry), made), $"tomb gem {id}: its model was parsed again");
            }
        GD.Print($"own death: {others} tomb gems' models asked for, {models.Count} kept");
        Expect(others > TombModels.Limit && models.Count <= TombModels.Limit + 2, $"{models.Count} tomb models kept of {others}");
        Ms2.Formats.Text.TableXml.LetGoSpares();    // what goes with them, so that the number is the tombs' own
        NifCache.LetGoUnused();
        World.FieldContents.UiOrNull?.LetGoRecent();
        long held = Settled();
        BackgroundMemory.Asked(15);     // Android is short of memory: the own two are left
        held -= Settled();
        GD.Print($"own death: the others' {TombModels.Limit} models held {held / 1048576.0:0.0} MB");
        Expect(models.Count == 2, $"{models.Count} tomb models are kept when memory is short");
        int parsed = TombModels.Parsed;
        foreach (bool blocked in new[] { false, true }) PlayerTombstone.Build(this, packs, builder, this, static () => true, blocked, true)?.Free();
        Expect(TombModels.Parsed == parsed, "the own tombs' models were dropped for others'");
    }

    static long Settled()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        return GC.GetTotalMemory(true);
    }

    /// <summary>A kf that does not load is tried once: neither the sequences after it nor the next death pay for it again.</summary>
    void Broken(PackSet packs, ModelBuilder builder)
    {
        var plain = PlayerTombstone.ReadAhead(packs, builder, PlayerTombstone.Flat, null, new(), new(), new());
        var model = new TombModel(packs, builder, plain.Archive, plain.Entry);
        model.Kfm.Sequences.Add(new(9999, plain.Entry, "NoKf"));    // the kfm itself is no kf
        int parsed = TombModels.Parsed;
        Expect(model.Read("NoKf") == null && TombModels.Parsed == parsed + 1, "a sequence whose kf does not load is there, or its kf was not tried (the check sees nothing)");
        Expect(model.Read("NoKf") == null && TombModels.Parsed == parsed + 1, "a kf that does not load is parsed again");
    }

    /// <summary>The quit frees the engine's side of every kept tomb: what is still held there when the engine ends is a leaked object.</summary>
    void Ended(PackSet packs, ModelBuilder builder)
    {
        var model = PlayerTombstone.ReadAhead(packs, builder, PlayerTombstone.Flat, null, new(), new(), new());
        var read = model.Kfm.Sequences.Select(s => model.Read(s.Name)).Where(static s => s?.Keys.Keys != null).ToList();
        Expect(read.Count > 0 && read.All(static s => s.Keys.Keys.Held), "the plain tomb's sequences have no keys (the check sees nothing)");
        TombModels.End();
        Expect(TombModels.For(packs).Count == 0 && !read.Any(static s => s.Keys.Keys.Held), $"after the quit {TombModels.For(packs).Count} tomb models are kept and {read.Count(static s => s.Keys.Keys.Held)} sequences hold the engine's keys");
    }

    void Death(PackSet packs, ModelBuilder builder)
    {
        var gems = Ms2.Ui.TombGems.Load(packs);
        var gem = Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", "table/itemgemproperty_tomb.xml")).Root!.Elements("tomb").Select(e => gems.Find((int)e.Attribute("id"))).FirstOrDefault(g => g?.Normal?.RegenEffect is { Length: > 0 });
        foreach (var worn in new[] { null, gem })
        {
            var ahead = Net.OwnDeathAhead.Run(packs, builder, worn, GameOptions.StringLanguage);
            GD.Print($"own death: gem {worn?.Id}, {string.Join(", ", ahead.Read.Concat(ahead.Textures).Select(f => f.Entry[(f.Entry.LastIndexOf('/') + 1)..]))}; {string.Join(", ", ahead.Effects)}");
            bool Has(string end) => ahead.Read.Concat(ahead.Textures).Any(f => f.Entry.EndsWith(end, StringComparison.OrdinalIgnoreCase));
            foreach (var what in new[] { ".kfm", ".nif", "regen_a.kf", "idle_a.kf", ".dds", "deathpenalty.png", "deathinvincible.png" })
                Expect(Has(what), $"own death, tomb gem {worn?.Id}: no {what} read ahead");
            // the textures made ready in the field's preload, then the tomb as a death builds it
            var field = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs) { TextureArchives = [.. FieldBuilder.FieldTextureArchives] };
            using var lease = new NifCache.Lease();
            var pre = new Net.EffectPreload(packs, field, lease);
            pre.AddTextures(ahead.Textures);
            while (pre.Step()) { }
            foreach (bool blocked in new[] { false, true })
                for (int death = 1; death <= 2; death++)
                {
                    int decodes = field.Decodes, clips = ClipCache.Built;
                    long reads = PackReads();
                    var tomb = PlayerTombstone.Build(this, packs, field, this, static () => true, blocked, true, worn == null ? null : new(worn.Id, worn));
                    string which = $"own death {death}, tomb gem {worn?.Id}{(blocked ? ", dark" : "")}";
                    Expect(tomb != null && field.Decodes == decodes, $"{which}: {field.Decodes - decodes} textures of the tomb were decoded when it was built");
                    Expect(PackReads() == reads, $"{which}: building its tomb read {PackReads() - reads} files");
                    Expect(death == 1 || ClipCache.Built == clips, $"{which}: building its tomb made {ClipCache.Built - clips} clips again");
                    Expect(tomb?.Playing == true && !string.IsNullOrEmpty(tomb.Current), $"{which}: its tomb plays nothing");
                    tomb?.Free();
                }
            pre.Free();
            if (worn != null) Expect(ahead.Effects.Contains(worn.Normal.RegenEffect), $"own death: the effect {worn.Normal.RegenEffect} of the tomb gem {worn.Id} is not listed");
        }
        Expect(gem != null, "no tomb gem with an effect (the check sees nothing)");
        Store(packs, builder, Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", "table/itemgemproperty_tomb.xml")).Root!.Elements("tomb").Select(e => (int)e.Attribute("id")));
    }

    /// <summary>The quest beam: listed as the field lists it (Field.AddFieldEffects), then drawn as the HUD draws it
    /// (HudScene.CreateQuestNavigationBeam). Its builder searches other archives than the field's, so the preload has to too.</summary>
    void Beam(Ms2.Formats.Pack.PackSet packs)
    {
        var field = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs) { TextureArchives = [.. FieldBuilder.FieldTextureArchives] };
        using var lease = new NifCache.Lease();
        var pre = new Net.EffectPreload(packs, field, lease);
        int before = pre.DecodedOff;
        pre.AddScene(Ui.HudScene.QuestBeamEntry, Ui.HudScene.QuestBeamBuilder(packs));
        while (pre.Step()) { }
        Expect(pre.DecodedOff > before, "quest beam: the preload made none of its textures (the check sees nothing)");
        Expect(pre.GetChildCount() == 0, $"quest beam: the preload made {pre.GetChildCount()} beam(s) of its own beside the one the HUD keeps");
        var draws = Ui.HudScene.QuestBeamBuilder(packs);
        var scene = EffectScene.Load(GlowWeights.Load(draws.Spec, packs, Ui.HudScene.QuestBeamArchive, Ui.HudScene.QuestBeamEntry), started: false);
        var beam = new Net.EffectInstance(scene, draws, 1e7f, 1);
        Expect(draws.Decodes == 0, $"quest beam: {draws.Decodes} of its textures were decoded when it was made");
        GD.Print($"quest beam: {pre.DecodedOff - before} textures made ahead, {draws.Decodes} when it was made");
        beam.Free();
        pre.Free();
    }
}
