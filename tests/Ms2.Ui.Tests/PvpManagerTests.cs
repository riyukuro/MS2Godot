using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CPVPManager (pvpmanager.h:140-167, pvpmanager.cpp:85-122), the arena wait labels (UIIndividualPvpDialog::UpdateWaitTimeLabels,
/// uiindividualpvpdialog.cpp:277-299), CIndividualArenaDataTable (individualarenadata.cpp:60-135) and CRankingArenaDataTable on the data.</summary>
[DataFixture]
public class PvpManagerTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();

    static PvpManager New() => new(new PvpRankingList());

    [Test]
    public void TheStateAndSelectionStartIdleAndFollowModes9To11()
    {
        var m = New();
        Assert.That((m.State, m.Selection), Is.EqualTo((0, 0)));
        Assert.That(m.Apply(new PvpArenaRegistered(3)), Is.EqualTo(1));
        Assert.That((m.State, m.Selection), Is.EqualTo((1, 3)));
        Assert.That(m.Apply(new PvpArenaMatched(2)), Is.EqualTo(2));
        Assert.That((m.State, m.Selection), Is.EqualTo((2, 2)));
        Assert.That(m.Apply(new PvpArenaCancelled()), Is.EqualTo(2), "mode 10 returns the state it ended (its notice shows only for 1)");
        Assert.That((m.State, m.Selection), Is.EqualTo((0, 0)));
    }

    [Test]
    public void ClearEmptiesTheRankingButNotTheStateSelectionOrRankDuel()
    {
        var ranking = new PvpRankingList();
        var m = new PvpManager(ranking);
        ranking.SetScore(5, 1, 0, 0, 0);
        m.Apply(new PvpArenaRegistered(1));
        m.Apply(new PvpRankDuelOwnRecord(1, 1500, 1600, 7));
        m.Clear();
        Assert.That((ranking.Count, m.State, m.Selection, m.RankDuel.Rating), Is.EqualTo((0, 1, 1, 1500)));
    }

    /// <summary>MsToMinutes is the unsigned milliseconds / 60000; 0 is 0x425, more than 10 minutes 0x427, else 0x426 with the minutes.</summary>
    [Test]
    public void TheWaitLabelFollowsTheMinutes()
    {
        Assert.That(PvpManager.LabelOf(0), Is.EqualTo(new PvpManager.WaitLabel(0x425, 0)));
        Assert.That(PvpManager.LabelOf(1), Is.EqualTo(new PvpManager.WaitLabel(0x426, 0)), "under a minute still counts as a wait");
        Assert.That(PvpManager.LabelOf(90000), Is.EqualTo(new PvpManager.WaitLabel(0x426, 1)));
        Assert.That(PvpManager.LabelOf(600000), Is.EqualTo(new PvpManager.WaitLabel(0x426, 10)));
        Assert.That(PvpManager.LabelOf(660000), Is.EqualTo(new PvpManager.WaitLabel(0x427, 11)));
        Assert.That(PvpManager.LabelOf(-60000), Is.EqualTo(new PvpManager.WaitLabel(0x427, 71581)), "a negative i32 is read unsigned");
    }

    [Test]
    public void TheLabelsSkipArenasTheDialogLacksAndArena2()
    {
        var m = New();
        m.Apply(new PvpWaitTimes([new PvpPair(1, 0), new PvpPair(2, 90000), new PvpPair(3, 900000), new PvpPair(9, 5)]));
        var got = m.Labels(k => k <= 3).ToDictionary(kv => kv.Key, kv => kv.Value);
        Assert.That(got.Keys, Is.EquivalentTo(new[] { 1, 3 }));
        Assert.That((got[1].StringId, got[3].StringId), Is.EqualTo((0x425, 0x427)));
        m.Apply(new PvpWaitTimes([new PvpPair(1, 120000)]));
        Assert.That((m.WaitTimes[1], m.WaitTimes.Count), Is.EqualTo((120000, 4)), "a later pair of a key replaces its value, other keys stay");
    }

    [Test]
    public void TheRankDuelRatingsStartAt1000()
    {
        // CPvpRankDuelComponent's constructor runs Reset (@0x140dbf090): both ratings 1000 before any Pvp 0x16
        var d = New().RankDuel;
        Assert.That((d.State, d.League, d.Rating, d.BestRating, d.Gauge, d.Wins, d.Losses), Is.EqualTo((0, 0, 1000, 1000, 0, 0, 0)));
    }

    [Test]
    public void TheRankDuelFollowsItsModes()
    {
        var d = New().RankDuel;
        d.Apply(new PvpRankDuelRegistered());
        Assert.That(d.State, Is.EqualTo(1));
        d.Apply(new PvpRankDuelMatch(true));
        Assert.That(d.State, Is.EqualTo(2));
        d.Apply(new PvpRankDuelMatch(false));
        Assert.That(d.State, Is.EqualTo(0));
        d.Apply(new PvpRankDuelRegistered());
        d.Apply(new PvpRankDuelUnregistered());
        Assert.That(d.State, Is.EqualTo(0));
        d.Apply(new PvpRankDuelRecords([new PvpDuelRecord(1, 2, 3), new PvpDuelRecord(4, 5, 6), new PvpDuelRecord(1, 10, 20)]));
        Assert.That((d.Records.Count, d.Records[1], d.Wins, d.Losses), Is.EqualTo((2, new PvpDuelRecord(1, 10, 20), 17, 29)));
    }

    const string ArenaXml = "<ms2><individualArena arenaType='0' arenaName='s_empty_string_IndividualArena' arenaDetail='s_empty_string_IndividualArena'/>"
        + "<individualArena arenaType='1' arenaName='s_arenaname_1' arenaDetail='s_arenadetail_1' bannerPath='b/1.png' fieldID='9' playerCount='2' "
        + "rewardItemId1='5' reward1Winner='10' reward1Loser='3' rewardItemId2='' reward2Winner='' reward2Loser=''/>"
        + "<individualArena arenaType='3' arenaName='s_arenaname_3' arenaDetail='s_arenadetail_3'/></ms2>";

    [Test]
    public void TheIndividualArenaTableReadsItsRowsAndSkipsType0()
    {
        var t = new IndividualArenaTable(XDocument.Parse(ArenaXml));
        Assert.That(t.Loaded, Is.True);
        Assert.That(t.Rows.Select(r => r.ArenaType), Is.EqualTo(new[] { 1, 3 }));
        Assert.That(t.Get(1), Is.EqualTo(new IndividualArenaTable.Arena(1, 1, 4, "b/1.png", 9, 2, 5, 10, 3, 0, 0, 0)));
        Assert.That(t.Get(3).DetailId, Is.EqualTo(6));
        Assert.That(t.Get(2), Is.Null);
        Assert.That(t.Get(0), Is.Null);
    }

    [Test]
    public void ARowNamingAnUnknownStringFailsTheWholeLoad()
    {
        var t = new IndividualArenaTable(XDocument.Parse(ArenaXml.Replace("s_arenadetail_3", "s_arenadetail_9")));
        Assert.That((t.Loaded, t.Rows.Count()), Is.EqualTo((false, 0)));
        Assert.That(new IndividualArenaTable(XDocument.Parse("<other/>")).Loaded, Is.False);
        Assert.That(new IndividualArenaTable((XDocument)null).Loaded, Is.False);
    }

    /// <summary>IndividualArena.xml on each data set: loads, the three arenas, each with its field, a player count and a banner.</summary>
    [Test, GameData]
    public void TheIndividualArenaTableLoadsOnTheData()
    {
        packs ??= TestData.Packs(DataSets.Dir());
        var t = new IndividualArenaTable(packs);
        Assert.That(t.Loaded, Is.True, IndividualArenaTable.File);
        TestContext.Out.WriteLine($"{DataSets.Name}: " + string.Join(" | ", t.Rows));
        Assert.That(t.Rows.Select(r => r.ArenaType), Is.EqualTo(new[] { 1, 2, 3 }));
        foreach (var r in t.Rows)
        {
            Assert.That(r.NameId, Is.EqualTo(r.ArenaType), $"arena {r.ArenaType} name");
            Assert.That(r.DetailId, Is.EqualTo(r.ArenaType + 3), $"arena {r.ArenaType} detail");
            Assert.That(r.FieldId, Is.GreaterThan(0u), $"arena {r.ArenaType} field");
            Assert.That(r.PlayerCount, Is.GreaterThan(0), $"arena {r.ArenaType} players");
            Assert.That(r.BannerPath, Is.Not.Empty, $"arena {r.ArenaType} banner");
        }
    }

    /// <summary>pvpRankingDuelMode.xml on each data set (PV-10): all seven grades load, grade 8 reads as grade 1, the ratings rise with the
    /// grade and GetGradeOfRating gives each grade at its own rating.</summary>
    [Test, GameData]
    public void TheRankDuelGradesLoadOnTheData()
    {
        packs ??= TestData.Packs(DataSets.Dir());
        var t = new RankingArenaDataTable(packs);
        Assert.That(t.Loaded, Is.True, RankingArenaDataTable.File);
        Assert.That(t.GetGrade(8).Id, Is.EqualTo(1));
        TestContext.Out.WriteLine($"{DataSets.Name}: ratings " + string.Join(" ", Enumerable.Range(1, 7).Select(g => t.GetGrade(g).GradeRating)));
        for (int g = 1; g < 8; g++)
        {
            var row = t.GetGrade(g);
            Assert.That(row.Id, Is.EqualTo(g));
            Assert.That(t.GetGradeOfRating(row.GradeRating).Id, Is.EqualTo(g), $"grade {g} at its own rating");
            if (g > 1) Assert.That(row.GradeRating, Is.GreaterThan(t.GetGrade(g - 1).GradeRating), $"grade {g} above grade {g - 1}");
        }
    }
}
