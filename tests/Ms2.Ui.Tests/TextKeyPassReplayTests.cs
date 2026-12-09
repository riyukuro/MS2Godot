using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Net.Replay;
using Ms2.Tests.TextKeyReferences;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The old per-actor key passes (OldTextKeyPasses.cs) and the shared pass (<see cref="TextKeyReader"/>) over the text keys of
/// every sequence of the first 12 hostile mob models (the AnimKeysCheck set: npc 21000000 to 21099999, one per kfm), joined with
/// the kfm's companion xml's keys as NpcLayer loads them: the same keys in the same order for each actor kind, at several frame
/// rates, from the start and from a later position, with a restart in the middle.
/// </summary>
[DataFixture]
public class TextKeyPassReplayTests
{
    const string Npc = "Resource/Model/Npc";

    struct Sink : ITextKeySink
    {
        public List<string> Got;
        public bool Key(double time, string text) { Got.Add(text); return true; }
    }

    /// <summary>The same keys; the old passes threw a wrap's head before its tail and the shared pass throws the tail first
    /// (TextKeyPassTests has the order), so only a wrap pass compares without the order; a forward pass keeps the exact order.</summary>
    static bool SameKeys(List<string> got, List<string> want) =>
        got.OrderBy(k => k, StringComparer.Ordinal).SequenceEqual(want.OrderBy(k => k, StringComparer.Ordinal));

    [Test, GameData]
    public void TheFirstTwelveMobModelsSequencesGiveTheSameKeysThroughTheOldAndTheNewPasses()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var npcs = NpcTable.For(packs);
        var bodies = new NpcCastSequences(packs);
        var kfmNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in packs.List(Npc))
            if (e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)) kfmNames.Add(Path.GetFileNameWithoutExtension(e));
        var rows = npcs.Rows.Where(r => r.Id >= 21000000 && r.Id < 21100000 && r.Friendly == 0 && !string.IsNullOrEmpty(r.Kfm) && kfmNames.Contains(r.Kfm))
            .GroupBy(r => r.Kfm.ToLowerInvariant()).Select(g => g.First()).OrderBy(r => r.Id).Take(12).ToList();
        Assert.That(rows.Count, Is.EqualTo(12), "mob models read");
        int seqs = 0, withKeys = 0, passes = 0, keysThrown = 0;
        var bad = new List<string>();
        foreach (var row in rows)
        {
            string entry = packs.List(Npc).First(e => e.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase) && string.Equals(Path.GetFileNameWithoutExtension(e), row.Kfm, StringComparison.OrdinalIgnoreCase));
            var kfm = KfmFile.Load(packs.Read(Npc, entry));
            foreach (var seq in kfm.Sequences)
            {
                if (bodies.Get(row.Kfm, seq.Name, out var keys, out var kf, out _, out _, out _) != NpcCastSequences.Found.Keys) continue;
                seqs++;
                if (keys.Count == 0) continue;
                withKeys++;
                double len = kf.Duration;
                foreach (double dt in new[] { 1.0 / 30, 1.0 / 60, 1.0 / 144, 0.0173 })
                {
                    // own pc / avatar: a looping clip for two cycles, a restart after 40 frames
                    var own = new OldOwn(); var rd = new TextKeyReader();
                    double clock = 0;
                    for (int f = 0; f < 2 * (int)(len / dt) + 8; f++)
                    {
                        clock += dt;
                        double pos = len > 0 ? clock % len : 0;
                        if (f == 40) { own.Restart(); rd.Restart(); }
                        var want = own.Pass(keys, pos).ToList();
                        var got = new List<string>(); var sink = new Sink { Got = got };
                        bool wrapped = rd.Backwards(pos);
                        rd.Advance(keys, pos, wrapped, ref sink);
                        passes++; keysThrown += got.Count;
                        if (!(wrapped ? SameKeys(got, want) : got.SequenceEqual(want))) { bad.Add($"own {row.Kfm} {seq.Name} dt {dt:0.####} f {f}: {string.Join(",", got)} vs {string.Join(",", want)}"); break; }
                    }
                    // npc cast: the clock's time, from the start and from a later position, a next round's restart at frame 25
                    foreach (double begin in new[] { 0, len * 0.4 })
                    {
                        var oldNpc = new OldNpc(); oldNpc.Begin(keys, len, begin);
                        var rn = new TextKeyReader { Mark = begin > 0 ? begin : TextKeyPass.FromStart };
                        double pos = begin;
                        for (int f = 0; f < 2 * (int)(len / dt) + 8; f++)
                        {
                            pos += dt;
                            if (f == 25) { pos = len * 0.1; oldNpc.Restart(); rn.Restart(); }
                            var want = oldNpc.Pass(pos).ToList();
                            var got = new List<string>(); var sink = new Sink { Got = got };
                            rn.Advance(keys, pos, false, ref sink, len);
                            passes++; keysThrown += got.Count;
                            if (!got.SequenceEqual(want)) { bad.Add($"npc {row.Kfm} {seq.Name} dt {dt:0.####} begin {begin:0.##} f {f}: {string.Join(",", got)} vs {string.Join(",", want)}"); break; }
                        }
                    }
                    // another pc: the old pass threw nothing on the frame after a play (it only kept the position) and the
                    // client throws the keys from 0 up to it; every later frame is the same
                    var remote = new OldRemote(); var rr = new TextKeyReader();
                    remote.PlayAction(); rr.Restart();
                    clock = 0;
                    for (int f = 0; f < 2 * (int)(len / dt) + 8; f++)
                    {
                        clock += dt;
                        double pos = len > 0 ? clock % len : 0;
                        var want = remote.Pass(keys, pos).ToList();
                        var got = new List<string>(); var sink = new Sink { Got = got };
                        bool wrapped = rr.Backwards(pos);
                        rr.Advance(keys, pos, wrapped, ref sink);
                        passes++; keysThrown += got.Count;
                        if (f == 0)
                        {
                            var first = keys.Where(k => k.time <= pos).Select(k => k.text).ToList();
                            if (want.Count != 0 || !got.SequenceEqual(first)) bad.Add($"remote {row.Kfm} {seq.Name} dt {dt:0.####} first frame {string.Join(",", got)} vs keys 0..{pos:0.###}");
                        }
                        else if (!(wrapped ? SameKeys(got, want) : got.SequenceEqual(want))) { bad.Add($"remote {row.Kfm} {seq.Name} dt {dt:0.####} f {f}: {string.Join(",", got)} vs {string.Join(",", want)}"); break; }
                    }
                }
            }
        }
        TestContext.WriteLine($"{DataSets.Var}: {rows.Count} models, {seqs} sequences ({withKeys} with text keys), {passes} frame passes through old and new, {keysThrown} keys thrown; differing {bad.Count}");
        foreach (var b in bad.Take(30)) TestContext.WriteLine("  BAD " + b);
        Assert.That(withKeys, Is.GreaterThan(20), "sequences with text keys read");
        Assert.That(bad, Is.Empty);
    }
}
