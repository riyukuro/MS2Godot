using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// The &lt;guide&gt; block's guideGroup / guideIcon / guideMinLevel / guideMaxLevel and &lt;completeReward&gt; missionPoint
/// (CQuestData::Load, questdata.cpp:1416 and :1451-1458), the fields UIDailyMissionDialog reads (uidailymissiondialog.cpp:231, :264,
/// :357, :483). The dialog itself is not ported, so these are read and kept for it.
/// </summary>
[DataFixture]
public class QuestGuideDataTests
{
    static QuestData One(string body)
    {
        var t = new QuestTable("NA", _ => true);
        t.AddQuests(XDocument.Parse($@"<ms2><quest id=""7""><basic />{body}</quest></ms2>"));
        return t.Quest(7);
    }

    [TestCase("levelup", 0), TestCase("community", 1), TestCase("special", 2), TestCase("specup", 3), TestCase("farmmeso", 4),
     TestCase("farmingredient", 5), TestCase("FarmMeso", 4), TestCase("", 6), TestCase("other", 6)]
    public void TheGuideGroupIsTheGroupNameOr6(string name, int group) =>
        Assert.That(One($@"<guide guideType=""daily_pick_once"" guideGroup=""{name}""/>").GuideGroup, Is.EqualTo(group));

    [Test]
    public void AGuideWithoutAGroupKeepsTheDefault6AndAQuestWithoutAGuideToo()
    {
        Assert.That(One(@"<guide guideType=""level""/>").GuideGroup, Is.EqualTo(6));
        Assert.That(One("").GuideGroup, Is.EqualTo(6));
    }

    [Test]
    public void TheIconAndTheLevelRangeAreRead()
    {
        var q = One(@"<guide guideType=""daily_pick_repeat"" guideIcon=""icon_a"" guideMinLevel=""10"" guideMaxLevel=""50""/>");
        Assert.That((q.GuideType, q.GuideIcon, q.GuideMinLevel, q.GuideMaxLevel), Is.EqualTo((4, "icon_a", 10, 50)));
        var none = One(@"<guide guideType=""level""/>");
        Assert.That((none.GuideIcon, none.GuideMinLevel, none.GuideMaxLevel), Is.EqualTo(("", 0, 0)));
    }

    [Test]
    public void TheMissionPointIsReadFromTheCompleteReward()
    {
        Assert.That(One(@"<completeReward money=""5"" missionPoint=""30""/>").Complete.MissionPoint, Is.EqualTo(30));
        Assert.That(One(@"<completeReward money=""5""/>").Complete.MissionPoint, Is.EqualTo(0));
    }

    [Test]
    [GameData]
    public void EveryGuideAndMissionPointRowOfTheDataIsRead()
    {
        var packs = new PackSet(DataSets.Dir());
        var (table, rows) = QuestSweep.Load(packs);
        int guides = 0, groups = 0, icons = 0, ranges = 0, points = 0, pointSum = 0;
        var bad = new List<string>();
        foreach (var (id, row) in rows)
        {
            if (table.Quest(id) is not { } q) continue;
            if (row.Element("guide") is { } g)
            {
                guides++;
                string name = (string)g.Attribute("guideGroup");
                int group = QuestTable.ParseGuideGroup(name);
                if (name != null) groups++;
                if (q.GuideGroup != (name == null ? 6 : group)) bad.Add($"{id} group {q.GuideGroup}");
                if (q.GuideIcon != ((string)g.Attribute("guideIcon") ?? "")) bad.Add($"{id} icon {q.GuideIcon}");
                if (g.Attribute("guideIcon") != null) icons++;
                ushort min = ushort.TryParse((string)g.Attribute("guideMinLevel"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : (ushort)0;
                ushort max = ushort.TryParse((string)g.Attribute("guideMaxLevel"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var b) ? b : (ushort)0;
                if (q.GuideMinLevel != min || q.GuideMaxLevel != max) bad.Add($"{id} range {q.GuideMinLevel}-{q.GuideMaxLevel}");
                if (g.Attribute("guideMinLevel") != null || g.Attribute("guideMaxLevel") != null) ranges++;
            }
            else if (q.GuideGroup != 6 || q.GuideIcon.Length != 0) bad.Add($"{id} has no guide");
            int want = int.TryParse((string)row.Element("completeReward")?.Attribute("missionPoint"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int mp) ? mp : 0;
            if (q.Complete.MissionPoint != want) bad.Add($"{id} missionPoint {q.Complete.MissionPoint} != {want}");
            if (row.Element("completeReward")?.Attribute("missionPoint") != null) { points++; pointSum += want; }
        }
        TestContext.WriteLine($"{DataSets.Name}: {rows.Count} rows, {guides} guides ({groups} guideGroup, {icons} guideIcon, {ranges} with a level range), {points} missionPoint rows (sum {pointSum})");
        Assert.That(bad, Is.Empty, string.Join("; ", bad.Take(8)));
        Assert.That(guides, Is.GreaterThan(0));
        Assert.That(points, Is.GreaterThan(0));
    }
}
