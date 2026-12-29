using Maple2.PacketLib.Tools;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Bench = PlainBench<DungeonSearchController, DungeonSearchWindow, PhoneDungeonSearchWindow, DungeonSearchModel>;

/// <summary>The dungeon search drawn by the engine, as the desktop's window and as the phone's page.</summary>
[DataFixture]
public class DungeonSearchWindowTests
{
    static readonly bool[] Forms = { false, true };
    static readonly PerDataSet<PackSet> packs = new();
    internal static readonly DungeonSearchPlaces Wide = new(1420, 1030, 55, (1420.9, 1039), new(1381, 16, 26, 27),
        new(1420, 1030, 55, new(1381, 16, 26, 27), new(38.95, 391, 148, 38), 206.95, 281, true, new(178.95, 280, 22, 22)), 454);
    /// <summary>The global version's picture: no rewards.</summary>
    static readonly DungeonSearchPlaces Low = Wide with { Height = 851, Centred = (1420.9, 860), Reward = null, SubY = 275 };
    const long Now = 1_000_000;

    sealed class Case
    {
        public Bench B;
        public DungeonSearchRooms Rooms = new();
        public PartyBook Book = new();
        public DungeonRewardEnv Env;
        public long Clock;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<(int Page, uint[] Offered, uint[] Picked)> Selects = new();
        public readonly List<int> Groups = new();
        public int Chat, PartySearch, Closed;

        /// <summary>A box answered as the box window does it: it is gone, then its answer is told.</summary>
        public void Answer(int button) { var b = Boxes[^1]; Boxes.Remove(b); b.Callback(button, b); B.Settle(); }
        public void Hear(PartyMessage message) { Book.Apply(message, 1, true); B.C.OnPartyApplied(message); B.Settle(); }

        void Do(ChatRect box, string name, int times) { if (B.Pc != null) B.Press(box, times); else B.Tap(name, times); }
        public void Find(int page = 0, int times = 1) => Do(DungeonSearchWindow.FindBox(page), "find " + page, times);
        public void Cancel(int page = 0, int times = 1) => Do(DungeonSearchWindow.CancelBox(page), "cancel " + page, times);
        public void Setting(int page = 0, int times = 1) => Do(DungeonSearchWindow.SettingBox(page), "setting " + page, times);
        public void Sub(int i, int times = 1) => Do(B.Pc?.SubBox(i) ?? default, "sub " + i, times);
        public void Reset(int times = 1) => Do(B.Pc?.At.Reward.Reset ?? default, "reset", times);
    }

    static Case Make(bool phone, int weekly = 0, bool features = true, bool rooms = true, double text = 1, PhoneScreen? screen = null, bool low = false, int level = 60)
    {
        var set = packs.Value ??= TestData.Packs(DataSets.Dir());
        var tables = GameTables.Shared(set, "en");
        var model = new UiModel(tables) { HasLocalPlayer = true };
        model.Features.Add(DungeonUnitedReward.ResetFeature);
        if (features) for (int i = 0; i < 12; i++) if (DungeonSearchController.FeatureOfSubButton(i) is var f and >= 0 && f != 0xf0) model.Features.Add(f);
        var k = new Case();
        var book = new DungeonRecordBook { ServerTime = () => Now, CharacterId = () => 77, Rooms = tables.DungeonRooms };
        Weekly(book, weekly);
        k.Env = new DungeonRewardEnv
        {
            Records = book, LocalLevel = () => (ushort)level, ServerTime = () => Now, Send = k.Sent.Add, ShowBox = k.Boxes.Add, ChatLine = (_, _) => k.Chat++,
            BoxShown = k.Boxes.Contains, CloseBox = b => k.Boxes.Remove(b),
        };
        if (rooms) { k.Rooms.Custom.Add(11000001); k.Rooms.Random.Add(11000002); }
        var c = new DungeonSearchController(k.Book, k.Env, k.Rooms)
        {
            IsGms2 = low, LocalPlayer = () => ((ushort)level, 0u), SelfCharacterId = () => 1,
            OpenSelect = (n, offered, picked) => k.Selects.Add((n, offered.ToArray(), picked.ToArray())),
            OpenRoomGroup = k.Groups.Add, TogglePartySearch = () => k.PartySearch++,
        };
        c.Waiting.Now = () => k.Clock;
        c.Unloaded += () => k.Closed++;
        k.B = new Bench(c, model, w => new DungeonSearchWindowHost(w, low ? Low : Wide), static kit => new PhoneDungeonSearchWindow(kit), phone, text, screen);
        return k;
    }

