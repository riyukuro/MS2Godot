using Maple2.PacketLib.Tools;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The club book (CClubClientManager / CClubCli, clubcli.cpp): the 28 receive modes of OnClub (@0x140b158c0) on the book, and the
/// checks before each send. Texts are the common string ids (the fake table returns "#id|{0}|{1}|{2}"), so no language's strings.
/// </summary>
public class ClubBookTests
{
    const string Me = "Lead";

    sealed class Rig
    {
        public readonly ClubBook Book = new();
        public readonly List<IOutPacket> Sent = new();
        public readonly List<string> Notices = new();
        public readonly List<(string Text, int Channel)> Chat = new();
        public readonly List<(string Text, Action<int> Answer)> Boxes = new();
        public int Refreshes;

        public Rig()
        {
            Book.Common = id => $"#{id:x}|{{0}}|{{1}}|{{2}}";
            Book.Send = p => Sent.Add(p);
            Book.LocalName = () => Me;
            Book.Notice += t => Notices.Add(t);
            Book.ChatLine += (t, c) => Chat.Add((t, c));
            Book.Box += (t, a) => Boxes.Add((t, a));
            Book.Refresh += () => Refreshes++;
        }

        public bool Apply(byte mode, Action<ClubPacket> f = null)
        {
            var p = new ClubPacket { Mode = mode };
            f?.Invoke(p);
            return Book.Apply(p);
        }

        public string LastChat => Chat[^1].Text;
    }

    static ClubMember Member(long character, string name, bool online = true) => new()
    {
        Type = 2, Offline = (byte) (online ? 0 : 1),
        Info = new ClubMemberProxy { AccountId = character + 1000, CharacterId = character, Name = name },
    };

    static ClubInfo Club(long id, string name, int state, params (long Character, string Name)[] members)
    {
        var c = new ClubInfo { Id = id, Name = name, State = state, LeaderCharacterId = members[0].Character, LeaderName = members[0].Name };
        foreach (var (ch, n) in members) c.AddMember(Member(ch, n));
        c.Leader = c.FindMember(members[0].Name);
        return c;
    }

    static ClubInvite Inv(long id) => new() { InviteId = id, ClubName = "Club", LeaderName = "Boss", InviteeName = Me };

    static Rig Held(int state = 2)
    {
        var r = new Rig();
        r.Book.AddClub(Club(5, "Club", state, (100, Me), (101, "Mate")));
        return r;
    }

    [Test] public void FeatureNameIsClub() => Assert.That(FeatureTable.Names[ClubBook.Feature - 1], Is.EqualTo("Club"));

    [Test] public void FeatureOffAppliesNothing()
    {
        var r = new Rig();
        r.Book.FeatureEnabled = () => false;
        Assert.That(r.Apply(0, p => p.Club = Club(5, "Club", 2, (100, Me))), Is.False);
        Assert.That(r.Book.ClubCount, Is.EqualTo(0));
        Assert.That(r.Book.Apply(null), Is.False);
    }

    [Test] public void ClubAddedGoesInTheBook()
    {
        var r = new Rig();
        Assert.That(r.Apply(0, p => p.Club = Club(5, "Club", 2, (100, Me), (101, "Mate"))), Is.True);
        Assert.That(r.Book.HasClub(5), Is.True);
        Assert.That(r.Book.GetClubName(5), Is.EqualTo("Club"));
        Assert.That(r.Book.GetClubIdByName("Club"), Is.EqualTo(5));
        Assert.That(r.Book.CountOnlineMembers(5), Is.EqualTo(2));
        Assert.That(r.Refreshes, Is.EqualTo(1));
    }

    [Test] public void ClubsAndInvitesShareTheLimitOfThree()
    {
        var r = new Rig();
        r.Book.AddClub(Club(1, "A", 2, (1, "a")));
        r.Book.AddClub(Club(2, "B", 2, (2, "b")));
        r.Book.AddInvite(Inv(9));
        Assert.That(r.Book.IsLimitReached, Is.True);
        r.Apply(0, p => p.Club = Club(3, "C", 2, (3, "c")));
        Assert.That(r.Book.ClubCount, Is.EqualTo(2), "a club at the limit is not added");
        r.Apply(7, p => p.Invite = Inv(10));
        Assert.That(r.Book.InviteCount, Is.EqualTo(1), "an invite at the limit is not added");
        Assert.That(r.Boxes, Is.Empty);
    }

