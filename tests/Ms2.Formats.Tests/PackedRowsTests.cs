using System.Diagnostics;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary><see cref="PackedRows"/>: every row is the row of the listed file, in a fraction of its memory.</summary>
[DataFixture]
public class PackedRowsTests
{
    static PackedRows Of(string xml, bool last = false) => new(TableXml.Read(System.Text.Encoding.UTF8.GetBytes(xml)), "item", last);

    [Test]
    public void TheRowThatCountsIsGiven([Values] bool last)
    {
        var rows = Of("<ms2>\n<item id=\"7\" n=\"a\"/><!-- c --><other id=\"8\"/>\n<item id=\"3\" n=\"b\"><in>t</in></item><item id=\"7\" n=\"c\"/><item n=\"d\"/><item id=\"x\"/></ms2>\n", last);
        Assert.That(rows.Ids, Is.EqualTo(new[] { 3, 7 }));
        Assert.That(rows.Get(7)["n"], Is.EqualTo(last ? "c" : "a"));
        Assert.That(rows.Get(3)["n"], Is.EqualTo("b"));
        Assert.That(rows.Read(7, n => n["n"] == (last ? "a" : "c") ? "found" : null), Is.EqualTo("found"), "the next row of the id is asked");
        Assert.That(rows.Get(8).Exists || rows.Has(8) || rows.Read(8, _ => "") != null || PackedRows.None.Get(3).Exists, Is.False);
    }

    [Test]
    public void AFileWithTextBetweenItsRowsIsHeldAsItIs()
    {
        var rows = Of("<ms2><item id=\"1\" n=\"a\"/>text<item id=\"2\" n=\"b\"/><item id=\"1\" n=\"c\"/></ms2>");
        Assert.That((rows.Get(1)["n"], rows.Get(2)["n"], rows.Has(3)), Is.EqualTo(("a", "b", false)));
        Assert.That(rows.Read(1, n => n["n"] == "c" ? "found" : null), Is.EqualTo("found"));
    }

    [TestCase("</ms2>")]
    [TestCase("</ms2 >\r\n")]
    [TestCase("<!-- </item> --></ms2>")]
    [TestCase("</ms2><!-- end -->")]
    [TestCase("</ms2>\n<!-- <item id=\"2\"></item> -->\n")]
    [TestCase("</ms2><!-- </ms2> -->")]
    public void TheLastRowEndsWhereTheRootDoes(string end)
    {
        var rows = Of("<ms2><item id=\"1\" n=\"a\"/><item id=\"2\" n=\"b\"><in>t</in></item>" + end);
        Assert.That(rows.Ids, Is.EqualTo(new[] { 1, 2 }));
        Assert.That(rows.Get(2).ToXElement().ToString(System.Xml.Linq.SaveOptions.DisableFormatting), Is.EqualTo("<item id=\"2\" n=\"b\"><in>t</in></item>"));
        Assert.That(rows.Get(1)["n"], Is.EqualTo("a"));
    }

    /// <summary>The rows taken from the pack's file one by one are those of the file listed as a whole: a plain file, rows of other names and
    /// without a number between them, text between them and a file the byte reader does not take (both are listed), one longer than the reader's window.</summary>
    [Test]
    public void TheRowsOfAPackFileAreTheListedOnes([Values] bool last, [Values("id", "code")] string key)
    {
        string many = string.Concat(Enumerable.Range(0, 4000).Select(i => $"<item id=\"{i * 7 % 900}\" code=\"{i % 1300}\" n=\"{i}\"><in>{new string('x', i % 90)}</in></item>\n"));
        string[] files =
        {
            "<ms2/>", "<ms2></ms2>",
            "<?xml version=\"1.0\"?>\n<ms2 a=\"b\">\n<item id=\"7\" code=\"1\" n=\"a\"/><!-- c --><other id=\"8\" code=\"8\"/>\n<item id=\"3\" code=\"1\" n=\"b\"><in>t &amp; u</in></item><item id=\"7\" code=\"-2\" n=\"c\"/><item n=\"d\"/><item id=\"x\" code=\"\"/></ms2>\n",
            "<ms2><item id=\"1\" code=\"4\" n=\"a\"/>text<item id=\"2\" code=\"4\" n=\"b\"/><item id=\"1\" code=\"5\" n=\"c\"/></ms2>",
            "<!DOCTYPE ms2><ms2><item id=\"1\" code=\"4\" n=\"a\"/><item id=\"1\" code=\"5\" n=\"c\"/></ms2>",
            "<ms2>" + many + "</ms2>",
            "<ms2>" + many + "text<item id=\"1\" code=\"5\" n=\"last\"/></ms2>",
        };
        using var small = new SmallPack(files.Select((f, i) => ($"t/{i}.xml", f)).ToArray());
        using var packs = small.Open();
        for (int i = 0; i < files.Length; i++)
        {
            var want = new PackedRows(TableXml.Read(packs, "Xml", $"t/{i}.xml"), "item", last, key);
            var got = PackedRows.Read(packs, "Xml", $"t/{i}.xml", "item", last, key);
            Assert.That(got.Ids, Is.EquivalentTo(want.Ids), $"file {i}");
            foreach (int id in want.Ids.Distinct()) Assert.That(All(got, id), Is.EqualTo(All(want, id)), $"file {i} row {id}");
        }
        Assert.That(PackedRows.Read(packs, "Xml", "t/5.xml", "item").Ids.Distinct().Count(), Is.EqualTo(900));
    }

