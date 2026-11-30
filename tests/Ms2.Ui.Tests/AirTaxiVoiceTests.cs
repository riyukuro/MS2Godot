using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The air taxi call's phone and voice (GitHub issue #75). StateCashCall::vfunc_4 (statecashcalldata.cpp:155-187) plays only
/// GetEffectName's sequence; no code names the voice (the systemsound row PC_AirTaxi_Call has no reference). The voice comes
/// from the data: the body's AirTaxi_A sequence carries the text key emo_AirTaxi_A at 0, PCBase::TextKeyEvent
/// (pcbase.cpp:1032-1039) plays that emotion of the pc's face (FUN_14166ef10, :3688-3722), and the emotion's
/// &lt;effect file="CH/Emotion/Eff_AirTaxi.xml"/&gt; plays on the pc (:3712-3720): the phone nif in the left hand and the
/// caster's gender and job voice, the same ids as the PC_AirTaxi_Call row. Before, the emotion's effect files were read and
/// never played (<see cref="FaceEmotion.EffectHost"/>).
/// </summary>
public class AirTaxiVoiceTests
{
    const string AirTaxi = "AirTaxi_A", AirTaxiEffect = "CH/Emotion/Eff_AirTaxi.xml";

    sealed class Face : IFaceTexture
    {
        public bool Has(string target) => target == "FA";
        public bool Show(string target, string baseEntry, string controlEntry) => true;
        public void Stop() { }
    }

    sealed class Host
    {
        public readonly List<string> Spawned = new();
        public readonly List<int> Removed = new();
        public (Func<string, int>, Action<int>) Pair => (f => { Spawned.Add(f); return Spawned.Count; }, h => Removed.Add(h));
    }

