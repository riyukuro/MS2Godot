using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The rows of the tables that are spread over several files (<see cref="RowFiles"/>): found without listing the files, the
/// same rows as the whole document has.</summary>
[DataFixture]
public class RowFilesTests
{
    /// <summary>Every form gives the document's rows, the last of a number; only the client's own form is cut without a list. A file that
    /// is opened for a row, and read through a window, gives the same.</summary>
    [TestCase("<ms2><npc id=\"1\" a=\"x\"><b/></npc>\r\n<npc id=\"2\">t</npc></ms2>", 0)]
    [TestCase("\uFEFF<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<ms2>\n\t<npc id=\"1\"><npb/></npc></ms2>\n", 0)]
    [TestCase("<ms2></ms2>", 0)]
    [TestCase("<ms2><npc id=\"1\" a=\"&lt;/npc&gt;>\"></npc><npc id=\"1\"><late/></npc></ms2>", 0)]
    [TestCase("<ms2/>", 1)]
    [TestCase("<ms2><!-- <npc id=\"9\"></npc> --><npc id=\"1\"></npc></ms2>", 1)]
    [TestCase("<ms2><npc id=\"1\"><![CDATA[</npc>]]></npc></ms2>", 1)]
    [TestCase("<ms2><npc id=\"1\"/><npc id=\"2\"></npc></ms2>", 1)]
    [TestCase("<ms2><npc id=\"1\"><npc id=\"3\"></npc></npc></ms2>", 1)]
    [TestCase("<ms2><npc a=\"b\" id=\"1\"></npc></ms2>", 1)]
    [TestCase("<ms2><npc id='1'></npc></ms2>", 1)]
    [TestCase("<ms2><npc id=\"&#49;\"></npc></ms2>", 1)]
    [TestCase("<ms2><other/><npc id=\"1\"></npc></ms2>", 1)]
    [TestCase("<ms2><npc id=\"1\"></npc>text<npc id=\"2\"></npc></ms2>", 1)]
    [TestCase("<ms2><npc id=\"1\"></npc ></ms2>", 1)]
    [TestCase("<ms2 v=\"1\"><npc id=\"1\"></npc></ms2>", 1)]
    [TestCase("<set><npc id=\"1\"></npc></set>", 1)]
    [TestCase("<ms2><npc id=\"1\"></npc></ms2><ms2></ms2>", 1)]
    [TestCase("<ms2><npc id=\"1\"></npc>", 1)]
    [TestCase(" ", 1)]
    public void TheRowsOfEveryForm(string text, int listed)
    {
        using var small = new SmallPack(("npcdata/110.xml", text));
        var packs = small.Open();
        XElement root = null;
        try { root = PackXml.Parse(packs.Read("Xml", "npcdata/110.xml")).Root; } catch (System.Xml.XmlException) { }
        var want = (root?.Name == "ms2" ? root.Elements("npc") : Enumerable.Empty<XElement>()).GroupBy(e => (uint)(int)e.Attribute("id")).ToDictionary(g => g.Key, g => g.Last());
        foreach (var one in new[] { null, new HashSet<uint> { 1 } })
        {
            var rows = new RowFiles(packs, new[] { "npcdata/110.xml" }, "npc", want: one);
            Assert.That(rows.Ids, Is.EquivalentTo(want.Keys));
            foreach (var (id, e) in want) Assert.That(Text(rows.Element(id)), Is.EqualTo(Text(e)));
            Assert.That(rows.Listed, Is.EqualTo(listed));
        }
    }

