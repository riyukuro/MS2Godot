using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Xml;
using Ms2.Formats.Pack;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>A server data pack's row changes on a table (docs/server-data.md, "Row changes").</summary>
[DataFixture]
public class RowTableTests
{
    const string Table = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<ms2>\r\n\t<item id=\"1\" name=\"Cap\" />\r\n\t<item id=\"2\" name=\"Coat\" feature=\"New\">\r\n\t\t<!-- kept -->\r\n\t\t<tag v='a'/>\r\n\t\t<tag v='b'/>\r\n\t</item>\r\n\t<item id=\"2\" name=\"Old coat\" />\r\n\t<shop id=\"9\"/>\r\n</ms2>\r\n";

    static List<RowChange> Changes(params string[] rows)
    {
        var all = new List<RowChange>();
        RowChange.Parse("rows/a.json", Encoding.UTF8.GetBytes("{\"changes\":[" + string.Join(',', rows) + "]}"), all);
        return all;
    }

    static string Row(string rest) => "{\"file\":\"table/a.xml\"," + rest.Replace('`', '"') + "}";

    static (string Text, string Notes) Applied(string table, params string[] rows)
    {
        var notes = new List<string>();
        var got = RowTable.Apply(Encoding.UTF8.GetBytes(table), Changes(rows.Select(Row).ToArray()), (c, n) => notes.Add($"{c.Order}:{n}"), out var fault);
        Assert.That(fault, Is.Null);
        return (Encoding.UTF8.GetString(got), string.Join(' ', notes.Order(StringComparer.Ordinal)));
    }

    static void Becomes(string from, string to, string notes, params string[] rows)
    {
        Assert.That(Table, Does.Contain(from));
        Assert.That(Applied(Table, rows), Is.EqualTo((Table.Replace(from, to), notes)));
    }

    [Test]
    public void Set_changes_the_value_and_no_other_byte()
    {
        Becomes("\"Cap\"", "\"A &lt;new&gt; &amp; &quot;fine&quot; cap\"", "", "`set`:`item[@id='1']`,`to`:{`name`:`A <new> & \\`fine\\` cap`}");
        Becomes("name=\"Cap\" />", "name=\"Cap\" level=\"5\" />", "", "`set`:`item[@id='1']`,`to`:{`level`:`5`}");
        Becomes(" name=\"Cap\"", "", "", "`set`:`item[@id='1']`,`to`:{`name`:null,`other`:null}");
        Becomes("id=\"1\" name=\"Cap\"", "id=\"3\"", "", "`set`:`item[@id='1']`,`to`:{`name`:null,`id`:`3`}");
        Becomes("v='b'", "v='c'", "", "`set`:`item[@id='2'][@feature]/tag[2]`,`to`:{`v`:`c`}");
    }

    [Test]
    public void The_later_of_two_values_counts() =>
        Becomes("\"Cap\"", "\"Two\" level=\"5\"", "", "`set`:`item[@id='1']`,`to`:{`name`:`One`,`level`:`5`}", "`set`:`item[@id='1']`,`to`:{`name`:`Two`}");

    [Test]
    public void A_name_for_several_rows_needs_all()
    {
        Becomes("Cap", "Cap", "0:Several", "`set`:`item[@id='2']`,`to`:{`name`:`x`}");
        Becomes("Old coat", "x", "", "`set`:`item[@id='2'][not(@feature)]`,`to`:{`name`:`x`}");
        Becomes("v='a'/>\r\n\t\t<tag v='b'", "v='x'/>\r\n\t\t<tag v='x'", "", "`set`:`item/tag`,`to`:{`v`:`x`},`all`:true");
        Becomes("Cap", "Cap", "0:NoRow 1:NoRow", "`set`:`item[@id='7']`,`to`:{`name`:`x`}", "`remove`:`item[@id='1']/tag`");
    }

    [Test]
    public void Remove_takes_the_line_out()
    {
        Becomes("\r\n\t<item id=\"1\" name=\"Cap\" />", "", "", "`remove`:`item[@id='1']`");
        Becomes("\r\n\t<shop id=\"9\"/>", "", "0:Overruled", "`set`:`shop`,`to`:{`id`:`8`}", "`remove`:`shop`", "`remove`:`shop[@id='9']`");
    }

