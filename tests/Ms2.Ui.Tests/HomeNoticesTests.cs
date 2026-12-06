using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>HomeInvite's box and answer, PlayerHost's lines and HomeAction's notices (OnHomeInvite, FUN_141740280,
/// FUN_14173b5a0, OnHomeAction), and HomeBlockManager::OnPacket (homeblockmanager.cpp).</summary>
public class HomeNoticesTests
{
    sealed class Env
    {
        public readonly List<IOutPacket> Sent = new();
        public readonly List<(string, int)> Notices = new(), Lines = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<long> Visits = new();
        public bool Refuse, Blind, Blocked;
        public HomeNotices N;

        public Env()
        {
            N = new HomeNotices
            {
                Common = id => id == 0x2b8 ? "left {0}" : "c" + id.ToString("x") + ":{0}",
                CommonByKey = k => k + ":{0}|{1}",
                ItemName = id => "i" + id,
                MapName = id => "m" + id,
                StringIdText = t => t.Text,
                Notice = (t, type) => Notices.Add((t, type)),
                ChatLine = (t, k) => Lines.Add((t, k)),
                RefuseInvite = () => Refuse,
                IsBlindBlocked = _ => Blind,
                IsBlockedBuddy = (_, _) => Blocked,
                VisitHome = Visits.Add,
                Send = Sent.Add,
                ShowBox = Boxes.Add,
            };
        }
    }

    static StringIdText Text(string s) => new(false, 0, 0, Array.Empty<string>(), s);

    [Test]
    public void AnInvitationOpensATimedModalessBoxWithTheAccountAndName()
    {
        var e = new Env();
        var box = e.N.Apply(new HomeInvitePacket.Request(77, "Mira"));
        Assert.That(e.Boxes, Is.EqualTo(new[] { box }));
        Assert.That(box.Msg, Is.EqualTo("c87f:Mira"));
        Assert.That((box.Type, box.HasTimer, box.Timer.Sec, box.Timer.ShowFormat, box.Timer.Format), Is.EqualTo((1, true, 0x14, 1, "left {0}")));
        Assert.That((box.Modaless, box.NoInputBlock, box.EnterAllowed), Is.EqualTo((true, true, false)));
        Assert.That(box.Args, Is.EqualTo(new[] { "77", "Mira" }));
        Assert.That(e.Sent, Is.Empty);
    }

    [Test]
    public void RefusedInvitationsAnswerFiveWithoutABox()
    {
        var e = new Env { Refuse = true };
        Assert.That(e.N.Apply(new HomeInvitePacket.Request(77, "Mira")), Is.Null);
        Assert.That(e.Boxes, Is.Empty);
        Assert.That(e.Sent, Is.EqualTo(new IOutPacket[] { new HomeInviteAnswer("Mira", HomeInviteAnswer.Refused) }));
    }

    [Test]
    public void TheBoxAnswersYesWithTheVisitNoAndTimeout()
    {
        var e = new Env();
        var box = e.N.Apply(new HomeInvitePacket.Request(77, "Mira"));
        Assert.That(box.Callback(0, box), Is.True);
        Assert.That(e.Visits, Is.EqualTo(new[] { 77L }));
        Assert.That(box.Callback(1, box), Is.True);
        box.Timer.Button = 1;
        Assert.That(box.Callback(1, box), Is.True);
        Assert.That(e.Sent, Is.EqualTo(new IOutPacket[] {
            new HomeInviteAnswer("Mira", HomeInviteAnswer.Accept),
            new HomeInviteAnswer("Mira", HomeInviteAnswer.Decline),
            new HomeInviteAnswer("Mira", HomeInviteAnswer.TimedOut) }));
        Assert.That(e.Visits, Has.Count.EqualTo(1));
    }

    [Test]
    public void ResultsShowTheirNoticeWithOrWithoutTheName()
    {
        var e = new Env();
        e.N.Apply(new HomeInvitePacket.Result(1, "Mira"));
        e.N.Apply(new HomeInvitePacket.Result(3, "Mira"));
        e.N.Apply(new HomeInvitePacket.Result(8, "Mira"));
        e.N.Apply(new HomeInvitePacket.Other(5));
        Assert.That(e.Notices, Is.EqualTo(new[] { ("c880:Mira", 1), ("c882:{0}", 1) }));
    }

    [Test]
    public void PlayerHostWritesItsChatLinesAsKindEleven()
    {
        var e = new Env();
        e.N.Apply(new PlayerHostPacket.MassiveOpen("Mira", 5));
        e.N.Apply(new PlayerHostPacket.EnvelopeShare(false, 0, 0, 0, "", ""));
        e.N.Apply(new PlayerHostPacket.ExtraReward(false, 9, 3));
        e.N.Apply(new PlayerHostPacket.ExtraReward(true, 3, 9));
        e.N.Apply(new PlayerHostPacket.EnvelopeOpened(1, 2, 3, 4, 5, "Mira"));
        Assert.That(e.Lines.Select(l => l.Item2), Is.All.EqualTo(0x11));
        Assert.That(e.Lines[0].Item1, Is.EqualTo("s_msg_item_open_massive_open_message:Mira|m5"));
        Assert.That(e.Lines[1].Item1, Is.EqualTo("s_special_item_hongbao_cantget:{0}|{1}"));
        Assert.That(e.Lines[2].Item1, Is.EqualTo("s_msg_item_open_massive_extra_reward_clear:3|6"));
        Assert.That(e.Lines[3].Item1, Is.EqualTo("s_special_item_hongbao_create:Mira|i1"));
        Assert.That(e.Lines[4].Item1, Does.StartWith("s_speical_item_hongbao_announce:Mira|").And.Contain("event:itemSelect,HongBao,2"));
        Assert.That(e.Lines, Has.Count.EqualTo(5));
    }

