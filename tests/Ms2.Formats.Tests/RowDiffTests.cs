using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using NUnit.Framework;
using ServerData;

namespace Ms2.Formats.Tests;

/// <summary>The author's tool: the row changes between two versions of a table.</summary>
[DataFixture]
public class RowDiffTests
{
    static byte[] B(string s) => Encoding.UTF8.GetBytes(s.Replace('`', '"'));

    /// <summary>The changes, put on the first version, give the second one.</summary>
    static RowDiff Carried(byte[] before, byte[] after)
    {
        var d = RowDiff.Of("a.xml", before, after);
        Assert.That(d.Lost, Is.Empty);
        var all = new List<RowChange>();
        RowChange.Parse("r.json", Encoding.UTF8.GetBytes("{\"changes\":[" + string.Join(',', d.Changes) + "]}"), all);
        var notes = new List<string>();
        byte[] made = all.Count == 0 ? before : RowTable.Apply(before, all, (c, n) => notes.Add($"{c}: {n}"), out var fault);
        Assert.That(notes, Is.Empty);
        Assert.That(RowDiff.Load(made).Hash, Is.EqualTo(RowDiff.Load(after).Hash));
        return d;
    }

    static string Changes(string before, string after) => string.Join('\n', Carried(B(before), B(after)).Changes).Replace('"', '`');

    [TestCase("<ms2><item id=`1` name=`a`/><item id=`2` name=`b`/></ms2>", "<ms2><item name=`c` id=`1`/><item id=`2`/></ms2>",
        "{`file`:`a.xml`,`set`:`item[@id='1']`,`to`:{`name`:`c`}}\n{`file`:`a.xml`,`set`:`item[@id='2']`,`to`:{`name`:null}}", TestName = "values")]
    [TestCase("<ms2><item id=`1`/><item id=`3`/></ms2>", "<ms2>\n <item id=`1`/> <!-- new --> <item id=`2`><p a='x'/></item><item id=`3`/></ms2>",
        "{`file`:`a.xml`,`add`:`<item id=\\`2\\`><p a=\\`x\\` /></item>`,`key`:[`id`],`before`:`item[@id='3']`}", TestName = "a new row")]
    [TestCase("<ms2><item id=`1`/><item id=`3`/></ms2>", "<ms2><item id=`3`/></ms2>", "{`file`:`a.xml`,`remove`:`item[@id='1']`}", TestName = "a row less")]
    [TestCase("<ms2><s id=`1` n=`a`/><s id=`1` n=`b` feature=`F`/></ms2>", "<ms2><s id=`1` n=`c`/><s id=`1` n=`b` feature=`F`/></ms2>",
        "{`file`:`a.xml`,`set`:`s[@id='1'][not(@feature)]`,`to`:{`n`:`c`}}", TestName = "a row beside the one of a feature")]
    [TestCase("<ms2><a><b/><b/></a></ms2>", "<ms2><a><b/><b x=`1`/></a></ms2>", "{`file`:`a.xml`,`set`:`a/b[2]`,`to`:{`x`:`1`}}", TestName = "rows with nothing to tell them apart")]
    [TestCase("<ms2><item id=`1` name=`a`/></ms2>", "<ms2><item id=`2` name=`a`/></ms2>",
        "{`file`:`a.xml`,`remove`:`item[@id='1']`}\n{`file`:`a.xml`,`add`:`<item id=\\`2\\` name=\\`a\\` />`,`key`:[`id`]}", TestName = "another id is another row")]
    [TestCase("<ms2><t>one</t></ms2>", "<ms2><t>two &amp; three</t></ms2>",
        "{`file`:`a.xml`,`remove`:`t`}\n{`file`:`a.xml`,`add`:`<t>two &amp; three</t>`,`key`:[]}", TestName = "a text")]
    [TestCase("<ms2><t>\n <a id=`1`/>\n <a id=`2`/> --> \n</t></ms2>", "<ms2><t><a id=`1` n=`x`/><a id=`2`/> --> \n</t></ms2>",
        "{`file`:`a.xml`,`set`:`t/a[@id='1']`,`to`:{`n`:`x`}}", TestName = "a row beside a stray text")]
    [TestCase("<ms2><a id=`1`/><!-- x --><a id=`2`/></ms2>", "<ms2>\r\n<a id='1'></a><a id='2'/></ms2>", "", TestName = "nothing")]
    public void The_changes_are_the_ones_an_author_would_write(string before, string after, string changes) => Assert.That(Changes(before, after), Is.EqualTo(changes));

    [Test]
    public void A_byte_order_mark_is_no_change_and_stays()
    {
        byte[] mark = [0xef, 0xbb, 0xbf], a = B("<?xml version=`1.0` encoding=`utf-8`?>\r\n<m><a id=`1` n=`x`/></m>"), b = B("<m><a id=`1` n=`y`/></m>");
        Assert.That(Carried([.. mark, .. a], a).Changes, Is.Empty);
        Assert.That(Carried([.. mark, .. a], b).Changes, Has.Count.EqualTo(1));
        Assert.That(Carried(a, [.. mark, .. b]).Changes, Has.Count.EqualTo(1));
    }

    [Test]
    public void A_moved_row_is_one_row_out_and_in()
    {
        var c = Carried(B("<m><a id='1'/><a id='2'/><a id='3'/><a id='4'/></m>"), B("<m><a id='4'/><a id='1'/><a id='2'/><a id='3'/></m>")).Changes;
        Assert.That(c, Has.Count.EqualTo(2));
    }