    [Test]
    public void Add_stands_where_it_says()
    {
        Becomes("<shop id=\"9\"/>", "<shop id=\"9\"/>\r\n\t<item id=\"5\"/>", "", "`add`:`<item id='5'/>`,`key`:[`id`]".Replace("<item id='5'/>", "<item id=\\`5\\`/>"));
        Becomes("\r\n\t<shop", "\r\n\t<b/>\r\n\t<shop", "", "`add`:`<b/>`,`key`:[],`before`:`shop`");
        Becomes("Cap\" />", "Cap\" />\r\n\t<b/>\r\n\t<c/>", "", "`add`:`<b/>`,`key`:[],`after`:`item[@id='1']`", "`add`:`<c/>`,`key`:[],`after`:`item[@id='1']`");
        Becomes("v='b'/>", "v='b'/>\r\n\t\t<tag v='c'/>", "", "`add`:`<tag v='c'/>`,`key`:[`v`],`in`:`item[@feature='New']`");
        Becomes("<shop id=\"9\"/>", "<shop id=\"9\"><a/><b/></shop>", "", "`add`:`<a/>`,`key`:[],`in`:`shop`", "`add`:`<b/>`,`key`:[],`in`:`shop`");
        Becomes("<shop id=\"9\"/>", "<shop id=\"9\"/>\r\n\t<b/>", "0:AtTheEnd 1:NoParent", "`add`:`<b/>`,`key`:[],`before`:`item[@id='77']`", "`add`:`<c/>`,`key`:[],`in`:`item[@id='77']`");
        Assert.That(Applied("<ms2></ms2>", "`add`:`<a/>`,`key`:[]").Text, Is.EqualTo("<ms2><a/></ms2>"));
        Assert.That(Applied("<ms2/>", "`add`:`<a/>`,`key`:[]").Text, Is.EqualTo("<ms2><a/></ms2>"));
    }

    [Test]
    public void An_added_row_takes_the_place_of_the_same_row()
    {
        Becomes("<item id=\"1\" name=\"Cap\" />", "<item id='1' name='B'/>", "0:Overruled 1:Overruled 2:Overruled",
            "`add`:`<item id='1' name='A'/>`,`key`:[`id`]", "`set`:`item[@id='1']`,`to`:{`name`:`x`}", "`remove`:`item[@id='1']`", "`add`:`<item id='1' name='B'/>`,`key`:[`id`]");
        // the row without a feature is not the one with
        Becomes("<item id=\"2\" name=\"Old coat\" />", "<item id='2'/>", "", "`add`:`<item id='2'/>`,`key`:[`id`]");
        Becomes("<shop id=\"9\"/>", "<shop id=\"9\"/>\r\n\t<item id='4' n='2'/>", "0:Overruled", "`add`:`<item id='4' n='1'/>`,`key`:[`id`]", "`add`:`<item id='4' n='2'/>`,`key`:[`id`]");
    }

    [Test]
    public void A_row_with_a_web_address_can_only_be_taken_out()
    {
        foreach (string row in (string[])["<a id='1' u='http://x.example/'/>", "<a id='1' webUrl='x'/>", "<a id='1' u='&#104;ttp://x.example/'/>"])
        {
            string table = $"<ms2>{row}<b/></ms2>";
            Assert.That(Applied(table, "`set`:`a`,`to`:{`id`:`2`}"), Is.EqualTo((table, "0:Address")), row);
            Assert.That(Applied(table, "`add`:`<a id='1' n='2'/>`,`key`:[`id`]"), Is.EqualTo((table, "0:Address")), row);
            Assert.That(Applied(table, "`remove`:`a`"), Is.EqualTo(("<ms2><b/></ms2>", "")), row);
        }
    }

