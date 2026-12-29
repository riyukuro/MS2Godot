using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The house on a phone (<see cref="PhoneHouseWindow"/>) over the controllers of the client's own windows: which buttons each player
/// has, that a tap calls what the movie's click calls, and where the card, the row and the page stand.</summary>
[DataFixture]
public class PhoneHouseWindowTests
{
    static readonly string[] Frames = ["default", "default_craft", "design", "design_craft", "blueprint", "blueprint_craft", "other", "other_craft"];

    /// <summary>The player's house in the state a frame of the menu is for.</summary>
    static HomeMenuDialogTests.Host HostOf(string frame) => new()
    {
        InCubeMode = frame.EndsWith("_craft"), OwnsHome = !frame.StartsWith("other"), CanChange = !frame.StartsWith("other"), CanEditHome = true,
        PlotMode = frame.StartsWith("design") ? 1 : frame.StartsWith("blueprint") ? 3 : 0,
    };

    static HomeMenuDialogController MenuOf(HomeMenuDialogTests.Host h) => new(h)
    {
        SystemNotice = s => h.Log.Add("notice " + s), ShowBox = b => h.Log.Add("box " + b.Msg), CommonText = id => "common" + id, Str = k => k,
        CallMovie = (_, _) => { }, SetMember = (_, _, _) => { }, ChildButton = _ => null,
    };

    static PhoneHouseWindow Window(double text = 1, PhoneScreen? screen = null)
    {
        var s = screen ?? PhonePartsTests.Phone;
        var w = new PhoneHouseWindow(new PhoneKit(new PhoneMetrics(s, PhoneHouseWindow.LayoutWidth, text), new PhonePartsTests.Letters()));
        w.Place(new PhoneRect(w.M.SafeLeft, w.M.Gap, w.M.SafeRight - w.M.SafeLeft, w.M.SafeBottom - w.M.Gap), [], new PhoneRect(700, 16, 1200, 1130));
        return w;
    }

    static PhonePart Part(PhoneHouseWindow w, PhoneArea a, string name) { w.Settle(); return a.Find(name); }

    double now = 10;
    void Tap(PhoneHouseWindow w, PhoneArea a, string name)
    {
        w.Clock = () => now;
        var p = Part(w, a, name);
        Assert.That(p, Is.Not.Null, name + " is there");
        if (!a.Parts.Contains(p)) { a.List.Show(p); w.Mark(a); p = Part(w, a, name); }
        var b = a.Parts.Contains(p) ? p.Box : p.Box.Moved(a.List.View.X, a.List.View.Y - a.List.Scroll.Offset);
        w.MouseDown(b.X + b.W / 2.0, b.Y + b.H / 2.0);
        w.Settle();
        w.MouseUp(b.X + b.W / 2.0, b.Y + b.H / 2.0, false);
        now += 1;
        w.Settle();
    }

    static string[] Tools(PhoneHouseWindow w)
    {
        w.Settle();
        return w.Page.List.Parts.Where(p => p.Kind == PhoneKind.Button && p.Name.StartsWith("m_")).Select(p => p.Name).ToArray();
    }

