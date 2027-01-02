using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UIWebBrowser (dialog 0x4e6a, uiupperhuddialog.cpp:2245-2460) on its movie (needs MS2_DATA): the window starts at the
/// largest size with the small-size button showing, the size buttons swap and change the window type, the page buttons reach
/// the browser manager, the news request waits for its token, the stored page comes back, and the maview sounds play.</summary>
[DataFixture]
public class WebBrowserDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static void Setup()
    {
        var d = DataSets.Dir();
        packs ??= TestData.Packs(d);
        src ??= TestData.Movies(packs);
        tables ??= GameTables.Shared(packs, "en");
    }

    internal sealed class Pages : IWebPages
    {
        public readonly List<string> Calls = new();
        public void Open(int id, string page, string token, int windowType) => Calls.Add($"open {id} {page} {token} {windowType}");
        public void Navigate(int id, string url) => Calls.Add($"go {id} {url}");
        public void Command(int id, int kind) => Calls.Add($"cmd {id} {kind}");
        public void SetWindowType(int id, int windowType) => Calls.Add($"type {id} {windowType}");
        public void Show(int id, bool show) => Calls.Add($"show {id} {show}");
        public void Resize(int id, int width, int height) => Calls.Add($"size {id} {width}x{height}");
        public void Close(int id) => Calls.Add($"close {id}");
        /// <summary>SetBrowserKeyboard calls, apart from <see cref="Calls"/>.</summary>
        public readonly List<string> Keys = new();
        public void SetKeyboard(int id, bool on) => Keys.Add($"keys {id} {on}");
    }

    static (WebBrowserDialogController c, Pages pages, List<string> news) Open(Action<WebBrowserDialogController> before = null)
    {
        Setup();
        var pages = new Pages();
        var news = new List<string>();
        var c = new WebBrowserDialogController();
        c.Service.SetMaviewUrl("http://maview.test");
        c.Service.Pages = pages;
        c.Service.Ask = (url, go, _) => go(url);
        c.NewsRequested += (flag, id) => news.Add(flag + " " + id);
        before?.Invoke(c);
        Load(c);
        return (c, pages, news);
    }

    [Test, GameData]
    public void AWindowThatGoesWithoutACloseTakesTheBrowsingFlagOffTheOwnPc()
    {
        var browsing = new List<bool>();
        var (c, _, _) = Open(x => x.PlayerBrowsing += browsing.Add);
        c.OnCallback("onFocusIn", Array.Empty<object>());
        Assert.That(browsing.Last(), Is.True);
        c.Host.Unload();
        Assert.That(browsing.Last(), Is.False);
    }

    static void Load(UiController c, Action<UiHost> before = null)
    {
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(tables));
        before?.Invoke(h);
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors) + " missing: " + string.Join("; ", rt.Missing.Keys));
        for (int i = 0; i < 3; i++) p.Tick();
    }

    static void Click(UiController c, string name)
    {
        var b = c.Host.Child(name);
        Assert.That(b, Is.Not.Null, name);
        c.Host.Invoke(b, "dispatchEvent", c.Host.RT.Construct(c.Host.RT.GetClass("scaleform.clik.events.ButtonEvent"), new object[] { "buttonClick" }));
    }

    static bool Visible(UiController c, string name) => Rt.ToBoolean(c.Host.Get(c.Host.Child(name), "visible"));

    [Test, GameData]
    public void TheWindowOpensAtTheLargestSizeAndTheSizeButtonsSwap()
    {
        var (c, pages, _) = Open();
        TestContext.Out.WriteLine($"size {c.Width}x{c.Height} min {c.MinWidth}x{c.MinHeight} max {c.MaxWidth}x{c.MaxHeight} "
            + $"texture {c.TextureSize} sizing {c.Resizable}");
        Assert.That((c.MinWidth, c.MinHeight, c.MaxWidth, c.MaxHeight), Is.EqualTo(DataSets.Name == "cms2" ? (1050, 1000, 1074, 1003) : (438, 708, 1700, 1003)));
        int texture = DataSets.Name == "cms2" ? 1662 : (int)c.MaxWidth - 38;   // the movie's own number
        Assert.That(c.TextureSize, Is.EqualTo((uint)texture));
        Assert.That((c.Width, c.Height), Is.EqualTo((c.MaxWidth, c.MaxHeight)), "onBrowserResize after setBrowserSize(max)");
        Assert.That(c.WindowType, Is.EqualTo(1));
        Assert.That(Rt.ToNumber(c.Host.Get(c.Host.Entity, "m_targetWidth")), Is.EqualTo(texture));
        Assert.That(Visible(c, "m_btnMaxSize"), Is.False);
        // the movie of the Chinese files has one size and shows neither button
        Assert.That(Visible(c, "m_btnMinSize"), Is.EqualTo(DataSets.Name != "cms2"));
        if (DataSets.Name == "cms2") return;

        pages.Calls.Clear();
        Click(c, "m_btnMinSize");
        Assert.That((c.Width, c.Height), Is.EqualTo((c.MinWidth, c.MinHeight)));
        Assert.That(c.WindowType, Is.EqualTo(2));
        Assert.That(Visible(c, "m_btnMinSize"), Is.False);
        Assert.That(Visible(c, "m_btnMaxSize"), Is.True);
        Assert.That(pages.Calls, Does.Contain("type 0 2"));
        Assert.That(pages.Calls[^1], Is.EqualTo("cmd 0 3"), "OnMinSizeClick ends with a reload");

        pages.Calls.Clear();
        Click(c, "m_btnMaxSize");
        Assert.That((c.Width, c.Height), Is.EqualTo((c.MaxWidth, c.MaxHeight)));
        Assert.That(pages.Calls, Does.Contain("type 0 1"));
        Assert.That(pages.Calls[^1], Is.EqualTo("cmd 0 3"));
    }

    [Test, GameData]
    public void ThePageButtonsSendHomeBackForwardAndReload()
    {
        var (c, pages, _) = Open();
        pages.Calls.Clear();
        Click(c, "m_btnHome");
        Click(c, "m_btnPrev");
        Click(c, "m_btnNext");
        Click(c, "m_btnRefresh");
        Assert.That(pages.Calls, Is.EqualTo(new[] { "go 0 http://maview.test/", "cmd 0 2", "cmd 0 1", "cmd 0 3" }));
    }

    [Test, GameData]
    public void TheMaviewHomeWaitsForTheNewsToken()
    {
        var (c, pages, news) = Open();
        Assert.That(news, Is.EqualTo(new[] { "True 0" }));
        Assert.That(pages.Calls.Any(s => s.StartsWith("open")), Is.False, "no page before the token");
        Assert.That(pages.Calls, Does.Contain("show 0 True"));
        c.OpenPage("tok");
        Assert.That(pages.Calls, Does.Contain("open 0 http://maview.test tok 1"));
        Assert.That(pages.Calls.Any(s => s.StartsWith("size 0 ")), Is.True, "the browser takes the view size");
    }

    [Test, GameData]
    public void ANavigateBeforeTheLoadOpensThePageWithoutAToken()
    {
        int opened = 0;
        var (c, pages, news) = Open(w => { w.OpenRequested += () => opened++; w.Navigate("maview:/Rank/Main", false); });
        Assert.That(opened, Is.EqualTo(1), "a closed dialog asks to be opened");
        Assert.That(news, Is.Empty);
        Assert.That(pages.Calls, Does.Contain("open 0 http://maview.test/Rank/Main  1"));
        Assert.That(c.PendingUrl, Is.Empty);

        pages.Calls.Clear();
        c.Navigate("maview:/Game/Banner", true);
        Assert.That(pages.Calls, Is.EqualTo(new[] { "go 0 http://maview.test/Game/Banner" }), "an open dialog's browser goes there now");
    }

    /// <summary>uiwebbrowser.cpp:169-172 and :190-194: the global client sends the news request on every load (the m_b18d test is
    /// left out) and never opens the page without a token, also for a Navigate with once = false; the popup is the same OnLoadComplete.</summary>
    [Test, GameData]
    public void TheGlobalClientAlwaysAsksForTheNewsTokenAndNeverOpensWithoutOne()
    {
        var (c, pages, news) = Open(w => { w.Gms2 = true; w.Navigate("maview:/Rank/Main", false); });
        Assert.That(news, Is.EqualTo(new[] { "True 0" }), "SendNewsNotification(true, 0) although once is false");
        Assert.That(pages.Calls.Any(s => s.StartsWith("open")), Is.False, "no page before the token (the vfunc_89(\"\") fallback is left out)");
        c.OpenPage("tok");
        Assert.That(pages.Calls, Does.Contain("open 0 http://maview.test/Rank/Main tok 1"));

        Setup();
        var popupNews = new List<string>();
        var popup = new WebBrowserPopupController { Gms2 = true };
        popup.Service.SetMaviewUrl("http://maview.test");
        var popupPages = new Pages();
        popup.Service.Pages = popupPages;
        popup.Service.Ask = (url, go, _) => go(url);
        popup.NewsRequested += (flag, id) => popupNews.Add(flag + " " + id);
        popup.Navigate("maview:/Rank/Main", false);
        Load(popup);
        Assert.That(popupNews, Is.EqualTo(new[] { "True 5" }));
        Assert.That(popupPages.Calls.Any(s => s.StartsWith("open")), Is.False);
    }

    [Test, GameData]
    public void ASecondOpenReturnsToTheStoredPageUntilTheGameStarts()
    {
        var (c, pages, _) = Open();
        c.OpenPage("tok");
        c.Service.OnNavigated(WebBrowserDialogController.BrowserId, "http://maview.test/Rank/Guild");
        Assert.That(c.Stored, Is.EqualTo("http://maview.test/Rank/Guild"));
        c.Close();

        pages.Calls.Clear();
        Load(c);                                   // the host keeps the controller across opens
        c.OpenPage("t2");
        Assert.That(pages.Calls, Does.Contain("open 0 http://maview.test/Rank/Guild t2 1"));

        c.Close();
        c.GameStarted();
        Assert.That(c.Stored, Is.Empty);
        pages.Calls.Clear();
        Load(c);
        c.OpenPage("t3");
        Assert.That(pages.Calls, Does.Contain("open 0 http://maview.test t3 1"));
    }

    [Test, GameData]
    public void TheCloseClosesTheBrowserAndDropsTheBrowsingFlag()
    {
        var flags = new List<bool>();
        var (c, pages, _) = Open(w => w.PlayerBrowsing += flags.Add);
        Assert.That(flags, Is.EqualTo(new[] { true }));
        pages.Calls.Clear();
        c.Close();
        Assert.That(flags, Is.EqualTo(new[] { true, false }));
        Assert.That(pages.Calls, Is.EqualTo(new[] { "show 0 False", "close 0" }));
    }

    [Test, GameData, NonParallelizable]   // sets UiSound.Requested
    public void TheDialogPlaysTheMaviewSounds()
    {
        var got = new List<string>();
        UiSound.Requested = (n, a) => got.Add(n);
        try
        {
            var (c, _, _) = Open();
            c.Close();
        }
        finally { UiSound.Requested = null; }
        Assert.That(got, Does.Contain(WebBrowserDialogController.MaviewOpenSound));
        Assert.That(got, Does.Contain(WebBrowserDialogController.MaviewCloseSound));
        Assert.That(got, Does.Not.Contain(UiController.OpenSound));
        Assert.That(got, Does.Not.Contain(UiController.CloseSound));
    }

    [Test]
    public void TheServiceIgnoresBrowserIdsOutsideZeroToSix()
    {
        var pages = new Pages();
        var s = new WebBrowserService { Pages = pages, Log = null, Ask = (url, go, _) => go(url) };
        s.Command(6, 0);
        Assert.That(pages.Calls, Is.Empty, "home with no maview address from the server");
        s.ServerEnter("http://h:1", "", "");
        s.OpenBrowser(7, null, "t", 1);
        s.OpenBrowser(-1, null, "t", 1);
        s.Command(7, 0);
        s.Command(6, 0);
        Assert.That(pages.Calls, Is.EqualTo(new[] { "go 6 http://h:1" }));
    }

    /// <summary>The question stands before every page of every browser, and before a page that leads to another site.</summary>
    [Test]
    public void AWindowShowsAPageAfterTheYesAndAsksAgainForAnotherSite()
    {
        var pages = new Pages();
        var asked = new List<(string Url, Action<string> Go, Action No)>();
        var refused = new List<int>();
        long now = 0;
        var s = new WebBrowserService { Pages = pages, Log = null, Clock = () => now };
        s.Refused += refused.Add;
        s.OpenBrowser(5, "https://a.example/", "t", 1);
        Assert.That((pages.Calls.Count, refused.Count), Is.EqualTo((0, 1)), "nobody asks: nothing opens");
        s.Ask = (url, go, no) => asked.Add((url, go, no));
        pages.Calls.Clear();

        s.OpenBrowser(5, "https://a.example/", "t", 1);
        s.OpenBrowser(5, "https://b.example/", "t", 1);
        Assert.That((asked.Count, pages.Calls.Any(c => c.Contains("example"))), Is.EqualTo((1, false)));
        asked[0].Go("https://a.example/");
        Assert.That(pages.Calls.Count(c => c.Contains("https://a.example/")), Is.EqualTo(1));
        s.Navigate(5, "https://a.example/next");
        Assert.That((asked.Count, pages.Calls.Last()), Is.EqualTo((1, "go 5 https://a.example/next")));
        foreach (string other in new[] { "https://b.example/", "http://a.example/", "https://a.example:444/" }) { s.Navigate(5, other); asked[^1].No(); }
        Assert.That((asked.Count, pages.Calls.Last()), Is.EqualTo((4, "go 5 https://a.example/next")));
        Assert.That(refused, Has.Count.EqualTo(1), "the page that stands stays");

        // a yes that comes after the window has gone opens nothing, and the next window asks anew
        s.Navigate(5, "https://b.example/");
        s.CloseBrowser(5);
        int calls = pages.Calls.Count;
        asked[^1].Go("https://b.example/");
        Assert.That(pages.Calls, Has.Count.EqualTo(calls));
        s.OpenBrowser(5, "https://a.example/", "t", 1);
        Assert.That(asked, Has.Count.EqualTo(6));
        asked[^1].No();
        Assert.That(refused, Is.EqualTo(new[] { 5, 5 }));
    }

    /// <summary>The yes given before a window opened is good for one browser, that site and a minute.</summary>
    [Test]
    public void AYesBeforeTheWindowIsNotAskedForAgain()
    {
        var pages = new Pages();
        var asked = new List<string>();
        long now = 0;
        var s = new WebBrowserService { Pages = pages, Log = null, Clock = () => now, Ask = (url, _, _) => asked.Add(url) };
        s.Approve("https://a.example/x");
        s.OpenBrowser(0, "https://a.example/y", "", 0);
        Assert.That(asked, Is.Empty);
        s.OpenBrowser(1, "https://a.example/y", "", 0);
        Assert.That(asked, Has.Count.EqualTo(1), "once");
        s.Approve("https://a.example/x");
        s.OpenBrowser(2, "https://b.example/", "", 0);
        Assert.That(asked, Has.Count.EqualTo(2));
        now = WebBrowserService.ApprovalMs;
        s.OpenBrowser(3, "https://a.example/", "", 0);
        Assert.That(asked, Has.Count.EqualTo(3), "too late");
    }

    /// <summary>Records, at every "alignment" call, the browser size the controller set since the last one ("none" when
    /// it set none): vfunc_43 sets the size first.</summary>
    static List<string> AlignSizes(WebBrowserDialogController c)
    {
        var got = new List<string>();
        string size = "none";
        Load(c, h => h.Invoked += (t, m, a) =>
        {
            if (m == "setBrowserSize") size = $"{Rt.ToNumber(a[0])}x{Rt.ToNumber(a[1])}";
            else if (m == "alignment") { got.Add(size); size = "none"; }
        });
        bool aligns = c.Host.Player.FindOwner("alignment") != null;
        TestContext.Out.WriteLine($"{c.Movie}: aligns {aligns}, sizes at alignment: {string.Join(", ", got)}");
        if (!aligns) Assert.Ignore(c.Movie + " has no alignment method in this data");
        return got;
    }

    [Test, GameData]
    public void TheAlignmentPlacesTheWindowByTheBrowserSizeOnLoadAndAfterAResize()
    {
        Setup();
        var c = new WebBrowserDialogController();
        c.Service.Pages = new Pages();
        var got = AlignSizes(c);
        Assert.That(got, Is.EqualTo(new[] { $"{c.MaxWidth}x{c.MaxHeight}" }), "load: setBrowserSize(m_nWidth, m_nHeight) before the alignment");

        Click(c, "m_btnMinSize");
        got.Clear();
        c.Layout(1280, 720);
        Assert.That(got, Is.EqualTo(new[] { $"{c.MinWidth}x{c.MinHeight}" }), "a stage resize after the small size");

        var popup = new WebBrowserPopupController();
        popup.Service.Pages = new Pages();
        Assert.That(AlignSizes(popup), Is.EqualTo(new[] { DataSets.Name == "cms2" ? $"{popup.Width}x{popup.Height}" : "850x1003" }), "the popup inherits vfunc_43");
    }

    [Test, GameData]
    public void ThePopupAsksForNewsFiveOpensAtItsLargestSizeAndTakesTheToken()
    {
        Setup();
        var pages = new Pages();
        var news = new List<string>();
        var c = new WebBrowserPopupController();
        c.Service.SetMaviewUrl("http://maview.test");
        c.Service.Pages = pages;
        c.Service.Ask = (url, go, _) => go(url);
        c.NewsRequested += (flag, id) => news.Add(flag + " " + id);
        Load(c);
        TestContext.Out.WriteLine($"popup size {c.Width}x{c.Height} min {c.MinWidth}x{c.MinHeight} max {c.MaxWidth}x{c.MaxHeight} "
            + $"title \"{Rt.ToString(c.Host.Get(c.Host.Child("m_title"), "text"))}\"");
        Assert.That((WebBrowserPopupController.UiId, c.Browser), Is.EqualTo((0x4f40, 5)));
        Assert.That(news, Is.EqualTo(new[] { "True 5" }), "SendNewsNotification(true, 5)");
        Assert.That((c.MinWidth, c.MinHeight, c.MaxWidth, c.MaxHeight), Is.EqualTo((800, 1000, 850, 1003)), "WebBrowserPopupSize*");
        Assert.That((c.Width, c.Height), Is.EqualTo((850, 1003)));
        Assert.That(pages.Calls, Does.Contain("show 5 True"));
        Assert.That(pages.Calls.Any(s => s.EndsWith(" 0 True") || s.StartsWith("open 0") || s.StartsWith("size 0")), Is.False,
            "the popup never drives browser 0");
        c.OpenPage("tok");
        Assert.That(pages.Calls, Does.Contain("open 5 http://maview.test tok 1"));

        Click(c, "m_btnMinSize");
        Assert.That((c.Width, c.Height), Is.EqualTo((800, 1000)));
        c.Close();
        Assert.That(pages.Calls[^1], Is.EqualTo("close 5"));
        Load(c);
        Assert.That((c.Width, c.Height), Is.EqualTo((850, 1003)), "every open starts at the largest size");
    }
}