    [TestCase("<ms2><a></ms2>"), TestCase("<ms2 a='1' a='2'/>"), TestCase("<ms2/><ms2/>"), TestCase("<ms2>&nbsp;</ms2>"), TestCase("<ms2 a='<'/>"), TestCase("<ms2>a]]>b</ms2>"),
     TestCase("<!DOCTYPE ms2><ms2/>"), TestCase("<ms2><!-- a -- b --></ms2>"), TestCase("<ms2"), TestCase("<ms2 a"), TestCase("<ms2 a="), TestCase("<ms2 a='"), TestCase("<ms2><!--"), TestCase("<ms2><!"), TestCase("<ms2><"),
     TestCase("<ms2></"), TestCase("<ms2></ms2"), TestCase("<ms2>&#xD800;</ms2>"), TestCase("<ms2>&#1;</ms2>"), TestCase("<ms2>\u0001</ms2>"), TestCase(""), TestCase("x"), TestCase("<ms2 a='1'b='2'/>"),
     TestCase("<?xml version='1.0' encoding='euc-kr'?><ms2/>"), TestCase(" <?xml version='1.0'?><ms2/>"), TestCase("<ms2><![CDATA[</ms2>"), TestCase("<ms2><?a</ms2>"), TestCase("<ms2><!--></ms2>")]
    public void A_table_that_is_not_well_formed_stays_as_it_is(string text)
    {
        var table = Encoding.UTF8.GetBytes(text);
        Assert.That(RowTable.Apply(table, Changes(Row("`add`:`<a/>`,`key`:[]")), null, out var fault), Is.SameAs(table));
        Assert.That(fault, Is.Not.Null);
    }

    [Test]
    public void Changes_that_cost_too_much_leave_the_table_as_it_is()
    {
        var table = Encoding.UTF8.GetBytes("<ms2>" + string.Concat(Enumerable.Range(0, 50_000).Select(i => $"<a i='{i}'/>")) + "</ms2>");
        // each with other names in its conditions, so none shares a look-up
        var many = Changes(Enumerable.Range(0, 500).Select(i => Row($"`set`:`a[@i][not(@x{i})]`,`to`:{{`n`:`1`}},`all`:true")).ToArray());
        var time = Stopwatch.StartNew();
        Assert.That(RowTable.Apply(table, many, null, out var fault, RowTable.Budget / 4), Is.SameAs(table));
        Assert.That(fault, Does.Contain("too long"));
        var large = Changes(Row($"`set`:`a`,`to`:{{`n`:`{new string('x', 100_000)}`}},`all`:true"));
        Assert.That(RowTable.Apply(table, large, null, out fault), Is.SameAs(table));
        Assert.That(fault, Does.Contain("too large"));
        Assert.That(time.Elapsed.TotalSeconds, Is.LessThan(20));
    }

    [Test]
    public void A_small_table_stays_small()
    {
        var table = Encoding.UTF8.GetBytes("<ms2>" + string.Concat(Enumerable.Repeat("<a/>", 2000)) + "</ms2>");
        Assert.That(RowTable.Apply(table, Changes(Row($"`set`:`a`,`to`:{{`n`:`{new string('x', 1000)}`}},`all`:true")), null, out var fault), Is.SameAs(table));
        Assert.That(fault, Does.Contain("too large"));
        // what a pack brings itself may be more than the table
        string own = new('x', 1_000_000);
        Assert.That(RowTable.Apply(table, Changes(Row($"`add`:`<b n='{own}'/>`,`key`:[]"), Row($"`set`:`a[1]`,`to`:{{`n`:`{own}`}}")), null, out fault), Has.Length.GreaterThan(2_000_000));
        Assert.That(fault, Is.Null);
        var many = RowTable.Apply(table, Changes(Enumerable.Range(0, 60_000).Select(i => Row($"`add`:`<b i='{i}'/>`,`key`:[`i`]")).ToArray()), null, out fault);
        Assert.That((fault, many.Length), Is.EqualTo(((string)null, table.Length + Enumerable.Range(0, 60_000).Sum(i => $"<b i='{i}'/>".Length))));
    }

