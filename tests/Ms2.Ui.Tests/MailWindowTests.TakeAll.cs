using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>"Collect all": the letters of every page, a page's worth in a request, and only what gives without asking.</summary>
public partial class MailWindowTests
{
    static MailInfo[] Many(int n, byte kind = 101, int from = 1) => Enumerable.Range(from, n).Select(i => M(kind, i, 1000 + i, read: 1, meso: 10)).ToArray();

    /// <summary>The server took the letters.</summary>
    static void Took(Box b, IEnumerable<long> ids) { foreach (long id in ids) b.Answer(new MailMessage.CollectedAll(id, b.Now)); }

    /// <summary>The ids of the only request that is out; none when nothing was sent.</summary>
    static long[] Asked(Box b)
    {
        Assert.That(b.Sent, Has.Count.LessThanOrEqualTo(1), "one request at a time");
        Assert.That(b.Sent, Has.All.TypeOf<MailCollectListRequest>());
        long[] ids = b.Sent.Cast<MailCollectListRequest>().SelectMany(r => r.Ids).ToArray();
        b.Sent.Clear();
        return ids;
    }

    [Test, GameData]
    public void AllPagesAndBothTabsAreTakenAPageAtATime()
    {
        var b = new Box(phone, Many(31).Concat(Many(3, 1, 101)).ToArray());
        Assert.That(b.W.TakeAllEnabled, Is.True);
        b.W.PickTakeAll();
        b.W.PickTakeAll();
        var all = new List<long>();
        var sizes = new List<int>();
        while (Asked(b) is { Length: > 0 } ids)
        {
            sizes.Add(ids.Length);
            all.AddRange(ids);
            Assert.That((b.W.Waiting, b.W.TakeAllEnabled, b.C.TakingAll), Is.EqualTo((true, false, true)));
            Took(b, ids.SkipLast(1));
            b.C.Process();
            Assert.That(Asked(b), Is.Empty, "the next only after the whole answer");
            Took(b, ids.TakeLast(1));
        }
        Assert.That(sizes, Is.EqualTo(new[] { 14, 14, 6 }));
        Assert.That(all, Is.Unique);
        Assert.That(all, Is.EquivalentTo(Enumerable.Range(1, 31).Concat(Enumerable.Range(101, 3)).Select(i => (long)i)));
        Assert.That((b.W.Waiting, b.W.AnyToTake, b.C.TakingAll), Is.EqualTo((false, false, false)));
        Assert.That(b.Boxes, Is.Empty);
    }

    /// <summary>Whatever stands in the box, a request names no offer, no invitation, no unknown kind, nothing over and nothing empty.</summary>
    [Test, GameData]
    public void OnlyLettersThatGiveAreInARequest()
    {
        MailInfo Offer(MailInfo m) { m.Ads[0] = new MailAd(20000004, 1, 1, 1, 0, 100, 90); m.AdEnd = 90_000; return m; }
        var bad = With(M(101, 9, 9, read: 1), 0, 1);
        bad.Attachments[1].Amount = 0;
        var taken = M(101, 10, 10, read: 1, meso: 5);
        taken.Meso.Claim = 7;
        MailInfo Short(long id, Action<MailInfo> set) { var m = With(M(101, id, id, read: 1), 0); set(m); return m; }
        MailInfo[] stay =
        [
            Offer(M(200, 1, 1, read: 1)), Offer(With(M(200, 2, 2, read: 1, meso: 5), 0)), Offer(With(M(101, 3, 3, read: 1, meso: 5), 0)),     // offers
            With(M(200, 4, 4, read: 1), 0), With(M(0x70, 5, 5, read: 1, meso: 5), 0), With(M(0x71, 6, 6, read: 1), 0), With(M(50, 7, 7, read: 1), 0),
            Short(13, m => m.Meso.Begin = -1), Short(14, m => m.Meret.Begin = -1), Short(15, m => m.RedMeret.Begin = -1),                  // an amount below 0
            Short(16, m => m.Benefits.Add(new MailBenefit { Type = 3, Amount = -1 })),
            With(M(101, 8, 8, expire: 900, read: 1, meso: 5), 0), bad, taken, M(101, 11, 11, read: 1), M(1, 12, 12, read: 1),
        ];
        var b = new Box(phone, stay);
        Assert.That((b.W.AnyToTake, b.W.TakeAllEnabled), Is.EqualTo((false, false)));
        b.W.PickTakeAll();
        b.C.OnCallback("onCollectAll", []);
        Assert.That(Asked(b), Is.Empty);

        long id = 100;
        var give = new byte[] { 1, 2, 3, 101, 102, 103, 104, 106, 0x6f }.Select(k => With(M(k, ++id, id, read: 1), 0)).ToArray();
        b = new Box(phone, stay.Concat(give).ToArray());
        b.W.PickTakeAll();
        Assert.That(Asked(b), Is.EquivalentTo(give.Select(m => m.Id)));
    }