    /// <summary>The emo_ keys of a body sequence in the body's companion xml.</summary>
    static List<string> EmoKeys(PackSet packs, string body, string sequence)
    {
        var doc = PackXml.Parse(packs.Read(BodySequences.Archive, $"{body}/{body}.xml"));
        var seq = doc.Root?.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, sequence, StringComparison.OrdinalIgnoreCase));
        return seq == null ? new List<string>() : seq.Elements("key").Select(k => (string)k.Attribute("text"))
            .Where(t => t is { Length: > 4 } && t.StartsWith("emo_", StringComparison.Ordinal)).ToList();
    }

    /// <summary>The systemsound row's jobSoundID: job code -> (male, female).</summary>
    static Dictionary<int, (string Male, string Female)> SystemSoundJobs(PackSet packs, string key)
    {
        var doc = PackXml.Parse(packs.Read("Xml", "table/systemsound.xml"));
        var row = doc.Descendants("systemSound").Single(e => (string)e.Attribute("key") == key);
        var jobs = new Dictionary<int, (string, string)>();
        foreach (var entry in ((string)row.Attribute("jobSoundID")).Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = entry.Split(':');
            var ids = kv[1].Split(',');
            jobs[int.Parse(kv[0])] = (ids[0], ids[1]);
        }
        return jobs;
    }

    /// <summary>
    /// Both base faces of both data sets: the call's key plays the face's AirTaxi_A emotion with its effect file through the
    /// pc's effect host; the rest face that follows removes it and plays none; the same emotion again does not start over.
    /// </summary>
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void TheAirTaxiKeyPlaysItsEmotionsEffectOnBothFaces(string variable)
    {
        using var packs = new PackSet(RcGap.Data(variable));
        var table = new EmotionTable(packs, EmotionTable.Item);
        foreach (var (gender, body) in new[] { (0, "male"), (1, "female") })
        {
            Assert.That(EmoKeys(packs, body, AirTaxi), Is.EqualTo(new[] { "emo_" + AirTaxi }), $"{body}: the sequence's key");
            var group = table.Group((uint)FaceEmotion.DefaultFace(packs, gender));
            Assert.That(group.Find(AirTaxi)?.Effects, Is.EqualTo(new[] { AirTaxiEffect }), $"{body}: the face's emotion");

            var host = new Host();
            var fe = new FaceEmotion(new Face()) { EffectHost = host.Pair };
            fe.SetGroup(group, 0);
            fe.Tick(1);
            Assert.That(host.Spawned, Is.Empty, "the rest face plays no effect");
            Assert.That(fe.TextKey("emo_" + AirTaxi, 10), Is.True);
            Assert.That(fe.Current, Is.EqualTo(AirTaxi));
            Assert.That(host.Spawned, Is.EqualTo(new[] { AirTaxiEffect }), $"{body}: the phone and the voice");
            Assert.That(fe.LastEffects, Is.EqualTo(new[] { AirTaxiEffect }));
            Assert.That(fe.TextKey("emo_" + AirTaxi, 20), Is.False, "the same emotion again: nothing new");
            Assert.That(host.Spawned, Has.Count.EqualTo(1));
            fe.ToRest(true, 30);
            Assert.That(host.Removed, Is.EqualTo(new[] { 1 }), "the next emotion clears it (ClearEffects)");
            Assert.That(host.Spawned, Has.Count.EqualTo(1), "the rest face plays none");

            // a new face model of the same pc takes the handles over and clears them on its own next play
            fe.TextKey("emo_" + AirTaxi, 40);
            var next = new FaceEmotion(new Face()) { EffectHost = host.Pair };
            next.SetGroup(group, 50);
            next.TakeEffects(fe);
            next.ToRest(true, 60);
            Assert.That(host.Removed, Is.EqualTo(new[] { 1, 2 }));
        }
    }

    /// <summary>
    /// Eff_AirTaxi.xml on both data sets: the phone nif in the left hand, and per caster one voice: the own pc's gender's
    /// part only (onlyCasterMyPC: nothing for another pc), its job's event the same as the PC_AirTaxi_Call row for every job.
    /// </summary>
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void TheEffectIsThePhoneAndTheCallersVoice(string variable)
    {
        using var packs = new PackSet(RcGap.Data(variable));
        var parts = new EffectTable(packs).Get(AirTaxiEffect);
        Assert.That(parts, Is.Not.Null.And.Not.Empty, AirTaxiEffect);
        var nif = parts.Single(p => p.Type == "nif");
        Assert.That(nif.FilePath, Is.EqualTo("CH/Emotion/AirTaxiPhone.nif").IgnoreCase);
        Assert.That(nif.ParentNode, Is.EqualTo("Weapon_Hand_L_Point"));
        var jobs = SystemSoundJobs(packs, "PC_AirTaxi_Call");
        Assert.That(jobs.Keys, Is.SupersetOf(new[] { 1, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110 }));
        foreach (int gender in new[] { 0, 1 })
            foreach (var (job, ids) in jobs)
            {
                var voices = parts.Where(p => p.Type == "soundEvent" && !p.SkippedFor(new EffectOwner(EffectOwner.KindMyPc, gender, job, false))).ToList();
                Assert.That(voices, Has.Count.EqualTo(1), $"gender {gender} job {job}: one voice");
                Assert.That(voices[0].SoundGroup, Does.StartWith("MS2Sound/Sound/Voice/"));
                Assert.That(voices[0].DoNotStop, Is.True, "the voice plays out when the effect goes");
                Assert.That(voices[0].SoundEventFor(job, false), Is.EqualTo(gender == 0 ? ids.Male : ids.Female), $"gender {gender} job {job}");
                Assert.That(parts.Where(p => p.Type == "soundEvent" && !p.SkippedFor(new EffectOwner(2, gender, job, false))), Is.Empty,
                    "another pc's call: no voice");
            }
    }

    /// <summary>
    /// The whole list: every cash call kind's and the car taxi call's sequence on both bodies, its emo_ keys, the base face's
    /// emotion effects and their voices (job 1). The air taxi (kinds 1-3: 90000105 / 91000103) and the emergency helicopter (kind 5:
    /// 90000069 / 91000067) have a face effect with a voice; the black market one (kind 4) a face effect without; kind 6 and
    /// the car taxi none.
    /// </summary>
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void EveryCallSequencesFaceEffects(string variable)
    {
        using var packs = new PackSet(RcGap.Data(variable));
        var table = new EmotionTable(packs, EmotionTable.Item);
        var effects = new EffectTable(packs);
        var withVoice = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (gender, body) in new[] { (0, "male"), (1, "female") })
        {
            var group = table.Group((uint)FaceEmotion.DefaultFace(packs, gender));
            var calls = new[] { 1, 2, 3, 4, 5, 6 }.Select(k => ($"cash kind {k}", CashCallState.AnimationName(k)))
                .Append(("car taxi", TaxiCallState.CallAnimation));
            foreach (var (call, seq) in calls)
            {
                foreach (var key in EmoKeys(packs, body, seq))
                {
                    var data = group.Find(key[4..]);
                    var files = data?.Effects ?? Array.Empty<string>();
                    var voices = files.SelectMany(f => effects.Get(f) ?? new List<EffectPart>())
                        .Where(p => p.Type == "soundEvent" && !p.SkippedFor(new EffectOwner(EffectOwner.KindMyPc, gender, 1, false)))
                        .Select(p => p.SoundEventFor(1, false)).ToList();
                    TestContext.Progress.WriteLine($"{variable} {body} {call}: {seq} {key} -> emotion {(data == null ? "none" : data.Name)}, effects [{string.Join(", ", files)}], voices [{string.Join(", ", voices)}]");
                    if (voices.Count != 0) withVoice.Add(seq);
                }
            }
        }
        Assert.That(withVoice, Is.EqualTo(new[] { AirTaxi, "EmergencyHelicopter_A" }));
    }
}
