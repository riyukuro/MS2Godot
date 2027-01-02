using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Tests;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The notice tab drawn by the engine beside the movie's: the same presses open and close it at the same frames with the same calls to
/// the browser, and a stage too low for the movie's panel still shows its head and the whole page (<see cref="NativeNoticeDialog"/>).
/// </summary>
[DataFixture]
public class NativeNoticeDialogTests
{
    sealed class Rig
    {
        public readonly NoticeDialogController C;
        public UiHost H;
        public double Now = 100_000;
        public readonly WebBrowserDialogTests.Pages Pages = new();
        public int News, Web;
        public double StageW = 1920, StageH = 1080;
        bool native;

        public Rig(bool native)
        {
            this.native = native;
            var web = new WebBrowserService { Pages = Pages, Ask = (url, go, _) => go(url) };
            web.ServerEnter("http://n", "", "");
            C = new NoticeDialogController { NoticeUrl = "maview:/notice", ExpandUrlPrefix = web.ExpandUrlPrefix, Service = web, TickMs = () => (uint)Now };
            C.NewsRequested += (_, _) => News++;
            C.ToggleWebBrowser += () => Web++;
            Load();
        }

        void Load()
        {
            if (native) H = new UiHost(NativeNoticeDialog.NewHost(C).Player, C, HudTests.Model());
            else
            {
                var (_, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(C.Movie, r => r.Budget = 20_000_000, C.Libraries);
                p.StageW = StageW; p.StageH = StageH;
                H = new UiHost(p, C, HudTests.Model());
            }
            H.Player.Clock = () => Now;
            Assert.That(H.Load(), Is.True);
        }

        public void Switch()
        {
            native = !native;
            C.KeepNotice();
            H.Unload();
            C.PartHost?.Release();
            Load();
        }

        public void Frame()
        {
            Now += NoticeClock.FrameMs;
            C.Update((uint)Now);
            if (C.Native is { } n) n.Turn();
            H.Player.Tick();
        }

        /// <summary>The panel's x and whether the handle shows it as open.</summary>
        public (double X, bool Open) Shown()
        {
            if (C.Native is { } n) return (Math.Round(n.X, 1), n.Open);
            var main = H.Child("m_mainWindow");
            return (Math.Round(Rt.ToNumber(H.Get(main, "x")), 1), Rt.ToBoolean(H.Get(H.Child("m_showButton", main), "selected")));
        }

        /// <summary>A press and a release at a place of the panel as it stands.</summary>
        public void Press(double x, double y)
        {
            Frame();
            var at = (AsDisplayObject)H.Entity;
            if (at.x + Shown().X + x < 0) return;       // the mouse does not get there
            H.Player.MouseMove(at.x + Shown().X + x, at.y + y);
            H.Player.MouseButton(true);
            H.Player.MouseButton(false);
        }

        public string Calls()
        {
            string all = string.Join(", ", Pages.Calls.Concat(Pages.Keys));
            Pages.Calls.Clear();
            Pages.Keys.Clear();
            return all;
        }
    }

    static void Both(Rig a, Rig b, Action<Rig> does, string what)
    {
        does(a);
        does(b);
        Assert.That(b.Shown(), Is.EqualTo(a.Shown()), what);
        Assert.That((b.News, b.Web, b.C.BrowserVisible, b.C.IsOpen), Is.EqualTo((a.News, a.Web, a.C.BrowserVisible, a.C.IsOpen)), what);
    }

    /// <summary>Presses at the handle, the page, the web button and beside, at any moment of the slide, the news' answer and the
    /// server's notice between them.</summary>
    [Test, GameData]
    public void SameAsTheMovie([Values(1, 2, 3)] int seed)
    {
        Rig movie = new(false), native = new(true);
        var random = new Random(seed);
        int open = 0, focused = 0;
        for (int frame = 0; frame < 1500; frame++)
        {
            if (random.Next(12) == 0)
                switch (random.Next(6))
                {
                    case 0 or 1: Both(movie, native, r => r.Press(453, 800), $"handle at {frame}"); break;
                    case 2: Both(movie, native, r => r.Press(200, 700), $"page at {frame}"); break;
                    case 3: Both(movie, native, r => r.Press(1200, 700), $"beside at {frame}"); break;
                    case 4: Both(movie, native, r => r.C.OnNoticeDialog(0, (uint)r.Now, 700), $"notice at {frame}"); break;
                    default: Both(movie, native, r => r.C.OpenUrl("tok"), $"answer at {frame}"); break;
                }
            Both(movie, native, r => r.Frame(), $"frame {frame}");
            if (native.C.IsOpen) open++;
            if (native.C.BrowserVisible) focused++;
        }
        Assert.That((open, focused, native.News), Is.GreaterThan((200, 50, 5)));
        TestContext.Out.WriteLine($"open {open}, focused {focused}, asked {native.News}");
    }

