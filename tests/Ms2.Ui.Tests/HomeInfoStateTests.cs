using Ms2.Net;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The home info state: the cube map service's balance and helper set (cubemapinformationservice_3.cpp:1123-1129,
/// :1208-1233, reset :5541-5543), the owner rename, the own vote time, the bank / doctor cooldowns
/// (uihomeinfodialog.cpp:793-821, uiinventorydialog.cpp:1275-1281) and IsNotRecentDayChange (timeutil.cpp:344).</summary>
[NonParallelizable]   // MsTime's zone is process-wide
public class HomeInfoStateTests
{
    [Test]
    public void BalanceAndHelpersComeFromTheServerAndTheResetClearsThem()
    {
        var c = new CubeMapInfo();
        c.SetBalance(1200, 30);
        c.AddHelper(9); c.AddHelper(3); c.AddHelper(9);
        Assert.That((c.BalanceMeso, c.BalanceMerat), Is.EqualTo((1200L, 30L)));
        Assert.That(c.Helpers, Is.EqualTo(new long[] { 3, 9 }));          // a set, in id order
        Assert.That((c.IsHelper(3), c.IsHelper(4)), Is.EqualTo((true, false)));
        c.RemoveHelper(3); c.RemoveHelper(77);                              // an unknown id changes nothing
        Assert.That(c.Helpers, Is.EqualTo(new long[] { 9 }));
        c.SetName("Home"); c.SetMessage("Hi"); c.SetArchitectScores(4, 12);
        Assert.That((c.Name, c.Message, c.CurrentArchitectScore, c.ArchitectScore), Is.EqualTo(("Home", "Hi", 4, 12)));
        c.Reset();
        Assert.That((c.BalanceMeso, c.BalanceMerat, c.Helpers.Count, c.Name, c.Message), Is.EqualTo((0L, 0L, 0, "", "")));
    }

    [Test]
    public void OwnerRenameNeedsAKnownPair()
    {
        var p = new CubePlots();
        p.Apply(new LoadCubesPlots(LoadCubesPlots.ModeOwners, [], [new LoadCubesPlots.PlotOwner(5, 1, "Old", 77)], []));
        p.SetOwnerName(5, 1, "New");
        p.SetOwnerName(5, 2, "Nobody");
        Assert.That((p.FindOwner(5, 1).Name, p.FindOwner(5, 2)), Is.EqualTo(("New", (CubePlots.Owner)null)));
    }

    [Test]
    public void OnlyTheOwnAccountsVoteMovesTheVoteTime()
    {
        var h = new HousingState();
        h.Apply(new ResponseCubeHomeVote(0, 41, 500), 42);
        Assert.That(h.VoteTime, Is.EqualTo(0));
        h.Apply(new ResponseCubeHomeVote(0, 42, 500), 42);
        Assert.That(h.VoteTime, Is.EqualTo(500));
        h.Apply(new ResponseCubeHomeVote(5, 42, 0), 42);                    // a refusal changes nothing
        Assert.That(h.VoteTime, Is.EqualTo(500));
    }

    [Test]
    public void TheEntrysHomeCommandSetsTheOwnVoteTime()
    {
        var h = new HousingState();
        h.Apply(new HomeCommandVoteTime(0, 41, 500), 42);
        Assert.That(h.VoteTime, Is.EqualTo(0));
        h.Apply(new HomeCommandVoteTime(0, 42, 500), 42);
        Assert.That(h.VoteTime, Is.EqualTo(500));
        h.Apply(new HomeCommandVoteTime(2, 42, 900), 42);
        Assert.That(h.VoteTime, Is.EqualTo(900));
        h.Apply((HomeCommandVoteTime)null, 42);
        Assert.That(h.VoteTime, Is.EqualTo(900));
    }

    [Test]
    public void CooldownsCountFromTheServersTime()
    {
        var c = new HomeCooldowns();
        Assert.That((c.BankRemainingMs(1000), c.DoctorRemainingMs(1000)), Is.EqualTo((0u, 0u)));   // never used
        c.Seed(1000, 990);
        Assert.That(c.BankRemainingMs(1000), Is.EqualTo(30000u));
        Assert.That(c.BankRemainingMs(1012), Is.EqualTo(18000u));
        Assert.That(c.BankRemainingMs(1030), Is.EqualTo(0u));                // elapsed == limit: (30 - 30) * 1000
        Assert.That(c.BankRemainingMs(1031), Is.EqualTo(0u));
        Assert.That(c.DoctorRemainingMs(1000), Is.EqualTo(20000u));
        Assert.That(c.BankRemainingMs(995), Is.EqualTo(35000u));             // a time ahead of the server's, as the client
        c.DoctorCooltimeMs = 60000; c.SetDoctor(2000);
        Assert.That(c.DoctorRemainingMs(2010), Is.EqualTo(50000u));
        c.SetBank(0);
        Assert.That(c.BankRemainingMs(5000), Is.EqualTo(0u));
    }

    [Test]
    public void TheInventoryBankButtonHasItsOwnCheck()
    {
        var c = new HomeCooldowns();
        Assert.That(c.InventoryBankRefusalSeconds(1_700_000_000), Is.Null);   // 0 is long ago
        c.SetBank(1000);
        Assert.That(c.InventoryBankRefusalSeconds(1010), Is.EqualTo(20));
        Assert.That(c.InventoryBankRefusalSeconds(1030), Is.Null);           // elapsed < cooltime, not <=
    }

    [Test]
    public void IsNotRecentDayChangeUsesTheServersDay()
    {
        var saved = MsTime.Save();
        try
        {
            MsTime.SetTimeZone(0, 0);
            long noon = 1_700_000_000 - 1_700_000_000 % 86400 + 43200;
            Assert.That(MsTime.IsNotRecentDayChange(0, noon), Is.EqualTo(1));
            Assert.That(MsTime.IsNotRecentDayChange(noon, noon), Is.EqualTo(0));
            Assert.That(MsTime.IsNotRecentDayChange(noon - 3600, noon), Is.EqualTo(0));      // the same day
            Assert.That(MsTime.IsNotRecentDayChange(noon - 43201, noon), Is.EqualTo(1));     // yesterday
            Assert.That(MsTime.IsNotRecentDayChange(noon - 90000, noon), Is.EqualTo(1));
            MsTime.SetTimeZone(-43200, 0);                                                   // UTC+12: both in the next day
            Assert.That(MsTime.IsNotRecentDayChange(noon - 3600, noon), Is.EqualTo(1));
        }
        finally { MsTime.Restore(saved); }
    }
}