    /// <summary>The end of a row, the row after it and a mark stand at every place around the window's first end: the rows and their
    /// places are the document's, and the mark is seen.</summary>
    [TestCase("<npc id=\"2\" a=\"x\"><b/></npc>\r\n<npc id=\"3\">t</npc>", 0)]
    [TestCase("<npc id=\"2\"><![CDATA[</npc>]]></npc><npc id=\"3\"/>", 1)]
    [TestCase("<!-- <npc id=\"9\"></npc> --><npc id=\"2\"></npc><npc id=\"3\"></npc>", 1)]
    public void TheRowsOverTheEndOfTheWindow(string rest, int listed)
    {
        const int window = 64 << 10;
        string first = "<ms2><npc id=\"1\"><b v=\"\"/></npc>", tail = $"{rest}<npc id=\"4\"><c/></npc></ms2>";
        string File(int before) => first.Replace("v=\"", "v=\"" + new string('a', window - before - first.Length)) + tail;
        // from a window that ends inside the first row's end tag to one that holds the whole file
        var names = Enumerable.Range(0, tail.Length + 12).Select(k => (Name: $"npcdata/{100 + k}.xml", Text: File(k - 10))).ToArray();
        using var small = new SmallPack(names);
        var packs = small.Open();
        foreach (var (name, text) in names)
        {
            var rows = new RowFiles(packs, new[] { name }, "npc", want: new HashSet<uint> { 1, 3 });
            Assert.That(rows.Listed, Is.EqualTo(listed), name);
            var root = XDocument.Parse(text, LoadOptions.PreserveWhitespace).Root!;
            Assert.That(rows.Ids, Is.EquivalentTo(new uint[] { 1, 2, 3, 4 }), name);
            foreach (var e in root.Elements("npc")) Assert.That(Text(rows.Element((uint)(int)e.Attribute("id"))), Is.EqualTo(Text(e)), name);
        }
    }

    /// <summary>A row of three windows between small ones.</summary>
    [Test]
    public void ARowLargerThanTheWindow()
    {
        string large = $"<npc id=\"2\"><b v=\"{Convert.ToHexString(Bytes(new Random(3), 100_000))}\"/></npc>";
        using var small = new SmallPack(("npcdata/110.xml", $"<ms2><npc id=\"1\"></npc>{large}<npc id=\"3\"><c/></npc></ms2>"));
        var rows = new RowFiles(small.Open(), new[] { "npcdata/110.xml" }, "npc", want: new HashSet<uint> { 3 });
        Assert.That(rows.Listed, Is.Zero);
        Assert.That(rows.Ids, Is.EquivalentTo(new uint[] { 1, 2, 3 }));
        Assert.That(Text(rows.Element(2)), Is.EqualTo(Text(XElement.Parse(large))));
        Assert.That(Text(rows.Element(3)), Is.EqualTo(Text(XElement.Parse("<npc id=\"3\"><c/></npc>"))));
    }

    // names, attributes and values in order; <a/> and <a></a>, and text in or out of a CDATA section, read the same
    static string Text(XElement e) =>
        $"<{e.Name} {string.Join(' ', e.Attributes().Select(a => $"{a.Name}={a.Value}\0"))}>{string.Concat(e.Nodes().Select(n => n is XElement c ? Text(c) : (n as XText)?.Value))}</>";

