using Maple2.PacketLib.Tools;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

using Bench = PlainBench<DungeonControlCenterController, FinderWindow, PhoneFinderWindow, FinderModel>;

/// <summary>The dungeon finder drawn by the engine, as the desktop's window and as the phone's page.</summary>
[DataFixture]
public class FinderWindowTests
{
    static readonly bool[] Forms = { false, true };
    static readonly PerDataSet<PackSet> packs = new();
    static readonly string[] PhoneNames = { "tab levels", "tab events", "bookmarks", "search", "match", "cancel match", "setting", "steps" };

    sealed class Case
    {
        public Bench B;
        public readonly PartyBook Book = new();
        public readonly List<IOutPacket> Sent = new();
        public readonly List<string> Log = new();
        public bool Blocked;
        public FinderModel M => B.Model;

        /// <summary>The same press in both forms.</summary>
        public void Do(FinderPart part, int index = 0, int times = 1)
        {
            if (B.Pc == null)
            {
                B.Tap(part switch
                {
                    FinderPart.LevelTab => "tab levels", FinderPart.EventTab => "tab events", FinderPart.Bookmark => "bookmarks", FinderPart.Search => "search",
                    FinderPart.Match => "match", FinderPart.CancelMatch => "cancel match", FinderPart.Setting => "setting", FinderPart.Detail => "steps",
                    FinderPart.Level => "level " + index, FinderPart.Lobby => "lobby " + index, FinderPart.Tile => "room " + index,
                    _ => throw new ArgumentOutOfRangeException(nameof(part)),
                }, times);
                return;
            }
            var (x, y) = Where(part, index);
            B.Press(x, y, times);
        }

        /// <summary>The middle of a part, searched in the window itself: a part nothing hits is a failure.</summary>
        (double X, double Y) Where(FinderPart part, int index)
        {
            var (x0, y0, x1, y1) = (double.MaxValue, double.MaxValue, 0.0, 0.0);
            for (double y = 1; y < FinderWindow.H; y += 4)
                for (double x = 1; x < FinderWindow.W; x += 4)
                    if (B.Pc.HitTest(x, y) == new PlaceHit((int)part, index)) (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
            Assert.That(x1, Is.GreaterThan(0), $"nothing hits {part} {index}");
            return ((x0 + x1) / 2, (y0 + y1) / 2);
        }

        public void Hear(PartyMessage message) { Book.Apply(message, 1, false); B.C.OnPartyApplied(message); B.Settle(); }
    }

    static Case Make(bool phone, ushort level = 60, double text = 1, PhoneScreen? screen = null)
    {
        var set = packs.Value ??= TestData.Packs(DataSets.Dir());
        var tables = GameTables.Shared(set, "en");
        var k = new Case();
        var c = new DungeonControlCenterController(k.Book)
        {
            PreloadTables = tables, LocalPlayer = () => (level, 0u), SelfCharacterId = () => 1, Send = k.Sent.Add, PartySearchBlocked = () => k.Blocked,
            SessionBlocksDungeon = () => k.Blocked,
            TogglePartySearch = () => k.Log.Add("search"), TogglePopupDetail = () => k.Log.Add("steps"), OpenBookmarkRoomDialog = () => k.Log.Add("bookmarks"),
            OpenSetting = _ => k.Log.Add("setting"), OpenRoomDialog = id => k.Log.Add("room " + id),
        };
        var model = new UiModel(tables) { HasLocalPlayer = true };
        for (int f = 0; f < 0x200; f++) model.Features.Add(f);
        k.B = new Bench(c, model, static c => new FinderWindowHost(c), static kit => new PhoneFinderWindow(kit), phone, text, screen);
        k.B.Settle();
        return k;
    }

    static byte[] Bytes(IOutPacket p) { var w = new ByteWriter(); p.Write(w); return w.Buffer.AsSpan(0, w.Length).ToArray(); }
    static int LobbyGroup(Case k)
    {
        for (int level = k.M.Levels.Count; level >= 0; level--)
        {
            if (level == k.M.Levels.Count) k.Do(FinderPart.EventTab);
            else { k.Do(FinderPart.LevelTab); k.Do(FinderPart.Level, level); }
            for (int i = 0; i < k.M.Groups.Count; i++) if (k.M.Groups[i].HasLobby) return i;
        }
        return -1;
    }

