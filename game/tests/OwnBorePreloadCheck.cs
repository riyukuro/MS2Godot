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
/// - what an own death reads is read ahead (OwnDeathAhead): the tombs' files, and the icons of the buffs a revival puts on.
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
        try
        {
            var packs = PackSet.Shared(Settings.DataDir);
            var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
            builder.TextureArchives = builder.TextureArchives.Prepend(ModelBuilder.ModelArchive).ToArray();
            var (visual, anim, md, bodyDir) = Look.PlayerLook.Build(builder, packs);
            var pc = Player.Create(visual, anim, faceGrids);
            pc.Anims = ActionAnims.Load(packs, builder, md, anim, bodyDir);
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
            GD.Print($"own bore preload: {bodyDir}, {bores.Count} sequences, {task.Result.Count} keys, {reads} kf reads, {played.Count} played, {listed.Count} listed: {string.Join(", ", listed)}");
            Expect(played.Count > 0 && emotions > 0, $"{bodyDir}: the sequences play {played.Count} effects and {emotions} emotions (the check sees nothing)");
            Expect(builder.Decodes == decodes, $"{bodyDir}: {builder.Decodes - decodes} textures of the face were decoded as it showed them");
            Expect(played.Any(static f => f.Contains("resurrection", StringComparison.OrdinalIgnoreCase)), $"{bodyDir}: a revival plays no effect");
            var missing = played.Where(f => !listed.Contains(f)).ToList();
            Expect(missing.Count == 0, $"{bodyDir}: effects not in the own preload: {string.Join(", ", missing)}");
            var extra = listed.Where(f => !played.Contains(f)).ToList();
            Death(packs, builder);
            Expect(extra.Count == 0, $"{bodyDir}: listed effects no sequence plays: {string.Join(", ", extra)}");
        }
        catch (Exception e) { fails.Add($"{e.InnerException ?? e}"); }
        try { pre?.Free(); lease?.Dispose(); NifCache.Clear(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (var f in fails) GD.PrintErr("FAIL " + f);
        GD.Print(fails.Count == 0 ? "own bore preload: ok" : $"own bore preload: {fails.Count} FAILED");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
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
            int decodes = field.Decodes;
            var tomb = PlayerTombstone.Build(this, packs, field, this, static () => true, false, true, worn == null ? null : new(worn.Id, worn));
            Expect(tomb != null && field.Decodes == decodes, $"own death, tomb gem {worn?.Id}: {field.Decodes - decodes} textures of the tomb were decoded when it was built");
            tomb?.Free();
            pre.Free();
            if (worn != null) Expect(ahead.Effects.Contains(worn.Normal.RegenEffect), $"own death: the effect {worn.Normal.RegenEffect} of the tomb gem {worn.Id} is not listed");
        }
        Expect(gem != null, "no tomb gem with an effect (the check sees nothing)");
    }
}
