using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The option files of the KMS data, whose rows are made at the first question about their code: every code gives what the file's own row
/// says, and the first question does not pay for the thousands of rows nobody asked for (the first gear tooltip of a session did, 5 MB of it).
/// </summary>
[NonParallelizable]   // counts allocations
[DataFixture]
public class ItemOptionCodeRowsTests
{
    static List<XElement> Options(PackSet packs, string file) =>
        PackXml.Parse(packs.Read("Xml", file)).Root.Elements("option").Where(e => On(packs, e)).ToList();

    static bool On(PackSet packs, XElement e) => (string)e.Attribute("feature") is not { Length: > 0 } f || LobbyFeatures.IsEnabledByName(packs, f);
    static int Int(XElement e, string name) => (string)e.Attribute(name) is { Length: > 0 } v ? int.Parse(v) : 0;

    [Test]
    [GameData("kms")]
    public void EveryRandomCodeIsItsFilesRow()
    {
        using var packs = new PackSet(DataSets.Dir());
        var g = new GameTables(packs, "en");
        var o = g.ItemOptions;
        int codes = 0, wrong = 0;
        long hash = 17;
        void Add(string v) { foreach (char c in v) hash = hash * 1000003 + c; }
        foreach (var rows in Options(packs, "table/itemoptionrandom.xml").GroupBy(e => Int(e, "code")).Where(r => r.Key != 0))
        {
            codes++;
            var row = rows.First();
            var stats = new HashSet<int>(); var specials = new HashSet<int>();
            foreach (var v in row.Elements("v").Where(v => On(packs, v)))
            {
                string name = (string)v.Attribute("name") ?? "";
                if (o.FindStatByName(name) is not -1 and var s) stats.Add(s);
                else if (o.FindSpecialByName(name) is not 0 and var p) specials.Add(p);
            }
            for (int s = 0; s < 0x23; s++) if (o.RandomHas(rows.Key, s, 0) != stats.Contains(s)) wrong++;
            for (int p = 1; p < 0xcf; p++) if (o.RandomHas(rows.Key, -1, p) != specials.Contains(p)) wrong++;
            var d = new ItemData { Id = 11300001, Type = 1, RandomId = rows.Key };
            for (int rank = 1; rank <= 6; rank++)
            {
                Add($"{o.PickCount(d, rank)}");
                foreach (int s in stats) Add($"{o.RandomOptionRange(d, rank, s, 0)}");
                var (stat, special) = o.RollRandomOptions(d, rank, rows.Key);
                foreach (var (k, v) in stat.Concat(special).OrderBy(x => x.Key)) Add($"{k}={v}");
            }
        }
        TestContext.Out.WriteLine($"{codes} random codes, rolls {hash:x}");
        Assert.That(codes, Is.GreaterThan(400));
        Assert.That(wrong, Is.Zero);
        Assert.That((o.RandomHas(0, 0, 0), o.RandomHas(-5, 0, 0)), Is.EqualTo(((bool?)null, (bool?)null)));
    }

    [Test]
    [GameData("kms")]
    public void EveryConstantCodeIsItsFilesRanks()
    {
        using var packs = new PackSet(DataSets.Dir());
        var o = new GameTables(packs, "en").ItemOptions;
        int codes = 0;
        var wrong = new List<string>();
        foreach (var rows in Options(packs, "table/itemoptionconstant.xml").GroupBy(e => Int(e, "code")).Where(r => r.Key != 0))
        {
            codes++;
            var d = new ItemData { Id = 11300001, Type = 1, Subtype = 0xd, LevelLimit = 50, ConstantId = rows.Key };
            var ranks = rows.Elements("rank").Where(r => On(packs, r)).ToList();
            if (o.HasConstantSource(d) != ranks.Count > 0) wrong.Add($"{rows.Key}");
            for (int rank = 0; rank <= 6; rank++)
            {
                XElement pick = null;
                foreach (var r in ranks) if (Int(r, "grade") <= rank) pick = r;      // the file's last: a few codes have a grade out of order
                var want = new Dictionary<(int, int), int>();
                foreach (var v in pick?.Elements("v").Where(v => On(packs, v)) ?? [])
                {
                    string name = (string)v.Attribute("name") ?? "";
                    int stat = o.FindStatByName(name), special = stat != -1 ? 0 : o.FindSpecialByName(name), value = Int(v, "value");
                    if (stat == -1 && special == 0) continue;
                    if (stat != -1 && Int(pick, "createType") == 3) value = ItemOptionConstantFormula.ResolveValue(d, stat, (uint)Int(v, "luaIndex"), value, rank);
                    if (value > 0) want[(stat, special)] = value;
                }
                var got = o.ConstantOptions(d, rank).Value;
                if (!got.Stat.Select(x => ((x.Key, 0), x.Value)).Concat(got.Special.Select(x => ((-1, x.Key), x.Value))).ToHashSet().SetEquals(want.Select(x => (x.Key, x.Value))))
                    wrong.Add($"{rows.Key} rank {rank}");
            }
        }
        TestContext.Out.WriteLine($"{codes} constant codes");
        Assert.That(codes, Is.GreaterThan(1000));
        Assert.That(wrong, Is.Empty);
        Assert.That(o.HasConstantSource(new ItemData { ConstantId = -5 }), Is.False);
    }