    /// <summary>The browser gets the same calls in the same order: opened, sized to the page's place, no keys, closed.</summary>
    [Test, GameData]
    public void TheBrowserIsCalledAlike()
    {
        Rig movie = new(false), native = new(true);
        foreach (var r in new[] { movie, native })
        {
            r.Calls();
            r.Press(453, 800);
            r.C.OpenUrl("tok");
            for (int i = 0; i < 30; i++) r.Frame();
        }
        string opened = native.Calls();
        Assert.That(opened, Is.EqualTo(movie.Calls()));
        Assert.That(opened, Does.Contain("open 2 http://n/notice tok 0").And.Contain("size 2 406x915").And.Contain("keys 2 False"));
        Assert.That(native.C.Native.Page, Is.EqualTo($"img://{native.H.Id}:webBrowser/406/915"));
        foreach (var r in new[] { movie, native })
        {
            r.Press(453, 800);
            for (int i = 0; i < 30; i++) r.Frame();
        }
        string closed = native.Calls();
        Assert.That(closed, Is.EqualTo(movie.Calls()));
        Assert.That(closed, Does.Contain("close 2"));
        Assert.That(native.C.Native.Away, Is.True);
    }

    /// <summary>One press opens the web browser once, and is no press on the page.</summary>
    [Test, GameData]
    public void TheWebButtonAsksOnce()
    {
        Rig movie = new(false), native = new(true);
        Both(movie, native, r => { r.Press(453, 800); for (int i = 0; i < 30; i++) r.Frame(); }, "opened");
        Both(movie, native, r => r.Press(420, 339), "web button");
        Assert.That((native.Web, native.C.IsOpen), Is.EqualTo((1, true)));
    }

    /// <summary>Switched to the other form the panel stays out with its page, asks for nothing again and still goes at its time.</summary>
    [Test, GameData]
    public void StaysOpenInTheOtherForm([Values] bool fromNative)
    {
        var r = new Rig(fromNative);
        r.C.OnNoticeDialog(0, (uint)r.Now, 5000);
        r.C.OpenUrl("tok");
        for (int i = 0; i < 40; i++) r.Frame();
        r.Calls();
        r.Switch();
        Assert.That((r.Shown(), r.News, r.C.BrowserVisible), Is.EqualTo(((-26.0, true), 1, true)));
        string calls = r.Calls();
        Assert.That(calls, Does.Contain("size 2 406x915").And.Not.Contain("open").And.Not.Contain("close"));
        for (int i = 0; i < 100; i++) r.Frame();
        Assert.That(r.C.IsOpen, Is.True);
        r.Now += 5000;
        for (int i = 0; i < 30; i++) r.Frame();
        Assert.That(r.Shown(), Is.EqualTo((-442.0, false)));
        Assert.That(r.Calls(), Does.Contain("close 2"));
        r.Switch();
        Assert.That(r.Shown(), Is.EqualTo((-442.0, false)));
    }

    /// <summary>From about 980 units the places are the movie's; below, the head and the page's end stay on the stage.</summary>
    [Test]
    public void TheHeadAndThePageStayOnALowStage([Values(540, 654, 720, 900, 980, 1080, 1440)] double height)
    {
        var c = new NoticeDialogController();
        var host = NativeNoticeDialog.NewHost(c);
        var part = new NativeNoticeDialog(new UiHost(host.Player, c, null), host.Entity, () => 0) { StageHeight = height };
        double top = 799.975 - height / 2, end = 799.975 + height / 2;
        var page = part.PageArea;
        Assert.That(part.Web.Y, Is.GreaterThanOrEqualTo(top + 11));
        Assert.That(page.Y + page.H, Is.LessThanOrEqualTo(end - 11));
        Assert.That(page.H, Is.GreaterThan(Math.Min(height, 1080) * .8));
        Assert.That(part.TitleY - part.Web.Y, Is.EqualTo(5).Within(.01));
        if (height >= 980) Assert.That((part.Web.Y, part.TitleY, page.Y), Is.EqualTo((326.0, 331f, 360.0)));
        if (height >= 1080) Assert.That(page.H, Is.EqualTo(914.553).Within(.001));
    }

