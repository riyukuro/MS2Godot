using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CMentoringManager::OnPacket (mentoringmanager.cpp:255): each of the 15 modes over the bytes the client's readers
/// take (mentor.cpp: CMentor::Read, the result, list, pair mode, id, value, two value, two id and detail payloads), read through
/// <see cref="MentoringPacket"/> with every byte consumed, as the fork's MentorPacket writes them.</summary>
public class MentoringBookTests
{
    sealed class Rig
    {
        public readonly MentoringBook Book = new();
        public readonly List<string> Log = new();
        public readonly HashSet<int> Open = new();
        public readonly HashSet<int> Players = new();
        public readonly Dictionary<long, string> Names = new();
        public bool Shown;
        public long Now = 1_000_000;

        public Rig()
        {
            Book.Common = key => key switch
            {
                "s_mentoring_invite_invite_mentee" or "s_mentoring_invite_approve_mentor" or "s_mentoring_invite_decline_mentor"
                    or "s_mentoring_notify_mentor_request" => key + "({0})",
                _ => key,
            };
            Book.ServerTime = () => Now;
            Book.FindPlayer = Players.Contains;
            Book.SelfObject = () => 7;
            Book.DialogOpen = Open.Contains;
            Book.DialogShown = () => Shown;
            Book.CharacterName = id => Names.TryGetValue(id, out var n) ? n : "";
            Book.ChatLine += (t, type) => Log.Add($"chat {type:x} {t}");
            Book.Notice += t => Log.Add("notice " + t);
            Book.Dialog += a => Log.Add("dialog " + a);
        }