    /// <summary>The bag is full in the middle: what was taken is taken, the rest stays, and nothing more is sent.</summary>
    [Test, GameData]
    public void ARefusalEndsIt()
    {
        var b = new Box(phone, Many(40));
        b.W.PickTakeAll();
        Took(b, Asked(b));
        var second = Asked(b);
        Took(b, second.Take(5));
        b.Answer(new MailMessage.Error(0, 0xb));
        for (int i = 0; i < 3; i++) { b.Ms += MailListController.AnswerMs; b.C.Process(); }
        Assert.That(Asked(b), Is.Empty);
        Assert.That((b.W.Waiting, b.C.TakingAll, b.W.TakeAllEnabled), Is.EqualTo((false, false, true)));
        Assert.That(b.Book.Mails.Count(m => m.HasAttachment()), Is.EqualTo(40 - 14 - 5));
        b.W.PickTakeAll();
        Assert.That(Asked(b), Has.Length.EqualTo(14).And.No.Member(second[0]), "there is room again: the ones that are left");
    }

    [Test, GameData]
    public void NoAnswerAtAllEndsItAndAPartOfOneDoesNot()
    {
        var b = new Box(phone, Many(40));
        b.W.PickTakeAll();
        var first = Asked(b);
        Took(b, first.Take(3));
        b.Ms += MailListController.AnswerMs - 1; b.C.Process();
        Assert.That(Asked(b), Is.Empty);
        b.Ms += 1; b.C.Process();
        var second = Asked(b);
        Assert.That(second, Has.Length.EqualTo(14));
        Assert.That(second.Intersect(first), Is.Empty, "a letter is asked for once");
        b.Ms += MailListController.AnswerMs; b.C.Process();
        Assert.That(Asked(b), Is.Empty);
        Assert.That((b.W.Waiting, b.C.TakingAll, b.W.TakeAllEnabled), Is.EqualTo((false, false, true)));
        Took(b, second);
        Assert.That(Asked(b), Is.Empty, "the answer that came late");
    }

    /// <summary>What a letter is counts when it is asked for, not when the button was pressed: one that meanwhile ran out, was taken from or
    /// came again as something else stays out.</summary>
    [Test, GameData]
    public void ALetterThatChangedMeanwhileStays()
    {
        var letters = Many(20);
        letters[0].ExpireTime = 1500;
        var b = new Box(phone, letters);
        b.W.PickTakeAll();
        var first = Asked(b);
        Assert.That(first, Has.Length.EqualTo(14).And.No.Member(1L).And.No.Member(2L).And.No.Member(3L).And.No.Member(4L));
        var again = Many(20);
        again[0].ExpireTime = 1500;
        again[1] = M(200, 2, 1002, read: 1, meso: 10);      // an offer
        again[2] = M(0x70, 3, 1003, read: 1, meso: 10);     // an invitation
        b.Answer(new MailMessage.Clear());
        b.Answer(new MailMessage.Listed(again));
        b.Answer(new MailMessage.EndList());
        b.Answer(new MailMessage.CollectedAll(4, b.Now));
        b.Now = 1501;
        Took(b, first);
        Assert.That(Asked(b), Is.EquivalentTo(new[] { 5L, 6L }));
    }

    /// <summary>A server that takes long for a request is not asked for more while parts of the answer still come.</summary>
    [Test, GameData]
    public void ASlowServerIsWaitedFor()
    {
        var b = new Box(phone, Many(40));
        b.W.PickTakeAll();
        var first = Asked(b);
        foreach (long id in first)
        {
            b.Ms += MailListController.AnswerMs - 1; b.C.Process();
            Assert.That(Asked(b), Is.Empty, "it is still at the first request");
            Took(b, [id]);
        }
        var second = Asked(b);
        Assert.That(second, Has.Length.EqualTo(14));
        // what comes twice, and what comes about other letters, is no sign of it
        b.Ms += MailListController.AnswerMs - 1;
        Took(b, first.Append(40));
        b.Ms += 1; b.C.Process();
        Assert.That((Asked(b).Length, b.C.TakingAll), Is.EqualTo((0, false)));
    }