    [Test]
    public void What_a_pack_may_not_carry_is_said_and_the_rest_stays()
    {
        var d = RowDiff.Of("a.xml", B("<m v='1'><a id='1' n='x'/><a id='2' url='y'/><a id='3'/></m>"), B("<m v='2'><a id='1' n='http://x'/><a id='2' url='z'/><a id='3' n='w'/><a id='4' n='www.x'/></m>"));
        Assert.That(d.Changes, Is.EqualTo(new[] { "{\"file\":\"a.xml\",\"set\":\"a[@id='3']\",\"to\":{\"n\":\"w\"}}" }));
        Assert.That(d.Lost, Has.Count.EqualTo(4));
        Assert.That(d.Lost[1], Does.StartWith("a[@id='1']: the value of n has a web address"));
    }

    [TestCase("<m><a/>", "<m/>"), TestCase("<m/>", "<m><a>"), TestCase("<m/>", "<n/>")]
    public void A_table_that_can_not_be_compared_is_said(string before, string after)
    {
        var d = RowDiff.Of("a.xml", B(before), B(after));
        Assert.That(d.Lost, Has.Count.EqualTo(1));
        Assert.That(d.Changes, Is.Empty);
    }

    /// <summary>Random changes of random small tables, with rows alike, texts between rows and elements in elements.</summary>
    [Test]
    public void Random_tables_are_carried_whole()
    {
        var random = new Random(1794);
        string Pick(params string[] of) => of[random.Next(of.Length)];
        XElement Row(int deep)
        {
            var e = new XElement(Pick("a", "a", "b"));
            foreach (string name in (string[])["id", "n", "feature", "q"]) if (random.Next(2) == 0) e.SetAttributeValue(name, Pick("1", "2", "3", "it's", "\"<&>\"", " x\n"));
            if (deep > 0) for (int i = random.Next(4); i > 0; i--) e.Add(Row(deep - 1));
            if (random.Next(12) == 0) e.Add(new XText("t" + random.Next(3)));
            return e;
        }
        int changed = 0;
        for (int i = 0; i < 6000; i++)
        {
            var root = new XElement("m", Enumerable.Range(0, random.Next(7)).Select(_ => Row(2)));
            byte[] before = B2(root);
            for (int n = random.Next(5); n >= 0; n--) Mutate(root, random, () => Row(1));
            byte[] after = B2(root);
            var d = RowDiff.Of("a.xml", before, after);
            if (d.Lost.Any(l => l.Contains("the text of its outermost"))) continue;
            try { changed += Carried(before, after).Changes.Count; }
            catch (AssertionException) { TestContext.Out.WriteLine(Encoding.UTF8.GetString(before) + "\n" + Encoding.UTF8.GetString(after) + "\n" + string.Join('\n', d.Lost)); throw; }
        }
        Assert.That(changed, Is.GreaterThan(6000));
    }

    static byte[] B2(XElement e) => Encoding.UTF8.GetBytes(e.ToString(SaveOptions.DisableFormatting));

    /// <summary>One change somewhere below <paramref name="root"/>.</summary>
    static void Mutate(XElement root, Random random, Func<XElement> row)
    {
        var all = root.Descendants().ToList();
        if (all.Count == 0) { root.Add(row()); return; }
        var e = all[random.Next(all.Count)];
        switch (random.Next(6))
        {
            case 0: e.Remove(); break;
            case 1: e.AddBeforeSelf(row()); break;
            case 2: e.Remove(); all[0].AncestorsAndSelf().Last().Add(e); break;
            case 3: e.Attributes().FirstOrDefault()?.Remove(); break;
            case 4: e.AddAfterSelf(new XElement(e)); break;
            default: foreach (var a in e.Attributes().Take(2)) a.Value += "7"; break;
        }
    }

    /// <summary>Tables of the game with some rows changed, taken out, moved and doubled.</summary>
    [Test, GameData]
    public void Changed_tables_of_the_game_are_carried_whole()
    {
        using var packs = new PackSet(DataSets.Dir());
        var names = packs.List("Xml").Where(n => n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList();
        int step = Math.Max(1, names.Count / 1500), tables = 0, changes = 0;
        var odd = new List<string>();
        Parallel.For(0, names.Count / step, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            string name = names[i * step];
            byte[] before = packs.Read("Xml", name);
            if (before.Length > 3_000_000 || !RowTable.Readable(before, out _)) return;
            XElement root;
            try { using var x = ServerPackRules.Reader(before); root = XElement.Load(x); }
            catch (XmlException e) { lock (odd) odd.Add($"{name}: only the row changes can read it: {e.Message}"); return; }
            var random = new Random(i);
            for (int n = 0; n < 5; n++) Mutate(root, random, () => new XElement("row", new XAttribute("id", "x" + n)));
            var d = RowDiff.Of(name, before, B2(root));
            Interlocked.Increment(ref tables);
            Interlocked.Add(ref changes, d.Changes.Count);
            foreach (string lost in d.Lost) if (!lost.Contains("web address")) lock (odd) odd.Add($"{name}: {lost}");
        });
        TestContext.Out.WriteLine($"{tables} tables, {changes} changes, {odd.Count} not carried");
        foreach (var line in odd.Order(StringComparer.Ordinal).Take(40)) TestContext.Out.WriteLine(line);
        Assert.That(odd, Is.Empty);
        Assert.That(tables, Is.GreaterThan(1000));
        Assert.That(changes, Is.LessThan(tables * 40));
    }
}
