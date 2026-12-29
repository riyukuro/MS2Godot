using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public class ScreenModesTests
{
    static ScreenModes List() => new(new[]
    {
        new DisplayMode(800, 600, 32), new DisplayMode(1024, 768, 16), new DisplayMode(1024, 768, 32), new DisplayMode(1024, 768, 32),
        new DisplayMode(1280, 720, 32), new DisplayMode(1280, 700, 32), new DisplayMode(1920, 1080, 32),
    });

    [Test]
    public void UniqueRowsAndTheUsableFilter()
    {
        var m = List();
        Assert.That(m.Modes.Count, Is.EqualTo(6), "the duplicate (refresh rate) row merges");
        Assert.That(m.IsAvailable(1024, 768), Is.True);
        Assert.That(m.IsAvailable(800, 600), Is.False, "under 1024 wide");
        Assert.That(m.IsAvailable(1280, 700), Is.False, "under 720 high");
        Assert.That(ScreenModes.Usable(new DisplayMode(1024, 768, 16)), Is.False, "16 bpp");
        var g = new GameOption.Graphic();
        Assert.That(m.PickRow(g, 1280, 720), Is.True);
        Assert.That(g.ResolutionIndex, Is.EqualTo(3));
        Assert.That(m.PickRow(g, 800, 600), Is.False);
        Assert.That((g.ResolutionIndex, g.Width, g.Height), Is.EqualTo((3, 1280, 720)), "no usable row leaves the option");
    }

    // topmost wanted, the game has the focus (null: nobody), topmost now, just restyled, an ordinary window in front
    [TestCase(true, true, false, false, false, WindowStep.TopMost, TestName = "back in the game: above all windows again")]
    [TestCase(true, true, true, false, false, WindowStep.Stay, TestName = "in the game and above already: nothing is touched")]
    [TestCase(true, false, true, false, true, WindowStep.BehindActive, TestName = "another program comes in front")]
    [TestCase(true, false, true, false, false, WindowStep.BelowTopMost, TestName = "the Windows key or the desktop: only no longer topmost")]
    [TestCase(true, false, false, false, true, WindowStep.Stay, TestName = "behind already: nothing is touched")]
    [TestCase(true, false, false, true, true, WindowStep.BehindActive, TestName = "a style change without the focus goes behind again")]
    [TestCase(false, false, false, true, true, WindowStep.BehindActive, TestName = "also a window that is never topmost")]
    [TestCase(false, false, true, false, true, WindowStep.Stay, TestName = "a window another tool made topmost stays so")]
    [TestCase(false, true, false, false, false, WindowStep.Stay, TestName = "the full window is never topmost")]
    [TestCase(true, null, true, false, false, WindowStep.Stay, TestName = "nobody has the focus: topmost stays")]
    [TestCase(true, null, false, true, false, WindowStep.Stay, TestName = "nobody has the focus: it does not come up")]
    public void TopMostOnlyWithTheFocus(bool topMost, bool? active, bool isTopMost, bool restyled, bool ordinaryFront, WindowStep step)
        => Assert.That(ScreenModes.Stack(topMost, active, isTopMost, restyled, ordinaryFront), Is.EqualTo(step));

    [Test]
    public void AStoredSizeTheAdapterLacksStartsAt1024x768()
    {
        var m = List();
        Assert.That(m.Available(1280, 720), Is.EqualTo((1280, 720)));
        Assert.That(m.Available(1600, 900), Is.EqualTo((1024, 768)));
        var g = new GameOption.Graphic { ScreenMode = 1, Width = 1600, Height = 900 };
        var r = m.Startup(g, fresh: false, 1920, 1080, out _);
        Assert.That((r.Width, r.Height), Is.EqualTo(m.Available(1600, 900)), "the start and the startup window file use the same size");
    }

    [Test]
    public void APhoneFollowsItsScreenWhenTheStoredSizeIsGone()
    {
        var m = new ScreenModes(new[] { new DisplayMode(3120, 1440, 32) });
        var g = new GameOption.Graphic { ScreenMode = 1, ResolutionIndex = 0, Width = 2340, Height = 1080 };
        Assert.That(m.FollowScreen(g, 3120, 1440), Is.True);
        Assert.That((g.ScreenMode, g.ResolutionIndex, g.Width, g.Height), Is.EqualTo((2, 0, 3120, 1440)));
        Assert.That(m.Startup(g, false, 3120, 1440, out _), Is.EqualTo(new WindowRequest(true, true, 3120, 1440)), "no 1024x768, no bars");
        Assert.That(m.FollowScreen(g, 3120, 1440), Is.False, "the same screen again: nothing to store");

        var small = new ScreenModes(new[] { new DisplayMode(960, 540, 32) });
        Assert.That(small.FollowScreen(g, 960, 540), Is.False, "a screen under the smallest size leaves the option");
        Assert.That((g.Width, g.Height), Is.EqualTo((3120, 1440)));
    }

    [Test]
    public void ASizeNobodyChoseBecomesTheScreens()
    {
        var m = new ScreenModes(new[] { new DisplayMode(640, 480, 32), new DisplayMode(1024, 768, 32), new DisplayMode(1920, 1080, 32) });
        GameOption.Graphic Stored(int mode, int row) => new() { ScreenMode = mode, ResolutionIndex = row, Width = 1024, Height = 768 };
        var g = Stored(2, 0);
        Assert.That(m.RepairUnchosen(g, 1920, 1080), Is.True);
        Assert.That((g.ScreenMode, g.ResolutionIndex, g.Width, g.Height), Is.EqualTo((2, 2, 1920, 1080)));
        Assert.That(m.RepairUnchosen(g, 1920, 1080), Is.False, "once");
        Assert.That(m.RepairUnchosen(Stored(2, 1), 1920, 1080), Is.False, "picked in the options: its own row");
        Assert.That(m.RepairUnchosen(Stored(1, 0), 1920, 1080), Is.False, "a window has no bars");
        Assert.That(m.RepairUnchosen(Stored(2, 0), 2560, 1440), Is.False, "a screen that is not in the list");
        var first = new ScreenModes(new[] { new DisplayMode(1024, 768, 32), new DisplayMode(1920, 1080, 32) });
        Assert.That(first.RepairUnchosen(Stored(2, 0), 1920, 1080), Is.False, "row 0 is that size here");
    }

    [Test]
    public void FreshStartIsAFullWindowAtTheDesktopSize()
    {
        var g = new GameOption.Graphic { ScreenMode = 1, ResolutionIndex = 4, Width = 1024, Height = 768 };
        var r = List().Startup(g, fresh: true, 1920, 1080, out bool save);
        Assert.That(r, Is.EqualTo(new WindowRequest(true, true, 1920, 1080)));
        Assert.That(save, Is.True);
        Assert.That((g.ScreenMode, g.ResolutionIndex, g.Width, g.Height), Is.EqualTo((2, 5, 1920, 1080)));
    }

    [Test]
    public void StoredModeAndTheFallback()
    {
        var m = List();
        var g = new GameOption.Graphic { ScreenMode = 1, Width = 1280, Height = 720 };
        Assert.That(m.Startup(g, false, 1920, 1080, out bool save), Is.EqualTo(new WindowRequest(false, false, 1280, 720)));
        Assert.That(save, Is.False);
        g.Width = 1600; g.Height = 900;
        Assert.That(m.Startup(g, false, 1920, 1080, out _), Is.EqualTo(new WindowRequest(false, false, 1024, 768)), "not on the adapter");
        g.ScreenMode = 0;
        Assert.That(m.Startup(g, false, 1920, 1080, out _).Borderless, Is.True);
    }

    [Test]
    public void SwitchStoresTheRowSizeOrFallsBack()
    {
        var m = List();
        var g = new GameOption.Graphic();
        Assert.That(m.Switch(g, 2, 3, out bool save), Is.EqualTo(new WindowRequest(false, true, 1280, 720)));
        Assert.That((save, g.Width, g.Height), Is.EqualTo((true, 1280, 720)));
        Assert.That(m.Switch(g, 1, 0, out save), Is.EqualTo(new WindowRequest(false, false, 1024, 768)), "800x600 row: 1024x768");
        Assert.That((save, g.Width, g.Height), Is.EqualTo((false, 1280, 720)), "the fallback is not stored");
        Assert.That(new ScreenModes(new[] { new DisplayMode(800, 600, 32) }).Switch(g, 1, 0, out _), Is.Null);
    }

    /// <summary>A display that is put back is the window a start makes of it: by its size, whatever the row says.</summary>
    [TestCase(1, 3, 1280, 720, false, false, 1280, 720)]
    [TestCase(0, 0, 1280, 720, true, false, 1280, 720, TestName = "Back_TheRowIsAnotherSize")]
    [TestCase(2, 99, 1280, 720, true, true, 1280, 720, TestName = "Back_NoSuchRow")]
    [TestCase(2, 99, 1111, 777, true, true, 1024, 768, TestName = "Back_NoSuchSize")]
    public void ADisplayGoesBackByItsSize(int mode, int row, int w, int h, bool full, bool fullWindow, int toW, int toH)
    {
        var g = new GameOption.Graphic { ScreenMode = 1, ResolutionIndex = 1, Width = 1024, Height = 768 };
        Assert.That(List().Back(g, mode, row, w, h), Is.EqualTo(new WindowRequest(full, fullWindow, toW, toH)));
        Assert.That((g.ScreenMode, g.ResolutionIndex, g.Width, g.Height), Is.EqualTo((mode, row, w, h)), "stored as it was");
    }

    [Test]
    public void WindowedPlacementClampsAndCentres()
    {
        Assert.That(ScreenModes.WindowedPlacement(1280, 720, 1920, 1080, 16, 39), Is.EqualTo((1280, 720, 312, 160)));
        Assert.That(ScreenModes.WindowedPlacement(1920, 1080, 1280, 720, 16, 39), Is.EqualTo((1280, 720, 0, 0)));
    }

    /// <summary>A framed window fits the work area with its frame (GitHub issue #10: a client size of the whole screen with a
    /// title bar reached past the screen's edge and ran at about 2 frames a second): the client is clamped to the work area
    /// less the frame, and a window that already fits is left alone.</summary>
    [Test]
    public void AFramedWindowFitsTheWorkAreaWithItsFrame()
    {
        Assert.That(ScreenModes.FitFramed(1920, 1080, 1920, 1080, 0, 28), Is.EqualTo((1920, 1052)));
        Assert.That(ScreenModes.FitFramed(1920, 1080, 1920, 1036, 2, 28), Is.EqualTo((1918, 1008)), "a panel takes part of the screen");
        Assert.That(ScreenModes.FitFramed(1920, 1080, 1920, 1040, 16, 39), Is.EqualTo((1904, 1001)), "Windows: a task bar of 40 and the usual frame");
        Assert.That(ScreenModes.FitFramed(1280, 720, 1920, 1080, 0, 28), Is.EqualTo((1280, 720)));
        Assert.That(ScreenModes.FitFramed(1920, 1052, 1920, 1080, 0, 28), Is.EqualTo((1920, 1052)));
        Assert.That(ScreenModes.FitFramed(2560, 1440, 1920, 1080, 0, 28), Is.EqualTo((1920, 1052)));
        Assert.That(ScreenModes.FitFramed(800, 600, 20, 20, 40, 40), Is.EqualTo((1, 1)), "never below 1 x 1");
    }

    /// <summary>Every screen mode the options offer (full screen, window, full window) at a size equal to, lower than and higher
    /// than the screen: the full modes are the window manager's full-screen state at the screen's size (the panel hidden, no
    /// gap) with the content at the requested size; the window is framed, not topmost and clamped to the screen. A plan sets
    /// every field and depends on its request alone, so a window gets the same state from a window, from a full screen and
    /// going back.</summary>
    [Test]
    public void EveryScreenModeAndSizeMakesTheWindowTheScreenOrAFramedWindow()
    {
        const int sw = 1920, sh = 1080;
        var sizes = new[] { (1920, 1080), (1280, 720), (1024, 768), (2560, 1440), (3840, 2160) };
        var all = new List<WindowRequest>();
        foreach (var (w, h) in sizes)
            foreach (var (full, max) in new[] { (true, false), (false, false), (false, true) })
                all.Add(new WindowRequest(full, max, w, h));
        foreach (var r in all)
        {
            var p = ScreenModes.Plan(r, sw, sh);
            string what = $"mode {ScreenModes.ModeOf(r)} {r.Width}x{r.Height}";
            if (ScreenModes.ModeOf(r) == 1)
            {
                Assert.That((p.WmFullscreen, p.Borderless, p.TopMost), Is.EqualTo((false, false, false)), what);
                Assert.That((p.Width, p.Height), Is.EqualTo((Math.Min(r.Width, sw), Math.Min(r.Height, sh))), what + ": clamped to the screen");
                Assert.That((p.ContentWidth, p.ContentHeight), Is.EqualTo((0, 0)), what + ": drawn at the window's size");
            }
            else
            {
                Assert.That((p.WmFullscreen, p.Borderless), Is.EqualTo((true, true)), what + ": no panel, no frame");
                Assert.That((p.Width, p.Height), Is.EqualTo((sw, sh)), what + ": the window is the screen");
                Assert.That((p.ContentWidth, p.ContentHeight), Is.EqualTo((r.Width, r.Height)), what + ": content at the asked size");
            }
            // Windows: the same window and content; the client's popup in place of a window manager's state, topmost for the
            // full screen on the primary monitor only
            foreach (bool primary in new[] { true, false })
                Assert.That(ScreenModes.Plan(r, sw, sh, windows: true, primary),
                    Is.EqualTo(p with { WmFullscreen = false, TopMost = primary && ScreenModes.ModeOf(r) == 0 }), what + " on Windows");
            // from any earlier request and back: the plan is the request's alone
            foreach (var before in all)
            {
                ScreenModes.Plan(before, sw, sh);
                Assert.That(ScreenModes.Plan(r, sw, sh), Is.EqualTo(p), what);
            }
        }
    }

    /// <summary>A stored full screen (0) without the exclusive one shows as the borderless one and stays 0 until another is chosen.</summary>
    [TestCase(0, false, 2)] [TestCase(1, false, 1)] [TestCase(2, false, 2)] [TestCase(0, true, 0)] [TestCase(1, true, 1)] [TestCase(2, true, 2)]
    public void TheStoredModeIsShownAsWhatIsOffered(int stored, bool offered, int shown)
    {
        Assert.That(ScreenModes.Shown(stored, offered), Is.EqualTo(shown));
        Assert.That(ScreenModes.Stored(shown, stored, offered), Is.EqualTo(stored), "not changed");
        Assert.That(ScreenModes.Stored(1, stored, offered), Is.EqualTo(1));
    }
}