    /// <summary>One letter whose things come one by one is a part of an answer, too.</summary>
    [Test, GameData]
    public void ALetterIsTakenPartByPart()
    {
        var b = new Box(phone, Many(20).Prepend(With(M(101, 50, 9000, read: 1, meso: 5), 0, 1, 2)).ToArray());
        b.W.PickTakeAll();
        var first = Asked(b);
        Assert.That(first, Does.Contain(50L));
        for (int slot = 0; slot < 3; slot++)
        {
            b.Ms += MailListController.AnswerMs - 1; b.C.Process();
            b.Answer(new MailMessage.Collected(50, true, slot, b.Now));
        }
        Assert.That((Asked(b).Length, b.C.TakingAll), Is.EqualTo((0, true)));
        Took(b, first);
        Assert.That(Asked(b), Has.Length.EqualTo(7));
    }

    /// <summary>The money limit: the letter's money stays, the server says so once, and nothing more is sent.</summary>
    [Test, GameData]
    public void TheMoneyLimitEndsIt()
    {
        var b = new Box(phone, Many(40));
        var notices = new List<string>();
        b.Book.Notice += (text, _, _) => notices.Add(text);
        b.W.PickTakeAll();
        var first = Asked(b);
        Took(b, first.Take(2));
        b.Answer(new MailMessage.Error(19, 255));
        for (int i = 0; i < 3; i++) { b.Ms += MailListController.AnswerMs; b.C.Process(); }
        Assert.That(Asked(b), Is.Empty);
        Assert.That(notices, Has.Count.EqualTo(1));
        Assert.That((b.W.Waiting, b.C.TakingAll, b.W.TakeAllEnabled), Is.EqualTo((false, false, true)));
        Assert.That(b.Book.Mails.Count(m => m.Meso.IsUnclaimed), Is.EqualTo(38));
    }

    /// <summary>A letter opened while its own taking is on its way: the server has read it already and says so, which ends nothing.</summary>
    [Test, GameData]
    public void OpeningALetterMeanwhileDoesNotEndIt()
    {
        var letters = Many(20);
        foreach (var m in letters) m.ReadTime = 0;
        var b = new Box(phone, letters);
        b.W.PickTakeAll();
        var first = Asked(b);
        b.Pick(first[0]);
        Assert.That(b.Sent.OfType<MailReadRequest>().Select(r => r.Id), Is.EqualTo(new[] { first[0] }));
        b.Sent.Clear();
        b.Answer(new MailMessage.Error(2, 0x10));
        Assert.That((b.C.TakingAll, b.W.Waiting), Is.EqualTo((true, true)));
        Took(b, first);
        Assert.That(Asked(b), Has.Length.EqualTo(6));
    }

    /// <summary>The connection goes in the middle, also in the middle of a list: nothing more is sent, and the next box is as new.</summary>
    [Test, GameData]
    public void ALostConnectionEndsIt([Values] bool inAList)
    {
        var b = new Box(phone, Many(40));
        b.W.PickTakeAll();
        Assert.That(Asked(b), Has.Length.EqualTo(14));
        if (inAList) { b.Answer(new MailMessage.Clear()); b.Answer(new MailMessage.Listed(Many(5))); }
        b.Book.Clear();
        b.C.Process();
        Assert.That((Asked(b).Length, b.C.TakingAll, b.W.Waiting), Is.EqualTo((0, false, false)));
        b.W.PickTakeAll();
        Assert.That(b.Sent, Is.Empty, "there is nothing to take from");

        b.Answer(new MailMessage.Listed(Many(20)));
        b.C.RefreshMailList();
        b.Sent.Clear();
        b.W.PickTakeAll();
        Took(b, Asked(b));
        Assert.That(Asked(b), Has.Length.EqualTo(6));
    }

