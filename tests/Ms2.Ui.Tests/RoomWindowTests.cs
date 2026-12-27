using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Bench = PlainBench<DungeonRoomDialogController, RoomWindow, PhoneRoomWindow, RoomModel>;

/// <summary>The dungeon room window drawn by the engine, as the desktop's window and as the phone's page.</summary>
[DataFixture]
public class RoomWindowTests
{
    static readonly bool[] Forms = { false, true };

    sealed class Case
    {
        public Bench B;
        public PartyBook Book;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new(), Open = new();
        public long Now = 1000;
        public RoomModel M => B.Model;
        public RoomBoard Board => M.Board;
        public DungeonRoomInfoPanel Panel => B.C.Panel;

        /// <summary>The same press in both forms, on the place the part really has.</summary>
        public void Do(RoomPart part, int index = 0, int times = 1)
        {
            if (B.Pc == null)
            {
                if (part == RoomPart.MenuRow) B.Tap("group");
                B.Tap(part switch
                {
                    RoomPart.Solo => "solo", RoomPart.Search => "search", RoomPart.Party => "party", RoomPart.Favourite => "favourite", RoomPart.Reset => "reset",
                    RoomPart.Extra => "extra", RoomPart.Expert => "change expert", RoomPart.FindHelper => "find helper", RoomPart.FindMember => "find member",
                    RoomPart.Condition => "condition", RoomPart.Room => "room " + index, RoomPart.MenuRow => "group " + index,
                    _ => throw new ArgumentOutOfRangeException(nameof(part)),
                }, times);
                return;
            }
            var hit = new PlaceHit((int)part, index);
            if (part == RoomPart.MenuRow) Do(RoomPart.Combo);
            if (part == RoomPart.Room) B.Pc.List.Bar.MoveTo((int)(index * RoomWindow.RowHeight));
            if (part is RoomPart.Tab or RoomPart.Condition or RoomPart.Label or RoomPart.Preview or RoomPart.Season) B.Pc.Text.Bar.MoveTo((int)B.Pc.ContentBoxOf(hit).Y);
            var box = B.Pc.BoxOf(hit);
            Assert.That(B.Pc.HitTest(box.X + box.W / 2, box.Y + box.H / 2), Is.EqualTo(hit), "the part is where it is drawn");
            B.Press(box, times);
        }

        /// <summary>The last question's answer; its box closes.</summary>
        public void Answer(int button) { var box = Open[^1]; Open.Remove(box); box.Callback(button, box); }
    }

    static Case Make(bool phone, DungeonRoomData room, PartyBook book = null, Action<Case, DungeonRoomDialogController> before = null, double text = 1, PhoneScreen? screen = null)
    {
        var tables = DungeonRoomPanelTests.Tables();
        var k = new Case { Book = book ?? new PartyBook() };
        var c = new DungeonRoomDialogController(k.Book) { LocalPlayer = static () => (99, 99999u), Send = k.Sent.Add };
        c.ShowBox = box => { k.Boxes.Add(box); k.Open.Add(box); };
        c.Records.ServerTime = static () => 1_000_000;
        c.Records.CharacterId = static () => 1;
        c.Hooks.ClearState = static _ => 0;
        c.SetRoom(room);
        before?.Invoke(k, c);
        var model = new UiModel(tables) { HasLocalPlayer = true };
        for (int f = 0; f < 0x200; f++) model.Features.Add(f);
        k.B = new Bench(c, model, static c => new RoomWindowHost(c), static kit => new PhoneRoomWindow(kit), phone, text, screen);
        k.Panel.Clock = () => k.Now;
        k.Panel.BoxShown = k.Open.Contains;
        k.Panel.CloseBox = box => k.Open.Remove(box);
        k.B.Settle();
        return k;
    }

    static DungeonRoomData Room(Func<DungeonRoomData, bool> pred, string what)
    {
        var r = DungeonRoomPanelTests.Rooms().RoomList.FirstOrDefault(r => r.GroupType > 0 && r.MaxUserCount > 0 && pred(r));
        if (r == null) Assert.Ignore("no room with " + what);
        return r;
    }

    /// <summary>The first room whose window shows what is asked for.</summary>
    static DungeonRoomData Showing(Func<RoomBoard, bool> pred, string what, Func<DungeonRoomData, PartyBook> book = null, Action<Case, DungeonRoomDialogController> before = null) =>
        Room(r => pred(Make(false, r, book?.Invoke(r), before).Board), what);

    static readonly Func<RoomBoard, bool> CanGoAlone = static b => b.Solo && b.SoloOn && !b.Cooldown;

    // ---- what it shows

