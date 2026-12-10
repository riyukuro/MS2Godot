using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// <see cref="KfmFile.LoadEntry"/> parses a KFM from the pack's inflating stream in small reads instead of reading the whole
/// entry into one array (a pc body's KFM is ~34 MB, nearly all of it skipped blend data). Every KFM of the model archives
/// parses to the same file both ways: the same head, sequences and transitions, so the stream's read boundaries change
/// nothing, and an entry that fails to parse fails both ways.
/// </summary>
[DataFixture]
public class KfmStreamLoadTests
{
    static readonly string[] Archives = { "Resource/Model/Character", "Resource/Model/Npc", "Resource/Model/Item", "Resource/Model/Effect", "Resource/Model/Map" };

    static string T(KfmFile.Transition t) =>
        $"{(int)t.Type}/{BitConverter.SingleToInt32Bits(t.Duration)}/{t.BlendPairs}/{t.ChainLength}/{string.Join(",", t.Chain)}";

    [Test, GameData]
    public void StreamParseEqualsWholeEntryParse()
    {
        using var packs = new PackSet(DataSets.Dir());
        int kfms = 0;
        var bad = new List<string>();
        foreach (var archive in Archives)
        {
            List<string> entries;
            try { entries = packs.List(archive).Where(x => x.EndsWith(".kfm", StringComparison.OrdinalIgnoreCase)).ToList(); }
            catch (FileNotFoundException) { continue; }     // a data set without the archive
            foreach (var e in entries)
            {
                KfmFile a = null, b = null;
                string ae = null, be = null;
                try { a = KfmFile.Load(packs.Read(archive, e)); } catch (Exception x) { ae = x.GetType().Name + ": " + x.Message; }
                try { b = KfmFile.LoadEntry(packs, archive, e); } catch (Exception x) { be = x.GetType().Name + ": " + x.Message; }
                kfms++;
                string diff = null;
                if ((a == null) != (b == null)) diff = $"one failed: whole entry '{ae}', stream '{be}'";
                else if (a != null)
                {
                    if (a.Nif != b.Nif || a.Root != b.Root || T(a.DefaultSync) != T(b.DefaultSync) || T(a.DefaultNonSync) != T(b.DefaultNonSync)) diff = "head";
                    else if (a.Sequences.Count != b.Sequences.Count) diff = "sequence count";
                    else
                    {
                        for (int i = 0; i < a.Sequences.Count && diff == null; i++)
                            if (a.Sequences[i].Id != b.Sequences[i].Id || a.Sequences[i].KfPath != b.Sequences[i].KfPath || a.Sequences[i].Name != b.Sequences[i].Name)
                                diff = "sequence " + i;
                        var ids = a.Sequences.Select(s => s.Id).Distinct().ToArray();
                        foreach (var s in ids)
                            foreach (var d in ids)
                                if (diff == null && T(a.GetTransition(s, d)) != T(b.GetTransition(s, d))) diff = $"transition {s}->{d}";
                    }
                }
                if (diff != null) bad.Add($"{archive}/{e}: {diff}");
            }
        }
        TestContext.WriteLine($"{DataSets.Var}: {kfms} kfms");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(30)));
        Assert.That(kfms, Is.GreaterThan(1000), "the model archives hold few KFMs: the data changed");
    }
}