    /// <summary>On a phone the panel has a height of its own, which the stage's does not change.</summary>
    [Test]
    public void APhonesRoomReplacesTheStages()
    {
        var c = new NoticeDialogController();
        var host = NativeNoticeDialog.NewHost(c);
        int sized = 0;
        var part = new NativeNoticeDialog(new UiHost(host.Player, c, null), host.Entity, () => 0) { StageHeight = 1080 };
        part.Resized = () => sized++;
        part.Room = 640;
        var page = part.PageArea;
        Assert.That((sized, page.Y + page.H), Is.EqualTo((1, 799.975 + 320 - 12)).Using<(int, double)>((a, b) => a.Item1 == b.Item1 && Math.Abs(a.Item2 - b.Item2) < .01));
        part.StageHeight = 720;
        Assert.That(part.PageArea.Equals(page), Is.True);
        Assert.That(sized, Is.EqualTo(1));
        part.Room = 0;
        Assert.That(part.PageArea.Y + part.PageArea.H, Is.EqualTo(799.975 + 360 - 12).Within(.01));
    }

    /// <summary>The handle that gave its place to another part is pressed where it is drawn, and the panel stays where it is.</summary>
    [Test]
    public void AMovedHandleIsPressedWhereItStands()
    {
        var c = new NoticeDialogController();
        var host = NativeNoticeDialog.NewHost(c);
        var part = new NativeNoticeDialog(new UiHost(host.Player, c, null), host.Entity, () => 0) { Reach = 64, HandleDown = -200 };
        double x = part.X + NativeNoticeDialog.Handle.X + 5;
        Assert.That(part.At(x, 800), Is.Null);
        Assert.That(part.At(x, 600), Is.SameAs(NativeNoticeDialog.HandleHit));
        Assert.That(part.PlaceOf(NativeNoticeDialog.HandleHit).Y, Is.EqualTo(548));
        Assert.That(part.Web.Y, Is.EqualTo(326));
    }

    /// <summary>A page that stands open when the stage gets lower is made again in its new size.</summary>
    [Test, GameData]
    public void AnotherStageSizesThePageAgain()
    {
        var r = new Rig(true);
        r.Press(453, 800);
        r.C.OpenUrl("tok");
        r.Calls();
        r.C.Layout(1280, 720);
        string calls = r.Calls();
        var page = r.C.Native.PageArea;
        Assert.That(calls, Does.Contain($"size 2 406x{Math.Ceiling(page.H)}"));
        Assert.That(r.C.Native.Page, Does.EndWith($"/406/{Math.Ceiling(page.H)}"));
        r.C.Layout(1280, 720);
        Assert.That(r.Calls(), Is.Empty);
    }

    /// <summary>Without pages of the client's own a press opens the address outside, once, and the server's notice nothing.</summary>
    [Test, GameData]
    public void OpensOutsideWhereNoPageCanBeDrawn([Values] bool can)
    {
        var r = new Rig(true);
        var opened = new List<string>();
        r.C.OpenOutside = url => { opened.Add(url); return can; };
        r.C.OnNoticeDialog(0, (uint)r.Now, 5000);
        Assert.That((opened.Count, r.C.IsOpen, r.News), Is.EqualTo((0, false, 0)));
        r.Press(453, 800);
        Assert.That(opened, Is.EqualTo(new[] { "maview:/notice" }));
        Assert.That(r.C.IsOpen, Is.EqualTo(!can));
        r = new Rig(false);
        r.C.OpenOutside = url => { opened.Add(url); return true; };
        r.Press(453, 800);
        Assert.That((opened.Count, r.C.IsOpen), Is.EqualTo((1, true)), "the movie keeps its way");
    }

    /// <summary>A finger finds the two buttons in more than their pictures.</summary>
    [Test, GameData]
    public void AFingerFindsTheButtons()
    {
        var part = new Rig(true).C.Native;
        part.Reach = 70;
        Assert.That(part.At(part.X + 438 + 65, 800), Is.SameAs(NativeNoticeDialog.HandleHit));
        Assert.That(part.At(part.X + 438 + 75, 800), Is.Null);
        part.Put(true);
        for (int i = 0; i < 20; i++) part.Turn();
        Assert.That(part.At(part.X + 420 - 30, 339 + 30), Is.SameAs(NativeNoticeDialog.WebHit));
        Assert.That(part.At(part.X + 420 - 40, 339), Is.Not.Null.And.Not.SameAs(NativeNoticeDialog.WebHit));
    }

    /// <summary>It stands or lies still: no bytes.</summary>
    [Test, GameData]
    public void NothingAtRest([Values] bool open)
    {
        var r = new Rig(true);
        if (open) r.C.ToggleShowHide();
        var part = r.C.Native;
        for (int i = 0; i < 30; i++) part.Turn();
        part.Drawn();
        long bytes = Alloc.Least(() => { for (int i = 0; i < 100; i++) { r.Now += 16; r.C.Update((uint)r.Now); part.Step(); } });
        Assert.That(bytes, Is.Zero);
        Assert.That(part.Dirty, Is.False);
    }