    /// <summary>The buttons of a state are the ones the movie's frame of that name has.</summary>
    [Test, GameData]
    public void TheToolsOfEachStateAreTheMoviesButtons()
    {
        foreach (string frame in Frames)
        {
            var packs = TestData.Packs(DataSets.Dir());
            var c = new HomeMenuDialogController(HostOf(frame));
            var (rt, p) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
            (p.StageW, p.StageH) = (1280, 720);
            var h = new UiHost(p, c, new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true });
            Assert.That(h.Load(), Is.True, string.Join("; ", rt.Errors));
            for (int i = 0; i < 5; i++) p.Tick();
            Assert.That(c.GetStateFrameName(), Is.EqualTo(frame));
            var shown = HomeMenuDialogController.AllTools.Where(t => h.Child(t.Button) is AsDisplayObject { Parent: not null } b && Rt.ToBoolean(h.Get(b, "visible")))
                .OrderBy(t => Rt.ToNumber(h.Get(h.Child(t.Button), "x"))).Select(t => t.Button);
            Assert.That(HomeMenuDialogController.ToolsOf(frame).Select(t => t.Button), Is.EqualTo(shown), frame);
            foreach (var t in HomeMenuDialogController.ToolsOf(frame))
            {
                var (selected, enabled) = c.StateOf(t.Button);
                Assert.That(Rt.ToBoolean(h.Get(h.Child(t.Button), "enabled")), Is.EqualTo(enabled ?? true), $"{frame} {t.Button} enabled");
                Assert.That(Rt.ToBoolean(h.Get(h.Child(t.Button), "selected")), Is.EqualTo(selected ?? false), $"{frame} {t.Button} selected");
            }
        }
    }

    /// <summary>In every state each tool of the page does what the same call of the movie does, and one that is off does nothing.</summary>
    [Test]
    public void ATapOnAToolIsTheMoviesClick([Values] bool shops)
    {
        foreach (string frame in Frames)
        {
            foreach (var tool in HomeMenuDialogController.ToolsOf(frame))
            {
                var (tapped, clicked) = (HostOf(frame), HostOf(frame));
                (tapped.Shop, tapped.Blueprints, clicked.Shop, clicked.Blueprints) = (shops, shops, shops, shops);
                var w = Window();
                var menu = MenuOf(tapped);
                w.Follow(menu, null, null);
                w.OpenPage(true);
                Assert.That(Tools(w), Is.EqualTo(HomeMenuDialogController.ToolsOf(frame).Select(t => t.Button)), frame);
                bool off = menu.StateOf(tool.Button).Enabled == false;
                Assert.That(Part(w, w.Page, tool.Button).Look, Is.EqualTo(off ? PhoneLook.Off : menu.StateOf(tool.Button).Selected == true ? PhoneLook.CellOn : PhoneLook.Cell), $"{frame} {tool.Button}");
                tapped.Log.Clear();
                bool on = menu.StateOf(tool.Button).Selected == true, picture = tool.Button == "m_screenshot";
                Tap(w, w.Page, tool.Button);
                Assert.That(w.Open, Is.EqualTo(off || !(picture || !on && tool.Button is ("m_craftMode" or "m_freeCamera"))), $"{frame} {tool.Button}: a tool that needs the view closes the page");
                if (picture) Assert.That(tapped.Log.Where(l => !l.StartsWith("bp False")), Is.Empty, "the picture waits for the closed page");
                for (int i = 0; i < 4; i++) w.Tick(0.01);
                if (!off) MenuOf(clicked).OnCallback(tool.Call, []);
                Assert.That(tapped.Log.Where(l => !l.StartsWith("bp False")), Is.EqualTo(clicked.Log.Where(l => !l.StartsWith("bp False"))), $"{frame} {tool.Button}");
                Assert.That(off || clicked.Log.Count > 0, Is.True, $"{frame} {tool.Button} does something");
            }
        }
    }

    /// <summary>A guest's card says the owner's words without anything opened; the page has the guest's buttons, each the movie's call.</summary>
    [Test, GameData]
    public void AGuestReadsTheOwnersWordsAndHasTheGuestsButtons()
    {
        var (c, e, boxes) = HomeInfoDialogTests.Open(new HomeInfoDialogTests.Env { CubeMap = HomeInfoDialogTests.House(77, "Mind\nthe step"), InOwnersHouse = false });
        var w = Window();
        w.Follow(MenuOf(HostOf("other")), c, null);
        w.Settle();
        Assert.That((w.Card.Hidden, w.CardWords, w.Tabs.Count), Is.EqualTo((false, "Mind the step", 1)));
        Tap(w, w.Card, "card");
        Assert.That((w.Open, w.Card.Hidden), Is.EqualTo((true, true)));
        string[] Names() => w.Page.List.Parts.Where(p => p.Kind == PhoneKind.Button).Select(p => p.Name).ToArray();
        w.Settle();
        Assert.That(Names(), Is.EqualTo(new[] { "vote", "book", "report", "leave", "m_freeCamera", "m_screenshot" }));
        Tap(w, w.Page, "book");
        Tap(w, w.Page, "leave");
        Assert.That(e.Calls, Is.EqualTo(new[] { "toggle " + HomeInfoDialogController.VisitorsBookUiId.ToString("x"), "leave" }));
        long reported = 0;
        c.Report = (owner, _) => reported = owner;
        Tap(w, w.Page, "report");
        Assert.That(reported, Is.EqualTo(77), "the report is about the owner");

        // after today's vote its button is off
        e.VoteDoneToday = true;
        w.Renew();
        Assert.That(Part(w, w.Page, "vote").Why, Is.Not.Null);
        // the feature takes the book away
        e.Features.Clear();
        w.Renew();
        w.Settle();
        Assert.That(Names(), Does.Not.Contain("book"));
    }

    /// <summary>In every state the page has the parts of the frame the panel of the movie shows: the owner's words, the services, the
    /// guest's buttons, the blueprint's name, and the money for building.</summary>
    [Test, GameData]
    public void TheHousesPartsAreTheOnesOfTheMoviesFrame([Values(0, 1, 2)] int plot, [Values] bool building, [Values] bool own, [Values] bool delegated)
    {
        var (c, _, _) = HomeInfoDialogTests.Open(new HomeInfoDialogTests.Env
            { CubeMap = HomeInfoDialogTests.House(own ? 42 : 77, plotMode: (byte)plot), InCubeMode = building, InOwnersHouse = delegated });
        var panel = c.Host.Child("m_homeInfoPanel");
        bool Has(string name, object of = null) => c.Host.Child(name, of ?? panel) is AsDisplayObject { Parent: not null } o && Rt.ToBoolean(c.Host.Get(o, "visible"));
        var frame = Has("m_itemName") ? HomeInfoDialogController.Form.Preview : Has("m_bank") ? HomeInfoDialogController.Form.Self
            : Has("m_recommend") ? HomeInfoDialogController.Form.Other : HomeInfoDialogController.Form.Construct;
        Assert.That(c.Shown, Is.EqualTo(frame));
        Assert.That(c.BuildPartShown, Is.EqualTo(Has("m_homeConvenientPanel")), "the money for building");
        Assert.That(c.Building, Is.EqualTo(building));

        var w = Window();
        var host = HostOf(own ? "default" : "other");
        (host.InCubeMode, host.PlotMode, host.InOwnersHouse) = (building, plot, delegated);
        w.Follow(MenuOf(host), c, null);
        w.Settle();
        Assert.That((w.BuildRow.Hidden, w.Card.Hidden), Is.EqualTo((!building, building)), "the build keys are there in the build mode only");
        if (frame == HomeInfoDialogController.Form.Construct) Assert.That(w.CardWords, Is.EqualTo(PhoneHouseWindow.HouseKey), "no owner's words in this frame");
        w.OpenPage(true);
        foreach (var tab in w.Tabs.ToArray())
        {
            w.Choose(tab);
            w.Settle();
            Assert.That(w.Page.List.Parts, Is.Not.Empty, $"{tab} is an empty page");
        }
    }

    /// <summary>A guest whom the owner lets build has no key for it on a phone: the page has the button, from the moment the right comes.</summary>
    [Test, GameData]
    public void AGuestWhoMayBuildCanStartAndStopIt()
    {
        var (c, _, _) = HomeInfoDialogTests.Open(new HomeInfoDialogTests.Env { CubeMap = HomeInfoDialogTests.House(77), InOwnersHouse = false });
        var host = HostOf("other");
        var w = Window();
        w.Follow(MenuOf(host), c, null);
        w.OpenPage(true);
        Assert.That(Tools(w), Is.EqualTo(new[] { "m_freeCamera", "m_screenshot" }));
        host.InOwnersHouse = true;
        c.UpdateBalance();      // the answer that brings the right
        Assert.That(Tools(w), Is.EqualTo(new[] { "m_craftMode", "m_freeCamera", "m_screenshot" }));
        Assert.That(w.Tabs, Has.Count.EqualTo(1), "still a guest's page");
        host.Log.Clear();
        Tap(w, w.Page, "m_craftMode");
        Assert.That((w.Open, host.Log.Count), Is.EqualTo((false, 1)), string.Join(", ", host.Log));
        host.InCubeMode = true;
        w.Renew();
        w.OpenPage(true);
        Assert.That(Tools(w), Is.EqualTo(new[] { "m_craftMode", "m_screenshot" }));
        Tap(w, w.Page, "m_craftMode");
        Assert.That(host.Log, Has.Count.EqualTo(2), string.Join(", ", host.Log));
        (host.InCubeMode, host.PlotMode) = (false, 2);
        w.Renew();
        Assert.That(Tools(w), Does.Not.Contain("m_craftMode"), "nobody builds in a blueprint that is looked at");
    }

    [Test, GameData]
    public void TheOwnersPageHasTheOwnersButtonsAndTheHelpers()
    {
        var e = new HomeInfoDialogTests.Env { CubeMap = HomeInfoDialogTests.House(42) };
        e.CubeMap.SetBalance(1_234_567, 89);
        var (c, _, _) = HomeInfoDialogTests.Open(e);
        var w = Window();
        w.Follow(MenuOf(HostOf("default")), c, null);
        w.OpenPage(true);
        w.Choose(PhoneHouseWindow.Tab.House);
        w.Settle();
        string Texts() => string.Join("|", w.Page.List.Parts.SelectMany(p => p.Texts).Select(t => t.Text));
        Assert.That(Texts(), Does.Contain("Welcome").And.Contain("Addr").And.Contain("4/12").And.Contain("1,234,567").And.Contain("89"));
        foreach (string name in new[] { "edit", "book", "bank", "doctor", "leave", "budget" }) Tap(w, w.Page, name);
        Assert.That(e.Calls, Does.Contain("bank").And.Contain("doctor").And.Contain("leave"));
        Assert.That(e.Calls.Count(x => x.StartsWith("open") || x.StartsWith("toggle")), Is.GreaterThanOrEqualTo(2), "the owner's words and the book: " + string.Join(", ", e.Calls));

        // while the bank waits its button is off and says how long
        e.Cooldowns.SetBank(e.ServerTime + 90_000);
        w.Renew();
        w.Settle();
        if (c.CallsWait.BankMs > 0) Assert.That(Part(w, w.Page, "bank").Why, Is.Not.Null);
    }

    /// <summary>The card, the row and the page: one shows at a time, the back key closes the page, and something else that opens hides the card.</summary>
    [Test]
    public void OneOfTheFormsShows()
    {
        var host = HostOf("default");
        var w = Window();
        var menu = MenuOf(host);
        w.Follow(menu, null, null);
        (bool, bool, bool) Shown() { w.Settle(); return (!w.Card.Hidden, !w.BuildRow.Hidden, !w.Page.Hidden); }
        Assert.That(Shown(), Is.EqualTo((true, false, false)));
        w.Away = true;
        Assert.That(Shown(), Is.EqualTo((false, false, false)));
        w.Away = false;
        w.OpenPage(true);
        Assert.That(Shown(), Is.EqualTo((false, false, true)));
        w.Back();
        Assert.That(Shown(), Is.EqualTo((true, false, false)));
        host.InCubeMode = true;
        menu.UpdateButtons();
        Assert.That(Shown(), Is.EqualTo((false, true, false)), "the controller's news come to it");
        var keys = new List<int>();
        w.BuildTapped = keys.Add;
        foreach (var p in w.BuildRow.Parts.Where(p => p.Tap != null && p.Name != "house").ToArray()) Tap(w, w.BuildRow, p.Name);
        Assert.That(keys, Is.EqualTo(new[] { 0x39, 0x12, 0x13, 0x11, 0x1f, 0x21, 0x2e, 0x1e }));
        w.Unfollow();
        menu.UpdateButtons();
        Assert.That(menu.Changed, Is.Null, "it lets the controller go");
    }

    static readonly PhoneScreen[] Screens =
        [PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(2640, 1080, 420, Left: 120), new(1920, 1200, 420, Left: 60), new(960, 540, 220), new(1440, 1080, 400, Left: 110)];

    /// <summary>The page's room is clear of the stick and of every button, and a page of three columns of fingers fits in it.</summary>
    [Test]
    public void ThePageIsClearOfTheThumbs([ValueSource(nameof(Screens))] PhoneScreen s, [Values] bool left)
    {
        var t = new TouchLayout();
        t.Resolve(s.Width, s.Height, (float)s.Dpi, 100, left, s.Left, s.Top, s.Right, s.Bottom, compact: true);
        for (int i = 0; i < TouchLayout.Buttons; i++) t.Show((TouchButton)i, true);
        var m = new PhoneMetrics(s, PhoneHouseWindow.LayoutWidth);
        var r = PhoneHouseRoom.Page(t, m, (int)(s.Height * .85));
        Assert.That(r.W >= 4 * m.Button && r.H >= PhoneHouseRoom.HeadHeight(m) + PhoneHouseRoom.Edge(m) + 2 * m.Button + m.Gap, Is.True, $"{r} holds the page");
        Assert.That(r.W, Is.GreaterThanOrEqualTo(PhoneHouseRoom.TabsLeast(m)), "three tabs and the cross side by side");
        Assert.That(r.X >= m.SafeLeft && r.Right <= m.SafeRight && r.Y >= m.SafeTop, Is.True, $"{r} is on the screen");
        bool Clear(float x, float y, float radius)
        {
            double dx = x - Math.Clamp(x, r.X, r.Right), dy = y - Math.Clamp(y, r.Y, r.Bottom);
            return dx * dx + dy * dy >= radius * radius;
        }
        Assert.That(Clear(t.StickX, t.StickY, t.StickRadius), Is.True, "the stick");
        for (var b = TouchButton.Slot1; b < TouchButton.Cancel; b++)
            if (t.Radius(b) is > 0f and var radius) Assert.That(Clear(t.X(b), t.Y(b), radius), Is.True, b.ToString());
    }

    /// <summary>Where not every tool shows at once, whole rows do, down to the page's margin: none is cut at rest, wherever the list is left.</summary>
    [Test, GameData]
    public void NoToolIsCutAtTheEndOfThePage([ValueSource(nameof(Screens))] PhoneScreen s, [Values(1, 1.5)] double text, [Values(.8, .85, 1)] double foot)
    {
        var t = new TouchLayout();
        t.Resolve(s.Width, s.Height, (float)s.Dpi, 100, false, s.Left, s.Top, s.Right, s.Bottom, compact: true);
        for (int i = 0; i < TouchLayout.Buttons; i++) t.Show((TouchButton)i, true);
        var w = Window(text, s);
        var room = PhoneHouseRoom.Page(t, w.M, (int)(s.Height * foot));
        w.Follow(MenuOf(HostOf("default")), null, null);
        w.Place(new PhoneRect(w.M.SafeLeft, w.M.Gap, w.M.SafeRight - w.M.SafeLeft, w.M.SafeBottom - w.M.Gap), [], room);
        w.OpenPage(true);
        w.Settle();
        var list = w.Page.List;
        Assert.That(Tools(w), Has.Length.GreaterThan(6));
        void Whole(string when)
        {
            var seen = new PhoneRect(0, list.Scroll.Offset, list.View.W, list.View.H);
            foreach (var p in list.Parts.Where(p => p.Box.Meets(seen))) Assert.That(seen.Has(p.Box), Is.True, $"{when}: {p.Name} {p.Box} in {seen}");
        }
        Whole("opened");
        foreach (var p in list.Parts.ToArray()) { list.Show(p); Whole("at " + p.Name); }
        Assert.That(list.Parts.Where(p => p.Tap != null).Min(p => p.Box.H), Is.GreaterThanOrEqualTo(w.M.Button));
        Assert.That(w.Page.Box.Bottom - PhoneHouseRoom.Edge(w.M) - list.View.Bottom, Is.InRange(0, list.View.H / w.M.Button), "the rows end at the margin");
    }

    /// <summary>A 4:3 phone with large texts: the quests leave no strip as wide as three keys. The row lies over them then, and over
    /// nothing else; without it nobody could furnish.</summary>
    [Test, GameData]
    public void TheBuildRowIsThereWhereTheQuestsLeaveNoRoom()
    {
        PhoneRect[] needed = [new(965, 145, 473, 111), new(1140, 0, 72, 95), new(1226, 0, 214, 143), new(265, 799, 311, 29), new(188, 486, 312, 312),
            new(962, 702, 142, 142), new(1110, 646, 142, 142), new(777, 687, 142, 142), new(878, 565, 142, 142), new(1021, 497, 142, 142),
            new(1179, 495, 142, 142), new(1067, 817, 214, 214), new(896, 846, 142, 142), new(579, 835, 142, 142), new(738, 840, 142, 142),
            new(694, 570, 120, 120), new(123, 806, 1194, 234)];
        PhoneRect quests = new(112, 38, 489, 446);
        var w = Window(1.5, new PhoneScreen(1440, 1080, 400, Left: 110));
        var host = HostOf("default_craft");
        var (c, _, _) = HomeInfoDialogTests.Open(new HomeInfoDialogTests.Env { CubeMap = HomeInfoDialogTests.House(42), InCubeMode = true });
        w.Follow(MenuOf(host), c, null);
        w.Place(new PhoneRect(110, 9, 1220, 1062), [.. needed, quests], default, needed.Length);
        w.Settle();
        Assert.That(w.BuildRow.Hidden, Is.False, "the row is there");
        Assert.That(w.BuildRow.Parts.Count(p => p.Tap != null), Is.EqualTo(9));
        foreach (var t in needed) Assert.That(w.BuildRow.Box.Meets(t), Is.False, $"{w.BuildRow.Box} lies on {t}");
        w.Place(new PhoneRect(110, 9, 1220, 1062), [.. needed, new PhoneRect(112, 38, 200, 446)], default, needed.Length);
        w.Settle();
        Assert.That(w.BuildRow.Box.Meets(new PhoneRect(112, 38, 200, 446)), Is.False, "beside the quests where that has room");
    }

    /// <summary>A Design Lab room has none of the house's windows: the card begins the build mode instead of opening a page, the row
    /// has the same keys as in a house and its first button ends the mode.</summary>
    [Test]
    public void ARoomThatIsOnlyBuiltInHasTheBuildButtonsWithoutAPage()
    {
        var w = Window();
        int asked = 0;
        var keys = new List<int>();
        (w.CraftTapped, w.BuildTapped) = (() => asked++, keys.Add);
        w.BuildRoom = false;
        w.Settle();
        Assert.That((w.Card.Hidden, w.BuildRow.Hidden, w.Page.Hidden), Is.EqualTo((false, true, true)));
        Assert.That(w.CardWords, Is.Not.EqualTo(w.Words(PhoneHouseWindow.HouseKey)), "the build mode's name, not the house's");
        Tap(w, w.Card, "card");
        Assert.That((asked, w.Open), Is.EqualTo((1, false)));
        w.BuildRoom = true;
        now += 1;
        w.Settle();
        Assert.That((w.Card.Hidden, w.BuildRow.Hidden), Is.EqualTo((true, false)));
        foreach (string name in w.BuildRow.Parts.Where(p => p.Tap != null && p.Name != "craft").Select(p => p.Name).ToArray()) Tap(w, w.BuildRow, name);
        Assert.That(keys, Is.EqualTo(new[] { 0x39, 0x12, 0x13, 0x11, 0x1f, 0x21, 0x2e, 0x1e }));
        Tap(w, w.BuildRow, "craft");
        Assert.That(asked, Is.EqualTo(2));
        w.BuildRoom = null;     // a house again
        w.Settle();
        Assert.That(w.BuildRow.Hidden, Is.True);
        Tap(w, w.Card, "card");
        Assert.That((asked, w.Open), Is.EqualTo((2, true)));
    }

    /// <summary>The server's answer takes a while: an impatient second tap asks nothing again, and a tap that comes just as the row
    /// appears under the finger places nothing.</summary>
    [Test]
    public void TheBuildModeIsAskedOnceAndTheRowTakesNoTapMeantForTheCard()
    {
        var w = Window();
        int asked = 0;
        var keys = new List<int>();
        (w.CraftTapped, w.BuildTapped) = (() => asked++, keys.Add);
        w.BuildRoom = false;
        Tap(w, w.Card, "card");
        now -= .4;
        Tap(w, w.Card, "card");
        Assert.That(asked, Is.EqualTo(1), "0.6 s later: the answer is still on its way");
        now += 1;
        Tap(w, w.Card, "card");
        Assert.That(asked, Is.EqualTo(2), "no answer came: it asks again");
        w.BuildRoom = true;
        foreach (string name in new[] { "$s_construct_slot_place", "$s_construct_slot_rotate", "craft" }) { Tap(w, w.BuildRow, name); now -= 1; }
        Assert.That((asked, keys.Count), Is.EqualTo((2, 0)), "the row has just come");
        now += .4;
        Tap(w, w.BuildRow, "$s_construct_slot_place");
        Tap(w, w.BuildRow, "craft");
        Assert.That((asked, keys.Count), Is.EqualTo((3, 1)));
    }

    [Test]
    public void TheCardGoesBesideOrUnderWhatStandsThere()
    {
        var room = new PhoneRect(100, 10, 2000, 1000);
        Assert.That(PhoneHouseRoom.Free(room, [], 100, 200, 600, 16), Is.EqualTo(new PhoneRect(800, 10, 600, 100)), "alone: the middle at the top");
        PhoneRect a = new(100, 0, 800, 120), b = new(1500, 0, 700, 300);
        var box = PhoneHouseRoom.Free(room, [a, b], 100, 200, 600, 16);
        Assert.That((box.Meets(a), box.Meets(b), box.Y), Is.EqualTo((false, false, 10)), "between them: " + box);
        PhoneRect over = new(700, 0, 800, 200);
        box = PhoneHouseRoom.Free(room, [over], 100, 600, 600, 16);
        Assert.That(box.Y, Is.EqualTo(216), "no room at the top: under it");
        Assert.That(PhoneHouseRoom.Free(room, [new PhoneRect(0, 0, 3000, 2000)], 100, 200, 600, 16).Empty, Is.True, "no room at all");
    }

    /// <summary>A label without spaces goes on in a second line where the button has no room for it, and is cut only when two lines are too few.</summary>
    [TestCase("\u30ab\u30b9\u30bf\u30de\u30a4\u30ba\u30e2\u30fc\u30c9\u306b\u79fb\u52d5\u3059\u308b", "\u30ab\u30b9\u30bf\u30de\u30a4\u30ba\u30e2\u30fc\u30c9\u306b")]
    [TestCase("\u81ea\u7531\u30ab\u30e1\u30e9\u30e2\u30fc\u30c9\u79fb\u52d5/\u7d42\u4e86", "\u81ea\u7531\u30ab\u30e1\u30e9\u30e2\u30fc\u30c9")]
    public void ALabelWithoutSpacesTakesTwoLines(string label, string first)
    {
        var kit = new PhoneKit(new PhoneMetrics(PhonePartsTests.Phone, PhoneHouseWindow.LayoutWidth), new PhonePartsTests.Letters());
        double all = kit.Width(label, kit.M.Least);
        var (lines, size) = kit.Fit(label, kit.M.Text(40), all * .75, kit.M.Button);
        Assert.That((lines.Length, lines[0], string.Concat(lines), size), Is.EqualTo((2, first, label, kit.M.Least)));
        Assert.That(kit.Fit(label, kit.M.Text(40), all + 1, kit.M.Button).Lines, Has.Length.EqualTo(1));
    }
}