    /// <summary>The frames in which an answer is awaited make nothing.</summary>
    [Test, GameData]
    public void WaitingMakesNothing([Values] bool all)
    {
        var b = new Box(phone, Many(40).Select(m => { m.Benefits.Add(new MailBenefit { Type = 3 }); return m; }).ToArray());
        if (all) b.W.PickTakeAll(); else { b.Pick(40); b.W.PickAct(); }
        Assert.That(b.W.Waiting, Is.True);
        void Frames(int n) { for (int i = 0; i < n; i++) b.C.Process(); }
        Frames(200);
        long least = long.MaxValue;
        for (int k = 0; k < 5; k++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Frames(100);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.That(b.W.Waiting, Is.True);
        Assert.That(least, Is.Zero);
    }

    [Test, GameData]
    public void TheClosedWindowSendsNoMore()
    {
        var b = new Box(phone, Many(40));
        b.W.PickTakeAll();
        var first = Asked(b);
        b.C.Close();
        Took(b, first);
        Assert.That((Asked(b).Length, b.C.TakingAll), Is.EqualTo((0, false)));

        b = new Box(phone, Many(40));
        b.W.PickTakeAll();
        first = Asked(b);
        b.Host.Unload();
        foreach (long id in first) b.Book.Apply(new MailMessage.CollectedAll(id, b.Now), false, b.Now);
        b.Open(phone);
        b.C.Process();
        Assert.That((Asked(b).Length, b.C.TakingAll, b.W.TakeAllEnabled), Is.EqualTo((0, false, true)));
    }

    /// <summary>The server sends the list anew while a request is out: letters that are not there yet were not taken.</summary>
    [Test, GameData]
    public void AListOnItsWayIsNoAnswer()
    {
        var letters = Many(20);
        var b = new Box(phone, letters);
        b.W.PickTakeAll();
        var first = Asked(b);
        b.Answer(new MailMessage.Clear());
        b.Answer(new MailMessage.Listed(letters.Take(3).ToArray()));
        Assert.That(b.Sent.OfType<MailCollectListRequest>(), Is.Empty);
        b.Answer(new MailMessage.Listed(letters.Skip(3).ToArray()));
        b.Answer(new MailMessage.EndList());
        Assert.That(b.Sent.OfType<MailCollectListRequest>(), Is.Empty);
        b.Sent.Clear();
        Took(b, first);
        Assert.That(Asked(b), Has.Length.EqualTo(6));
    }

    /// <summary>Another window in its place, as after a change of the layout, goes on with it.</summary>
    [Test, GameData]
    public void AnotherWindowGoesOnWithIt()
    {
        var b = new Box(phone, Many(20));
        b.W.PickTakeAll();
        var first = Asked(b);
        var was = b.C.Shown;
        b.Host.Unload();
        b.Open(!phone);
        b.C.ShowAgain(was);
        Assert.That((b.W.Waiting, b.W.AnyToTake, b.W.TakeAllEnabled), Is.EqualTo((true, true, false)));
        Took(b, first);
        Assert.That(Asked(b), Has.Length.EqualTo(6).And.Not.SubsetOf(first));
    }

    /// <summary>It waits for the answer to another request, and an answer to the window a letter is written in does not end it.</summary>
    [Test, GameData]
    public void OneRequestAtATime()
    {
        var b = new Box(phone, Many(20));
        b.Pick(20);
        b.W.PickAct();
        Assert.That(b.Take(), Has.Length.EqualTo(1));
        Assert.That(b.W.TakeAllEnabled, Is.False);
        b.C.OnCallback("onCollectAll", []);
        Assert.That(b.Take(), Is.EqualTo(Nothing));
        Took(b, [20]);
        b.W.PickTakeAll();
        Assert.That(Asked(b), Has.Length.EqualTo(14).And.No.Member(20L));
        b.W.PickAct();
        Assert.That(b.Take(), Is.EqualTo(Nothing));
        b.Answer(new MailMessage.Error(0, 0xc));
        Assert.That(b.C.TakingAll, Is.True);
    }

    /// <summary>The last letter with something in it runs out while the window is open: the button goes gray by itself.</summary>
    [Test, GameData]
    public void NothingIsLeftWhenTheLastOneIsOver()
    {
        var b = new Box(phone, M(101, 1, 5, expire: 1010, read: 1, meso: 5), M(101, 2, 6, read: 1));
        Assert.That(b.W.TakeAllEnabled, Is.True);
        b.Now = 1011; b.Ms = 11_000;
        b.C.Process();
        Assert.That(b.W.TakeAllEnabled, Is.False);
    }
}
