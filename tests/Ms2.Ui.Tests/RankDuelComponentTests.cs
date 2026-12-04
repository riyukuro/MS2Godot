using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CPvpRankDuelComponent (pvprankduelcomponent.cpp:426-485): Reset, RefreshLeague, RequestCancelMatch, CurrentRating (the weekly reward max),
/// FindRecord and the lobby's throttled sends; RefreshLeague over every SeasonData_PvP row of each data set.</summary>
[DataFixture]
public class RankDuelComponentTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();

    const string Grades = "<ms2>"
        + "<gradeInfo grade='1' gradeRating='0' weeklyRewardMax='100'/><gradeInfo grade='2' gradeRating='1100' weeklyRewardMax='200'/>"
        + "<gradeInfo grade='3' gradeRating='1200' weeklyRewardMax='300'/><gradeInfo grade='4' gradeRating='1300' weeklyRewardMax='400'/>"
        + "<gradeInfo grade='5' gradeRating='1400' weeklyRewardMax='500'/><gradeInfo grade='6' gradeRating='1500' weeklyRewardMax='600'/>"
        + "<gradeInfo grade='7' gradeRating='1600' weeklyRewardMax='700'/></ms2>";

    static (PvpRankDuel d, List<IOutPacket> sent, Func<uint, uint> at) New()
    {
        var sent = new List<IOutPacket>();
        uint now = 5000;
        var d = new PvpRankDuel { Send = sent.Add, TickMs = () => now };
        return (d, sent, t => now = t);
    }

    static byte Mode(IOutPacket p) => ((PvpRequest)p).Mode;

    [Test]
    public void RefreshLeagueTakesANewSeasonAndResetsOnlyTheRating()
    {
        var (d, _, _) = New();
        d.Apply(new PvpRankDuelOwnRecord(3, 1500, 1700, 9));
        int season = 3;
        d.CurrentSeasonId = () => season;
        d.RefreshLeague();
        Assert.That((d.League, d.Rating, d.BestRating, d.Gauge), Is.EqualTo((3, 1500, 1700, 9)), "same season: nothing changes");
        season = 4;
        d.RefreshLeague();
        Assert.That((d.League, d.Rating, d.BestRating, d.Gauge), Is.EqualTo((4, 1000, 1700, 9)), "a new season: the rating goes back to 1000");
        season = 0;
        d.RefreshLeague();
        Assert.That((d.League, d.Rating), Is.EqualTo((0, 1000)), "no season holding now: league 0");
    }

    [Test]
    public void ResetClearsEverything()
    {
        var (d, _, _) = New();
        d.Apply(new PvpRankDuelRegistered());
        d.Apply(new PvpRankDuelOwnRecord(3, 1500, 1700, 9));
        d.Apply(new PvpRankDuelRecords(new[] { new PvpDuelRecord(10, 2, 1) }));
        d.Reset();
        Assert.That((d.State, d.League, d.Rating, d.BestRating, d.Gauge, d.Wins, d.Losses, d.Records.Count),
            Is.EqualTo((0, 0, 1000, 1000, 0, 0, 0, 0)));
    }

    [Test]
    public void WeeklyRewardMaxIsTheRatingsGradesWeeklyRewardMax()
    {
        var (d, _, _) = New();
        Assert.That(d.WeeklyRewardMax(), Is.EqualTo(0), "no table");
        var t = new RankingArenaDataTable(XDocument.Parse(Grades));
        d.Grades = () => t;
        Assert.That(d.WeeklyRewardMax(), Is.EqualTo(100), "1000 is in grade 1");
        d.Apply(new PvpRankDuelOwnRecord(1, 1450, 1450, 0));
        Assert.That(d.WeeklyRewardMax(), Is.EqualTo(500));
        d.Apply(new PvpRankDuelOwnRecord(1, 9999, 9999, 0));
        Assert.That(d.WeeklyRewardMax(), Is.EqualTo(700));
    }

    [Test]
    public void FindRecordGivesTheRowOfAKey()
    {
        var (d, _, _) = New();
        d.Apply(new PvpRankDuelRecords(new[] { new PvpDuelRecord(10, 2, 1), new PvpDuelRecord(20, 0, 4) }));
        Assert.That(d.FindRecord(20), Is.EqualTo(new PvpDuelRecord(20, 0, 4)));
        Assert.That(d.FindRecord(30), Is.Null);
    }

    [Test]
    public void TheSendsAreThrottledPerModeForASecond()
    {
        var (d, sent, at) = New();
        Assert.That(d.SendRegister(), Is.True);
        Assert.That(d.SendRegister(), Is.False, "the same mode inside the second");
        Assert.That(d.SendUnregister(), Is.True, "another mode has its own key");
        at(5999);
        Assert.That(d.SendRegister(), Is.False);
        at(6000);
        Assert.That(d.SendRegister(), Is.True, "a second later");
        Assert.That(sent.Select(Mode), Is.EqualTo(new byte[] { 0xe, 0xf, 0xe }));
    }

    [Test]
    public void RequestCancelMatchNeedsALivingPc()
    {
        var (d, sent, _) = New();
        var notices = new List<int>();
        Assert.That(d.RequestCancelMatch(null, notices.Add), Is.False, "no local PC");
        Assert.That(d.RequestCancelMatch(true, notices.Add), Is.False, "dead");
        Assert.That(notices, Is.EqualTo(new[] { 0x279 }));
        Assert.That(sent, Is.Empty);
        Assert.That(d.RequestCancelMatch(false, notices.Add), Is.True);
        Assert.That(d.RequestCancelMatch(false, notices.Add), Is.True, "true also when the throttle holds the packet back");
        Assert.That(sent.Select(Mode), Is.EqualTo(new byte[] { 0x10 }));
    }

    /// <summary>SeasonData_PvP.xml (SeasonRankType 1) on each data set: every row with dates is taken by RefreshLeague at its own
    /// start, a time before every season gives league 0.</summary>
    [Test, GameData]
    public void RefreshLeagueTakesEverySeasonOfTheData()
    {
        packs ??= TestData.Packs(DataSets.Dir());
        var seasons = new SeasonDataTable(packs, "PvP");
        TestContext.Out.WriteLine($"{DataSets.Name}: {seasons.Count} PvP seasons: "
            + string.Join(" ", seasons.All.Select(s => $"{s.Id}[{s.LocalStart}..{s.LocalEnd})")));
        Assert.That(seasons.Count, Is.GreaterThan(0), "SeasonData_PvP.xml");
        var (d, _, _) = New();
        long now = 0;
        d.CurrentSeasonId = () => seasons.Current(now, 0)?.Id ?? 0;
        int taken = 0;
        foreach (var s in seasons.All)
        {
            if (s.LocalStart == 0 || s.LocalEnd <= s.LocalStart) continue;
            now = s.LocalStart;
            d.Apply(new PvpRankDuelOwnRecord(d.League, 1500, 1500, 0));
            d.RefreshLeague();
            Assert.That(d.League, Is.EqualTo(seasons.Current(now, 0).Id), $"season {s.Id}");
            taken++;
        }
        Assert.That(taken, Is.GreaterThan(0));
        now = seasons.All.Where(s => s.LocalStart > 0).Min(s => s.LocalStart) - 1;
        d.RefreshLeague();
        Assert.That((d.League, d.Rating), Is.EqualTo((0, 1000)));
    }
}
