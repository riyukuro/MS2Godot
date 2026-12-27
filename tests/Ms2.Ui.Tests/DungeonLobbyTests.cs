using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The dungeon lobby notice (UIDungeonLobby, uidungeonlobby.cpp) on its movie (needs MS2_DATA): the title and sub title the packet's
/// room and value give, and the web guide button for the raid groups. No test asserts a language-specific string.</summary>
[DataFixture]
public class DungeonLobbyTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static GameTables Tables()
    {
        var d = DataSets.Dir();
        packs ??= TestData.Packs(d);
        src ??= TestData.Movies(packs);
        return tables ??= GameTables.Shared(packs, "en");
    }

    static DungeonLobbyController Open(int roomId, int size, out UiHost host, bool guideRow = false)
    {
        var t = Tables();
        var model = new UiModel(t);
        if (guideRow)
        {
            model = new UiModel(GuideRows.Over(new GameTables(packs, "en"), "DungeonLobby"));
            model.Features.Add(UiController.WebGuideFeature);
        }
        var c = new DungeonLobbyController();
        c.OnRoomPacket(new DungeonWaiting(roomId, size));
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        host = new UiHost(p, c, model);
        Assert.That(host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors) + " missing: " + string.Join("; ", rt.Missing.Keys));
        for (int i = 0; i < 5; i++) p.Tick();
        return c;
    }

    static string Text(UiHost h, string name)
    {
        var n = h.Child(name);
        Assert.That(n, Is.Not.Null, name);
        var f = h.Has(n, "htmlText") ? n : h.Child("textField", n);
        return Rt.ToString(h.Get(f, "text"));
    }

    static DungeonRoomData RoomOfGroup(Func<int, bool> group)
    {
        var r = Tables().DungeonRooms.RoomList.FirstOrDefault(x => group(x.GroupType));
        if (r == null) Assert.Ignore("no room of that group");
        return r;
    }

    [Test]
    public void TheClientsTypeNameAndUiIdAreTheDialogs()
    {
        var c = new DungeonLobbyController();
        Assert.That(c.TypeName, Is.EqualTo("DungeonLobby"));
        Assert.That(DungeonLobbyController.UiId, Is.EqualTo(0x4f21));
    }

    [Test]
    public void TheLobbyAndTheMetersAreAlwaysOnDialogs()
    {
        // ctors SetFlag(0, 1): UIDungeonLobby @0x140e176a0, UIPartyDPSDialog @0x141a7b050, UIChaosDPSDialog @0x140e05460
        var book = new PartyBook();
        var records = new BattleRecordManager();
        Assert.That(new DungeonLobbyController().AlwaysOn, Is.True, "lobby");
        Assert.That(new PartyDpsController(book, records).AlwaysOn, Is.True, "party meter");
        Assert.That(new ChaosDpsController(book, records).AlwaysOn, Is.True, "chaos meter");
    }

    [Test]
    public void ThePacketSetsTheRoomAndTheSecondValue()
    {
        var c = new DungeonLobbyController();
        c.OnRoomPacket(new DungeonWaiting(77, 5));
        Assert.That((c.RoomId, c.Size), Is.EqualTo((77, 5)));
    }

    [Test]
    [GameData]
    public void TheTitleAndTheSubTitleCarryTheRoomAndTheValue()
    {
        var room = RoomOfGroup(g => g > 0);
        Open((int)room.Id, 7, out var h);
        string title = Text(h, "m_title"), sub = Text(h, "m_subTitle");
        string name = Tables().FieldEnteranceName((int)room.Id) ?? "";
        Assert.That(title, Does.Contain(name));
        Assert.That(sub, Does.Contain("7"));
    }

    [Test]
    [GameData]
    public void ARoomNotInTheTableLeavesTheTexts()
    {
        Open(int.MaxValue, 3, out var h);
        Assert.That(Text(h, "m_subTitle"), Does.Not.Contain("3").Or.Empty);
    }

    [Test]
    [GameData]
    public void TheWebGuideButtonMovesRightOfTheTitleForARaidAndStaysHiddenForEveryGroup()
    {
        var raid = RoomOfGroup(g => g == 2 || g == 3);
        Open((int)raid.Id, 1, out var hr);
        var web = hr.Child("m_webGuideButton");
        Assert.That(Rt.ToBoolean(hr.Get(web, "visible")), Is.False, "BindWebGuideButton hides it: no WebGuideTable row for the lobby");
        double x = Rt.ToNumber(hr.Get(web, "x")), titleX = Rt.ToNumber(hr.Get(hr.Child("m_title"), "x"));
        Assert.That(x, Is.GreaterThan(titleX));

        var normal = RoomOfGroup(g => g > 0 && g != 2 && g != 3);
        Open((int)normal.Id, 1, out var hn);
        Assert.That(Rt.ToBoolean(hn.Get(hn.Child("m_webGuideButton"), "visible")), Is.False);
    }

    /// <summary>UIDungeonLobby (uidungeonlobby.cpp:104-114) with a "DungeonLobby" WebGuide row and feature 0x5f on: the raid groups (2, 3)
    /// move the shown button to the right of the title; every other group hides it (m_pWebGuideButton->vfunc_4(false), :113).</summary>
    [Test]
    [GameData]
    public void TheWebGuideButtonShowsForARaidAndIsHiddenForEveryOtherGroup()
    {
        var raid = RoomOfGroup(g => g == 2 || g == 3);
        Open((int)raid.Id, 1, out var hr, guideRow: true);
        var web = hr.Child("m_webGuideButton");
        Assert.That(Rt.ToBoolean(hr.Get(web, "visible")), Is.True, "a raid keeps the bound button");
        Assert.That(Rt.ToNumber(hr.Get(web, "x")), Is.GreaterThan(Rt.ToNumber(hr.Get(hr.Child("m_title"), "x"))));

        var normal = RoomOfGroup(g => g > 0 && g != 2 && g != 3);
        Open((int)normal.Id, 1, out var hn, guideRow: true);
        Assert.That(Rt.ToBoolean(hn.Get(hn.Child("m_webGuideButton"), "visible")), Is.False, "a normal group hides it");
    }

    static DungeonLobbyController OpenDrawn(int roomId, int size, out UiHost host)
    {
        var c = new DungeonLobbyController();
        c.OnRoomPacket(new DungeonWaiting(roomId, size));
        var part = NativeLobbyTitle.NewHost(c);
        host = new UiHost(part.Player, c, new UiModel(Tables()));
        Assert.That(host.Load(), Is.True);
        return c;
    }

    /// <summary>What the engine draws says what the movie says and stands where it stands, on every screen.</summary>
    [Test]
    [GameData]
    public void TheDrawnTitleSaysAndStandsAsTheMovie()
    {
        var room = RoomOfGroup(g => g > 0);
        Open((int)room.Id, 7, out var movie);
        var c = OpenDrawn((int)room.Id, 7, out var drawn);
        Assert.That((c.Title.Title, c.Title.Line), Is.EqualTo((Text(movie, "m_title"), Text(movie, "m_subTitle"))));
        foreach (var (w, h) in new[] { (1922, 1082), (1282, 722), (2562, 1442), (3842, 1602) })
        {
            foreach (var host in new[] { movie, drawn }) { (host.Player.StageW, host.Player.StageH) = (w, h); host.Controller.Layout(w, h); }
            foreach (string axis in new[] { "x", "y" })
                Assert.That(Rt.ToNumber(drawn.Get(drawn.Entity, axis)), Is.EqualTo(Rt.ToNumber(movie.Get(movie.Entity, axis))).Within(.05), $"{axis} at {w}x{h}");
        }
    }

    [Test]
    [GameData]
    public void TheDrawnTitleOfAnUnknownRoomIsEmptyAndLeavesTheMouseToTheField()
    {
        var c = OpenDrawn(int.MaxValue, 3, out var h);
        Assert.That(c.Title.Title + c.Title.Line, Is.Empty);
        c.Title.Set("a", "b");
        Assert.That(c.Title.At(400, 40), Is.Null);
        Assert.That(c.PartHost.Look(960, 140), Is.EqualTo(default(Ms2.Ui.Touch.WindowLook)));
        c.Title.Drawn();
        c.Title.Set("a", "b");
        Assert.That(c.Title.Dirty, Is.False, "nothing is drawn again for the same texts");
        c.OnRoomPacket(new DungeonWaiting(1, 9));
        Assert.That(c.Title.Dirty, Is.False, "a second packet changes the values only, as in the client");
        c.Close();
        Assert.That(c.IsClosed, Is.True);
    }

    [Test]
    public void APhonesTitleStandsInTheMiddleBetweenThePartsBesideIt()
    {
        var part = new RectD(503, 100, NativeLobbyTitle.Wide, NativeLobbyTitle.High);
        foreach (var (w, h, dpi) in new[] { (3120, 1440, 512), (2400, 1080, 400), (1280, 720, 320) })
        {
            float left = w * .25f, right = w * .8f;
            var room = Phone.NoticeRoom.Of(new(w, h, dpi, 0), 1, .5f, 0, h * .5f, left, right);
            var (at, width, bottom) = Phone.PhoneTopPart.Of(room, part);
            double middle = at.X + (part.X + part.W / 2) * at.Scale, top = at.Y + part.Y * at.Scale;
            Assert.That(middle, Is.EqualTo(w / 2.0).Within(1));
            Assert.That(middle - width / 2 * at.Scale, Is.GreaterThan(left));
            Assert.That(middle + width / 2 * at.Scale, Is.LessThan(right));
            Assert.That(18 * at.Scale, Is.GreaterThanOrEqualTo(34.0 * Math.Min(h, w * 9 / 16.0) / 1440 * .99), "the small line's letters");
            Assert.That(top, Is.InRange(0, h * .03));
            Assert.That(bottom, Is.EqualTo(top + part.H * at.Scale).Within(1));
        }
    }
}