    [Test] public void ClubTakesTenMembersAtMost()
    {
        var c = new ClubInfo { Id = 1, Name = "A" };
        for (int i = 0; i < 12; i++) c.AddMember(Member(i, "m" + i));
        Assert.That(c.MemberCount, Is.EqualTo(ClubInfo.MaxMembers));
    }

    [Test] public void StagedClubWithTheLocalLeaderIsAnsweredAtOnce()
    {
        var r = new Rig();
        r.Apply(2, p => p.Club = Club(5, "Club", 1, (100, Me), (101, "Mate")));
        Assert.That(r.Sent, Is.EqualTo(new object[] { new ClubStagedAnswerRequest(5, 0) }));
        Assert.That(r.Boxes, Is.Empty);
    }

    [Test] public void StagedClubOfAnotherLeaderAsksAndAnswers()
    {
        foreach (var (result, code) in new[] { (0, 0), (1, ClubBook.DeclineCode) })
        {
            var r = new Rig();
            r.Apply(2, p => p.Club = Club(5, "Club", 1, (200, "Boss"), (100, Me)));
            Assert.That(r.Sent, Is.Empty);
            Assert.That(r.Boxes, Has.Count.EqualTo(1));
            Assert.That(r.Boxes[0].Text, Does.StartWith("#345|Boss|Club"));
            r.Boxes[0].Answer(result);
            Assert.That(r.Sent, Is.EqualTo(new object[] { new ClubStagedAnswerRequest(5, code) }));
        }
    }

    [Test] public void StagedAnswerIsOnlyForAStagedClub()
    {
        var r = Held(2);
        Assert.That(r.Book.SendStagedAnswer(5, 0), Is.False);
        Assert.That(r.Book.SendStagedAnswer(99, 0), Is.False);
        Assert.That(r.Sent, Is.Empty);
    }

    [Test] public void StagedClubDropsOnZeroAndErrorsOtherwise()
    {
        var r = Held(1);
        r.Apply(4, p => { p.ClubId = 5; p.Result = 0x0b; });
        Assert.That(r.Book.HasClub(5), Is.True);
        Assert.That(r.Notices, Is.EqualTo(new[] { "#372|{0}|{1}|{2}" }));
        r.Apply(4, p => { p.ClubId = 5; p.Result = 0; });
        Assert.That(r.Book.HasClub(5), Is.False);
    }

    [Test] public void ModeFiveAndTenDropTheClub()
    {
        var r = Held();
        r.Apply(5, p => p.ClubId = 5);
        Assert.That(r.Book.HasClub(5), Is.False);
        r = Held();
        r.Apply(10, p => p.ClubId = 5);
        Assert.That(r.Book.HasClub(5), Is.False);
        Assert.That(r.LastChat, Does.StartWith("#350|Club"));
        Assert.That(r.Chat[^1].Channel, Is.EqualTo(ClubBook.ClubChannel));
        r.Chat.Clear();
        r.Apply(10, p => p.ClubId = 5);
        Assert.That(r.Chat, Is.Empty, "an unknown club says nothing");
    }

    [Test] public void ModeSixTellsWhoWasAsked()
    {
        var r = Held();
        r.Apply(6, p => { p.ClubId = 5; p.Name = "Guest"; });
        Assert.That(r.Chat, Is.EqualTo(new[] { ("#347|Guest|Club|{2}", ClubBook.AskChannel) }));
    }

    [Test] public void InviteIsHeldAndAnswered()
    {
        foreach (var (result, accept) in new[] { (0, true), (1, false) })
        {
            var r = new Rig();
            r.Apply(7, p => p.Invite = Inv(9));
            Assert.That(r.Book.FindInvite(9), Is.Not.Null);
            Assert.That(r.Boxes[0].Text, Does.StartWith("#348|Boss|Club"));
            r.Apply(7, p => p.Invite = Inv(9));
            Assert.That(r.Boxes, Has.Count.EqualTo(1), "an invite already held is not asked again");
            r.Boxes[0].Answer(result);
            Assert.That(r.Sent, Has.Count.EqualTo(1));
            Assert.That(Bytes(r.Sent[0]), Is.EqualTo(Bytes(new ClubInviteAnswerRequest(Inv(9), accept))));
        }
    }

