using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Tests;
using Ms2.Formats.World;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The individual drop boxes read from their own rows (<see cref="IndividualDropTable"/>) are those the whole documents give.</summary>
[DataFixture]
public class IndividualDropRowsTests
{
    static readonly string[] Gms2Files =
    {
        "", "_monster", "_gacha", "_event", "_eventnpc", "_charge", "_quest_obj", "_quest_mob", "_pet", "_gearbox", "_newgacha",
    };

    /// <summary>The table as it was read before, every file as a document: each box with its groups, in order, all fields written out.</summary>
    static List<(int Box, string Groups)> FromDocuments(PackSet packs)
    {
        var order = new List<int>();
        var boxes = new Dictionary<int, List<(bool Gender, int Drop, List<string> Items)>>();
        const string kms = "table/individualitemdrop_final.xml";
        string S(XElement e, string a) => (string)e.Attribute(a) ?? "";
        int N(XElement e, string a) => ItemData.Atoi(S(e, a));
        bool B(XElement e, string a) => S(e, a).Equals("true", StringComparison.OrdinalIgnoreCase) || N(e, a) != 0;
        int Parts(XElement e, string a, char c) => S(e, a).Split(c, StringSplitOptions.RemoveEmptyEntries).Length;
        int Life(XElement e) => N(e, "itemLifeType") switch
        {
            1 when N(e, "itemLifeValue") != 0 => 1,
            2 when Parts(e, "itemLifeDateTime", '-') == 6 => 2,
            3 => 3,
            4 => 4,
            _ => 0,
        };
        string Item(XElement e, int id, int second, int rank, int min, int max) =>
            $"{id} {second} r{rank} e{N(e, "enchantLevel")} {min}-{max} t{N(e, "showTooltip")} {B(e, "tradableCountDeduction")} {e.Attribute("showIconOnGachaUI") == null || B(e, "showIconOnGachaUI")} l{Life(e)}";
        IEnumerable<XElement> Of(XElement e, string name) => e.Elements(name).Where(x => FeatureElements.IsAvailable(packs, x));

        if (packs.Exists("Xml", kms))
        {
            foreach (var b in Of(GameStrings.Parse(packs.Read("Xml", kms)).Root, "dropBox"))
            {
                var groups = new List<(bool, int, List<string>)>();
                foreach (var g in Of(b, "group"))
                {
                    var items = Of(g, "v").Select(v =>
                    {
                        int min = v.Attribute("minCount") != null ? N(v, "minCount") : 1;
                        return Item(v, N(v, "itemID"), N(v, "itemID2"), N(v, "uiItemRank"), min, Math.Max(min, N(v, "maxCount")));
                    }).ToList();
                    if (items.Count > 0) groups.Add((N(g, "isApplySmartGenderDrop") != 0, N(g, "smartDropRate"), items));
                }
                if (groups.Count > 0) boxes[N(b, "dropBoxID")] = groups;
            }
            return Written(boxes);
        }
        var all = new Dictionary<int, SortedDictionary<uint, (bool, int, List<string> Items)>>();
        foreach (var file in Gms2Files)
        {
            if (TablePath.Resolve(packs, "individualitemdrop" + file + ".xml") is not { } name) continue;
            foreach (var e in Of(GameStrings.Parse(packs.Read("Xml", name)).Root, "individualDropBox"))
            {
                if (!all.TryGetValue(N(e, "individualDropBoxID"), out var groups)) all[N(e, "individualDropBoxID")] = groups = new();
                uint id = (uint)N(e, "dropGroup");
                if (!groups.TryGetValue(id, out var group))
                {
                    if (Parts(e, "dropCount", ',') != Parts(e, "dropCountProbability", ',')) continue;
                    groups[id] = group = (B(e, "isApplySmartGenderDrop"), N(e, "smartDropRate"), new());
                }
                int item = N(e, "itemCode") != 0 ? N(e, "itemCode") : N(e, "item");
                int Count(string a) => (int)((float.TryParse(S(e, a), NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : 0) * (item == 90000008 ? 10000f : 1));
                group.Items.Add(Item(e, item, N(e, "item2"), N(e, "PackageUIShowGrade"), Count("minCount"), Count("maxCount")));
            }
        }
        foreach (var (box, groups) in all) boxes[box] = groups.Values.ToList();
        return Written(boxes);
    }

    static List<(int, string)> Written(Dictionary<int, List<(bool Gender, int Drop, List<string> Items)>> boxes) =>
        boxes.Select(b => (b.Key, string.Join("\n", b.Value.Select(g => $"{g.Gender} {g.Drop}: {string.Join(", ", g.Items)}")))).ToList();

    static List<(int, string)> FromRows(PackSet packs)
    {
        var t = new IndividualDropTable(packs);
        return t.BoxIds.Select(id => (id, string.Join("\n", t.Box(id).Select(g => $"{g.SmartGender} {g.SmartDropRate}: " + string.Join(", ", g.Items.Select(i =>
            $"{i.ItemId} {i.ItemId2} r{i.Rank} e{i.Enchant} {i.Count}-{i.MaxCount} t{i.Tooltip} {i.Tradable} {i.ShowIconOnGachaUI} l{i.LifeType}")))))).ToList();
    }

    static int Same(PackSet packs)
    {
        var want = FromDocuments(packs);
        var got = FromRows(packs);
        Assert.That(got.Select(b => b.Item1), Is.EqualTo(want.Select(b => b.Box)), "the boxes, in the files' order");
        var wrong = want.Zip(got).Where(p => p.First.Groups != p.Second.Item2).Select(p => $"box {p.First.Box}\n{p.First.Groups}\nreads\n{p.Second.Item2}").ToList();
        Assert.That(wrong, Is.Empty, () => $"{wrong.Count} boxes, the first: {wrong[0]}");
        return want.Count;
    }

    [Test]
    [GameData]
    public void EveryBoxOfTheDataReadsAsFromTheDocuments()
    {
        int boxes = Same(TestData.Packs(DataSets.Dir()));
        TestContext.Out.WriteLine($"{boxes} boxes");
        Assert.That(boxes, Is.GreaterThan(3000));
    }

    const string Kms = "table/individualitemdrop_final.xml";
    static readonly string KmsRows = """
        <dropBox dropBoxID="20000001"><group dropGroupID="1" smartDropRate="100" isApplySmartGenderDrop="1"><v itemID="1" /><v itemID="2" minCount="3" maxCount="2" itemLifeType="2" itemLifeDateTime="2020-1-1-0-0-0"/></group></dropBox>
        <dropBox dropBoxID="20000002"><group dropGroupID="1"><v itemID="3" minCount=" 5x" showIconOnGachaUI="0"/></group><group><v itemID="9" locale="XX"/></group><group/></dropBox>
        <dropBox dropBoxID="20000003"><group feature="NoSuchFeature"><v itemID="4"/></group></dropBox>
        <dropBox dropBoxID="20000001"><group><v itemID="5" itemID2="6" tradableCountDeduction="TRUE" uiItemRank="4" enchantLevel="-1"/></group></dropBox>
        <dropBox dropBoxID="20000002"><group/></dropBox>
        <dropBox><group><v/></group></dropBox>
        <other dropBoxID="20000009"><group><v itemID="7"/></group></other>
        """;
    static readonly string Rows = """
        <individualDropBox individualDropBoxID="30000001" dropGroup="2" item="1" minCount="0.036" maxCount="2.9" />
        <individualDropBox individualDropBoxID="30000001" dropGroup="1" item="90000008" minCount="0.036" maxCount="1e1" dropCount="1,,2" dropCountProbability="5,5"/>
        <!-- between two rows of a box -->
        <individualDropBox individualDropBoxID="30000001" dropGroup="1" item="2" itemCode="3" item2="4" PackageUIShowGrade="" isApplySmartGenderDrop="TRUE"/>
        <individualDropBox individualDropBoxID="30000001" dropGroup="1" item="99" locale="XX"/>
        <individualDropBox individualDropBoxID="30000001" dropGroup="-1" item="5" itemLifeType="1" itemLifeValue="7"/>
        <individualDropBox individualDropBoxID="30000002" dropGroup="1" item="6" dropCount="1,2" dropCountProbability="5"/>
        <individualDropBox individualDropBoxID="30000003" item="7"/>
        <individualDropBox individualDropBoxID="30000001" dropGroup="2" item="8"/>
        """;

    static string Doc(string rows, string head = "") => $"{head}<ms2>\n{rows}\n</ms2>";

    /// <summary>The rules of the rows on made-up files: a box named twice, rows of another region or a feature that is off, a box over
    /// several files, a group that does not load; and the same in a file an XML reader takes that is not plain (a document type), and in one only
    /// the client's reader takes (a lone '&amp;', a second root).</summary>
    [TestCase("", "")]
    [TestCase("<!DOCTYPE ms2>", "")]
    [TestCase("", "<x v=\"a & b\"/>")]
    [TestCase("", "</ms2><ms2>")]
    public void MadeUpFilesReadAsFromTheDocuments(string head, string extra)
    {
        using (var kms = new SmallPack((Kms, Doc(KmsRows + extra + KmsRows.Replace("2000000", "2100000"), head)), ("table/individualitemdrop.xml", Doc(Rows))))
        using (var packs = kms.Open())
            Assert.That(Same(packs), Is.GreaterThanOrEqualTo(3));
        using (var gms2 = new SmallPack(
            ("table/individualitemdrop.xml", Doc(Rows)), ("table/na/individualitemdrop_monster.xml", Doc(Rows + extra + Rows.Replace("3000000", "3100000"), head)),
            ("table/individualitemdrop_monster.xml", Doc(Rows.Replace("item=\"", "item=\"7"))), ("table/individualitemdrop_pet.xml", Doc(Rows))))
        using (var packs = gms2.Open())
            Assert.That(Same(packs), Is.GreaterThanOrEqualTo(3));
    }

    /// <summary>A file no reader takes fails at every question, as before, and leaves no half-read table behind.</summary>
    [Test]
    public void ABrokenFileFailsEveryQuestion()
    {
        using var pack = new SmallPack(("table/individualitemdrop.xml", Doc(Rows)), ("table/individualitemdrop_pet.xml", "<ms2>" + Rows + "<individualDropBox a="));
        using var packs = pack.Open();
        Assert.Throws<System.Xml.XmlException>(() => GameStrings.Parse(packs.Read("Xml", "table/individualitemdrop_pet.xml")));
        var t = new IndividualDropTable(packs);
        for (int i = 0; i < 2; i++) Assert.Throws<System.Xml.XmlException>(() => t.Has(30000001));
    }

    /// <summary>A character no XML writer takes, in a file only the client's reader takes, costs neither the table nor the character's row.</summary>
    [Test]
    public void ACharacterNoWriterTakesLosesNothing()
    {
        string kms = KmsRows.Replace("itemID=\"1\"", "itemID=\"1\" memo=\"a & \u0001\""), gms2 = Rows.Replace("item=\"1\"", "item=\"1\" memo=\"a & \u0001\"");
        using (var pack = new SmallPack((Kms, Doc(kms)), ("table/individualitemdrop.xml", Doc(Rows))))
        using (var packs = pack.Open())
            Assert.That(Same(packs), Is.GreaterThanOrEqualTo(3));
        using (var pack = new SmallPack(("table/individualitemdrop.xml", Doc(gms2)), ("table/individualitemdrop_pet.xml", Doc(Rows))))
        using (var packs = pack.Open())
            Assert.That(Same(packs), Is.GreaterThanOrEqualTo(3));
    }

    /// <summary>An archive written over in place while the game runs: a box read from its old place is refused with the file's name, never
    /// another box's items. A box already asked for stays.</summary>
    [Test]
    public void ABoxThatIsNoLongerAtItsPlaceIsRefused()
    {
        const string entry = "table/individualitemdrop.xml";
        static string Two(int a, int b) => Doc($"<individualDropBox individualDropBoxID=\"{a}\" item=\"{a}\"/><individualDropBox individualDropBoxID=\"{b}\" item=\"{b}\"/>");
        using var pack = new SmallPack((entry, Two(30000001, 30000002)));
        using var other = new SmallPack((entry, Two(30000002, 30000001)));
        using var packs = pack.Open();
        var t = new IndividualDropTable(packs);
        Assert.That(t.Box(30000001).Single().Items.Single().ItemId, Is.EqualTo(30000001));
        var bytes = File.ReadAllBytes(other.Body);
        Assume.That(bytes, Has.Length.EqualTo(new FileInfo(pack.Body).Length));
        File.WriteAllBytes(pack.Body, bytes);
        Assert.That(Assert.Throws<InvalidDataException>(() => t.Box(30000002)).Message, Does.Contain(entry));
        Assert.That(t.Box(30000001).Single().Items.Single().ItemId, Is.EqualTo(30000001));
    }

    /// <summary>Whatever byte of an entry is damaged: the table is the document's, or every question fails, with an error of the file.</summary>
    [Test]
    public void ADamagedEntryIsNeverHalfATable()
    {
        const string entry = "table/individualitemdrop.xml";
        int failed = 0;
        string text = Doc(string.Concat(Enumerable.Range(0, 40).Select(i => Rows.Replace("3000000", (3000000 + i).ToString()[..7]))));
        for (int i = 0; i < 60; i++)
        {
            using var pack = new SmallPack((entry, text)).Damage(entry, m => { int at = m.Length * i / 60; m.Span[at] = (byte)(m.Span[at] == 'A' ? 'B' : 'A'); });
            using var packs = pack.Open();
            Exception want = null;
            try { FromDocuments(packs); } catch (Exception e) { want = e; }
            if (want == null) { Same(packs); continue; }
            failed++;
            var t = new IndividualDropTable(packs);
            for (int k = 0; k < 2; k++)
                Assert.That(Assert.Catch(() => t.Has(30000001)), Is.Not.Null.And.Matches<Exception>(Ms2.Formats.Text.TableXml.Unreadable), $"{i}: {want.Message}");
        }
        Assert.That(failed, Is.GreaterThan(10));
    }

    /// <summary>Many threads with the first questions at once get the same boxes.</summary>
    [Test]
    [GameData]
    public void ThreadsThatAskAtOnceGetTheSameBoxes()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var alone = new IndividualDropTable(packs);
        var ids = alone.BoxIds.Take(200).ToArray();
        var t = new IndividualDropTable(packs);
        Parallel.For(0, 800, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            int id = ids[i % ids.Length];
            string Of(IndividualDropTable x) => string.Join("|", x.Box(id).Select(g => $"{g.SmartGender} {g.SmartDropRate} {string.Join(",", g.Items)}"));
            if (Of(t) != Of(alone)) throw new Exception($"box {id}");
        });
    }

    /// <summary>The first question takes a small part of what the documents took (25 MB for the KMS file, 61 MB for the GMS2 files), and
    /// a question about a box already asked for next to nothing.</summary>
    [Test]
    [GameData]
    public void AQuestionBuildsOnlyItsBox()
    {
        var packs = TestData.Packs(DataSets.Dir());
        int id = new IndividualDropTable(packs).BoxIds.First();
        IndividualDropTable t = null;
        long first = Ms2Godot.Tests.Alloc.Least(() => { t = new IndividualDropTable(packs); t.Box(id); });
        long again = Ms2Godot.Tests.Alloc.Least(() => { t.Box(id); });
        TestContext.Out.WriteLine($"first {first / 1024} KB, again {again} B");
        Assert.That(first, Is.LessThan(3 << 20));
        Assert.That(again, Is.Zero);
    }
}