    /// <summary>Tooltips are made ahead off the main thread: the first questions about the same codes from eight threads at once get what one thread gets.</summary>
    [Test]
    [GameData]
    public void EightThreadsAskAtOnce()
    {
        using var packs = new PackSet(DataSets.Dir());
        List<int> Codes(string file) => packs.Exists("Xml", file) ? Options(packs, file).Select(e => Int(e, "code")).Distinct().ToList() : [];
        List<int> random = Codes("table/itemoptionrandom.xml"), constant = Codes("table/itemoptionconstant.xml");
        static string Random(ItemOptionTables o, int code) =>
            string.Concat(Enumerable.Range(0, 0x23).Select(s => o.RandomHas(code, s, 0)).Concat(Enumerable.Range(1, 0xce).Select(p => o.RandomHas(code, -1, p))).Select(h => h == true ? '1' : h == false ? '0' : '~'));
        static string Constant(ItemOptionTables o, int code)
        {
            var d = new ItemData { Id = 11300001, Type = 1, Subtype = 0xd, LevelLimit = 50, ConstantId = code };
            return o.ConstantOptions(d, 4) is { } v ? string.Join(",", v.Stat.Concat(v.Special).Select(x => $"{x.Key}={x.Value}")) : "~";
        }
        var one = new GameTables(packs, "en").ItemOptions;
        string[] wantRandom = random.Select(c => Random(one, c)).ToArray(), wantConstant = constant.Select(c => Constant(one, c)).ToArray();
        int wrong = 0;
        var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        for (int round = 0; round < 4; round++)
        {
            var o = new GameTables(packs, "en").ItemOptions;
            using var go = new Barrier(8);
            var threads = Enumerable.Range(0, 8).Select(_ => new Thread(() =>
            {
                try
                {
                    go.SignalAndWait();      // all in the file's order, so they meet at the same rows
                    for (int i = 0; i < random.Count; i++) if (Random(o, random[i]) != wantRandom[i]) Interlocked.Increment(ref wrong);
                    for (int i = 0; i < constant.Count; i++) if (Constant(o, constant[i]) != wantConstant[i]) Interlocked.Increment(ref wrong);
                }
                catch (Exception e) { errors.Enqueue(e); }
            })).ToArray();
            foreach (var t in threads) t.Start();
            foreach (var t in threads) t.Join();
        }
        TestContext.Out.WriteLine($"{random.Count} random codes, {constant.Count} constant codes");
        Assert.That(errors, Is.Empty);
        Assert.That(wrong, Is.Zero);
    }

    /// <summary>What a session's first question about one item's options allocates on its thread.</summary>
    [Test]
    [GameData("kms")]
    public void TheFirstQuestionReadsNoWholeTable()
    {
        using var packs = new PackSet(DataSets.Dir());
        long options = Alloc.Least(() =>      // new tables for each window, so each asks for the first time
        {
            var g = new GameTables(packs, "en");
            var d = g.Items.Get(11300451);
            g.ItemOptions.FindStatByName("hp");
            g.ItemOptions.FindSpecialByName("seg");
            long at = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(g.ItemOptions.HasConstantSource(d), Is.True);
            g.ItemOptions.RandomHas(d.RandomId, 0, 0);
            return GC.GetAllocatedBytesForCurrentThread() - at;
        });
        TestContext.Out.WriteLine($"the item's options {options / 1024} KB");
        Assert.That(options, Is.LessThan(1 << 20), "options");
    }
}