    [Test] public void InviteAnswerNeedsTheHeldInvite()
    {
        var r = new Rig();
        Assert.That(r.Book.SendInviteAnswer(9, true), Is.False);
        Assert.That(r.Sent, Is.Empty);
    }

    [Test] public void InviteResultRemovesTheInviteAndOnlyQuietCodeIsQuiet()
    {
        var r = new Rig();
        r.Book.AddInvite(Inv(9));
        r.Apply(8, p => { p.Invite = Inv(9); p.Result = 0x46; });
        Assert.That(r.Book.InviteCount, Is.EqualTo(0));
        Assert.That(r.Notices, Is.Empty);
        r.Book.AddInvite(Inv(9));
        r.Apply(8, p => { p.Invite = Inv(9); p.Result = 52; });
        Assert.That(r.Book.InviteCount, Is.EqualTo(0));
        Assert.That(r.Notices, Is.EqualTo(new[] { "#378|{0}|{1}|{2}" }));
        r.Apply(8, p => { p.Invite = Inv(9); p.Result = 0; });
        Assert.That(r.Notices, Has.Count.EqualTo(1), "zero is no error");
    }

    [Test] public void ModeNineChatIdsFollowTheCode()
    {
        foreach (var (code, id) in new[] { (2, "#34f"), (3, "#34e"), (1, "#34d"), (0, "#34d") })
        {
            var r = Held();
            r.Apply(9, p => { p.ClubId = 5; p.Name = "Mate"; p.Type = 0; p.Code = (byte) code; });
            Assert.That(r.LastChat, Is.EqualTo($"{id}|Mate|Club|{{2}}"), $"code {code}");
        }
        var q = Held();
        q.Apply(9, p => { p.ClubId = 5; p.Name = "Mate"; p.Type = 1; p.Code = 2; });
        Assert.That(q.Chat, Is.Empty);
        Assert.That(q.Refreshes, Is.EqualTo(1));
        q.Apply(9, p => { p.ClubId = 99; p.Name = "Mate"; });
        Assert.That(q.Chat, Is.Empty, "an unknown club says nothing");
    }

    [Test] public void EstablishedClubZeroesTheMarksAndSays()
    {
        var r = Held(1);
        foreach (var m in r.Book.GetClub(5).Members) m.StagedMark = 4;
        r.Apply(15, p => { p.ClubId = 5; p.Result = 0; p.Name = "Mate"; });
        Assert.That(r.Book.GetClub(5).State, Is.EqualTo(2));
        Assert.That(r.Book.GetClub(5).Members.All(m => m.StagedMark == 0), Is.True);
        Assert.That(r.LastChat, Does.StartWith("#344|Club"));
        Assert.That(r.Book.GetClubIdByName("Club"), Is.EqualTo(5));
    }

    [Test] public void FailedEstablishNamesTheDecliner()
    {
        var r = Held(1);
        r.Apply(15, p => { p.ClubId = 5; p.Result = ClubBook.DeclineCode; p.Name = "Mate"; });
        Assert.That(r.LastChat, Is.EqualTo("#36a|Mate|Club|{2}"));
        r.Apply(15, p => { p.ClubId = 5; p.Result = 3; p.Name = "Mate"; });
        Assert.That(r.LastChat, Is.EqualTo("#369|Club|{1}|{2}"));
        Assert.That(r.Book.GetClub(5).State, Is.EqualTo(1));
    }

    [Test] public void ClubEndsAndOnlyTheDisbandCodeSays()
    {
        var r = Held();
        r.Apply(16, p => { p.ClubId = 5; p.Result = 207; });
        Assert.That(r.Book.HasClub(5), Is.False);
        Assert.That(r.LastChat, Does.StartWith("#346|Club"));
        r = Held();
        r.Apply(16, p => { p.ClubId = 5; p.Result = 1; });
        Assert.That(r.Book.HasClub(5), Is.False);
        Assert.That(r.Chat, Is.Empty);
    }