    [Test]
    public void A_change_that_is_nothing_but_large_is_refused()
    {
        Assert.That(() => Changes("[" + string.Join(',', Enumerable.Repeat("0", 3_000_000)) + "]"), Throws.TypeOf<ServerPackException>().With.Message.Contains("change 1: a change of"));
        List<RowChange> Read(string json) { var all = new List<RowChange>(); RowChange.Parse("a", Encoding.UTF8.GetBytes(json), all); return all; }
        string one = Row("`remove`:`a`");
        Assert.That(Read($"{{\"note\":[[1],{{}}],\"changes\":[{one},{one}],\"end\":null}}"), Has.Count.EqualTo(2));
        foreach (string bad in new[] { "[]", "1", "", "{}", "{\"changes\":{}}", $"{{\"changes\":[{one}],\"changes\":[{one}]}}", $"{{\"changes\":[{one}]", $"{{\"changes\":[{one}]}} 1", "{\"changes\":[1]}" })
            Assert.That(() => Read(bad), Throws.TypeOf<ServerPackException>(), bad);
    }

    [Test]
    public void Changes_keep_one_copy_of_what_they_repeat()
    {
        var c = Changes(Enumerable.Range(0, 2).SelectMany(i => new[] {
            Row($"`set`:`item[@id='{i}'][@locale='NA']`,`to`:{{`name`:`{i}`}}"), Row($"`add`:`<item id='{i}' locale='NA'/>`,`key`:[`id`],`in`:`list[@locale='NA']`") }).ToArray());
        Assert.That(c.Select(x => x.Text), Is.EqualTo(new[] { "item[@id='0'][@locale='NA']", "<item id='0' locale='NA'/>", "item[@id='1'][@locale='NA']", "<item id='1' locale='NA'/>" }));
        void Same(Func<RowChange, object> of, params int[] at) { foreach (int i in at) Assert.That(of(c[i]), Is.Not.Null.And.SameAs(of(c[at[0]]))); }
        Same(x => x.File, 0, 1, 2, 3);
        Same(x => x.To[0].Name, 0, 2);
        Same(x => (x.Path ?? x.In).Steps[0].Conditions[^1].Value, 0, 1, 2, 3);
        Same(x => x.Same.Conditions[^1].Name, 1, 3);
    }

    [Test]
    public void Many_changes_to_a_large_table_cost_their_sum()
    {
        const int Rows = 60_000;
        var table = Encoding.UTF8.GetBytes("<ms2>" + string.Concat(Enumerable.Range(0, Rows).Select(i => $"<a i='{i}'/>")) + "</ms2>");
        var got = RowTable.Apply(table, Changes(Enumerable.Range(0, Rows).Select(i => Row($"`set`:`a[@i='{i}']`,`to`:{{`i`:`{i + 1}`}}")).ToArray()), null, out var fault, 4_000_000);
        Assert.That(fault, Is.Null);
        Assert.That(Encoding.UTF8.GetString(got), Is.EqualTo("<ms2>" + string.Concat(Enumerable.Range(1, Rows).Select(i => $"<a i='{i}'/>")) + "</ms2>"));
    }

    static string Shape(XmlNode n) => n switch
    {
        XmlElement e => $"<{e.Name}{string.Concat(e.Attributes.Cast<XmlAttribute>().OrderBy(a => a.Name, StringComparer.Ordinal).Select(a => $" {a.Name}={JsonSerializer.Serialize(a.Value)}"))}>{string.Concat(e.ChildNodes.Cast<XmlNode>().Select(Shape))}</>",
        XmlText t => t.Value!.Trim(),         // the line of a removed row goes with it
        _ => "",
    };

    static XmlDocument Doc(string text) { var d = new XmlDocument(); d.LoadXml(text); return d; }

