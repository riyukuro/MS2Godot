using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>MentoringDataTable::Load (mentoringdatatable.cpp:56): Table/MentoringConfig.xml, the attend reward coins, the daily
/// coin caps of the mentor and the mentee, the mentor reward coin and the icon flag.</summary>
public class MentoringConfigTests
{
    static MentoringConfig Parse(string xml) => MentoringConfig.Read(System.Xml.Linq.XDocument.Parse(xml));

    [Test]
    public void TheConfigReadsEveryField()
    {
        var c = Parse("<ms2><MentoringConfig maxMentorDailyRewardCoin='30' maxMenteeDailyRewardCoin='12' isShowIcon='false'>" +
            "<AttendReward><RewardCoin v='1'/><RewardCoin v='2'/><RewardCoin v='4'/></AttendReward><MentorReward coin='5'/></MentoringConfig></ms2>");
        Assert.That(c.AttendRewardCoins, Is.EqualTo(new uint[] { 1, 2, 4 }));
        Assert.That((c.MaxMentorDailyRewardCoin, c.MaxMenteeDailyRewardCoin, c.MentorRewardCoin, c.ShowIcon), Is.EqualTo((30u, 12u, 5u, false)));
    }

    [Test]
    public void AMissingElementOrAttributeKeepsTheConstructorsValues()
    {
        var c = Parse("<ms2><MentoringConfig/></ms2>");
        Assert.That(c.AttendRewardCoins, Is.Empty);
        Assert.That((c.MaxMentorDailyRewardCoin, c.MaxMenteeDailyRewardCoin, c.MentorRewardCoin, c.ShowIcon), Is.EqualTo((0u, 0u, 0u, true)), "isShowIcon starts true (mentoringdatatable.cpp:37)");
        Assert.That(MentoringConfig.Read(null).ShowIcon, Is.True);
        Assert.That(Parse("<other/>").AttendRewardCoins, Is.Empty);
    }

    [Test]
    public void TheAttendRewardCoinClampsTheDayIntoTheList()
    {
        var c = Parse("<ms2><MentoringConfig><AttendReward><RewardCoin v='1'/><RewardCoin v='2'/><RewardCoin v='4'/></AttendReward></MentoringConfig></ms2>");
        Assert.That(new short[] { -3, 0, 1, 2, 3, 99 }.Select(c.GetAttendRewardCoin), Is.EqualTo(new uint[] { 1, 1, 2, 4, 4, 4 }));
        Assert.That(Parse("<ms2><MentoringConfig/></ms2>").GetAttendRewardCoin(1), Is.EqualTo(0), "no coins: 0");
    }

    [Test]
    public void TheRewardableCoinIsWhatIsLeftOfTheDailyCap()
    {
        var c = Parse("<ms2><MentoringConfig maxMentorDailyRewardCoin='30' maxMenteeDailyRewardCoin='12'/></ms2>");
        Assert.That(c.GetRewardableCoin(5, 0, false), Is.EqualTo(5));
        Assert.That(c.GetRewardableCoin(5, 28, false), Is.EqualTo(2), "min(coin, cap - today)");
        Assert.That(c.GetRewardableCoin(5, 30, false), Is.EqualTo(0));
        Assert.That(c.GetRewardableCoin(5, 99, false), Is.EqualTo(0), "past the cap");
        Assert.That(c.GetRewardableCoin(20, 0, true), Is.EqualTo(12), "the mentee's cap");
    }

    /// <summary>On the restore and the GMS2 data: the table is read, its lists and caps are filled and the icon flag is the one
    /// GameTables.MentoringShowIcon carries.</summary>
    [TestCase("MS2_DATA")]
    [TestCase("MS2_GMS2_DATA")]
    public void TheDataSetsConfigIsRead(string variable)
    {
        var data = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(data)) Assert.Ignore(variable + " not set");
        var t = GameTables.Shared(Ms2.Ui.Tests.TestData.Packs(data), "en");
        var c = t.Mentoring;
        TestContext.Out.WriteLine($"{variable}: coins [{string.Join(",", c.AttendRewardCoins)}] mentor cap {c.MaxMentorDailyRewardCoin} mentee cap {c.MaxMenteeDailyRewardCoin} mentor coin {c.MentorRewardCoin} icon {c.ShowIcon}");
        Assert.That(c.AttendRewardCoins, Is.EqualTo(new uint[] { 100, 200, 300 }));
        Assert.That((c.MaxMentorDailyRewardCoin, c.MaxMenteeDailyRewardCoin, c.MentorRewardCoin), Is.EqualTo((400u, 1500u, 1000u)));
        Assert.That(t.MentoringShowIcon, Is.EqualTo(c.ShowIcon));
    }
}