    [Test]
    public void HomeActionNoticeLineAndBlockedChat()
    {
        var e = new Env();
        e.N.Apply(new HomeActionPacket.Notice(Text("n")));
        e.N.Apply(new HomeActionPacket.FormattedLine(0x10, "a0", "a1", "a2", "a3", 4));
        e.N.Apply(new HomeActionPacket.ChatLine(1, "Mira", 0, Text("hi")));
        e.Blocked = true;
        e.N.Apply(new HomeActionPacket.ChatLine(1, "Mira", 0, Text("dropped")));
        e.Blocked = false; e.Blind = true;
        e.N.Apply(new HomeActionPacket.ChatLine(1, "Mira", 0, Text("dropped")));
        e.N.Apply(new HomeActionPacket.Other(5, -1));
        Assert.That(e.Notices, Is.EqualTo(new[] { ("n", 3) }));
        Assert.That(e.Lines, Is.EqualTo(new[] { ("c10:a1", TalkKind.SystemNotice), ("hi", TalkKind.SystemNotice) }));
    }

    static HomeBlockEntry Entry(long id, string name, string memo = "") => new(id, id * 10, id * 100, name, 50, 1, 10, "", memo);

    sealed class Book
    {
        public readonly HomeBlockBook B = new() { Common = id => "c" + id.ToString("x") + ":{0}" };
        public readonly List<string> Notices = new();
        public readonly List<string> Events = new();
        public readonly List<IOutPacket> Sent = new();
        public Book()
        {
            B.Send = Sent.Add;
            B.Notice += Notices.Add;
            B.Added += id => Events.Add("add " + id);
            B.MemoChanged += id => Events.Add("memo " + id);
            B.Removed += () => Events.Add("remove");
        }
    }

    [Test]
    public void TheListFillsSilentlyInIdOrder()
    {
        var b = new Book();
        b.B.Apply(new HomeBlockPacket.List(new[] { Entry(9, "B"), Entry(3, "A", "m") }));
        Assert.That(b.Notices, Is.Empty);
        Assert.That(b.Events, Is.Empty);
        Assert.That(b.B.Buddies().Select(x => x.Name), Is.EqualTo(new[] { "A", "B" }));
        Assert.That(b.B.FindById(3)?.Memo, Is.EqualTo("m"));
        Assert.That(b.B.FindByCharacterId(900)?.Name, Is.EqualTo("B"));
    }

    [Test]
    public void AddMemoRemoveNoticeWithTheName()
    {
        var b = new Book();
        b.B.Apply(new HomeBlockPacket.Added(Entry(3, "A")));
        b.B.Apply(new HomeBlockPacket.MemoChanged(3, "new"));
        b.B.Apply(new HomeBlockPacket.MemoChanged(4, "unknown"));
        b.B.Apply(new HomeBlockPacket.MemoChanged(0, "zero"));
        Assert.That(b.B.FindById(3).Memo, Is.EqualTo("new"));
        b.B.Apply(new HomeBlockPacket.Removed(4));
        b.B.Apply(new HomeBlockPacket.Removed(3));
        Assert.That(b.Notices, Is.EqualTo(new[] { "cd57:A", "cd59:A", "cd58:A" }));
        Assert.That(b.Events, Is.EqualTo(new[] { "add 3", "memo 3", "remove" }));
        Assert.That(b.B.Count, Is.Zero);
    }

    [Test]
    public void ResultsMapToTheirCommonStrings()
    {
        var b = new Book();
        b.B.Apply(new HomeBlockPacket.Result(0));
        b.B.Apply(new HomeBlockPacket.Result(6));
        b.B.Apply(new HomeBlockPacket.Result(7));
        b.B.Apply(new HomeBlockPacket.Result(-1));
        Assert.That(b.Notices, Is.EqualTo(new[] { "cd5a:{0}", "cd60:{0}" }));
    }

    [Test]
    public void RequestsSendTheClientModes()
    {
        var b = new Book();
        b.B.RequestAdd(5, "m");
        b.B.RequestMemo(5, "n");
        b.B.RequestRemove(5);
        Assert.That(b.Sent, Is.EqualTo(new IOutPacket[] { HomeBlockRequest.Add(5, "m"), HomeBlockRequest.EditMemo(5, "n"), HomeBlockRequest.Remove(5) }));
    }
}