    // every row of the id, in the order they are asked
    static List<string> All(PackedRows rows, int id)
    {
        var all = new List<string>();
        rows.Read<object>(id, n => { all.Add(n.ToXElement().ToString(System.Xml.Linq.SaveOptions.DisableFormatting)); return null; });
        return all;
    }

    [Test, NonParallelizable]
    [GameData]
    public void EveryItemAndModelRowIsTheListedOne()
    {
        using var packs = new PackSet(DataSets.Dir());
        var files = packs.List("Xml").Where(n => n.StartsWith("itemdata/", StringComparison.Ordinal) || n.StartsWith("itemmodel/", StringComparison.Ordinal)).ToList();
        if (files.Count == 0) Assert.Ignore("the data keeps one file per item");
        var texts = files.Select(f => packs.Read("Xml", f)).ToList();
        static long Now() { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); return GC.GetTotalMemory(true); }
        var held = new List<object>();
        long start = Now();
        foreach (var t in texts) held.Add(TableXml.Read(t.ToArray()).Keep());
        long listed = Now() - start;
        held.Clear();
        start = Now();
        double slowest = 0;
        int most = 0;
        for (int i = 0; i < files.Count; i++)
        {
            long at = Stopwatch.GetTimestamp();
            held.Add(new PackedRows(TableXml.Read(texts[i]), files[i].StartsWith("itemdata/", StringComparison.Ordinal) ? "item" : "ItemModel"));
            double ms = Stopwatch.GetElapsedTime(at).TotalMilliseconds;
            if (ms > slowest) (slowest, most) = (ms, texts[i].Length);
        }
        long packed = Now() - start;
        int rows = 0, bad = 0;
        long took = 0, worst = 0;
        for (int i = 0; i < files.Count; i++)
        {
            using var file = TableXml.Read(texts[i]);
            var some = (PackedRows)held[i];
            var read = PackedRows.Read(packs, "Xml", files[i], files[i].StartsWith("itemdata/", StringComparison.Ordinal) ? "item" : "ItemModel");
            var seen = new HashSet<int>();
            foreach (var e in file.Root.Elements())
            {
                if (!int.TryParse(e["id"], out int id) || !seen.Add(id)) continue;
                rows++;
                long at = Stopwatch.GetTimestamp();
                var got = some.Get(id);
                long t = Stopwatch.GetTimestamp() - at;
                took += t; worst = Math.Max(worst, t);
                string want = e.ToXElement().ToString();
                if (got.ToXElement().ToString() != want || read.Get(id).ToXElement().ToString() != want) bad++;
            }
            if (!some.Ids.ToHashSet().SetEquals(seen) || !read.Ids.SequenceEqual(some.Ids)) bad++;
        }
        TestContext.Out.WriteLine($"{files.Count} files, {rows} rows: listed {listed / 1e6:0.0} MB, packed {packed / 1e6:0.0} MB; the slowest file {slowest:0.0} ms ({most / 1024} KB); a row {took * 1e6 / Stopwatch.Frequency / rows:0.0} us");
        Assert.That(bad, Is.Zero);
        Assert.That(packed, Is.LessThan(listed / 4));
    }
}
