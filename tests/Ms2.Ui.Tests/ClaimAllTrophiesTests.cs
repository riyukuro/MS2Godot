using Ms2.Quest;
using Ms2.Net;
using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The trophy window's take-everything button of an extended server: which trophies it asks for, its 500 ms gap, and that a stock server has none.</summary>
public class ClaimAllTrophiesTests
{
    static AchieveData D(int id, int type)
    {
        var grades = new Dictionary<int, AchieveGrade> { [1] = new(1, new QuestCondition { Type = 1 }, new AchieveReward { Type = 1 }) };
        return new(id, type, 1, 1, new Dictionary<int, int> { [1] = 41 }) { MaxGrade = 1, Grades = grades };
    }

    // done and waiting (state 3), or still in progress (state 2)
    static (int, int, AchieveProgress) Row(int id, byte state) => (id, 1, new(state, 0, 1, 1, false, 1, new Dictionary<int, long> { [1] = 1 }));

    static ExtendedFeatures Server(bool? extended) => new() { Connected = () => extended, LoggedIn = () => extended == true, Data = _ => true };

    /// <summary>Four trophies of type 2 (ids 21100004 down to 21100001: three done, one open), one of type 8 done.</summary>
    static (AchieveController C, List<IOutPacket> Sent) Make()
    {
        var (book, c) = AchieveDialogTests.Make(D(21100003, 2), D(21100001, 2), D(21100002, 2), D(21100004, 2), D(81100009, 8));
        book.Apply(new AchieveMessage.Rows(new[] { Row(21100003, 3), Row(21100001, 3), Row(21100002, 3), Row(21100004, 2), Row(81100009, 3) }));
        var sent = new List<IOutPacket>();
        c.Send = sent.Add;
        return (c, sent);
    }

    [Test]
    public void ItAsksForEveryWaitingRewardInIdOrderAndLeavesKind8Out()
    {
        var (c, sent) = Make();
        var many = ClaimAllTrophies.Attach(c, Server(true));
        Assert.That(c.Many, Is.Not.Null);
        Assert.That(c.Many.Ready(), Is.True);
        Assert.That(many.Press(), Is.True);
        var p = sent.Single() as TrophyClaimAll;
        Assert.That(p.Ids, Is.EqualTo(new[] { 21100001, 21100002, 21100003 }));
        Assert.That(c.Many.Ready(), Is.False, "each is out until its answer");
    }

    [Test]
    public void AGapOf500MillisecondsHoldsTheNextSend()
    {
        var (c, sent) = Make();
        long now = 10_000;
        var many = ClaimAllTrophies.Attach(c, Server(true));
        many.Now = () => now;
        Assert.That(many.Press(), Is.True);
        c.claims.End(21100001);   // one answer came, a reward is waiting again
        now += TrophyClaimAll.GapMs - 1;
        Assert.That(many.Press(), Is.False);
        Assert.That(sent, Has.Count.EqualTo(1));
        now += 1;
        Assert.That(many.Press(), Is.True);
        Assert.That(((TrophyClaimAll) sent[1]).Ids, Is.EqualTo(new[] { 21100001 }), "only what no request is out for");
    }

    [Test]
    public void AtMost4096AreAskedFor()
    {
        var data = Enumerable.Range(0, TrophyClaimAll.Most + 10).Select(i => D(21000000 + i, 2)).ToArray();
        var (book, c) = AchieveDialogTests.Make(data);
        book.Apply(new AchieveMessage.Rows(data.Select(d => Row(d.Id, 3)).ToArray()));
        var sent = new List<IOutPacket>();
        c.Send = sent.Add;
        Assert.That(ClaimAllTrophies.Attach(c, Server(true)).Press(), Is.True);
        Assert.That(((TrophyClaimAll) sent.Single()).Ids, Has.Length.EqualTo(TrophyClaimAll.Most));
    }

    [Test]
    public void ADeadPlayerOrNoPlayerSendsNothing([Values] bool dead)
    {
        var (c, sent) = Make();
        c.HasPlayer = () => dead;
        c.LocalPlayerDead = () => dead;
        int notices = 0;
        c.SystemNotice += _ => notices++;
        Assert.That(ClaimAllTrophies.Attach(c, Server(true)).Press(), Is.False);
        Assert.That((sent.Count, notices, c.AnyRewardWaiting(ClaimAllTrophies.LeftOut)), Is.EqualTo((0, dead ? 1 : 0, true)), "nothing is out");
    }

    /// <summary>On every other server, and with none, the window has no button and a press sends nothing.</summary>
    [Test]
    public void AStockServerHasNoButtonAndSendsNothing([Values(false, null)] bool? extended)
    {
        var (c, sent) = Make();
        var many = ClaimAllTrophies.Attach(c, Server(extended));
        Assert.That(c.Many, Is.Null);
        Assert.That(many.Ready(), Is.False);
        Assert.That(many.Press(), Is.False);
        Assert.That(sent, Is.Empty);
    }

    [Test]
    public void LeavingForAStockServerTakesTheButtonAway()
    {
        var (c, sent) = Make();
        bool? extended = true;
        var features = new ExtendedFeatures { Connected = () => extended, LoggedIn = () => extended == true, Data = _ => true };
        var many = ClaimAllTrophies.Attach(c, features);
        extended = false;
        Assert.That(many.Press(), Is.False, "a button that was handed out before the change");
        Assert.That(sent, Is.Empty);
        Assert.That(ClaimAllTrophies.Attach(c, features), Is.Not.Null);
        Assert.That(c.Many, Is.Null);
    }

    /// <summary>One attached button follows the connection: an open window loses it, and gets it back, without being made again.</summary>
    [Test]
    public void TheButtonGoesAndComesWithTheConnection()
    {
        var (c, _) = Make();
        bool? extended = false;
        ClaimAllTrophies.Attach(c, new() { Connected = () => extended, LoggedIn = () => extended == true, Data = _ => true });
        Assert.That(c.Many, Is.Null);
        extended = true;
        Assert.That(c.Many, Is.Not.Null);
        extended = null;
        Assert.That(c.Many, Is.Null);
    }

    /// <summary>The state of the button is read each frame.</summary>
    [Test]
    public void AskingWhetherAnythingWaitsAllocatesNothing()
    {
        var (c, _) = Make();
        ClaimAllTrophies.Attach(c, Server(true));
        for (int i = 0; i < 200; i++) c.Many.Ready();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) c.Many.Ready();
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }
}