        /// <summary>One packet: the bytes the client's reader takes, read whole (ExpectEnd) and applied.</summary>
        public Rig Feed(Action<ByteWriter> bytes)
        {
            var w = new ByteWriter();
            bytes(w);
            Book.OnPacket(MentoringPacket.Read(new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray())));
            return this;
        }
    }

    static void Entry(ByteWriter w, long a, long c, string name, bool online = false, ushort level = 60)
    {
        w.WriteLong(a); w.WriteLong(2); w.WriteLong(c); w.WriteUnicodeString(name); w.WriteShort((short) level); w.WriteUnicodeString("Guild");
        w.WriteInt(7); w.WriteBool(online); w.WriteInt(9);
    }

    static Action<ByteWriter> Mentors(byte mode, params (long a, long c, string name)[] entries) => w =>
    {
        w.WriteByte(mode); w.WriteInt(entries.Length);
        foreach (var e in entries) Entry(w, e.a, e.c, e.name);
    };

    // ---- mode 1: OnResult ----

    [Test]
    public void TheFieldAddUserRoleIsThePlayersRoleUntilMode1()
    {
        // the fork writes the character's MentorRole in the FieldAddUser character block (4: a mentor who can register);
        // the client sets it on the new PC (scenestategame.cpp:11155), so the dialog's tabs follow it before any mode 1
        var r = new Rig();
        r.Players.Add(7);
        r.Book.AddUser(7, 4);
        r.Book.AddUser(8, 1);
        Assert.That((r.Book.LocalRole(), r.Book.RoleOf(8)), Is.EqualTo(((byte) 4, (byte) 1)));
        r.Feed(w => { w.WriteByte(1); w.WriteByte(5); w.WriteInt(7); });
        Assert.That(r.Book.LocalRole(), Is.EqualTo(5));
    }

    [Test]
    public void FieldRemoveUserDropsThatPlayersRoleOnly()
    {
        // CSceneStateGame::OnFieldRemoveUser destroys the PC with the object id, and its role with it
        var r = new Rig();
        r.Book.AddUser(7, 4);
        r.Book.AddUser(8, 1);
        r.Book.OnFieldRemoveUser(FieldRemoveUser.Read(new ByteReader(new byte[] { 8, 0, 0, 0 })));
        Assert.That((r.Book.LocalRole(), r.Book.RoleOf(8)), Is.EqualTo(((byte) 4, (byte) 0)));
    }

    [Test]
    public void LeavingTheFieldDropsEveryRoleIncludingTheOwn()
    {
        // WorldService::FUN_141bbc580 destroys every PC and the MyPC: a map change, a migration or the end of the session
        var r = new Rig();
        r.Book.AddUser(7, 4);
        r.Book.AddUser(8, 1);
        r.Book.ClearRoles();
        Assert.That((r.Book.LocalRole(), r.Book.RoleOf(7), r.Book.RoleOf(8)), Is.EqualTo(((byte) 0, (byte) 0, (byte) 0)));
        r.Book.AddUser(9, 2);   // the next field's players start from their own blocks
        Assert.That(r.Book.RoleOf(9), Is.EqualTo(2));
    }

    [Test]
    public void Mode1SetsTheRoleOfAPlayerTheFieldHolds()
    {
        var r = new Rig();
        r.Players.Add(7);
        r.Feed(w => { w.WriteByte(1); w.WriteByte(2); w.WriteInt(7); });
        r.Feed(w => { w.WriteByte(1); w.WriteByte(1); w.WriteInt(99); });        // FindPCById finds none: nothing
        Assert.That((r.Book.RoleOf(7), r.Book.RoleOf(99), r.Book.LocalRole()), Is.EqualTo(((byte) 2, (byte) 0, (byte) 2)));
        r.Book.Forget(7);
        Assert.That(r.Book.LocalRole(), Is.EqualTo(0));
    }

    // ---- modes 2 and 3: the lists ----

    [Test]
    public void Mode2ReplacesTheMentorsAndRefreshesTheInviteDialogWhenFound()
    {
        var r = new Rig();
        r.Feed(Mentors(2, (11, 1, "Ann")));
        Assert.That(r.Log, Is.Empty, "no invite dialog: no refresh");
        r.Open.Add(MentoringBook.InviteDialogId);
        r.Feed(Mentors(2, (12, 2, "Bo"), (13, 3, "Cy")));
        Assert.That(r.Book.Mentors.Select(m => m.Name), Is.EqualTo(new[] { "Bo", "Cy" }), "a list replaces the list");
        Assert.That(r.Log, Is.EqualTo(new[] { "dialog RefreshInviteList" }));
        Assert.That(r.Book.MentorCount, Is.EqualTo(2));
    }

    [Test]
    public void Mode3ReplacesTheMenteesAndRefreshesThePageWhenFound()
    {
        var r = new Rig();
        r.Feed(Mentors(3, (11, 1, "Ann"), (12, 2, "Bo")));
        Assert.That(r.Book.MenteeCount, Is.EqualTo(2));
        Assert.That(r.Log, Is.Empty);
        r.Open.Add(MentoringBook.MentoringDialogId);
        r.Feed(Mentors(3, (13, 3, "Cy")));
        Assert.That(r.Book.Mentees.Select(m => m.Name), Is.EqualTo(new[] { "Cy" }));
        Assert.That(r.Log, Is.EqualTo(new[] { "dialog RefreshMenteePage" }));
        r.Feed(Mentors(3));
        Assert.That(r.Book.MenteeCount, Is.EqualTo(0), "an empty list empties it");
    }

    [Test]
    public void GetMenteeIsBoundsChecked()
    {
        var r = new Rig();
        r.Feed(Mentors(3, (11, 1, "Ann")));
        Assert.That(r.Book.GetMentee(0)?.Name, Is.EqualTo("Ann"));
        Assert.That((r.Book.GetMentee(-1), r.Book.GetMentee(1)), Is.EqualTo(((MentorEntry) null, (MentorEntry) null)));
    }

    /// <summary>The fork's own bytes (MentorListPacketTests at f7d4c0c22): a mentee list of one entry (row 7, the character 0x0102030405060708,
    /// "Ab", level 0x1E, guild "p", online, 0x64), then the pair mode packet of a character 9 (the same entry's c is 9 here).</summary>
    [Test]
    public void TheForksWritersBytesReadIntoTheBook()
    {
        var r = new Rig();
        r.Book.OnPacket(MentoringPacket.Read(new ByteReader(Convert.FromHexString(
            "03" + "01000000" + "0700000000000000" + "0000000000000000" + "0807060504030201" + "0200" + "41006200" + "1E00"
            + "0100" + "7000" + "00000000" + "01" + "64000000"))));
        var e = r.Book.GetMentee(0);
        Assert.That((e.A, e.B, e.C, e.Name, e.Level, e.Guild, e.X, e.Online, e.Y),
            Is.EqualTo((7L, 0L, 0x0102030405060708L, "Ab", (ushort) 0x1E, "p", 0, true, 0x64)));
        r.Book.OnPacket(MentoringPacket.Read(new ByteReader(Convert.FromHexString("0F" + "01000000" + "0807060504030201" + "00"))));
        Assert.That(r.Book.GetMentee(0).Online, Is.False, "the pair flag of that character");
        r.Book.OnPacket(MentoringPacket.Read(new ByteReader(Convert.FromHexString("02" + "00000000"))));
        Assert.That((r.Book.MentorCount, r.Book.MenteeCount), Is.EqualTo((0, 1)));
    }

    // ---- mode 15: pair modes ----

    [Test]
    public void Mode15SetsTheOnlineFlagOfEveryMenteeOfThatC()
    {
        var r = new Rig();
        r.Feed(Mentors(3, (11, 100, "Ann"), (12, 200, "Bo"), (13, 100, "Cy")));
        r.Feed(w => { w.WriteByte(15); w.WriteInt(2); w.WriteLong(100); w.WriteBool(true); w.WriteLong(555); w.WriteBool(true); });
        Assert.That(r.Book.Mentees.Select(m => m.Online), Is.EqualTo(new[] { true, false, true }));
        r.Open.Add(MentoringBook.MentoringDialogId);
        r.Feed(w => { w.WriteByte(15); w.WriteInt(1); w.WriteLong(100); w.WriteBool(false); });
        Assert.That(r.Book.Mentees.Select(m => m.Online), Is.EqualTo(new[] { false, false, false }));
        Assert.That(r.Log, Is.EqualTo(new[] { "dialog RefreshMenteePage" }));
    }

    // ---- modes 4 and 8: registered ----

    [Test]
    public void Modes4And8CloseTheOpenDialogAndSayTheirLine()
    {
        var r = new Rig();
        r.Feed(w => w.WriteByte(4));
        r.Feed(w => w.WriteByte(8));
        Assert.That(r.Log, Is.EqualTo(new[] { "chat 10 s_mentoring_register_mentee", "chat 10 s_mentoring_register_mentor" }));
        r.Log.Clear();
        r.Open.Add(MentoringBook.MentoringDialogId);
        r.Feed(w => w.WriteByte(4));
        r.Feed(w => w.WriteByte(8));
        Assert.That(r.Log, Is.EqualTo(new[]
        {
            "dialog CloseMentoring", "chat 10 s_mentoring_register_mentee", "dialog CloseMentoring", "chat 10 s_mentoring_register_mentor",
        }));
    }

    // ---- mode 5: invite ----

    [Test]
    public void Mode5NamesTheInviter()
    {
        var r = new Rig();
        r.Feed(w => { w.WriteByte(5); w.WriteLong(9); w.WriteUnicodeString("Mochi"); });
        Assert.That(r.Log, Is.EqualTo(new[] { "chat 10 s_mentoring_invite_invite_mentee(Mochi)" }));
    }

    // ---- mode 6: approved ----

    [Test]
    public void Mode6MakesTheRequestAMenteeAndDropsTheRequests()
    {
        var r = new Rig();
        r.Feed(Mentors(2, (11, 1, "Ann"), (12, 2, "Bo")));
        r.Feed(w => { w.WriteByte(6); w.WriteLong(12); });
        Assert.That(r.Book.Mentees.Select(m => m.Name), Is.EqualTo(new[] { "Bo" }));
        Assert.That(r.Book.MentorCount, Is.EqualTo(0), "the requests are all dropped");
        Assert.That(r.Log, Is.EqualTo(new[] { "chat 10 s_mentoring_invite_approve_mentor(Bo)", "dialog CloseMentoring" }), "the dialog closes without being asked about");
    }

    [Test]
    public void Mode6OfAnUnknownIdStillDropsTheRequestsAndClosesWithoutALine()
    {
        var r = new Rig();
        r.Feed(Mentors(2, (11, 1, "Ann")));
        r.Feed(w => { w.WriteByte(6); w.WriteLong(99); });
        Assert.That((r.Book.MenteeCount, r.Book.MentorCount), Is.EqualTo((0, 0)));
        Assert.That(r.Log, Is.EqualTo(new[] { "dialog CloseMentoring" }));
    }

    // ---- mode 7: declined ----

    [Test]
    public void Mode7RemovesTheRequestAndSaysItsName()
    {
        var r = new Rig();
        r.Feed(Mentors(2, (11, 1, "Ann"), (12, 2, "Bo")));
        r.Open.Add(MentoringBook.InviteDialogId);
        r.Feed(w => { w.WriteByte(7); w.WriteLong(11); });
        Assert.That(r.Book.Mentors.Select(m => m.Name), Is.EqualTo(new[] { "Bo" }));
        Assert.That(r.Log, Is.EqualTo(new[] { "chat 10 s_mentoring_invite_decline_mentor(Ann)", "dialog RefreshInviteList" }));
    }

    [Test]
    public void Mode7SaysNothingForAnEmptyNameOrAnUnknownId()
    {
        var r = new Rig();
        r.Feed(Mentors(2, (11, 1, "")));
        r.Feed(w => { w.WriteByte(7); w.WriteLong(11); });
        r.Feed(w => { w.WriteByte(7); w.WriteLong(5); });
        Assert.That(r.Book.MentorCount, Is.EqualTo(0));
        Assert.That(r.Log, Is.Empty);
    }

    // ---- mode 9: show ----

    [Test]
    public void Mode9ShowsOrRefreshesTheDialogOnlyWhenItExists()
    {
        var r = new Rig();
        r.Feed(w => w.WriteByte(9));
        Assert.That(r.Log, Is.Empty);
        r.Open.Add(MentoringBook.MentoringDialogId);
        r.Feed(w => w.WriteByte(9));
        r.Shown = true;
        r.Feed(w => w.WriteByte(9));
        Assert.That(r.Log, Is.EqualTo(new[] { "dialog ShowMentoring", "dialog RefreshMentoring" }));
    }

    // ---- modes 10, 11, 12: the values ----

    [Test]
    public void Mode10SetsTheAttendValueAndTimeAndTheLevelFollowsTheDay()
    {
        var r = new Rig();
        r.Feed(w => { w.WriteByte(10); w.WriteInt(3); w.WriteLong(r.Now - 86399); });
        Assert.That((r.Book.AttendValue, r.Book.AttendTime), Is.EqualTo((3, r.Now - 86399)));
        Assert.That(r.Book.AttendLevel(), Is.EqualTo(3), "under a whole day apart");
        Assert.That(r.Book.AttendAvailable(), Is.True, "its time has come");
        r.Now += 1;
        Assert.That(r.Book.AttendLevel(), Is.EqualTo(0), "a whole day apart");
        r.Feed(w => { w.WriteByte(10); w.WriteInt(5); w.WriteLong(r.Now + 86399); });
        Assert.That(r.Book.AttendLevel(), Is.EqualTo(5), "the days are counted either way");
        Assert.That(r.Book.AttendAvailable(), Is.False, "not yet");
    }

    [Test]
    public void Mode11SetsTheCountsAndTheSecondOnlyCountsUntilItsTime()
    {
        var r = new Rig();
        r.Feed(w => { w.WriteByte(11); w.WriteInt(4); w.WriteInt(6); w.WriteLong(r.Now); });
        Assert.That((r.Book.CountA, r.Book.CountB, r.Book.CountUntil), Is.EqualTo((4, 6, r.Now)));
        Assert.That(r.Book.ValidCount(), Is.EqualTo(6), "at its time it still counts");
        r.Now += 1;
        Assert.That(r.Book.ValidCount(), Is.EqualTo(0));
    }

    [Test]
    public void Mode12SetsTheTwoIdsAndTheNamesComeFromTheCharacterList()
    {
        var r = new Rig();
        r.Feed(w => { w.WriteByte(12); w.WriteLong(31); w.WriteLong(32); });
        Assert.That((r.Book.IdA, r.Book.IdB, r.Book.NameA(), r.Book.NameB()), Is.EqualTo((31L, 32L, "", "")));
        r.Names[31] = "Ann";
        r.Names[32] = "Bo";
        Assert.That((r.Book.NameA(), r.Book.NameB()), Is.EqualTo(("Ann", "Bo")));
    }

    [Test]
    public void ResetClearsTheCountersAndListsButNotTheTwoIds()
    {
        var r = new Rig();
        r.Feed(Mentors(2, (11, 1, "Ann")));
        r.Feed(Mentors(3, (12, 2, "Bo")));
        r.Feed(w => { w.WriteByte(10); w.WriteInt(3); w.WriteLong(5); });
        r.Feed(w => { w.WriteByte(11); w.WriteInt(4); w.WriteInt(6); w.WriteLong(7); });
        r.Feed(w => { w.WriteByte(12); w.WriteLong(31); w.WriteLong(32); });
        r.Book.Reset();
        Assert.That((r.Book.MentorCount, r.Book.MenteeCount, r.Book.CountA, r.Book.CountB, r.Book.CountUntil, r.Book.AttendValue, r.Book.AttendTime),
            Is.EqualTo((0, 0, 0, 0, 0L, 0, 0L)));
        Assert.That((r.Book.IdA, r.Book.IdB), Is.EqualTo((31L, 32L)));
    }

    // ---- mode 14: a request ----

    [Test]
    public void Mode14AddsTheRequestAndNamesItInALine()
    {
        var r = new Rig();
        r.Open.Add(MentoringBook.InviteDialogId);
        r.Feed(w => { w.WriteByte(14); w.WriteUnicodeString("Ann"); Entry(w, 11, 1, "Ann"); });
        r.Feed(w => { w.WriteByte(14); w.WriteUnicodeString("Bo"); Entry(w, 12, 2, "Bo"); });
        Assert.That(r.Book.Mentors.Select(m => m.A), Is.EqualTo(new[] { 11L, 12L }), "added after the others");
        Assert.That(r.Log, Is.EqualTo(new[]
        {
            "dialog RefreshInviteList", "chat 10 s_mentoring_notify_mentor_request(Ann)",
            "dialog RefreshInviteList", "chat 10 s_mentoring_notify_mentor_request(Bo)",
        }));
    }

    // ---- mode 16: errors ----

    [TestCase(1, "s_mentoring_error_is_not_return_user")]
    [TestCase(2, "s_mentoring_error_target_not_exists")]
    [TestCase(3, "s_mentoring_error_invalid_target")]
    [TestCase(4, "s_mentoring_error_mentor_has_max_count_waiting")]
    [TestCase(5, "s_mentoring_error_mentee_has_max_count_received")]
    [TestCase(6, "s_mentoring_error_mentee_is_not_mentee")]
    [TestCase(7, "s_mentoring_error_mentee_has_already_mento")]
    [TestCase(8, "s_mentoring_error_already_requested_to_mentee")]
    [TestCase(9, "s_mentoring_error_full_earn_coin")]
    public void Mode16ShowsTheNoticeOfItsResult(int result, string key)
    {
        var r = new Rig();
        r.Feed(w => { w.WriteByte(16); w.WriteByte((byte) result); w.WriteInt(0); });
        Assert.That(r.Log, Is.EqualTo(new[] { "notice " + key }));
    }

    [Test]
    public void Mode16OfAnyOtherResultShowsNothing()
    {
        var r = new Rig();
        foreach (byte result in new byte[] { 0, 10, 255 }) r.Feed(w => { w.WriteByte(16); w.WriteByte(result); w.WriteInt(0); });
        Assert.That(r.Log, Is.Empty);
    }

    [Test]
    public void AModeTheClientDoesNotHandleChangesNothing()
    {
        var r = new Rig();
        r.Feed(Mentors(3, (11, 1, "Ann")));
        r.Feed(w => w.WriteByte(13));
        r.Feed(w => w.WriteByte(0x40));
        Assert.That((r.Book.MenteeCount, r.Log), Is.EqualTo((1, new List<string>())));
    }
}
