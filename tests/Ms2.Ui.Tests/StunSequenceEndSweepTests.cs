using System.Xml.Linq;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Net.Replay;
using NUnit.Framework;
using Ms2.Tests;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every stun-phase sequence whose end StateStun acts on, on every body that has it: the snare (stun 4, sub 0x42, Snare_A) and
/// vomit (stun 5, sub 0x43, Vomit_A) phases, whose EndOfSequence enters StateIdle (statestun.cpp:166-171), and each stun 99
/// effect's own stun animation (sub 0x46, &lt;Motion stunAnimation&gt;), played again from its start at each EndOfSequence
/// (:188-192). The EndOfSequence is the sequence's "end" text key (NiActorManager.cpp:1079-1093), thrown once per pass of a
/// LOOP kf and once for a CLAMP one (NiControllerSequence.cpp:542-589): each sequence has the key, at its duration, and
/// <see cref="SequenceEndClock"/> throws it as the port's bodies arm it (the pc bodies' kf with the body xml's keys,
/// ActionAnims.Sequence; an npc model's kf, NpcLayer.Anim) once per pass over three passes of a loop and once for a clamp.
/// </summary>
[DataFixture]
public class StunSequenceEndSweepTests
{
    const string Npc = "Resource/Model/Npc";
    static readonly string[] Bodies = { "male", "female" };

    [Test, GameData]
    public void EveryStunPhaseSequenceEndsAtItsEndKeyOncePerPass()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var spec = new NifSpec(NifXml());
        // the stun levels of every effect (AdditionalLevelData.Stun / StunAnimation, additionalactionadditional.cpp:1103-1104)
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        int snares = 0, vomits = 0, own = 0;
        foreach (var d in GameTables.NewAdditionalTable(packs).LoadAll())
            foreach (var l in d.Levels)
            {
                int sub = StunState.BuffSub(unchecked((int)l.Stun), true, false);
                if (l.Stun == 0) continue;
                if (sub == StunState.SubSnare) { snares++; names.Add(StunState.SetA[3]); }
                else if (sub == StunState.SubVomit) { vomits++; names.Add(StunState.SetA[4]); }
                else if (sub == StunState.SubOwnAnimation) { own++; if (l.StunAnimation.Length > 0) names.Add(l.StunAnimation); }
            }
        Assert.That(new[] { snares, vomits, own }, Is.All.GreaterThan(0), "the snare, vomit and own-animation levels");
        Assert.That(names, Does.Contain("Snare_A").And.Contain("Vomit_A"));

        var rows = new List<string>();
        var bad = new List<string>();
        int loops = 0, clamps = 0;
        void Check(string owner, string seq, KfAnimation kf)
        {
            double end = SequenceEndClock.EndKey(kf.TextKeys);
            bool loop = kf.Cycle == 0;
            if (loop) loops++; else clamps++;
            if (end < 0 || Math.Abs(end - kf.Duration) > 1e-4) { bad.Add($"{owner} {seq}: end {end:0.####}, duration {kf.Duration:0.####}"); return; }
            var c = SequenceEndClock.Start(0, end, kf.Duration, loop);
            int thrown = 0;
            const double Dt = 1 / 60.0;
            for (double t = 0; t < kf.Duration * 3 + Dt / 2; t += Dt) if (c.Thrown(t, t + Dt)) thrown++;
            if (thrown != (loop ? 3 : 1)) bad.Add($"{owner} {seq}: cycle {kf.Cycle}, {thrown} ends in three passes");
        }