    [Test, GameData]
    public void BothFormsShowTheRoomThatWasAskedFor()
    {
        var room = Room(static _ => true, "a group");
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room);
            Assert.That(k.M.Group, Is.InRange(0, k.M.Groups.Count - 1));
            Assert.That(k.M.Room, Is.InRange(0, k.M.Rooms.Count - 1));
            Assert.That(k.Board.Title, Is.Not.Empty);
            Assert.That(k.Board.SubTitle, Is.Not.Empty);
            Assert.That(k.Board.Banner, Is.Not.Empty);
            Assert.That(k.Board.Preview, Is.All.Not.Null);
        }
    }

    [Test, GameData]
    public void AnotherRoomOrGroupIsShownOnceAndTheChosenOneIsLeftAlone()
    {
        var room = Room(static _ => true, "a group");
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room);
            int row = -1, other = k.M.Groups.Count;
            while (--other >= 0)
            {
                if (other != k.M.Group) k.Do(RoomPart.MenuRow, other);
                Assert.That(k.M.Group, Is.EqualTo(other));
                k.B.Settle();
                if (k.M.Rooms.Count > 1) { row = k.M.Room == 0 ? 1 : 0; break; }
            }
            Assert.That(row, Is.Not.Negative, "a group with two rooms");
            var asked = new List<int>();
            var real = k.M.AskRoom;
            k.M.AskRoom = i => { asked.Add(i); real(i); };
            k.Do(RoomPart.Room, k.M.Room);
            Assert.That(asked, Is.Empty, "the chosen room again");
            var before = k.Panel.Room;
            k.Do(RoomPart.Room, row, 2);
            Assert.That(asked, Is.EqualTo(new[] { row }));
            Assert.That(k.M.Room, Is.EqualTo(row));
            Assert.That(k.Panel.Room, Is.Not.SameAs(before));
            Assert.That(k.Sent, Is.Empty, "looking at rooms asks the server nothing");
        }
    }

    // ---- entering

    [Test, GameData]
    public void LoadedAgainItKeepsTheGroupThatWasChosen()
    {
        var room = Room(static _ => true, "any group");
        var k = Make(false, room);
        for (int row = 0; row < k.M.Groups.Count; row++)
        {
            k.B.C.ShowGroup(k.B.C.GroupIds[row], 0);
            if (k.B.C.Rooms.Count == 0) continue;
            var (group, shown) = (k.B.C.CurrentGroup, k.B.C.Room);
            Assert.That(k.B.C.Rooms, Does.Contain(shown));
            var host = k.B.C.Host;
            host.Unload();
            Assert.That(new UiHost(host.Player, k.B.C, host.Model).Load(), Is.True);
            Assert.That((k.B.C.CurrentGroup, k.B.C.Room), Is.EqualTo((group, shown)));
            Assert.That(k.M.Group, Is.EqualTo(row));
        }
    }

    [Test, GameData]
    public void EnteringAloneIsAskedOnceUntilTheServerAnswers()
    {
        var room = Showing(CanGoAlone, "a way in alone");
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room);
            k.Do(RoomPart.Solo, 0, 3);
            Assert.That(k.Sent, Is.EqualTo(new IOutPacket[] { new RoomDungeonEntryRequest(room.Id, false, 0, false) }));
            Assert.That(k.M.Asked, Is.EqualTo(RoomAsk.Enter));
            k.M.Solo();
            Assert.That(k.Sent, Has.Count.EqualTo(1), "the panel itself keeps the second back too");
            k.B.C.OnNotifyEnterState();
            k.B.Settle();
            k.Do(RoomPart.Solo);
            Assert.That(k.Sent, Has.Count.EqualTo(2), "after the answer it can be asked again");
        }
    }

    [Test, GameData]
    public void AnAnswerThatNeverComesFreesTheButtonsAfterAWhile()
    {
        var room = Showing(CanGoAlone, "a way in alone");
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room);
            k.Do(RoomPart.Solo);
            k.Now += DungeonRoomInfoPanel.AnswerTime - 1;
            k.B.C.Tick();
            Assert.That(k.M.Asked, Is.EqualTo(RoomAsk.Enter));
            k.Now++;
            k.B.C.Tick();
            Assert.That(k.M.Asked, Is.EqualTo(RoomAsk.None));
        }
    }

    [Test, GameData]
    public void ARefusalFreesTheButtonsAtOnce()
    {
        var alone = Showing(CanGoAlone, "a way in alone");
        var random = Showing(static b => b.Search, "a party search");
        foreach (bool phone in Forms)
        {
            var k = Make(phone, alone);
            k.Do(RoomPart.Solo);
            k.B.C.OnMatchRefused();
            Assert.That(k.M.Asked, Is.EqualTo(RoomAsk.Enter), "another request's refusal");
            k.B.C.OnRoomRefused();
            Assert.That(k.M.Asked, Is.EqualTo(RoomAsk.None));
            foreach (bool error in Forms)
            {
                k = Make(phone, random);
                k.Do(RoomPart.Search);
                k.B.C.OnRoomRefused();
                Assert.That(k.M.Asked, Is.EqualTo(RoomAsk.Search));
                if (error) k.B.C.OnMatchRefused(); else k.B.C.OnPartyApplied(new PartyResult(1, ""));
                Assert.That(k.M.Asked, Is.EqualTo(RoomAsk.None));
            }
        }
    }

    [Test, GameData]
    public void ThePartyIsShownAsItIsAfterEveryChange()
    {
        var room = Showing(static b => b.PartyOn && !b.Cooldown, "a way in for a party", static _ => DungeonRoomPanelTests.PartyOf(1));
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room, DungeonRoomPanelTests.PartyOf(1));
            void Hear(PartyMessage m) { k.Book.Apply(m, 1, false); k.B.C.OnPartyApplied(m); k.B.C.OnRoomPacket53(m.Mode); k.B.Settle(); }
            Assert.That(k.Board.PartyOn, Is.True);
            long other = k.Book.Members.First(static m => m.User.CharacterId != 1).User.CharacterId;
            Hear(new PartyLeaderChange(other));
            Assert.That(k.Board.PartyOn, Is.False, "another one leads");
            Hear(new PartyLeaderChange(1));
            Assert.That(k.Board.PartyOn, Is.True, "led again");
            string status = k.Board.EnterStatus;
            Hear(new PartyDisband());
            Assert.That(k.Board.PartyOn, Is.False, "no party any more");
            Assert.That(k.Board.EnterStatus, Is.Not.EqualTo(status), "the line of one alone");
        }
    }

    [Test, GameData]
    public void NothingOfTheLastRoomStays()
    {
        var full = Showing(static b => b.Reward1.Length > 0 && b.MissionTip.Length > 0, "rewards and ranks");
        foreach (bool phone in Forms)
        {
            var k = Make(phone, full);
            k.Panel.SetRoom(full);
            Assert.That(k.Board.Reward1, Is.Not.Empty, "the same room again");
            foreach (var next in DungeonRoomPanelTests.Rooms().RoomList.Where(static r => r.GroupType > 0 && r.MaxUserCount > 0))
            {
                k.B.C.SetRoom(full); k.B.C.Refresh();
                k.B.C.SetRoom(next); k.B.C.Refresh();
                var (seen, alone) = (k.Board, Make(false, next).Board);
                Assert.That((seen.Reward1, seen.Reward2, seen.RewardTip1, seen.RewardTip2, seen.MissionTip, seen.Extra, seen.PartyLabel, seen.RankFrame, seen.Best, seen.NoMissions),
                    Is.EqualTo((alone.Reward1, alone.Reward2, alone.RewardTip1, alone.RewardTip2, alone.MissionTip, alone.Extra, alone.PartyLabel, alone.RankFrame, alone.Best, alone.NoMissions)), $"room {next.Id}");
                Assert.That(seen.SeasonRewards, Is.EqualTo(alone.SeasonRewards), $"room {next.Id}");
                Assert.That(seen.Missions, Is.EqualTo(alone.Missions), $"room {next.Id}");
                if (phone) break;
            }
        }
    }

    [Test, GameData]
    public void ACountIsZeroAtFirstAndZeroAgainAfterItsReset()
    {
        var table = DungeonRoomPanelTests.Rooms();
        var room = Room(r => !r.HasRoundGroup && table.GetRoom(r.RewardRoomId) is { SubRewardCount: 0, RewardCount: > 1 }, "a weekly reward");
        foreach (bool phone in Forms)
        {
            long now = 1_000_000;
            var k = Make(phone, room, null, (_, c) => c.Records.ServerTime = () => now);
            string none = k.Board.Reward1;
            Assert.That(none, Does.Contain("0 / "));
            k.B.C.Records.Apply(new RoomDungeonReply(RoomDungeonKind.AddRecord, 6, Array.Empty<DungeonRoomRecord>(),
                new DungeonRoomRecord(room.RewardRoomId, now + 100, 1, 1, now + 100, 0, 0, 0, 1, -1, 0, -1, 0) { Key = room.RewardRoomId }, 0, 0, 0,
                Array.Empty<ClosingPhotoEntry>(), 0, 0, Array.Empty<DungeonRankRewardEntry>(), null, 0, 0));
            k.B.C.OnRoomPacket(6, 0);
            Assert.That(k.Board.Reward1, Does.Contain("1 / "));
            now += 99;
            k.B.C.Tick();
            Assert.That(k.Board.Reward1, Does.Contain("1 / "));
            now++;
            k.B.C.Tick();
            Assert.That(k.Board.Reward1, Is.EqualTo(none));
        }
    }

    [Test, GameData]
    public void TheRecommendedListIsEmptyWithoutAPlayersLevel()
    {
        var room = Room(static _ => true, "a group");
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room);
            int recommended = k.B.C.GroupIds.ToList().IndexOf(1);
            if (recommended < 0) Assert.Ignore("no recommended group");
            Assert.That(k.M.Rooms, Is.Not.Empty);
            k.B.C.LocalPlayer = static () => (0, 0u);
            k.B.C.ShowGroup(1, 0);
            Assert.That((k.M.Group, k.M.Rooms.Count, k.M.Room), Is.EqualTo((recommended, 0, -1)));
        }
    }

    [Test, GameData]
    public void OnlyTheLeaderTakesThePartyIn()
    {
        var room = Showing(static b => b.PartyOn && !b.Cooldown, "a way in for a party", static _ => DungeonRoomPanelTests.PartyOf(1));
        foreach (bool phone in Forms)
        {
            var member = Make(phone, room, DungeonRoomPanelTests.PartyOf(2));
            Assert.That(member.Board.PartyOn, Is.False);
            member.Do(RoomPart.Party, 0, 2);
            Assert.That(member.Sent, Is.Empty);
            var leader = Make(phone, room, DungeonRoomPanelTests.PartyOf(1));
            leader.Do(RoomPart.Party, 0, 2);
            Assert.That(leader.Sent, Is.EqualTo(new IOutPacket[] { new RoomDungeonEntryRequest(room.Id, true, 0, false) }));
        }
    }

    /// <summary>Neither data set has a room with both a ticket and a way in alone, so the row borrows the coupon with id 2 (both sets have it).</summary>
    [Test, GameData, NonParallelizable]   // the row belongs to the shared table
    public void TheTicketIsAskedForOnceAndOnlyAYesUsesIt()
    {
        var room = Room(static r => r.LimitType == 2 && r.RewardRoomId == r.Id && !r.IsPartyOnly && r.MinUserCount == 0, "a limit of its own and a way in alone");
        var old = (room.CouponLink, room.ExtraRewardTicketTableId, room.ExtraRewardTicketBaseCount);
        (room.CouponLink, room.ExtraRewardTicketTableId, room.ExtraRewardTicketBaseCount) = (DungeonRoomPanelTests.Rooms().GetCoupon(2u), 2, 10);
        try
        {
            foreach (bool phone in Forms)
            {
                var k = Make(phone, room, before: (_, c) => c.Records.Apply(new RoomDungeonReply(RoomDungeonKind.AddRecord, 6, Array.Empty<DungeonRoomRecord>(),
                    DungeonRoomPanelTests.Rec(room.Id, 200, 200) with { UnionCooldown = 2_000_000, UnionSubCooldown = 2_000_000 }, 0, 0, 0, Array.Empty<ClosingPhotoEntry>(), 0, 0, Array.Empty<DungeonRankRewardEntry>(), null, 0, 0)));
                Assert.That(k.Board.Cooldown, Is.True, "the room is in its waiting time");
                k.Do(RoomPart.Solo, 0, 2);
                Assert.That(k.Boxes, Has.Count.EqualTo(1), "one question at a time");
                Assert.That(k.Sent, Is.Empty);
                k.Answer(1);
                Assert.That(k.Sent, Is.Empty, "a no");
                k.Do(RoomPart.Solo);
                Assert.That(k.Boxes, Has.Count.EqualTo(2), "a no lets the player ask again");
                k.Answer(0);
                k.Boxes[1].Callback(0, k.Boxes[1]);
                Assert.That(k.Sent, Is.EqualTo(new IOutPacket[] { new RoomDungeonEntryRequest(room.Id, false, 0, true) }));
            }
        }
        finally { (room.CouponLink, room.ExtraRewardTicketTableId, room.ExtraRewardTicketBaseCount) = old; }
    }

    [Test, GameData]
    public void ResettingARunIsAskedOnce()
    {
        PartyBook Matched(DungeonRoomData r) => DungeonRoomPanelTests.PartyOf(1, (int)r.Id, true);
        var room = Showing(static b => b.Reset && !b.Cooldown, "a run to reset", Matched);
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room, Matched(room));
            k.Do(RoomPart.Reset, 0, 2);
            Assert.That(k.Sent, Is.EqualTo(new IOutPacket[] { new RoomDungeonEntryRequest(room.Id, true, 0, false) }));
            k.B.Settle();
            k.Do(RoomPart.Party);
            Assert.That(k.Sent, Has.Count.EqualTo(1), "entering waits for the same answer");
        }
    }

    // ---- the search, the star, the help

    [Test, GameData]
    public void ASearchStartsOnceAndItsButtonThenCancelsOnce()
    {
        var room = Showing(static b => b.Search, "a party search");
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room);
            k.Do(RoomPart.Search, 0, 2);
            Assert.That(k.Sent, Is.EqualTo(new IOutPacket[] { new PartyDungeonSearchStartRequest(room.Id) }));
            k.B.C.OnRoomPacket53(30);
            k.B.Settle();
            Assert.That(k.M.Asked, Is.EqualTo(RoomAsk.None));
        }
        int bits = 1 << QuestCommonBit(room);
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room, DungeonRoomPanelTests.PartyOf(1, bits: bits));
            if (!k.Board.Searching) Assert.Ignore("the group's search bit is another one");
            k.Do(RoomPart.Search, 0, 2);
            Assert.That(k.Sent, Has.Count.EqualTo(1));
            Assert.That(k.Sent[0], Is.InstanceOf<PartyDungeonSearchCancelRequest>());
        }
    }
    static int QuestCommonBit(DungeonRoomData room) => QuestCommon.ClubBuffTypeOf(room.GroupType);

    [Test, GameData]
    public void TheStarIsAskedOnceAndTurnsWithTheAnswer()
    {
        var room = Room(static _ => true, "a group");
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room);
            Assert.That(k.Board.Favourite, Is.False);
            k.Do(RoomPart.Favourite, 0, 2);
            Assert.That(k.Sent, Is.EqualTo(new IOutPacket[] { new RoomDungeonFavoriteRequest(room.Id, true) }));
            Assert.That(k.Board.Favourite, Is.False, "not before the server said so");
            k.B.C.OnRoomPacket(7, 5);
            k.B.Settle();
            Assert.That(k.M.Asked, Is.EqualTo(RoomAsk.None), "answered");
        }
    }

    [Test, GameData]
    public void HelpIsAskedForOnce()
    {
        var room = Showing(static b => b.FindHelper, "a helper to find", static _ => DungeonRoomPanelTests.PartyOf(1, ids: new long[] { 1, 2 }));
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room, DungeonRoomPanelTests.PartyOf(1, ids: new long[] { 1, 2 }));
            k.Do(RoomPart.FindHelper, 0, 2);
            Assert.That(k.Sent, Is.EqualTo(new IOutPacket[] { new RoomDungeonFindHelperRequest(room.Id) }));
            k.B.C.OnRoomPacket(20, 0);
            k.B.Settle();
            Assert.That(k.M.Asked, Is.EqualTo(RoomAsk.None));
        }
    }

    [Test, GameData]
    public void AQuestionGoesAwayWithItsRoomAndWithItsWindow()
    {
        var room = Room(static _ => true, "a group");
        foreach (bool phone in Forms)
        {
            var k = Make(phone, room);
            k.M.Expert();
            k.M.Expert();
            Assert.That(k.Boxes, Has.Count.EqualTo(1), "one question at a time");
            k.B.C.Host.Unload();
            Assert.That(k.Open, Is.Empty, "no question stays behind a closed window");
            Assert.That(k.Sent, Is.Empty);
        }
    }

    [Test, GameData]
    public void TheWindowClosesWhileItWaits()
    {
        var room = Showing(CanGoAlone, "a way in alone");
        var k = Make(false, room);
        k.Do(RoomPart.Solo);
        Assert.That(k.B.Pc.Enabled(new PlaceHit((int)RoomPart.Close, 0)), Is.True);
        Assert.That(k.B.Pc.Enabled(new PlaceHit((int)RoomPart.Solo, 0)), Is.False);
    }

    // ---- the desktop's window

    [Test, GameData]
    public void TheMenuOfGroupsClosesByAPressBesideItOrTheEscapeKey()
    {
        var k = Make(false, Room(static _ => true, "a group"));
        var w = k.B.Pc;
        int group = k.M.Group;
        k.Do(RoomPart.Combo);
        Assert.That(w.Menu, Is.True);
        k.B.Press(500, 500);
        Assert.That(w.Menu, Is.False);
        k.Do(RoomPart.Combo);
        w.PressedOutside();
        Assert.That(w.Menu, Is.False);
        k.Do(RoomPart.Combo);
        Assert.That(k.M.StepBack(), Is.True, "the menu takes the first press of the key");
        Assert.That(w.Menu, Is.False);
        Assert.That(k.M.StepBack(), Is.False, "the next one closes the window");
        Assert.That(k.M.Group, Is.EqualTo(group));
    }

    [Test, GameData]
    public void ATabFoldsItsPartAndTheOnesBelowMoveUp()
    {
        var k = Make(false, Room(static _ => true, "a group"));
        var w = k.B.Pc;
        double high = w.ContentHeight, second = w.Sections[1].Y, first = w.Sections[0].Height;
        Assert.That(first, Is.GreaterThan(0));
        k.Do(RoomPart.Tab, w.Sections[0].Tab);
        k.B.Settle();
        Assert.That(w.Sections[0].Open, Is.False);
        Assert.That(w.Sections[1].Y, Is.LessThan(second));
        Assert.That(w.ContentHeight, Is.LessThan(high));
        k.Do(RoomPart.Tab, w.Sections[0].Tab);
        k.B.Settle();
        Assert.That((w.ContentHeight, w.Sections[1].Y), Is.EqualTo((high, second)));
    }

    [Test, GameData]
    public void EveryRoomsTextScrollsToItsEndAndItsButtonsDoNotOverlap()
    {
        foreach (var room in DungeonRoomPanelTests.Rooms().RoomList.Where(static r => r.GroupType > 0 && r.MaxUserCount > 0))
        {
            var k = Make(false, room, DungeonRoomPanelTests.PartyOf(1, (int)room.Id, true));
            var w = k.B.Pc;
            Assert.That(w.Text.Bar.Last, Is.EqualTo(Math.Max(0, w.ContentHeight - RoomWindow.View.H)).Within(1.01), "room " + room.Id);
            var shown = new[] { RoomPart.Solo, RoomPart.Search, RoomPart.Party, RoomPart.Reset, RoomPart.Extra, RoomPart.Cooldown, RoomPart.FindHelper }
                .Where(w.Shows).Select(p => (Part: p, Box: w.BoxOf(new PlaceHit((int)p, 0)))).ToArray();
            for (int i = 0; i < shown.Length; i++)
                for (int j = i + 1; j < shown.Length; j++)
                {
                    var (a, b) = (shown[i].Box, shown[j].Box);
                    Assert.That(a.X + a.W <= b.X || b.X + b.W <= a.X || a.Y + a.H <= b.Y || b.Y + b.H <= a.Y, Is.True, $"room {room.Id}: {shown[i].Part} over {shown[j].Part}");
                }
        }
    }

    [Test, GameData]
    public void ThePadReachesEveryPartAndCostsNothing()
    {
        var k = Make(false, Room(static r => RowsOf(r) <= RoomWindow.RowsShown, "a list that fits"), DungeonRoomPanelTests.PartyOf(1));
        k.B.Pad();
        Assert.That(k.Sent, Is.Empty);
    }

    [Test, GameData]
    public void ThePadWalksDownAndUpAListLongerThanTheWindow()
    {
        var k = Make(false, Room(static r => RowsOf(r) > RoomWindow.RowsShown, "a long list"));
        var f = PadWalk.On(k.B.Host);
        k.B.Pc.List.Bar.MoveTo(0);
        int last = k.M.Rooms.Count - 1;
        Assert.That(f.StandOn((int)RoomPart.Room, 0), Is.True);
        for (int i = 1; i <= last; i++) { f.Move(0, 1); Assert.That((f.At.Kind, f.At.Index), Is.EqualTo(((int)RoomPart.Room, i))); }
        for (int i = last - 1; i >= 0; i--) { f.Move(0, -1); Assert.That((f.At.Kind, f.At.Index), Is.EqualTo(((int)RoomPart.Room, i))); }
        Assert.That(k.Sent, Is.Empty);
    }

    [Test, GameData]
    public void TheStickMovesTheTextWhileTheFocusIsInIt()
    {
        var k = Make(false, Showing(static b => b.Tabs.Count(static t => t) >= 3 && b.Preview.Length > 7, "a long text"));
        var w = k.B.Pc;
        Assert.That(w.Text.Bar.Last, Is.GreaterThan(40));
        var f = PadWalk.On(k.B.Host);
        Assert.That(f.StandOn((int)RoomPart.Tab, w.Sections[0].Tab), Is.True);
        int rooms = w.List.Bar.First;
        Assert.That(f.Roll(1), Is.True);
        Assert.That((w.Text.Bar.First, w.List.Bar.First), Is.EqualTo((Math.Min(60, w.Text.Bar.Last), rooms)), "three of the text's steps, and the rooms stay");
        Assert.That(f.StandOn((int)RoomPart.Combo, 0), Is.True);
        Assert.That(f.Roll(1), Is.False, "nothing scrolls under the choice of the group");
    }

    [Test, GameData]
    public void EachPartUnderTheMouseShowsItsOwnTooltip()
    {
        var k = Make(false, Showing(static b => b.MissionTip.Length > 0 && b.RewardTip1.Length > 0 && b.Reward1.Length > 0, "missions and a reward"));
        var (w, host, b) = (k.B.Pc, k.B.Host, k.Board);
        var shown = new List<(string Text, double X, double Y)>();
        var ext = host.Player.External;
        host.Player.External = (id, args) =>
        {
            if (id == "Tooltip" && "createTooltip".Equals(args[0])) shown.Add((k.B.C.Host.Get(args[2], "text") as string, Convert.ToDouble(k.B.C.Host.Get(args[3], "x")), Convert.ToDouble(k.B.C.Host.Get(args[3], "y"))));
            return ext?.Invoke(id, args);
        };
        (string Text, double X, double Y) At(RoomPart part, int index = 0)
        {
            var hit = new PlaceHit((int)part, index);
            if (part == RoomPart.Tab) w.Text.Bar.MoveTo((int)w.ContentBoxOf(hit).Y);
            w.MouseMove(1, 1);
            shown.Clear();
            var box = w.BoxOf(hit);
            w.MouseMove(box.X + box.W / 2, box.Y + box.H / 2);
            Assert.That(shown, Has.Count.EqualTo(1), part + " " + index);
            var (x, y) = host.Entity.LocalToGlobal(box.X, box.Y);
            return (shown[0].Text, shown[0].X - x, shown[0].Y - y);
        }
        Assert.That(At(RoomPart.Reward1), Is.EqualTo((b.RewardTip1, 0.0, 0.0)));
        // the client counts this one's bar as 300 further to the right
        Assert.That(At(RoomPart.Tab, 3), Is.EqualTo((b.MissionTip, 300.0, 0.0)));
        shown.Clear();
        k.M.Changed(PlainDirty.Values);
        Assert.That(shown, Has.Count.EqualTo(1), "what it says may be other now: it comes anew");
        k.M.Changed(PlainDirty.Look);
        Assert.That(shown, Has.Count.EqualTo(1), "another look alone says nothing new");
    }

    static int RowsOf(DungeonRoomData room) => DungeonRoomPanelTests.Rooms().GetGroupRooms(room.GroupType).Count;

    // ---- the season

    [Test, GameData]
    public void TheSeasonsTotalStandsOverItsMostOnlyInASeason()
    {
        var room = Room(static r => DungeonRoomPanelTests.Rooms().IsSeasonRankRoom(r), "a season rank");
        foreach (bool phone in Forms)
        {
            Assert.That(Make(phone, room).Board.Summary, Is.False, "no season");
            var k = Make(phone, room, before: static (_, c) => c.Hooks.CurrentSeason = static () => new DungeonSeasonData { SeasonId = 1, MaxSeasonScore = 4321, DayOfWeeks = 2 });
            Assert.That((k.Board.Summary, k.Board.SummaryValue, k.Board.SummaryMost), Is.EqualTo((true, 0, 4321)));
            string words = k.B.C.SeasonSummaryText();
            Assert.That(words, Is.Not.Empty.And.Not.Contain("{0}"));
            if (phone) Assert.That(k.B.Words, Does.Contain("0 / 4321"));
        }
    }

    [Test, GameData]
    public void TheSeasonsRewardsAreItemsWithTheirTooltips()
    {
        var room = Showing(static b => b.SeasonRewards.Count > 0, "season rewards");
        var k = Make(false, room);
        for (int i = 0; i < k.Board.SeasonRewards.Count; i++)
        {
            string slot = k.B.Pc.SlotOf(new PlaceHit((int)RoomPart.Season, i));
            Assert.That(slot, Is.EqualTo(DungeonRoomDialogController.SeasonSlot + i));
            Assert.That(k.B.C.GetSlotTooltip(slot), Is.Not.Null);
            var members = new List<(string Name, object Value)>();
            Assert.That(k.B.C.SlotMembers(slot, members), Is.True);
            Assert.That(members.Find(static m => m.Name == "itemID").Value, Is.EqualTo((uint)k.Board.SeasonRewards[i].ItemId), "the slot shows no item without its number");
        }
        Assert.That(k.B.C.GetSlotTooltip(DungeonRoomDialogController.SeasonSlot + k.Board.SeasonRewards.Count), Is.Null, "past the last");
    }

    // ---- the phone's page

    /// <summary>One room for every set of buttons and sections the data has.</summary>
    [Test, GameData]
    public void ThePageFitsEveryPhone()
    {
        static PartyBook Matched(DungeonRoomData r) => DungeonRoomPanelTests.PartyOf(1, (int)r.Id, true);
        var rooms = DungeonRoomPanelTests.Rooms().RoomList.Where(static r => r.GroupType > 0 && r.MaxUserCount > 0).DistinctBy(static r =>
        {
            var b = Make(false, r, Matched(r)).Board;
            return (b.Solo, b.Search, b.Reset, b.FindHelper, b.FindMember, b.ChangeExpert, b.Extra != null, string.Concat(b.Tabs));
        }).ToArray();
        Assert.That(rooms, Has.Length.GreaterThan(1));
        foreach (var room in rooms)
        foreach (var screen in new[] { PhonePartsTests.Phone, new PhoneScreen(2400, 1080, 400, Left: 100), new PhoneScreen(1280, 720, 270) })
        foreach (double text in new[] { 1, 1.5, 2 })
        {
            string at = $" in {room.Id} at {screen} text {text}";
            var k = Make(true, room, Matched(room), text: text, screen: screen);
            k.B.FitsFingers();
            var wanted = new List<string> { "group", "favourite", "party" };
            if (k.Board.Search) wanted.Add("search"); else if (k.Board.Solo) wanted.Add("solo");
            foreach (var name in wanted) Assert.That(k.B.Find(name), Is.Not.Null, name + at);
            foreach (var area in k.B.Phone.Areas)
            {
                var parts = area.Parts.Where(static p => p.Tap != null).ToArray();
                for (int i = 0; i < parts.Length; i++)
                    for (int j = i + 1; j < parts.Length; j++)
                    {
                        var (a, b) = (parts[i].Box, parts[j].Box);
                        Assert.That(a.Right <= b.X || b.Right <= a.X || a.Bottom <= b.Y || b.Bottom <= a.Y, Is.True, $"{parts[i].Name} over {parts[j].Name}" + at);
                    }
            }
        }
    }

    /// <summary>The counts are what the reward lines are read for: they are never cut off, and an event's keep their colour.</summary>
    [Test, GameData]
    public void ThePageShowsTheRewardLinesToTheirEnd()
    {
        const string Said = "A long daily count of the rewards of this whole account 99 / 99 <FONT color='#FFDE4A'>| Event 999,999 / 999,998</FONT>";
        foreach (string tip in new[] { null, "more about it" })
        foreach (double text in new[] { 1, 2 })
        {
            var k = Make(true, Room(static _ => true, "a room"), text: text, screen: new PhoneScreen(1280, 720, 270));
            (k.Board.Reward1, k.Board.RewardTip1) = (Said, tip);
            k.M.Changed(PlainDirty.All);
            k.B.Phone.Settle();
            var parts = k.B.Phone.Areas.Where(static a => a.List != null).SelectMany(static a => a.List.Parts).Where(static p => p.Name.StartsWith("reward 1", StringComparison.Ordinal)).ToArray();
            var texts = parts.SelectMany(static p => p.Texts).ToArray();
            string at = $" tip {tip} text {text}";
            Assert.That(string.Join(" ", texts.Select(static t => t.Text.Trim())), Is.EqualTo(PhoneMarkup.Text(Said)), "whole" + at);
            Assert.That(texts.Where(static t => t.Text.Contains("999,99")).Select(static t => t.Color & 0xffffff), Is.Not.Empty.And.All.EqualTo(0xffde4a), "coloured" + at);
            if (tip == null) continue;
            var box = parts.Single().Box;
            Assert.That(texts.Select(static t => t.Y).Average(), Is.EqualTo(box.Y + box.H / 2.0).Within(texts[0].Size), "in the middle" + at);
            Assert.That(texts.All(t => t.Y - t.Size / 2 > box.Y && t.Y + t.Size / 2 < box.Bottom), Is.True, "inside" + at);
            k.B.FitsFingers();
        }
    }

    /// <summary>The heading of the party's marks stands right over them, under the reward lines, as in the desktop's window.</summary>
    [Test, GameData]
    public void ThePagesMarksStandUnderTheirHeading()
    {
        var k = Make(true, Room(static _ => true, "a room"));
        (k.Board.EnterStatus, k.Board.Reward1, k.Board.RewardTip1, k.Board.Marks[0]) = ("The party's state", "Daily 1 / 10", null, "green");
        k.M.Changed(PlainDirty.All);
        k.B.Phone.Settle();
        var parts = k.B.Phone.Areas.Single(static a => a.List?.Parts.Any(static p => p.Name == "members") == true).List.Parts;
        int marks = parts.FindIndex(static p => p.Name == "members");
        Assert.That(string.Concat(parts[marks - 1].Texts.Select(static t => t.Text)), Is.EqualTo("The party's state"));
        Assert.That(parts.FindIndex(static p => p.Name.StartsWith("reward 1", StringComparison.Ordinal)), Is.LessThan(marks - 1).And.GreaterThanOrEqualTo(0));
    }

    /// <summary>The rank is the best result's and stands beside it, and a reached reward's light has room under the heading.</summary>
    [Test, GameData]
    public void ThePageNamesTheRankAndLeavesTheSlotsRoom()
    {
        var k = Make(true, Room(static _ => true, "a room"));
        var b = k.Board;
        Array.Fill(b.Tabs, true);
        b.NoMissions = null;
        (b.RankName, b.Best) = ("S+", "32,767");
        b.SeasonRewards.Clear();
        for (int i = 1; i <= 3; i++) b.SeasonRewards.Add(new(i, 1, true));
        k.M.Changed(PlainDirty.All);
        k.B.Phone.Settle();
        var parts = k.B.Phone.Areas.Where(static a => a.List != null).SelectMany(static a => a.List.Parts).ToArray();
        var best = parts.Single(static p => p.Name == "best");
        var name = parts.Single(static p => p.Name == "best name");
        Assert.That(best.Texts.Single().Text, Does.StartWith("S+ ").And.EndWith("32,767"));
        Assert.That(best.Texts[0].Y, Is.EqualTo(name.Texts[0].Y));
        var head = parts.Single(static p => p.Name == "head 4");
        var slots = parts.Where(static p => p.Name.StartsWith("season item", StringComparison.Ordinal)).ToArray();
        Assert.That(slots.Select(static p => p.Chosen), Is.EqualTo(new[] { true, true, true }));
        int rings = 2 * k.B.Phone.Kit.M.Rim;
        Assert.That(slots[0].Box.X, Is.EqualTo(head.Box.X));
        Assert.That(slots[0].Box.Y - head.Box.Bottom, Is.GreaterThan(rings));
        Assert.That(slots[1].Box.X - slots[0].Box.Right, Is.GreaterThan(rings + 1), "the rings of two neighbours touch");
    }

    /// <summary>The largest score is told to its last digit in every size of letters: under its name when it has no room beside it.</summary>
    [Test, GameData]
    public void ThePageNeverCutsAScore()
    {
        foreach (double text in new[] { 1, 1.5, 2 })
        {
            var k = Make(true, Room(static _ => true, "a room"), text: text, screen: new PhoneScreen(1280, 720, 270));
            (k.Board.Summary, k.Board.SummaryValue, k.Board.SummaryMost) = (true, 999999, 999999);
            k.M.Changed(PlainDirty.All);
            k.B.Phone.Settle();
            var parts = k.B.Phone.Areas.Where(static a => a.List != null).SelectMany(static a => a.List.Parts).ToArray();
            var (name, value) = (parts.Single(static p => p.Name == "summary name"), parts.Single(static p => p.Name == "summary"));
            Assert.That(value.Texts.Single().Text, Is.EqualTo("999999 / 999999"), "text " + text);
            Assert.That(value.Texts[0].Size, Is.GreaterThanOrEqualTo(k.B.Phone.Kit.M.Text(42) * .8), "text " + text);
            Assert.That(value.Box.X >= name.Box.Right || value.Box.Y >= name.Box.Bottom, Is.True, "text " + text);
        }
    }

    /// <summary>A heading in the largest letters has its whole line, so that what follows it does not touch them.</summary>
    [Test, GameData]
    public void ThePagesHeadingsHaveTheirWholeLine()
    {
        var k = Make(true, Room(static _ => true, "a room"), text: 2);
        var b = k.Board;
        Array.Fill(b.Tabs, true);
        b.SeasonTip = null;
        b.SeasonRewards.Clear();
        b.SeasonRewards.Add(new(1, 1, true));
        k.M.Changed(PlainDirty.All);
        k.B.Phone.Settle();
        var parts = k.B.Phone.Areas.Where(static a => a.List != null).SelectMany(static a => a.List.Parts).ToArray();
        var head = parts.Single(static p => p.Name == "head 4").Texts.Single();
        int gap = k.B.Phone.Kit.M.Gap;
        Assert.That(parts.First(static p => p.Name.StartsWith("season item", StringComparison.Ordinal)).Box.Y, Is.GreaterThanOrEqualTo(head.Y + PhoneKit.LinePitch(head.Size) / 2 + gap));
    }

    [Test, GameData]
    public void OpenedAgainInTheSameFrameItIsWhole()
    {
        var room = Room(static _ => true, "a group");
        foreach (bool phone in Forms)
        {
            var first = Make(phone, room);
            first.B.C.Host.Unload();
            var again = Make(phone, room);
            Assert.That(again.Board.Title, Is.Not.Empty);
            Assert.That(again.M.Rooms, Is.Not.Empty);
            Assert.DoesNotThrow(() => { first.M.Solo(); first.B.Settle(); }, "a late press on the closed one");
            Assert.That(first.Sent, Is.Empty);
        }
    }

    [Test, GameData]
    public void TheWindowIsWholeOnEveryStage() => Make(false, Room(static _ => true, "a room")).B.StaysWhole();
}