    static void Weekly(DungeonRecordBook book, int weekly)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write((byte)6); w.Write(DungeonUnitedReward.WeeklyRecordRoom); w.Write(Now + 100000); w.Write((byte)weekly); w.Write((byte)0); w.Write(Now + 100000);
        w.Write((byte)0); w.Write((byte)0); w.Write(0); w.Write(0); w.Write(-1); w.Write(0); w.Write(-1L); w.Write((byte)0);
        book.Apply(RoomDungeonReply.Read(new ByteReader(ms.ToArray()), ProtocolProfile.Kms2525));
    }

    static readonly PartyMessage Started = new PartyDungeonMatchRegister(1, true, false, 1 << 1), Ended = new PartyDungeonMatchRegister(1, false, false, 0);

    [Test, GameData]
    public void ThePagesNameTheirSearchAndTheRoomsPickedChangeIt()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone, rooms: false);
            string before = k.B.Model.PageOf(0).Title;
            Assert.That(before, Is.Not.Empty.And.Not.Contains("s_dungeon"));
            Assert.That(k.B.Model.PageOf(1).Title, Is.Not.Empty.And.Not.EqualTo(before));
            k.B.C.SetPageRooms(1, [11000001]);
            Assert.That(k.B.Model.PageOf(0).Title, Is.Not.EqualTo(before), $"phone {phone}");
        }
    }

    [Test, GameData]
    public void ASearchGoesOutOnceUntilItIsAnswered()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            k.Find(1, 2);
            Assert.That(k.Sent, Has.Count.EqualTo(1), $"phone {phone}");
            Assert.That(k.Sent[0], Is.TypeOf<PartyDungeonMatchRequest>());
            var sent = (PartyDungeonMatchRequest)k.Sent[0];
            Assert.That((sent.RoomIds.ToArray(), sent.Start), Is.EqualTo((new uint[] { 11000002 }, true)));
            k.Find(0);
            Assert.That(k.Sent, Has.Count.EqualTo(1), "the other page's button waits too");
            k.Hear(Started);
            Assert.That(k.B.Model.PageOf(0).Searching && k.B.Model.PageOf(1).Searching, Is.True);
            k.Cancel(1, 2);
            Assert.That(k.Sent, Has.Count.EqualTo(2));
            Assert.That(k.Sent[1], Is.TypeOf<PartyDungeonMatchCancelRequest>());
            k.Hear(Ended);
            Assert.That(k.B.Model.PageOf(1).Searching, Is.False);
            k.Find();
            Assert.That(k.Sent, Has.Count.EqualTo(3), "after the answer it can search again");
        }
    }

    [Test, GameData]
    public void ARefusedOrLostSearchCanBeAskedForAgain()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            k.Find();
            k.B.C.OnMatchRefused(); k.B.Settle();
            k.Find();
            Assert.That(k.Sent, Has.Count.EqualTo(2), $"refused, phone {phone}");
            k.Clock += (long)(OnceEach.Waits * 1000) + 1;
            k.B.C.Tick(); k.B.Settle();
            Assert.That(k.B.Model.PageOf(0).Waits, Is.False);
            k.Find();
            Assert.That(k.Sent, Has.Count.EqualTo(3), $"lost, phone {phone}");
        }
    }

    [Test, GameData]
    public void WithNoRoomForTheCharacterABoxSaysItOnce()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone, rooms: false, level: 1);
            k.Find(0, 2);
            Assert.That((k.Boxes.Count, k.Sent.Count), Is.EqualTo((1, 0)), $"phone {phone}");
            k.Boxes.Clear();
            k.Find();
            Assert.That((k.Boxes.Count, k.Sent.Count), Is.EqualTo((1, 0)));
        }
    }

    [Test, GameData]
    public void WithNoRewardLeftABoxAsksOnceAndOnlyYesSearches()
    {
        foreach (bool phone in Forms)
            foreach (int button in new[] { 1, 0 })
            {
                var k = Make(phone, weekly: 255, rooms: false, level: 90);
                k.Find(1, 2);
                Assert.That((k.Boxes.Count, k.Sent.Count), Is.EqualTo((1, 0)), $"phone {phone}");
                k.Answer(button);
                Assert.That(k.Sent, Has.Count.EqualTo(button == 0 ? 1 : 0), $"button {button}, phone {phone}");
                if (button == 0) Assert.That(((PartyDungeonMatchRequest)k.Sent[0]).Start, Is.False);
            }
    }

    [Test, GameData]
    public void TheSettingOpensTheRoomsOfItsPage()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            k.Setting(0); k.Setting(1);
            Assert.That(k.Selects.Select(s => s.Page), Is.EqualTo(new[] { 1, 2 }), $"phone {phone}");
            Assert.That(k.Selects.Select(s => s.Picked[0]), Is.EqualTo(new uint[] { 11000001, 11000002 }));
            Assert.That(k.Selects[0].Offered, Is.Ordered.And.Unique);
            Assert.That(k.Sent, Is.Empty);
        }
    }

    [Test, GameData]
    public void EachButtonOfTheOtherContentsDoesItsThing()
    {
        foreach (bool phone in Forms)
            for (int i = 0; i < 12; i++)
            {
                var k = Make(phone);
                Assert.That(k.B.Model.HasSub(i), Is.EqualTo(i != 11), "button " + i);
                if (i == 11) continue;
                k.Sub(i);
                int group = DungeonSearchController.GroupOfSubButton(i), lobby = DungeonSearchController.LobbyOfSubButton(i);
                Assert.That(k.Groups, Is.EqualTo(group >= 0 ? new[] { group } : Array.Empty<int>()), $"button {i}, phone {phone}");
                Assert.That(k.PartySearch, Is.EqualTo(i == 3 ? 1 : 0), "button " + i);
                Assert.That(k.Sent.Cast<RoomDungeonLobbyRequest>().Select(p => (int)p.Lobby), Is.EqualTo(lobby >= 0 ? new[] { lobby } : Array.Empty<int>()), "button " + i);
            }
    }

    [Test, GameData]
    public void ALobbyIsAskedForOnceUntilItIsRefused()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            k.Sub(4, 2); k.Sub(8);
            Assert.That(k.Sent, Has.Count.EqualTo(1), $"phone {phone}");
            k.B.C.OnRoomRefused(); k.B.Settle();
            k.Sub(8);
            Assert.That(k.Sent, Has.Count.EqualTo(2));
        }
    }

    [Test, GameData]
    public void OnlyTheContentsOfTheVersionHaveAButton()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone, features: false);
            Assert.That(Enumerable.Range(0, 12).Where(k.B.Model.HasSub), Is.EqualTo(new[] { 2, 3 }), $"phone {phone}");
            if (phone) Assert.That((k.B.Find("sub 2") != null, k.B.Find("sub 4") != null), Is.EqualTo((true, false)));
            else { k.Sub(4); Assert.That(k.Sent, Is.Empty); }
        }
    }

    [Test, GameData]
    public void TheWeeklyRewardIsResetOncePerYes()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone, weekly: 5);
            Assert.That(k.B.Model.Reward.Steps, Has.Count.EqualTo(k.B.C.Reward.Steps.Count).And.Not.Empty);
            Assert.That(k.B.Model.Reward.Weekly, Is.EqualTo(k.B.C.Reward.WeeklyText).And.Not.Empty);
            if (!k.B.Model.Reward.ResetVisible) continue;
            k.Reset(2);
            Assert.That(k.Boxes, Has.Count.EqualTo(1), $"phone {phone}");
            k.Answer(1);
            Assert.That(k.Sent, Is.Empty);
            k.Reset();
            k.Answer(0);
            Assert.That(k.Sent, Has.Count.EqualTo(1));
            k.Reset();
            Assert.That((k.Boxes.Count, k.Sent.Count), Is.EqualTo((0, 1)), "it waits for the answer");
        }
    }

    /// <summary>The counts follow a clear and begin again at their reset, also while the window stands open.</summary>
    [Test, GameData]
    public void TheCountsFollowAClearAndTheirReset()
    {
        foreach (bool phone in Forms)
            foreach (int command in new[] { 6, 20 })
            {
                var k = Make(phone, weekly: 3);
                long now = Now;
                k.Env.ServerTime = k.Env.Records.ServerTime = () => now;
                string three = k.B.Model.Reward.Weekly;
                Weekly(k.Env.Records, 5);
                k.B.C.OnRewardPacket(command);
                string five = k.B.Model.Reward.Weekly;
                Assert.That(five, Is.Not.EqualTo(three), $"a clear, phone {phone}, command {command}");
                now += 99_999;
                k.B.C.Tick();
                Assert.That(k.B.Model.Reward.Weekly, Is.EqualTo(five));
                now++;
                k.B.C.Tick();
                Assert.That(k.B.Model.Reward.Weekly, Is.EqualTo(Make(phone).B.Model.Reward.Weekly), "the week is over");
            }
    }

    /// <summary>A button that would do nothing is grey: while an answer is awaited, and for a party's member who does not lead it.</summary>
    [Test, GameData]
    public void AButtonWithoutAnEffectIsGrey()
    {
        foreach (bool phone in Forms)
        {
            bool Free(Case k, DungeonSearchPart part, string name) =>
                phone ? !k.B.Find(name)!.Value.Part.Off : k.B.Pc.PlaceOf(new((int)part)) != null && k.B.Pc.Enabled(new((int)part));
            var k = Make(phone, weekly: 5);
            Assert.That(Free(k, DungeonSearchPart.Find, "find 0"), Is.True, $"phone {phone}");
            k.Find();
            k.B.Settle();
            Assert.That(Free(k, DungeonSearchPart.Find, "find 0"), Is.False, "it waits for the answer");
            k.B.C.OnMatchRefused();
            k.B.Settle();
            Assert.That(Free(k, DungeonSearchPart.Find, "find 0"), Is.True, "refused");
            k.Hear(new PartyInfo(false, 9, 2, new[] { Member(1), Member(2) }, false, 0));
            Assert.That((k.B.C.FindEnabled(), k.B.Model.PageOf(0).Waits), Is.EqualTo((false, false)), "another leads the party");
            Assert.That(Free(k, DungeonSearchPart.Find, "find 0"), Is.False);

            var r = Make(phone, weekly: 5);
            if (!r.B.Model.Reward.ResetVisible) continue;
            Assert.That(Free(r, DungeonSearchPart.Reset, "reset"), Is.True);
            r.Reset();
            r.Answer(0);
            Assert.That(Free(r, DungeonSearchPart.Reset, "reset"), Is.False, "the reset is asked for");
        }
    }

    static PartyInfoMember Member(long id) => new(false,
        new() { AccountId = 100 + id, CharacterId = id, Name = "n" + id, MapId = 2000001, Level = 90, Channel = 1, GearScore = 900 });

    [Test, GameData]
    public void TheGlobalPictureHasNoRewards()
    {
        var k = Make(false, weekly: 5, low: true);
        Assert.That(k.B.Model.RewardShown, Is.False);
        Assert.That(k.B.Pc.Height, Is.EqualTo(851));
        k.Sub(10);
        Assert.That(k.Sent, Has.Count.EqualTo(1));
        var p = Make(true, weekly: 5, low: true);
        Assert.That(p.B.Find("weekly"), Is.Null);
        Assert.That(p.B.Find("item 0"), Is.Null);
    }

    [Test, GameData]
    public void ItClosesWhileItWaitsAndALateAnswerDoesNothing()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            k.Find(); k.Sub(4);
            k.B.C.Close();
            k.B.Settle();
            Assert.That(k.B.C.IsClosed || k.B.C.CloseRuns, Is.True, $"phone {phone}");
            int sent = k.Sent.Count;
            Assert.DoesNotThrow(() => { k.Hear(Started); k.B.C.OnMatchRefused(); k.B.C.OnRoomRefused(); k.B.C.Tick(); k.B.C.OnClickFind(1); k.B.C.OnClickSetting(1); for (int i = 0; i < DungeonSearchModel.Subs; i++) k.B.C.OnSubButton(i); });
            Assert.That((k.Sent.Count, k.Selects.Count, k.Groups.Count, k.PartySearch), Is.EqualTo((sent, 0, 0, 0)));
        }
    }

    [Test, GameData]
    public void TheWindowStaysWholeAndAPadReachesEveryButton()
    {
        foreach (bool low in new[] { false, true })
            foreach (double text in new[] { 1, 1.5, 2 })
            {
                var k = Make(false, weekly: 5, text: text, low: low);
                k.B.StaysWhole();
                k.B.Pad();
            }
    }

    [Test, GameData]
    public void ThePhonesPageFitsFingers()
    {
        foreach (var screen in new[] { PhonePartsTests.Phone, new PhoneScreen(2400, 1080, 400, Left: 100), new PhoneScreen(1280, 720, 270) })
            foreach (double text in new[] { 1, 1.5, 2 })
                foreach (bool low in new[] { false, true })
                {
                    var k = Make(true, weekly: 5, text: text, screen: screen, low: low);
                    k.B.FitsFingers();
                    k.Hear(Started);
                    k.B.FitsFingers();
                }
    }

    [Test, GameData]
    public void ThePhonesColumnsKeepTheirSides([Range(0, 11)] int more)
    {
        // a width of every remainder: a whole pixel a column must not all go to one side
        foreach (double text in new[] { 1, 1.5, 2 })
        {
            var k = Make(true, weekly: 5, text: text, screen: new PhoneScreen(1280 + more, 720, 270));
            foreach (string part in new[] { "sub ", "item ", "gauge ", "reset" }) k.B.KeepsSides(part, eachRow: part == "sub ");
        }
    }
}