    [Test] public void MemberJoinsAndAKnownOneIsReadAgain()
    {
        var r = Held();
        var joined = Member(102, "Newbie");
        r.Apply(17, p => { p.ClubId = 5; p.Name = "Mate"; p.Member = joined; });
        Assert.That(r.Book.GetClub(5).MemberCount, Is.EqualTo(3));
        Assert.That(r.LastChat, Does.StartWith("#352|Mate|Newbie|Club"));
        var again = Member(102, "newbie", false);
        r.Chat.Clear();
        r.Apply(17, p => { p.ClubId = 5; p.Name = "Mate"; p.Member = again; });
        Assert.That(r.Book.GetClub(5).MemberCount, Is.EqualTo(3));
        Assert.That(r.Book.GetClub(5).FindMember("Newbie").Offline, Is.EqualTo(1));
    }

    [Test] public void MemberLeavesWithAndWithoutTheClubName()
    {
        var r = Held();
        r.Apply(18, p => { p.ClubId = 5; p.Name = "Mate"; });
        Assert.That(r.Book.GetClub(5).FindMember("Mate"), Is.Null);
        Assert.That(r.LastChat, Is.EqualTo("#351|Mate|Club|{2}"));
        r = Held();
        r.Apply(25, p => { p.ClubId = 5; p.Name = "Mate"; });
        Assert.That(r.Book.GetClub(5).FindMember("Mate"), Is.Null);
        Assert.That(r.LastChat, Is.EqualTo("#351|Mate|{1}|{2}"), "mode 25 formats the name only");
        r.Chat.Clear();
        r.Apply(25, p => { p.ClubId = 5; p.Name = "Mate"; });
        Assert.That(r.Chat, Is.Empty, "an unknown member says nothing");
    }

    [Test] public void LoginAndLogoutFlipTheOnlineMark()
    {
        var r = Held();
        r.Apply(20, p => { p.ClubId = 5; p.Name = "Mate"; p.Time = 777; });
        var m = r.Book.FindMember(5, 101);
        Assert.That((m.IsOnline, m.LastOnlineTime), Is.EqualTo((false, 777L)));
        Assert.That(r.LastChat, Is.EqualTo("#354|Club|Mate|{2}"));
        r.Apply(19, p => { p.ClubId = 5; p.Name = "Mate"; });
        Assert.That(m.IsOnline, Is.True);
        Assert.That(r.LastChat, Is.EqualTo("#353|Club|Mate|{2}"));
        Assert.That(r.Book.CountOnlineMembers(5), Is.EqualTo(2));
    }

    [Test] public void LeaderChangeMovesTheLeaderAndSaysByWho()
    {
        var r = Held();
        r.Apply(21, p => { p.ClubId = 5; p.Name = Me; p.OtherName = "Mate"; p.Flag = 0; });
        var c = r.Book.GetClub(5);
        Assert.That((c.LeaderName, c.LeaderCharacterId, c.Leader.Info.Name), Is.EqualTo(("Mate", 101L, "Mate")));
        Assert.That(r.LastChat, Is.EqualTo("#356|Club|{1}|{2}"), "the local player gave it up");
        r = Held();
        r.Apply(21, p => { p.ClubId = 5; p.Name = Me; p.OtherName = "Mate"; p.Flag = 1; });
        Assert.That(r.Chat, Is.Empty, "a set flag is quiet");
        r = Held();
        r.Apply(21, p => { p.ClubId = 5; p.Name = "Mate"; p.OtherName = Me; });
        Assert.That(r.LastChat, Is.EqualTo("#355|Club|Lead|{2}"));
        r.Apply(21, p => { p.ClubId = 5; p.Name = "Mate"; p.OtherName = "Nobody"; });
        Assert.That(r.Book.GetClub(5).LeaderName, Is.EqualTo(Me), "an unknown new leader changes nothing");
    }

