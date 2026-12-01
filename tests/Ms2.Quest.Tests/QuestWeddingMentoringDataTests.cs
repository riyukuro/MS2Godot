using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Quest.Tests;

/// <summary>
/// The &lt;completeReward&gt; weddingExp (questdata.cpp:1422) and the &lt;mentoringMission&gt; block's mentoringIcon, openingDay and
/// mentoringSeason (:1462-1467). UIWeddingPageMission shows the wedding exp (uiweddingpage.cpp:414, :465); no client code reads the
/// mentoring block outside the quest data comparison. Neither dialog is ported, so the values are read and kept.
/// </summary>
[DataFixture]
public class QuestWeddingMentoringDataTests
{
    static QuestData One(string body)
    {
        var t = new QuestTable("NA", _ => true);
        t.AddQuests(XDocument.Parse($@"<ms2><quest id=""7""><basic />{body}</quest></ms2>"));
        return t.Quest(7);
    }

    [Test]
    public void TheWeddingExpIsReadFromTheCompleteReward()
    {
        Assert.That(One(@"<completeReward weddingExp=""50000001""/>").Complete.WeddingExp, Is.EqualTo(50000001L));
        Assert.That(One(@"<completeReward weddingExp=""5000000000""/>").Complete.WeddingExp, Is.EqualTo(5000000000L), "a 64 bit value");
        Assert.That(One(@"<completeReward money=""1""/>").Complete.WeddingExp, Is.EqualTo(0));
        Assert.That(One("").Complete.WeddingExp, Is.EqualTo(0));
    }

    [Test]
    public void TheMentoringBlockIsRead()
    {
        var q = One(@"<mentoringMission mentoringIcon=""icon_m"" openingDay=""3"" mentoringSeason=""2""/>");
        Assert.That((q.MentoringIcon, q.MentoringOpeningDay, q.MentoringSeason), Is.EqualTo(("icon_m", 3, 2)));
        var none = One("");
        Assert.That((none.MentoringIcon, none.MentoringOpeningDay, none.MentoringSeason), Is.EqualTo(("", 0, 0)));
    }

    [Test]
    [GameData]
    public void EveryWeddingExpAndMentoringRowOfTheDataIsRead()
    {
        var packs = new PackSet(DataSets.Dir());
        var (table, rows) = QuestSweep.Load(packs);
        int wedding = 0, mentoring = 0;
        long sum = 0;
        var bad = new List<string>();
        foreach (var (id, row) in rows)
        {
            if (table.Quest(id) is not { } q) continue;
            string w = (string)row.Element("completeReward")?.Attribute("weddingExp");
            long want = long.TryParse(w, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? n : 0;
            if (q.Complete.WeddingExp != want) bad.Add($"{id} weddingExp {q.Complete.WeddingExp} != {want}");
            if (w != null) { wedding++; sum += want; }
            if (row.Element("mentoringMission") is { } m)
            {
                mentoring++;
                int day = int.TryParse((string)m.Attribute("openingDay"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int a) ? a : 0;
                int season = int.TryParse((string)m.Attribute("mentoringSeason"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int b) ? b : 0;
                if (q.MentoringIcon != ((string)m.Attribute("mentoringIcon") ?? "") || q.MentoringOpeningDay != day || q.MentoringSeason != season)
                    bad.Add($"{id} mentoring {q.MentoringIcon}/{q.MentoringOpeningDay}/{q.MentoringSeason}");
            }
            else if (q.MentoringIcon.Length != 0 || q.MentoringOpeningDay != 0 || q.MentoringSeason != 0) bad.Add($"{id} has no mentoring block");
        }
        TestContext.WriteLine($"{DataSets.Name}: {rows.Count} rows, {wedding} weddingExp rows (sum {sum}), {mentoring} mentoringMission rows");
        Assert.That(bad, Is.Empty, string.Join("; ", bad.Take(8)));
        if (DataSets.Name == "kms") Assert.That((wedding, mentoring), Is.GreaterThan((0, 0)));
    }
}
