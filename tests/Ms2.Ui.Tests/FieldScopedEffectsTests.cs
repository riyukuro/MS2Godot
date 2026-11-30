using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The effect host of another pc's face (FUN_14166ef10's effect files, pcbase.cpp:3712-3720): an id is removed in the field's
/// effect layer it spawned in, a 0 id is never removed, and an id kept from another field's layer is not stopped in the new
/// one (the layer numbers its kept ids again). No data.
/// </summary>
public class FieldScopedEffectsTests
{
    [Test]
    public void AnIdIsRemovedOnlyInTheLayerItSpawnedInAndNeverAZeroId()
    {
        object layer = new object();
        var stopped = new List<int>();
        int next = 0;
        var fx = new FieldScopedEffects(f => f == "missing" ? 0 : ++next, stopped.Add, () => layer);

        int a = fx.Spawn("a.xml");
        fx.Remove(a);
        Assert.That(stopped, Is.EqualTo(new[] { 1 }), "the same layer: stopped");

        int none = fx.Spawn("missing");
        Assert.That(none, Is.Zero);
        fx.Remove(none);
        Assert.That(stopped, Is.EqualTo(new[] { 1 }), "a 0 id finds no effect (FUN_1411a6060)");

        int b = fx.Spawn("b.xml");
        layer = new object();                         // a field change: a new layer
        fx.Remove(b);
        Assert.That(stopped, Is.EqualTo(new[] { 1 }), "an id of the last field's layer is not stopped in the new one");

        int c = fx.Spawn("c.xml");                    // a spawn in the new layer takes it
        fx.Remove(c);
        Assert.That(stopped, Is.EqualTo(new[] { 1, 3 }));
    }

    [Test]
    public void WithoutALayerNothingIsStopped()
    {
        var stopped = new List<int>();
        var fx = new FieldScopedEffects(f => 5, stopped.Add, () => null);
        fx.Remove(fx.Spawn("a.xml"));
        Assert.That(stopped, Is.Empty);
    }
}

/// <summary>Another pc's face (<c>own: false</c>) on both data sets: the AirTaxi_A emotion's effect goes out through the
/// field-scoped host, the rest face removes it, and the teardown's ClearEffects (pcbase.cpp:830, :3581-3589) after a field
/// change stops nothing in the new field.</summary>
[DataFixture]
public class RemoteFaceEffectsTests
{
    sealed class Face : IFaceTexture
    {
        public bool Has(string target) => target == "FA";
        public bool Show(string target, string baseEntry, string controlEntry) => true;
        public void Stop() { }
    }

    [Test]
    [GameData]
    public void AnotherPcsEmotionEffectIsRemovedByTheRestFaceInItsOwnFieldOnly()
    {
        using var packs = new PackSet(DataSets.Dir());
        var group = new EmotionTable(packs, EmotionTable.Item).Group((uint)FaceEmotion.DefaultFace(packs, 1));
        object layer = new object();
        var spawned = new List<string>();
        var stopped = new List<int>();
        var fx = new FieldScopedEffects(f => { spawned.Add(f); return spawned.Count; }, stopped.Add, () => layer);
        var face = new FaceEmotion(new Face(), own: false) { EffectHost = fx.Host };
        face.SetGroup(group, 0);
        face.Tick(1);

        Assert.That(face.TextKey("emo_AirTaxi_A", 10), Is.True);
        Assert.That(spawned, Is.EqualTo(new[] { "CH/Emotion/Eff_AirTaxi.xml" }), "the emotion's effect on another pc");
        face.ToRest(true, 20);
        Assert.That(stopped, Is.EqualTo(new[] { 1 }), "the rest face clears it");

        face.TextKey("emo_AirTaxi_A", 30);
        layer = new object();
        face.ClearEffects();
        Assert.That(stopped, Is.EqualTo(new[] { 1 }), "kept in the last field: not stopped in the new one");
    }

    /// <summary>The whole list: every emotion skill row (main type 0xe, 90200001 on) whose paramStr names an emotion with
    /// effect files in a gender's base face group plays those files on another pc as StateEmotion's face does
    /// (FUN_14166ef10(anim, 1, 0, false), stateemotionidle.cpp:208-241, pcbase.cpp:3712-3720), and the rest face clears
    /// every one of them (FUN_14166f8f0(0, 1), :3581-3589).</summary>
    [Test]
    [GameData]
    public void EveryEmotionRowsEffectsPlayOnAnotherPcAndTheRestFaceClearsThem()
    {
        using var packs = new PackSet(DataSets.Dir());
        var skills = GameTables.Shared(packs, "en").Skills.Skills;
        var table = new EmotionTable(packs, EmotionTable.Item);
        var played = new List<string>();
        foreach (int gender in new[] { 0, 1 })
        {
            int item = FaceEmotion.DefaultFace(packs, gender);
            Assert.That(item, Is.GreaterThan(0), "gender " + gender + "'s base face item");
            var group = table.Group((uint)item);
            Assert.That(group, Is.Not.Null, "the base face's group");
            for (uint id = 90200001; id < 90200200; id++)
            {
                if (skills.GetSkillData(id) is not { MainType: 0xe, ParamStr: { Length: > 0 } anim }) continue;
                if (group.Find(anim) is not { Effects.Count: > 0 } data) continue;
                object layer = new object();
                var spawned = new List<string>();
                var stopped = new List<int>();
                var fx = new FieldScopedEffects(f => { spawned.Add(f); return spawned.Count; }, stopped.Add, () => layer);
                var face = new FaceEmotion(new Face(), own: false) { EffectHost = fx.Host };
                face.SetGroup(group, 0);
                Assert.That(face.Play(anim, false, 10), Is.True, $"skill {id} {anim}");
                Assert.That(spawned, Is.EqualTo(data.Effects), $"skill {id} {anim}: its effect files on another pc");
                face.ToRest(true, 20);
                Assert.That(stopped, Is.EqualTo(Enumerable.Range(1, spawned.Count)), $"skill {id} {anim}: the rest face clears them");
                played.Add($"{gender} {id} {anim}");
            }
        }
        Assert.That(played, Is.Not.Empty, "emotion rows with face effects");
    }
}