        foreach (var body in Bodies)
        {
            var xmlKeys = BodyXmlKeys(packs, body);
            foreach (var seq in names)
            {
                if (!BodySequences.Exists(packs, body, seq)) { rows.Add($"{body} {seq}: none"); continue; }
                var kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(BodySequences.Archive, BodySequences.Entry(body, seq))));
                if (xmlKeys.TryGetValue(seq.ToLowerInvariant(), out var extra)) kf.TextKeys.AddRange(extra);   // ActionAnims.AppendXmlKeys
                Check(body, seq, kf);
                rows.Add($"{body} {seq}: cycle {kf.Cycle}, end {SequenceEndClock.EndKey(kf.TextKeys):0.####} of {kf.Duration:0.####}");
            }
        }
        Assert.That(rows, Does.Contain("male Snare_A: cycle 0, end 1.5333 of 1.5333"), "Snare_A loops on the bodies");

        // every npc model (the Npc pack's kfms) that has one of the names: its kf as NpcLayer.Anim loads it
        int kfms = 0, npcSeqs = 0, npcSnareVomit = 0;
        // the kfs of one model folder at a time: the kfms of a folder share them, and the thousands of kfs of the whole
        // pack held at once were over a gigabyte alive beside the other fixtures' data (the run's heap is capped)
        var kfCache = new Dictionary<string, KfAnimation>(StringComparer.Ordinal);
        string cacheFolder = null;
        foreach (var e in packs.List(Npc).Where(e => e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)))
        {
            KfmFile kfm;
            try { kfm = KfmFile.Load(packs.Read(Npc, e)); } catch (InvalidDataException) { continue; }
            kfms++;
            string folder = e[..e.LastIndexOf('/')];
            if (folder != cacheFolder) { kfCache.Clear(); cacheFolder = folder; }
            foreach (var q in kfm.Sequences)
            {
                if (!names.Contains(q.Name)) continue;
                string entry = $"{folder}/{Path.GetFileName(q.KfPath.Replace('\\', '/')).ToLowerInvariant()}";
                if (!packs.Exists(Npc, entry)) continue;
                if (!kfCache.TryGetValue(entry, out var kf)) kfCache[entry] = kf = KfAnimation.Load(NifFile.Load(spec, packs.Read(Npc, entry)));
                npcSeqs++;
                if (q.Name.Equals("Snare_A", StringComparison.OrdinalIgnoreCase) || q.Name.Equals("Vomit_A", StringComparison.OrdinalIgnoreCase)) npcSnareVomit++;
                Check(e, q.Name, kf);
            }
        }
        TestContext.WriteLine($"{DataSets.Var}: levels snare {snares}, vomit {vomits}, own animation {own}; {names.Count} sequences " +
            $"({string.Join(", ", names)}); npc kfms {kfms}, npc sequences {npcSeqs}; loops {loops}, clamps {clamps}; failing {bad.Count}");
        foreach (var r in rows) TestContext.WriteLine("  " + r);
        foreach (var b in bad.Take(50)) TestContext.WriteLine("  BAD " + b);
        Assert.That(npcSeqs, Is.GreaterThan(1000), "npc stun animations read");
        Assert.That(npcSnareVomit, Is.Zero, "no npc model has Snare_A or Vomit_A (NpcLayer.StunStep's note)");
        Assert.That(bad, Is.Empty);
    }

    /// <summary>MS2_NIFXML, else the tree's external/nifxml (as OwnStateStillTests finds it).</summary>
    static string NifXml()
    {
        var nx = Environment.GetEnvironmentVariable("MS2_NIFXML");
        if (string.IsNullOrEmpty(nx))
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "MS2Godot.sln"))) { nx = Path.Combine(d.FullName, "external", "nifxml", "nif.xml"); break; }
        if (string.IsNullOrEmpty(nx) || !File.Exists(nx)) Assert.Ignore("MS2_NIFXML is not set and external/nifxml is not checked out");
        return nx;
    }

    /// <summary>The body xml's text keys by sequence name (&lt;body&gt;/&lt;body&gt;.xml), which ActionAnims adds to the kf's.</summary>
    static Dictionary<string, List<(double, string)>> BodyXmlKeys(PackSet packs, string body)
    {
        var keys = new Dictionary<string, List<(double, string)>>(StringComparer.OrdinalIgnoreCase);
        string entry = $"{body}/{body}.xml";
        if (!packs.Exists(BodySequences.Archive, entry)) return keys;
        foreach (var el in PackXml.Parse(packs.Read(BodySequences.Archive, entry)).Root?.Elements() ?? Enumerable.Empty<XElement>())
        {
            if (keys.ContainsKey(el.Name.LocalName)) continue;
            List<(double, string)> list = null;
            foreach (var k in el.Elements("key"))
            {
                string text = (string)k.Attribute("text");
                if (string.IsNullOrEmpty(text)) continue;
                double.TryParse((string)k.Attribute("time"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double t);
                (list ??= new()).Add((t, text));
            }
            if (list != null) keys[el.Name.LocalName] = list;
        }
        return keys;
    }
}