    static NativeNoticeDialog Alone(Func<double> now, out Action<double, double> move, out Action<bool> button, out Func<bool> focused)
    {
        var r = new Rig(true);
        r.C.TickMs = () => (uint)now();
        r.C.Native.StageHeight = 1080;
        var at = (AsDisplayObject)r.H.Entity;
        move = (x, y) => { r.H.Player.Tick(); r.H.Player.MouseMove(at.x + x, at.y + y); };
        button = down => r.H.Player.MouseButton(down);
        focused = () => ReferenceEquals(r.H.Player.Focus, r.C.Native.Root);
        return r.C.Native;
    }

    /// <summary>The panel slides in from its first place, however long it lay still.</summary>
    [Test, GameData]
    public void NothingOfAPauseIsCaughtUp()
    {
        double now = 1000;
        var part = Alone(() => now, out _, out _, out _);
        for (int i = 0; i < 60; i++) { now += 100; part.Step(); }
        part.Put(true);
        double from = part.X;
        now += 17;
        part.Step();
        double one = part.X;
        for (int i = 0; i < 2; i++) { now += 17; part.Step(); }
        var other = Alone(() => now, out _, out _, out _);
        other.Put(true);
        other.Turn();
        Assert.That(one, Is.EqualTo(other.X), $"one frame from {from}");
    }

    /// <summary>Only what can be pressed lights up or is held; the panel's face takes the click and nothing more.</summary>
    [Test, GameData]
    public void ThePanelItselfIsNeitherLitNorHeld()
    {
        var part = Alone(() => 0, out var move, out var button, out _);
        part.Stand(true);
        double page = part.X + 200;
        move(page, 600);
        button(true);
        Assert.That((part.Hovered, part.Held), Is.EqualTo(((object)null, (object)null)));
        button(false);
        double x = part.X + NativeNoticeDialog.Handle.X + 10, y = NativeNoticeDialog.Handle.Y + 40;
        move(x, y);
        button(true);
        Assert.That((part.Hovered, part.Held), Is.EqualTo(((object)NativeNoticeDialog.HandleHit, (object)NativeNoticeDialog.HandleHit)));
        part.Drawn();
        move(x + 1, y + 1);
        Assert.That(part.Dirty, Is.False, "still on it");
        move(part.X + 1200, y);
        Assert.That((part.Hovered, part.Held), Is.EqualTo(((object)null, (object)null)), "left");
        button(false);
    }

    /// <summary>The page takes the focus as the movie's field does: within its own height only.</summary>
    [Test, GameData]
    public void OnlyThePageTakesTheFocus()
    {
        var part = Alone(() => 0, out var move, out var button, out var focused);
        part.Stand(true);
        double top = 0;
        while (part.At(part.X + 200, top) == null) top++;
        void Press(double y) { move(part.X + 200, y); button(true); button(false); }
        Press(600);
        Assert.That(focused(), Is.True);
        Press(top + 5);
        Assert.That(focused(), Is.False, "the head above the page");
    }

    /// <summary>What takes the mouse is where the picture is: beside the handle the closed panel lets it through, and a handle that is
    /// moved, or a panel that is put at its place at once, takes its area along.</summary>
    [Test, GameData]
    public void TheMouseFindsWhatIsSeen()
    {
        var part = Alone(() => 0, out _, out _, out _);
        bool Takes(double x, double y)
        {
            var root = (AsDisplayObject)part.Root;
            var (gx, gy) = root.LocalToGlobal(x, y);
            return ReferenceEquals(root.P.MouseTarget(gx, gy), root);
        }
        part.Stand(false);
        double x = part.X + NativeNoticeDialog.Handle.X + 10, y = NativeNoticeDialog.Handle.Y + 40;
        Assert.That((Takes(x, y), Takes(4, 400)), Is.EqualTo((true, false)), "closed");
        part.HandleDown = -300;
        Assert.That((Takes(x, y), Takes(x, y - 300)), Is.EqualTo((false, true)), "the handle further up");
        part.HandleDown = 0;
        part.Stand(true);
        Assert.That(Takes(part.X + 200, 600), Is.True, "open");
        part.Stand(false);
        Assert.That(Takes(200, 600), Is.False, "closed again");
    }

    [Test, GameData]
    public void TheSameAgainIsNotDrawnAgain()
    {
        var part = Alone(() => 0, out _, out _, out _);
        int resized = 0;
        part.Resized += () => resized++;
        part.Stand(true);
        (part.StageHeight, part.HandleDown, part.Reach) = (900, 20, 60);
        part.ShowPage("http://a");
        part.Drawn();
        resized = 0;
        (part.StageHeight, part.HandleDown, part.Reach) = (900, 20, 60);
        part.ShowPage("http://a");
        Assert.That((part.Dirty, resized), Is.EqualTo((false, 0)));
    }
}