    [Test] public void BuffRenameAndMapUpdate()
    {
        var r = Held();
        r.Apply(22, p => { p.ClubId = 5; p.BuffId = 70; p.BuffLevel = 2; });
        Assert.That((r.Book.GetClub(5).BuffId, r.Book.GetClub(5).BuffLevel), Is.EqualTo((70, 2)));
        Assert.That(r.LastChat, Does.StartWith("#357|Club"));
        r.Apply(26, p => { p.ClubId = 5; p.Name = "Renamed"; p.Time = 1234; });
        Assert.That((r.Book.GetClub(5).Name, r.Book.GetClub(5).NameChangeAvailableTime), Is.EqualTo(("Renamed", 1234L)));
        Assert.That(r.LastChat, Is.EqualTo("#358|Club|Renamed|{2}"));
        r.Apply(23, p => { p.ClubId = 5; p.Name = "Mate"; p.MapId = 2000062; });
        Assert.That(r.Book.FindMember(5, 101).Info.MapId, Is.EqualTo(2000062));
        r.Apply(24, p => { p.ClubId = 5; p.Name = "Mate"; p.Info = new ClubMemberProxy { AccountId = 1101, CharacterId = 101, Name = "Mate", Level = 70 }; });
        Assert.That(r.Book.FindMember(5, 101).Info.Level, Is.EqualTo(70));
    }

    [Test] public void MemberRenameAndSilentRemoval()
    {
        var r = Held();
        r.Apply(27, p => { p.ClubId = 5; p.Name = "Mate"; p.OtherName = "Pal"; });
        Assert.That(r.Book.GetClub(5).FindMember("Mate"), Is.Null);
        Assert.That(r.Book.GetClub(5).FindMember("Pal"), Is.Not.Null);
        r.Apply(28, p => { p.ClubId = 5; p.Name = "Pal"; });
        Assert.That(r.Book.GetClub(5).FindMember("Pal"), Is.Null);
        Assert.That(r.Chat, Is.Empty);
    }

    [Test] public void ModesTheClientReadsAndDropsHaveNoEffect()
    {
        foreach (byte mode in new byte[] { 1, 12, 13, 30 })
        {
            var r = Held();
            Assert.That(r.Apply(mode, p => { p.ClubId = 5; p.Name = "Mate"; p.OtherName = "x"; }), Is.True, $"mode {mode}");
            Assert.That(r.Book.GetClub(5).Name, Is.EqualTo("Club"));
            Assert.That(r.Book.GetClub(5).MemberCount, Is.EqualTo(2));
            Assert.That((r.Chat.Count, r.Notices.Count, r.Boxes.Count, r.Sent.Count, r.Refreshes), Is.EqualTo((0, 0, 0, 0, 0)), $"mode {mode}");
        }
    }

    [Test] public void ErrorModeNamesTheErrorString()
    {
        var r = new Rig();
        r.Apply(29, p => { p.Kind = 1; p.Result = 51; });
        Assert.That(r.Notices, Is.EqualTo(new[] { "#37b|{0}|{1}|{2}" }));
    }

    [Test] public void ErrorStringIdsAreTheClientsTable()
    {
        var table = new Dictionary<int, int>
        {
            [1] = 0x368, [11] = 0x372, [12] = 0x372, [13] = 0x375, [14] = 0x36b, [15] = 0x37d, [51] = 0x37b, [52] = 0x378, [53] = 0x379,
            [54] = 0x36f, [55] = 0x37c, [57] = 0x377, [58] = 0x382, [60] = 0x373, [61] = 0x374, [62] = 0x376, [63] = 0x36d, [72] = 900,
            [67] = 899, [73] = 0x385, [74] = 0x386, [59] = 0x387,
        };
        foreach (var (code, id) in table) Assert.That(ClubBook.ErrorStringId(code), Is.EqualTo(id), $"code {code}");
        Assert.That(ClubBook.ErrorStringId(2), Is.EqualTo(0x37e));
        Assert.That(ClubBook.ErrorStringId(250), Is.EqualTo(0x37e));
    }

    [Test] public void SendsNeedTheClubAndTheLocalName()
    {
        var r = new Rig();
        Assert.That(r.Book.Withdraw(5), Is.False);
        Assert.That(r.Book.Invite(5, "x"), Is.False);
        r = Held();
        Assert.That(r.Book.Withdraw(5), Is.True);
        Assert.That(r.Sent, Is.EqualTo(new object[] { new ClubLeaveRequest(5) }));
        r.Book.LocalName = () => "";
        Assert.That(r.Book.Withdraw(5), Is.False);
    }