    /// <summary>The npc, skill and effect files of the data: every row reads as in its document, and no file needs the list, which takes
    /// five times as long and which the first npc of a file would wait for on its frame.</summary>
    [Test, GameData("kms")]   // the global data has a file per row: PerFileTable's tests
    public void TheDataFilesAreCutNotListed()
    {
        var packs = PackSet.Shared(DataSets.Dir());
        foreach (var (folder, element) in new[] { ("npcdata/", "npc"), ("skilldata/", "skill"), ("additional/", "additional") })
        {
            var files = packs.List("Xml").Where(n => n.StartsWith(folder) && n.EndsWith(".xml") && n.IndexOf('/', folder.Length) < 0).Order(StringComparer.Ordinal).ToArray();
            Assert.That(files, Is.Not.Empty, folder);
            Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = 4 }, file =>
            {
                var rows = new RowFiles(packs, new[] { file }, element);
                Assert.That(rows.Listed, Is.Zero, file);
                int n = 0;
                foreach (var g in PackXml.Parse(packs.Read("Xml", file)).Root!.Elements(element).GroupBy(e => (uint)(int)e.Attribute("id")))
                {
                    n++;
                    Assert.That(rows.Elements(g.Key).Select(Text), Is.EqualTo(g.Reverse().Select(Text)), $"{file} {g.Key}");
                }
                Assert.That(rows.Ids, Has.Count.EqualTo(n), file);

                // opened for two of its rows: the same rows at the same places
                var some = rows.Ids.Order().Where((_, i) => i == 0 || i == n / 2).ToHashSet();
                var part = new RowFiles(packs, new[] { file }, element, want: some);
                Assert.That(part.Listed, Is.Zero, file);
                Assert.That(part.Ids, Is.EquivalentTo(rows.Ids), file);
                part.Ahead(part.Ids);
                foreach (uint one in part.Ids) Assert.That(Text(part.Element(one)), Is.EqualTo(Text(rows.Element(one))), $"{file} {one}");
            });
        }
    }

    /// <summary>A row that no longer reads (broken inside, or its archive changed under the running game) is no row; the others stay.</summary>
    [Test]
    public void ARowThatDoesNotReadIsNone()
    {
        using var small = new SmallPack(("npcdata/110.xml", "<ms2><npc id=\"1\"><b></npc><npc id=\"2\"><b/></npc></ms2>"));
        var rows = new RowFiles(small.Open(), new[] { "npcdata/110.xml" }, "npc");
        Assert.That(rows.Element(1), Is.Null);
        Assert.That(rows.Elements(1), Is.Empty);
        Assert.That(rows.First(1, n => n.Name), Is.Null);
        Assert.That(rows.Element(2), Is.Not.Null);
    }

    /// <summary>The archive's body is replaced after the rows were found: a later question gives no row and does not throw.</summary>
    [Test]
    public void AnArchiveChangedUnderTheGame()
    {
        using var small = new SmallPack(("npcdata/110.xml", "<ms2><npc id=\"1\"><b/></npc></ms2>"));
        var rows = Found(small);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        small.Damage("npcdata/110.xml", b => b.Span.Fill((byte)'A'));
        XElement e = null;
        Assert.DoesNotThrow(() => e = rows.Element(1));
        Assert.That(e == null || e.Name == "npc");
    }

    /// <summary>A file of 400 rows of 4 KB, its bytes and the pool's large arrays collected: a row makes its own text and list, not the
    /// 1.6 MB of the file nor an array for its packed bytes; rows asked for together take one pass, and each reads as it does alone.</summary>
    [Test, NonParallelizable]
    public void ARowOfACollectedFileMakesOnlyItself()
    {
        var random = new Random(5);
        string File(int first)
        {
            var text = new System.Text.StringBuilder("<ms2>");
            for (int i = first; i < first + 400; i++) text.Append($"<npc id=\"{i}\"><b v=\"{Convert.ToHexString(Bytes(random, 2000))}\"/></npc>");
            return text.Append("</ms2>").ToString();
        }
        using var small = new SmallPack(("npcdata/110.xml", File(1)), ("npcdata/111.xml", File(401)));
        var rows = new RowFiles(small.Open(), new[] { "npcdata/110.xml", "npcdata/111.xml" }, "npc");
        long read = Alloc.Least(() =>
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();      // each window reads with the file's bytes gone, and no large array left in the pool
            long before = GC.GetAllocatedBytesForCurrentThread();
            string name = rows.First(400, n => n.Name);
            long made = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(name, Is.EqualTo("npc"));
            return made;
        });
        Assert.That(read, Is.LessThan(64 << 10));

        uint[] asked = { 300, 7, 300, 12, 9999, 1 };
        var alone = asked.Select(id => rows.Element(id)).ToArray();
        int passes = RowFiles.Passes;
        rows.Ahead(asked);
        Assert.That(RowFiles.Passes, Is.EqualTo(passes + 1));
        for (int i = 0; i < asked.Length; i++)
            if (i != 2) Assert.That(rows.Element(asked[i])?.ToString(), Is.EqualTo(alone[i]?.ToString()));
        Assert.That(RowFiles.Passes, Is.EqualTo(passes + 1));
        Assert.That(alone[4], Is.Null);
        rows.Element(7);                                 // what was read ahead is not kept
        Assert.That(RowFiles.Passes, Is.EqualTo(passes + 2));
    }

    /// <summary>A read ahead that ends inside a row keeps the rows before it and nothing of that one: once the file reads again the row is
    /// what it is, not the part that was read.</summary>
    [Test, NonParallelizable]
    public void AReadAheadThatBreaksOffKeepsNoHalfRow()
    {
        var random = new Random(5);
        var text = new System.Text.StringBuilder("<ms2>");
        for (int i = 1; i <= 200; i++) text.Append($"<npc id=\"{i}\"><b v=\"{Convert.ToHexString(Bytes(random, 2000))}\"/></npc>");
        using var small = new SmallPack(("npcdata/110.xml", text.Append("</ms2>").ToString()));
        var rows = Found(small);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var all = Enumerable.Range(1, 200).Select(i => (uint)i).ToArray();
        byte[] whole = null;
        small.Damage("npcdata/110.xml", b => { whole = b.ToArray(); b.Span[(3 * PackSet.PackedPart)..].Fill((byte)'*'); });
        rows.Ahead(all);
        small.Damage("npcdata/110.xml", b => whole.CopyTo(b));
        int passes = RowFiles.Passes;
        var read = all.Where(i => (string)rows.Element(i)?.Attribute("id") == $"{i}").ToArray();
        Assert.That(read, Is.EqualTo(all));
        Assert.That(RowFiles.Passes - passes, Is.InRange(40, 160), "some rows were read ahead, and the others were not");
    }

    /// <summary>A file of 1.6 MB that is opened for a row makes the row's text and the places of the others, not an array of the file;
    /// the rows it is opened for take no other pass, once each.</summary>
    [Test, NonParallelizable]
    public void AFileOpenedForARowIsNotHeldWhole()
    {
        var random = new Random(5);
        var text = new System.Text.StringBuilder("<ms2>");
        for (int i = 1; i <= 400; i++) text.Append($"<npc id=\"{i}\"><b v=\"{Convert.ToHexString(Bytes(random, 2000))}\"/></npc>");
        using var small = new SmallPack(("npcdata/110.xml", text.Append("<npc id=\"7\"><late/></npc></ms2>").ToString()));
        var packs = small.Open();
        RowFiles For(params uint[] ids) => new(packs, new[] { "npcdata/110.xml" }, "npc", want: ids.ToHashSet());
        For(1);
        long made = Alloc.Least(() =>
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            long before = GC.GetTotalAllocatedBytes(true);          // the file may be read on another thread than this one
            var one = For(300);
            long bytes = GC.GetTotalAllocatedBytes(true) - before;
            Assert.That(one.Has(300));
            return bytes;
        });
        TestContext.Out.WriteLine($"{made >> 10} KB for a row of a file of {text.Length >> 10} KB");
        Assert.That(made, Is.LessThan(192 << 10));

        var rows = For(300, 7);
        int passes = RowFiles.Passes;
        Assert.That((string)rows.Element(300).Attribute("id"), Is.EqualTo("300"));
        Assert.That(rows.Element(7).Element("late"), Is.Not.Null);
        Assert.That(RowFiles.Passes, Is.EqualTo(passes));
        Assert.That(rows.Elements(7).Select(e => e.Elements().Single().Name.LocalName), Is.EqualTo(new[] { "late", "b" }));
        Assert.That(RowFiles.Passes, Is.EqualTo(passes + 2));       // the text is given once, and the row that was replaced is read when it is asked for
    }

    static byte[] Bytes(Random random, int n) { var b = new byte[n]; random.NextBytes(b); return b; }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static RowFiles Found(SmallPack small) => new(small.Open(), new[] { "npcdata/110.xml" }, "npc");
}