    [Test]
    public void Random_changes_do_what_a_document_tree_does()
    {
        var random = new Random(1794);
        string Pick(params string[] of) => of[random.Next(of.Length)];
        string Attributes() => string.Concat(new[] { "p", "q", "r" }.Where(_ => random.Next(2) == 0).Select(a => $" {a}={Pick("'1'", "'2'", "\"&amp;\"", "\"x y\"")}"));
        string Element(int deep) => Pick("a", "b", "c") is var name && random.Next(4) == 0 ? $"<{name}{Attributes()}{Pick("", " ")}/>"
            : $"<{name}{Attributes()}>{string.Concat(Enumerable.Range(0, deep == 0 ? 0 : random.Next(5)).Select(_ => Pick("", "\n ", "<!--<a>-->", "t") + Element(deep - 1)))}{Pick("", "\n")}</{name}>";
        string Step() => Pick("a", "b", "c") + Pick("", "[@p='1']", "[@q='&']", "[@p][not(@r)]", "[@q='x y'][@p='2']") + Pick("", "", "[1]", "[2]");
        int applied = 0;
        for (int i = 0; i < 6000; i++)
        {
            string text = "<ms2>" + string.Concat(Enumerable.Range(0, random.Next(6)).Select(_ => Pick("", "\r\n\t") + Element(3))) + "</ms2>";
            var doc = Doc(text);
            // most paths lead to an element that is there
            var steps = new List<string>();
            for (XmlNode at = doc.DocumentElement; steps.Count < 3 && at.ChildNodes.OfType<XmlElement>().ToList() is { Count: > 0 } under && (steps.Count == 0 || random.Next(3) > 0);)
            {
                at = under[random.Next(under.Count)];
                steps.Add(random.Next(5) == 0 ? Step() : at.Name + string.Concat(at.Attributes!.Cast<XmlAttribute>().Where(_ => random.Next(3) > 0).Select(a => $"[@{a.Name}='{a.Value}']")) + Pick("", "", "[1]"));
            }
            string path = steps.Count == 0 ? Step() : string.Join('/', steps);
            var nodes = doc.DocumentElement!.SelectNodes(path)!.Cast<XmlElement>().ToList();
            bool all = random.Next(2) == 0;
            int kind = random.Next(3);
            string json = kind switch
            {
                0 => $"`set`:`{path}`,`to`:{{`p`:`n'`,`q`:null,`s`:`<`}},`all`:{(all ? "true" : "false")}",
                1 => $"`remove`:`{path}`,`all`:{(all ? "true" : "false")}",
                _ => $"`add`:`<n><m/></n>`,`key`:[],`in`:`{path}`",
            };
            if (nodes.Count == 1 || all && kind != 2)
                foreach (var e in nodes)
                {
                    applied++;
                    if (kind == 0) { e.SetAttribute("p", "n'"); e.RemoveAttribute("q"); e.SetAttribute("s", "<"); }
                    else if (kind == 1) e.ParentNode!.RemoveChild(e);
                    else
                    {
                        var last = e.ChildNodes.OfType<XmlElement>().LastOrDefault();
                        var row = doc.CreateElement("n");
                        row.AppendChild(doc.CreateElement("m"));
                        if (last != null) e.InsertAfter(row, last); else e.PrependChild(row);
                    }
                }
            Assert.That(Shape(Doc(Applied(text, json).Text).DocumentElement), Is.EqualTo(Shape(doc.DocumentElement)), $"{text}\n{json}");
        }
        Assert.That(applied, Is.GreaterThan(2000));
    }

    /// <summary>Every table that a reader takes can be changed, apart from the few in another coding.</summary>
    [Test, GameData]
    public void The_games_tables_can_be_changed()
    {
        using var packs = new PackSet(DataSets.Dir());
        int good = 0;
        var odd = new List<string>();
        Parallel.ForEach(packs.List("Xml").Where(n => n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).ToList(), name =>
        {
            var table = packs.Read("Xml", name);
            bool can = RowTable.Readable(table, out var fault), reads = true;
            string why = null;
            try { using var x = XmlReader.Create(new MemoryStream(table)); while (x.Read()) { } }
            catch (XmlException e) { (reads, why) = (false, e.Message); }
            if (can) Interlocked.Increment(ref good);
            if (can != reads) lock (odd) odd.Add($"{name}: {fault ?? "changes"} / {why ?? "reads"}");
        });
        TestContext.Out.WriteLine($"{good} tables, {odd.Count} differ");
        odd.Sort(StringComparer.Ordinal);
        foreach (var line in odd.Take(60)) TestContext.Out.WriteLine(line);
        Assert.That(odd.Count(o => o.Contains(": changes")), Is.Zero);
        Assert.That(odd, Has.Count.LessThan(20));
        Assert.That(good, Is.GreaterThan(10_000));
    }
}