    [Test] public void InviteIsForTheLeaderWithRoom()
    {
        var r = Held();
        Assert.That(r.Book.Invite(5, "Guest"), Is.True);
        Assert.That(r.Sent, Is.EqualTo(new object[] { new ClubInviteRequest(5, "Guest") }));
        r.Book.LocalName = () => "Mate";
        Assert.That(r.Book.Invite(5, "Guest"), Is.False, "only the leader invites");
        r = Held();
        var club = r.Book.GetClub(5);
        for (int i = 0; club.MemberCount < ClubInfo.MaxMembers; i++) club.AddMember(Member(500 + i, "f" + i));
        Assert.That(r.Book.Invite(5, "Guest"), Is.False, "a full club invites no one");
        Assert.That(r.Sent, Is.Empty);
    }

    [Test] public void InviteNameCheckFailureIsTold()
    {
        var r = Held();
        r.Book.InviteNameCheck = _ => 10;
        Assert.That(r.Book.Invite(5, "x"), Is.False);
        r.Book.InviteNameCheck = _ => 3;
        Assert.That(r.Book.Invite(5, "x"), Is.False);
        Assert.That(r.Notices, Is.EqualTo(new[] { "#349|{0}|{1}|{2}", "#34a|{0}|{1}|{2}" }));
        Assert.That(r.Sent, Is.Empty);
    }

    [Test] public void ChangeLeaderNeedsTheLeaderAndAnotherName()
    {
        var r = Held();
        Assert.That(r.Book.ChangeLeader(5, "lead"), Is.False, "not to oneself");
        Assert.That(r.Notices, Is.Empty);
        Assert.That(r.Book.ChangeLeader(5, "Mate"), Is.True);
        Assert.That(r.Sent, Is.EqualTo(new object[] { new ClubChangeLeaderRequest(5, "Mate") }));
        r.Book.LocalName = () => "Mate";
        Assert.That(r.Book.ChangeLeader(5, "Lead"), Is.False);
        Assert.That(r.Notices, Is.EqualTo(new[] { "#37b|{0}|{1}|{2}" }));
    }

    [Test] public void BuffChecks()
    {
        var r = Held();
        Assert.That(r.Book.SetBuff(5, 70, 2), Is.True);
        Assert.That(r.Sent, Is.EqualTo(new object[] { new ClubBuffRequest(5, 70, 2) }));
        r.Book.GetClub(5).BuffId = 70; r.Book.GetClub(5).BuffLevel = 2;
        Assert.That(r.Book.SetBuff(5, 70, 2), Is.False, "the buff already set");
        r.Book.BuffKnown = (_, _) => false;
        Assert.That(r.Book.SetBuff(5, 71, 1), Is.False, "a buff the table does not hold");
        Assert.That(r.Book.SetBuff(5, 0, 0), Is.True, "(0, 0) clears it");
        r.Book.LocalName = () => "Mate";
        Assert.That(r.Book.SetBuff(5, 0, 0), Is.False);
        Assert.That(r.Notices, Is.EqualTo(new[] { "#37b|{0}|{1}|{2}" }));
    }

    [Test] public void RenameChecks()
    {
        var r = Held();
        Assert.That(r.Book.Rename(5, ""), Is.False);
        Assert.That(r.Book.Rename(5, "two words"), Is.False);
        Assert.That(r.Book.Rename(5, "club"), Is.False);
        Assert.That(r.Notices, Is.EqualTo(new[] { "#386|{0}|{1}|{2}", "#385|{0}|{1}|{2}" }));
        Assert.That(r.Book.Rename(5, "Fresh"), Is.True);
        Assert.That(r.Sent, Is.EqualTo(new object[] { new ClubRenameRequest(5, "Fresh") }));
        r.Book.LocalName = () => "Mate";
        Assert.That(r.Book.Rename(5, "Other"), Is.False);
        Assert.That(r.Notices[^1], Is.EqualTo("#37b|{0}|{1}|{2}"));
    }

    [Test] public void ClearEmptiesClubsAndInvites()
    {
        var r = Held();
        r.Book.AddInvite(Inv(9));
        r.Book.Clear();
        Assert.That((r.Book.ClubCount, r.Book.InviteCount, r.Book.HasEstablishedClub), Is.EqualTo((0, 0, false)));
    }

    static byte[] Bytes(IOutPacket p)
    {
        var w = new ByteWriter();
        p.Write(w);
        return w.Buffer.AsSpan(0, w.Length).ToArray();
    }
}
