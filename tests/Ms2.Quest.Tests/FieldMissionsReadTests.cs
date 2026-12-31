using System.Reflection;
using System.Text;
using Ms2.Formats.Cache;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// FieldMissions.Load's cheaper reads give what the reads before them gave, on the data: the field mission marker tested on
/// the bytes picks the files the decoded text did, and the reserved word tables shared from the quest table are the ones
/// FieldMissions reads itself.
/// </summary>
[DataFixture]
public class FieldMissionsReadTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();

    static PackSet Packs()
    {
        var d = DataSets.Dir();
        return packs ??= new PackSet(d);
    }

    [Test]
    [GameData]
    public void TheByteMarkerPicksTheFilesTheTextDid()
    {
        var p = Packs();
        var marker = Encoding.ASCII.GetBytes("questType=\"4\"");
        int files = 0, picked = 0;
        foreach (var entry in p.List("Xml").Where(n => n.StartsWith("quest/", StringComparison.OrdinalIgnoreCase)
                                                    && n.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)))
        {
            var bytes = p.Read("Xml", entry);
            bool text = Encoding.UTF8.GetString(bytes).Contains("questType=\"4\"", StringComparison.Ordinal);
            Assert.That(bytes.AsSpan().IndexOf(marker) >= 0, Is.EqualTo(text), entry);
            files++;
            if (text) picked++;
        }
        TestContext.WriteLine($"quest files {files}, with field missions {picked}");
        Assert.That(files, Is.GreaterThan(0));
    }

    [Test]
    [GameData]
    public void SharedTablesAreTheOnesItReads()
    {
        var p = Packs();
        var langs = new Ms2.Formats.World.GameStrings(p, "en").Languages;
        Func<string, bool> features = f => f != "Off";
        var quests = QuestTable.Load(p, langs, "en", features);
        var own = FieldMissions.Load(p, langs, "en", features);
        var shared = FieldMissions.Load(p, langs, "en", features, quests.Words);

        var tables = typeof(ReservedWords).GetField("packed", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var a = (Dictionary<int, PackedTexts>)tables.GetValue(own.Words)!;
        var b = (Dictionary<int, PackedTexts>)tables.GetValue(shared.Words)!;
        Assert.That(a.Values.Sum(t => t.Count), Is.GreaterThan(1000));
        Assert.That(b.Keys, Is.EquivalentTo(a.Keys));
        foreach (var (t, d) in a)
        {
            Assert.That(b[t].Count, Is.EqualTo(d.Count), $"table {t}");
            for (int row = 0; row < d.Count; row++)
                if (d.Id(row) is var id && b[t].Get(id) != d.Get(id)) Assert.Fail($"table {t} id {id}: \"{d.Get(id)}\" vs \"{b[t].Get(id)}\"");
        }
        Assert.That(shared.CountFormat, Is.EqualTo(own.CountFormat));
        Assert.That(own.CountFormat, Is.Not.Null.And.Not.Empty);

        // the count format as the document read found it (the first s_quest_desc_with_count key of the first language)
        string dom = null;
        foreach (var lang in langs)
        {
            string entry = $"string/{lang}/stringcommon.xml";
            if (!p.Exists("Xml", entry)) continue;
            var key = System.Xml.Linq.XDocument.Parse(Encoding.UTF8.GetString(p.Read("Xml", entry)).TrimStart('\ufeff')).Descendants("key")
                .FirstOrDefault(k => (string)k.Attribute("id") == "s_quest_desc_with_count");
            if (key != null) { dom = ((string)key.Attribute("value"))?.Replace("\\n", "\n"); break; }
        }
        Assert.That(own.CountFormat, Is.EqualTo(dom));
    }

    /// <summary>
    /// The GMS2 field mission files hold an empty-locale block and an NA block with other goals; the client reads the NA
    /// block (FUN_14028f8d0), so field 02000001's mission goal is the talk of that block, not the empty block's taxi ride.
    /// </summary>
    [Test]
    [GameData("gms2")]
    public void TheGms2MissionsReadTheNaBlock()
    {
        var m = FieldMissions.Load(Packs(), new[] { "en" }, "NA", _ => true);
        Assert.That(m.Quest(72000002)?.Conditions.Select(c => c.Type), Is.EqualTo(new[] { "talk_in" }));
        Assert.That(m.Quest(72000025)?.Conditions.Select(c => c.Type).First(), Is.EqualTo("npc"));
    }

    /// <summary>Every exploration goal of the data at the lowest level: as before where its quest names no level (all of the official
    /// files), else grey one level below its own and plain at it.</summary>
    [Test]
    [GameData]
    public void OnlyGoalsWithALevelAreEverLocked()
    {
        var p = Packs();
        var langs = new Ms2.Formats.World.GameStrings(p, "en").Languages;
        var m = FieldMissions.Load(p, langs, "en", _ => true);
        Assert.That(m.LevelFormat, Does.Contain("{0}"), "the game's own words for a needed level");
        int all = 0, leveled = 0;
        var wrong = new List<string>();
        foreach (int id in Ids(p).Distinct())
        {
            if (m.Quest(id) is not { } q) continue;
            for (int j = 0; j < q.Conditions.Length; j++)
            {
                string plain = m.ConditionText(id, j, null);
                if (plain.Length == 0) continue;
                all++;
                if (q.Level > 1) leveled++;
                bool low = FieldMissions.SaysLocked(m.GoalText(id, j, null, q.Level > 1 ? q.Level - 1 : 1));
                if (low != q.Level > 1 || m.GoalText(id, j, null, Math.Max(1, q.Level)) != plain) wrong.Add($"{id} {j} level {q.Level}");
            }
        }
        TestContext.WriteLine($"goals {all}, with a level above 1 {leveled}");
        Assert.That(all, Is.GreaterThan(500));
        Assert.That(wrong, Is.Empty);
        if (!p.Exists("Resource/Gfx", "uirewarddashboarddialog.gfx")) Assert.That(leveled, Is.Zero, "the official files give no goal a level");
        else Assert.That(leveled, Is.GreaterThan(0));
    }

    static IEnumerable<int> Ids(PackSet p) => p.List("Xml").Where(n => n.StartsWith("quest/", StringComparison.OrdinalIgnoreCase))
        .Select(n => int.TryParse(Path.GetFileNameWithoutExtension(n), out int id) ? id : 0).Where(id => id != 0);
}
