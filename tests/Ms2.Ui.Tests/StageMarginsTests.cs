using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The HUD's reserved bottom area (the exp bars) in the movies' Common class (CUIService's common callback,
/// uiservice.cpp:3196-3197): the dockable windows (DockingDialog) keep their drag inside the stage less
/// Common.getBottomMarginOfStage (needs MS2_DATA).
/// </summary>
[DataFixture]
public class StageMarginsTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static KeyTable keys { get => keysBySet.Value; set => keysBySet.Value = value; }
    static readonly PerDataSet<KeyTable> keysBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static UiModel Model(bool adventureLevel)
    {
        if (packs == null)
        {
            var d = DataSets.Dir();
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
            keys = new KeyTable(packs, "en");
        }
        var m = new UiModel(tables) { Keys = keys };
        UiFixture.Apply(m);
        m.HasLocalPlayer = true;
        m.Player.Name = "Me";
        m.ServerTime = () => new DateTime(2026, 1, 1, 9, 5, 0);
        m.FeatureEnabledByName = name => adventureLevel || name != "AdventureLevel";
        return m;
    }

    static (UiHost h, Player p) ChatWindow(bool adventureLevel)
    {
        var m = Model(adventureLevel);
        var log = new MessengerBrowser { Model = m };
        var c = new MessengerController(m.Tables.DefaultMessengers[0], "messengerdialog0.xml", true, log);
        var (rt, p) = src.Open(c.Movie, r => { r.Budget = 20_000_000; r.FixedWallClock = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc); });
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, m);
        Assert.That(h.Load(), Is.True, string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) p.Tick();
        return (h, p);
    }

    /// <summary>Drags the window by its log (MOUSE_DOWN on it is DockingDialog.onStartDrag) down to the stage's bottom edge and lets go
    /// (onMoveWindow, then onStopDrag, which clamps y to stageHeight - Common.getBottomMarginOfStage() - height).</summary>
    static (double Y, double Height) DragToTheBottom(UiHost h, Player p)
    {
        var o = (AsDisplayObject)h.Child("m_textOutput");
        var b = o.GetBounds(o);
        var (gx, gy) = o.LocalToGlobal(b.X + b.W / 2, b.Y + b.H / 2);
        p.MouseMove(gx, gy);
        p.MouseButton(true);
        p.Tick();
        for (int i = 1; i <= 10; i++)
        {
            p.MouseMove(gx, gy + (p.StageH - gy) * i / 10.0);
            p.Tick();
        }
        p.MouseButton(false);
        p.Tick();
        Assert.That(h.RT.Errors, Is.Empty);
        return (Rt.ToNumber(h.Get(h.Entity, "y")), Rt.ToNumber(h.Get(h.Entity, "height")));
    }

    [TestCase(false, 18)]
    [TestCase(true, 19 + 19)]
    [GameData]
    public void TheChatWindowStaysAboveTheExpBars(bool adventureLevel, int margin)
    {
        var (h, p) = ChatWindow(adventureLevel);
        var (y, height) = DragToTheBottom(h, p);
        Assert.That(y + height, Is.EqualTo(p.StageH - margin).Within(0.01), "the window's bottom edge sits on the reserved area");
    }

    /// <summary>The chat window in one of its two forms, dragged by its log to places at and past every edge, and made larger and smaller
    /// by its handle.</summary>
    static string[] Drags(bool native, bool adventureLevel, int high, bool snap = false)
    {
        var m = Model(adventureLevel);
        m.WindowEdgeSnap = () => snap;
        m.BottomHudMargin = () => 78f;
        var log = new MessengerBrowser { Model = m };
        var c = new MessengerController(m.Tables.DefaultMessengers[0], "messengerdialog0.xml", true, log);
        Player p;
        if (native)
        {
            var own = new ChatWindowHost(c);
            own.Window.Log.Lay = html => new LaidLine(html);
            p = own.Player;
        }
        else p = src.Open(c.Movie, r => { r.Budget = 20_000_000; r.FixedWallClock = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc); }).Item2;
        (p.StageW, p.StageH) = (high * 16 / 9, high);
        var h = new UiHost(p, c, m);
        Assert.That(h.Load(), Is.True);
        for (int i = 0; i < 30; i++) p.Tick();
        var e = (AsDisplayObject)h.Entity;
        double w = p.StageW, far = w - 408, low = high - 270;
        var told = new List<string>();
        void Drag(string what, double fromX, double fromY, double holdX, double holdY, double byX, double byY, double again = 0)
        {
            (e.x, e.y) = (fromX, fromY);
            for (int i = 0; i < 3; i++) p.Tick();
            var (gx, gy) = e.LocalToGlobal(holdX, holdY);
            p.MouseMove(gx, gy); p.Tick();
            p.MouseButton(true); p.Tick();
            for (int i = 1; i <= 8; i++) { p.MouseMove(gx + byX * i / 8, gy + byY * i / 8); p.Tick(); }
            var held = (e.x, e.y);
            p.Tick();
            if (native && (e.x, e.y) != held) told.Add($"{what}: held at {held}, a frame later at {(e.x, e.y)}");
            // the movie looks at where the window was before the move
            if (again != 0) { p.MouseMove(gx + byX, gy + byY + again); p.Tick(); }
            p.MouseButton(false);
            for (int i = 0; i < 10; i++) p.Tick();
            told.Add($"{what}: {e.x:0},{e.y:0}");
        }
        double nearX = w / 30, nearY = high / 30.0, foot = low - (adventureLevel ? 38 : 18);
        foreach (var (x, y) in new[]
        {
            (-90.0, 100.0), (9, 100), (nearX - 4, 100), (nearX + 4, 100), (far - nearX - 4, 100), (far - nearX + 4, 100), (far + 200, 100),
            (300, -80), (300, 9), (300, nearY - 4), (300, nearY + 4), (300, foot - nearY - 4), (300, foot - nearY + 4), (300, foot + 9), (300, low + 100), (300, low + 400),
            (-50, low + 400), (far + 90, low + 400),
        })
            Drag($"to {x:0},{y:0}", 400, 200, 150, 100, x - 400, y - 200, .1);
        foreach (var (x, y) in new[] { (60.0, -80.0), (-200, 200), (2000, -2000) })
            Drag($"sized by {x:0},{y:0}", 0, low - 40, 408 - 9, 34, x, y);
        return told.ToArray();
    }

    /// <summary>The chat window drawn natively is dragged as the movie's: each edge draws it to itself, it goes past none and stops above the
    /// exp bars. The players' own option for windows that snap changes none of it.</summary>
    [Test, GameData]
    public void TheNativeChatWindowIsDraggedAsTheMovieIs([Values] bool adventureLevel, [Values(1080, 720)] int high, [Values] bool snap)
    {
        string[] movie = Drags(false, adventureLevel, high, snap), native = Drags(true, adventureLevel, high, snap);
        for (int i = 0; i < movie.Length; i++) TestContext.Out.WriteLine($"{movie[i]} | {native[i]}");
        Assert.That(native, Is.EqualTo(movie));
    }

    [Test]
    [GameData]
    public void TheMoviesAreToldTheGamePlaySceneMargin()
    {
        var (h, _) = ChatWindow(true);
        var common = h.RT.GetClass("scaleform.ms2.common.Common");
        Assert.That(Rt.ToNumber(h.RT.GetProperty(common, Name.Public("m_bottomMarginOfStage"))), Is.EqualTo(38));
        Assert.That(Rt.ToNumber(h.RT.GetProperty(common, Name.Public("m_bottomMarginOfGamePlayScene"))), Is.EqualTo(38 + 193));
    }

    /// <summary>The common callback's last member (uiservice.cpp:3205): Client::Constants TooltipLabelMaxWidth, from the data's
    /// table/constants.xml (0 when the row is missing).</summary>
    [Test]
    [GameData]
    public void TheMoviesAreToldTheTooltipLabelMaxWidth()
    {
        var (h, _) = ChatWindow(true);
        var common = h.RT.GetClass("scaleform.ms2.common.Common");
        int want = FeatureElements.Constants(packs).Int("TooltipLabelMaxWidth", 0);
        TestContext.Out.WriteLine($"TooltipLabelMaxWidth {want}");
        Assert.That(Rt.ToNumber(h.RT.GetProperty(common, Name.Public("m_tooltipLabelMaxWidth"))), Is.EqualTo(want));
    }
}