    [Test, GameData]
    public void TheListIsTheMoviesListInItsOrder()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            Assert.That(k.M.Levels, Is.Not.Empty);
            Assert.That((k.M.Tab, k.M.Level), Is.EqualTo((FinderModel.LevelTab, k.M.Levels.ToList().FindLastIndex(static l => l <= 60))));
            Assert.That(k.M.Groups.SelectMany(static g => g.Rooms), Is.Not.Empty);
            Assert.That(k.M.Groups.Skip(1).Any(static g => g.Recommended), Is.False, "the recommended rooms stand first");
            Assert.That(k.M.Groups.SelectMany(static g => g.Rooms).All(static r => r.Id != 0 && r.Title.Length > 0 && r.Banner.Length > 0), Is.True);
        }
    }

    [Test, GameData]
    public void TheTilesLieWhereTheMovieHasThem()
    {
        var k = Make(false);
        var at = k.B.Pc.Layout;
        Assert.That(at.Headers[0].Y, Is.EqualTo(412), "scenario list");
        Assert.That(at.Tiles[0].Box.Y - at.Headers[0].Y, Is.InRange(45, 46));
        k.Do(FinderPart.EventTab);
        Assert.That(at.Headers[0].Y, Is.EqualTo(230), "event list");
        Assert.That(k.B.Pc.Scroll.ThumbHeight, Is.EqualTo(741 / 2.0).Within(0.01));
        foreach (var t in at.Tiles)
            Assert.That(t.Box.X >= FinderWindow.ListX && t.Box.Right() <= 1337, Is.True, t.ToString());
    }

    /// <summary>The global version's file has the info sign too small to see: nothing answers there then.</summary>
    [Test]
    public void AnInfoSignThatIsNotShownTakesNoMouse()
    {
        const double x = 909, y = 82;
        Assert.Multiple(() =>
        {
            Assert.That(new FinderWindow().HitTest(x, y).Part, Is.EqualTo((int)FinderPart.Info));
            Assert.That(new FinderWindow(info: false).HitTest(x, y).Part, Is.Not.EqualTo((int)FinderPart.Info));
        });
    }

    [Test, GameData]
    public void TheListEndsWithItsLastRoomInView()
    {
        foreach (bool events in Forms)
        {
            var k = Make(false);
            if (events) k.Do(FinderPart.EventTab);
            var w = k.B.Pc;
            for (int i = w.Scroll.Last; i > 0; i--) w.Wheel(700, 700, -1);
            k.B.Settle();
            Assert.That(w.Scroll.First, Is.EqualTo(w.Scroll.Last));
            int rooms = k.M.Groups.Sum(static g => g.Rooms.Count);
            var last = w.Layout.Tiles.Single(t => t.Index == rooms - 1);
            Assert.That(last.Box.Y + last.Box.H, Is.LessThanOrEqualTo(w.ListTop + w.ListView + 0.5));
        }
    }

    [Test, GameData]
    public void ADoublePressSearchesOnceAndTheAnswerTurnsTheButton()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            k.Do(FinderPart.Match, times: 2);
            Assert.That(k.Sent.Select(static p => p.GetType()), Is.EqualTo(new[] { typeof(PartyDungeonMatchRequest) }));
            Assert.That((k.M.MatchWaits, k.M.Matching), Is.EqualTo((true, false)), "nothing changes before the answer");
            k.Hear(new PartyDungeonMatchRegister(1, true, false, 0xff));
            Assert.That((k.M.MatchWaits, k.M.Matching), Is.EqualTo((false, true)));
            k.Do(FinderPart.CancelMatch, times: 2);
            Assert.That(k.Sent.Select(static p => p.GetType()), Is.EqualTo(new[] { typeof(PartyDungeonMatchRequest), typeof(PartyDungeonMatchCancelRequest) }));
            k.Hear(new PartyDungeonMatchRegister(1, false, false, 0));
            Assert.That((k.M.MatchWaits, k.M.Matching), Is.EqualTo((false, false)));
            k.Do(FinderPart.Match);
            Assert.That(k.Sent, Has.Count.EqualTo(3));
        }
    }

    [Test, GameData]
    public void ARefusalFreesTheSearch()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            k.Do(FinderPart.Match);
            k.Hear(new PartyResult(1, ""));
            Assert.That((k.M.MatchWaits, k.M.Matching), Is.EqualTo((false, false)));
            k.Do(FinderPart.Match);
            Assert.That(k.Sent, Has.Count.EqualTo(2));
            k.B.C.OnMatchRefused();
            Assert.That(k.M.MatchWaits, Is.False, "a match error is an answer too");
            k.B.C.SendRoomDungeon((int)k.M.Groups[LobbyGroup(k)].GroupType);
            Assert.That(k.M.LobbyWaits, Is.True);
            k.B.C.OnRoomRefused();
            Assert.That(k.M.LobbyWaits, Is.False);
        }
    }

    [Test, GameData]
    public void TheWeeksCountBeginsAgainAtItsReset()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            long now = 1_000_000;
            k.B.C.Records.ServerTime = () => now;
            string none = k.M.Reward.Weekly;
            const uint week = DungeonControlCenterController.WeeklyRecordRoom;
            k.B.C.Records.Apply(new RoomDungeonReply(RoomDungeonKind.AddRecord, 6, Array.Empty<DungeonRoomRecord>(),
                new DungeonRoomRecord(week, now + 100, 2, 1, now + 100, 0, 0, 0, 1, -1, 0, -1, 0) { Key = week }, 0, 0, 0,
                Array.Empty<ClosingPhotoEntry>(), 0, 0, Array.Empty<DungeonRankRewardEntry>(), null, 0, 0));
            k.B.C.OnRewardPacket(6);
            Assert.That(k.M.Reward.Weekly, Is.Not.EqualTo(none), "a clear while it is open");
            now += 100;
            k.B.C.Tick();
            Assert.That(k.M.Reward.Weekly, Is.EqualTo(none));
        }
    }

    [Test, GameData]
    public void AnAnswerThatNeverComesFreesTheSearchAndTheLobbyAfterAWhile()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            long now = 1000;
            k.B.C.Waiting.Now = () => now;
            k.Do(FinderPart.Match);
            now += 4900;
            k.B.C.Tick();
            Assert.That(k.M.MatchWaits, Is.True, "still waiting");
            now += 200;
            k.B.C.Tick();
            Assert.That(k.M.MatchWaits, Is.False, "given up");
            k.Do(FinderPart.Match);
            Assert.That(k.Sent, Has.Count.EqualTo(2));
            k.B.C.SendRoomDungeon((int)k.M.Groups[LobbyGroup(k)].GroupType);
            Assert.That((k.M.LobbyWaits, k.Sent.Count), Is.EqualTo((true, 3)));
            now += 5100;
            k.B.C.Tick();
            Assert.That((k.M.LobbyWaits, k.M.MatchWaits), Is.EqualTo((false, false)));
        }
    }

    [Test, GameData]
    public void ItClosesWhileTheSearchWaitsAndALateAnswerDoesNothing()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            k.Do(FinderPart.Match);
            k.B.C.EscapeKey();
            k.B.Settle();
            Assert.That(k.B.C.IsClosed, Is.True);
            var late = new PartyDungeonMatchRegister(1, true, false, 0xff);
            k.Book.Apply(late, 1, false);
            Assert.DoesNotThrow(() => k.B.C.OnPartyApplied(late));
            Assert.That(k.Sent, Has.Count.EqualTo(1));
        }
    }

    [Test, GameData]
    public void WhoMayNotSearchSendsNothing()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            k.Blocked = true;
            k.Hear(new PartyDungeonMatchRegister(1, false, false, 0));
            Assert.That((k.M.FindEnabled, k.M.SearchEnabled), Is.EqualTo((false, false)));
            foreach (var part in new[] { FinderPart.Match, FinderPart.Search, FinderPart.Setting }) k.Do(part, times: 2);
            Assert.That((k.Sent.Count, k.Log.Count), Is.EqualTo((0, 0)));
        }
    }

    [Test, GameData]
    public void ALobbyIsAskedForOncePerPress()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            int group = LobbyGroup(k);
            if (group < 0) Assert.Fail("no group with a lobby in any list");
            uint type = k.M.Groups[group].GroupType;
            if (!phone)
            {
                int step = k.B.Pc.Scroll.First;
                while (k.B.Pc.Layout.Headers.All(h => h.Group != group || h.Y + 40 > k.B.Pc.ListTop + k.B.Pc.ListView) && step < k.B.Pc.Scroll.Last)
                    { k.B.Pc.Wheel(600, 600, -1); step++; k.B.Settle(); }
            }
            k.Do(FinderPart.Lobby, group, 2);
            Assert.That(k.Sent.Select(Bytes), Is.EqualTo(new[] { new[] { (byte)DungeonControlCenterController.LobbyOfGroup((int)type) } }), phone ? "phone" : "desktop");
            Assert.That(k.M.LobbyWaits, Is.True);
            k.Do(FinderPart.EventTab);
            Assert.That((k.M.Tab, k.M.LobbyWaits), Is.EqualTo((FinderModel.EventTab, false)));
            Assert.That(k.Sent, Has.Count.EqualTo(1));
        }
    }

    [Test, GameData]
    public void TheTabsAndLevelsChangeTheListAndTheTilesOpenTheirRoom()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            for (int i = 0; i < k.M.Levels.Count; i++)
            {
                k.Do(FinderPart.Level, i);
                Assert.That(k.M.Level, Is.EqualTo(i));
                var first = k.M.Groups.SelectMany(static g => g.Rooms).First();
                k.Log.Clear();
                k.Do(FinderPart.Tile);
                Assert.That(k.Log, Is.EqualTo(new[] { "room " + first.Id }));
            }
            k.Do(FinderPart.EventTab);
            Assert.That(k.M.Tab, Is.EqualTo(FinderModel.EventTab));
            Assert.That(k.M.Groups.Any(static g => g.Recommended), Is.False);
            k.Do(FinderPart.LevelTab);
            Assert.That(k.M.Tab, Is.EqualTo(FinderModel.LevelTab));
            Assert.That(k.Sent, Is.Empty);
        }
    }

    [Test, GameData]
    public void TheFirstGroupTileIsChosenUntilAnotherIsPressed()
    {
        var k = Make(false);
        var w = k.B.Pc;
        int count = k.M.Groups.Sum(static g => g.Rooms.Count), first = k.M.Groups.Where(static g => g.Recommended).Sum(static g => g.Rooms.Count);
        string Chosen() => string.Join(",", Enumerable.Range(0, count).Where(i => w.Chosen(new((int)FinderPart.Tile, i))));
        Assert.That(Chosen(), Is.EqualTo($"{first}"));
        Assert.That(first, Is.GreaterThan(0), "a list with recommended rooms");
        k.Do(FinderPart.Tile, 0);
        Assert.That(Chosen(), Is.EqualTo($"{first}"), "a recommended tile does not take the mark");
        k.Do(FinderPart.Tile, first + 1);
        Assert.That(Chosen(), Is.EqualTo($"{first + 1}"));
        k.Do(FinderPart.Level, k.M.Level == 0 ? 1 : 0);
        first = k.M.Groups.Where(static g => g.Recommended).Sum(static g => g.Rooms.Count);
        count = k.M.Groups.Sum(static g => g.Rooms.Count);
        Assert.That(Chosen(), Is.EqualTo(first < count ? $"{first}" : ""), "a new list starts anew");
    }

    [Test, GameData]
    public void EveryOtherButtonOpensItsWindowOnce()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            foreach (var part in new[] { FinderPart.Search, FinderPart.Setting, FinderPart.Bookmark, FinderPart.Detail }) k.Do(part);
            Assert.That(k.Log, Is.EqualTo(new[] { "search", "setting", "bookmarks", "steps" }));
            Assert.That(k.Sent, Is.Empty);
        }
    }

    [Test, GameData]
    public void TheCrossClosesItOnce()
    {
        var k = Make(false);
        int closed = 0;
        k.B.C.Unloaded += () => closed++;
        k.B.Press(1349, 29, 2);
        k.B.Settle();
        Assert.That((k.B.C.IsClosed, closed), Is.EqualTo((true, 1)));
    }

    [Test, GameData]
    public void ThePadReachesEveryPart()
    {
        foreach (bool events in Forms)
        {
            var k = Make(false);
            if (events) k.Do(FinderPart.EventTab);
            k.B.Pad();
            Assert.That(k.Sent, Is.Empty);
        }
    }

    /// <summary>With larger texts the words on the buttons are larger too, not only those of the tabs beside them.</summary>
    [Test, GameData]
    public void TheButtonsFollowTheTextSize()
    {
        static int[] Sizes(double text, Func<string, string> words)
        {
            var page = Make(true, text: text).B;
            if (words != null) { page.Phone.Translate = words; page.Phone.MarkAll(); page.Phone.Settle(); }
            return new[] { "steps", "search", "setting", "match", "bookmarks", "tab levels" }.Select(name => page.Find(name).Value.Part.Texts[0].Size).ToArray();
        }
        var (small, large) = (Sizes(1, static _ => "Go"), Sizes(1.3, static _ => "Go"));
        Assert.That(small, Is.All.EqualTo(small[5]));
        Assert.That(large, Is.All.EqualTo(large[5]));
        Assert.That(large[0], Is.GreaterThan(small[0]));
        // long words make the letters of the whole column smaller
        foreach (double text in new[] { 1, 1.3, 2 }) Assert.That(Sizes(text, null).Take(4).Distinct().Count(), Is.EqualTo(1), "text " + text);
    }

    /// <summary>A long heading over the week's count keeps the page's margin.</summary>
    [Test, GameData]
    public void ALongHeadingKeepsThePagesMargin()
    {
        var page = Make(true, text: 2, screen: new PhoneScreen(1280, 720, 270)).B;
        page.Phone.Translate = static key => key.EndsWith("reward_count", StringComparison.Ordinal) ? "Ausgeräumte Dungeons der Woche" : "Go";
        page.Phone.MarkAll();
        page.Phone.Settle();
        var area = page.Phone.Areas.Single(static a => a.Parts.Any(static p => p.Name == "reward head"));
        var head = area.Parts.Single(static p => p.Name == "reward head").Box;
        int edge = 2 * page.Phone.Kit.M.Gap;
        Assert.That(head.X - area.Box.X, Is.GreaterThanOrEqualTo(edge - 1));
        Assert.That(area.Box.Right - head.Right, Is.GreaterThanOrEqualTo(edge - 1));
    }

    [Test, GameData]
    public void ThePageFitsEveryPhone()
    {
        foreach (var screen in new[] { PhonePartsTests.Phone, new PhoneScreen(2400, 1080, 400, Left: 100), new PhoneScreen(1280, 720, 270) })
            foreach (double text in new[] { 1, 1.5, 2 })
            {
                var k = Make(true, text: text, screen: screen);
                k.B.FitsFingers();
                foreach (string name in PhoneNames) if (name != "cancel match") Assert.That(k.B.Find(name), Is.Not.Null, name);
                // the reward's lines above, the buttons below: no line under a button, and none in the next
                var side = k.B.Phone.Areas.First(static a => a.Name == "side");
                var clicks = side.Parts.Where(static p => p.Clicks).ToList();
                foreach (var p in side.Parts.Where(static p => !p.Clicks))
                    foreach (var c in clicks)
                        Assert.That(p.Box.H == 0 || p.Box.Bottom <= c.Box.Y || p.Box.Y >= c.Box.Bottom || p.Box.X >= c.Box.Right || p.Box.Right <= c.Box.X, Is.True,
                            $"{p.Name} {p.Box} under {c.Name} {c.Box} on {screen.Width} at {text}");
                var rooms = k.B.Phone.Areas.First(static a => a.Name == "rooms");
                Assert.That(rooms.List.View.H, Is.GreaterThanOrEqualTo(rooms.List.Row * 0.9), $"about a row of rooms fits on {screen.Width} at {text}");
            }
    }

    [Test, GameData]
    public void OpenedAgainInTheSameFrameItIsWhole()
    {
        foreach (bool phone in Forms)
        {
            var k = Make(phone);
            k.B.C.EscapeKey();
            var again = Make(phone);
            again.Do(FinderPart.Match);
            Assert.That((k.Sent.Count, again.Sent.Count), Is.EqualTo((0, 1)));
        }
    }

    [Test, GameData]
    public void TheWindowIsWholeOnEveryStage() => Make(false).B.StaysWhole();
}

static class ChatRectEdges
{
    public static double Right(this ChatRect r) => r.X + r.W;
}
