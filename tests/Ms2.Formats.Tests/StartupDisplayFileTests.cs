using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

public class StartupDisplayFileTests
{
    static string Value(string text, string key)
    {
        foreach (var line in text.Split('\n'))
            if (line.StartsWith(key + "=")) return line[(key.Length + 1)..];
        return null;
    }

    [Test]
    public void WindowedStartsAsAFramedWindowOfTheSavedSize()
    {
        var t = StartupDisplayFile.Render(1, 1280, 720, 0, true, 1920, 1080, windows: false);
        Assert.That(Value(t, "window/size/mode"), Is.EqualTo("0"));
        Assert.That(Value(t, "window/size/window_width_override"), Is.EqualTo("1280"));
        Assert.That(Value(t, "window/size/window_height_override"), Is.EqualTo("720"));
        Assert.That(Value(t, "window/size/borderless"), Is.EqualTo("false"));
        Assert.That(Value(t, "window/size/initial_position_type"), Is.EqualTo("1"), "centred by the engine");
        Assert.That(Value(t, "window/vsync/vsync_mode"), Is.EqualTo("1"));
    }

    [Test]
    public void WindowedLargerThanTheScreenIsClampedToIt()
    {
        var t = StartupDisplayFile.Render(1, 3840, 2160, 0, false, 1920, 1080, windows: false);
        Assert.That((Value(t, "window/size/window_width_override"), Value(t, "window/size/window_height_override")), Is.EqualTo(("1920", "1080")));
        Assert.That(Value(t, "window/vsync/vsync_mode"), Is.EqualTo("0"));
    }

    [TestCase(0)]
    [TestCase(2)]
    public void FullScreenAndFullWindowStartAsTheWindowManagersFullScreenOnTheScreen(int screenMode)
    {
        var t = StartupDisplayFile.Render(screenMode, 1280, 720, 0, true, 1920, 1080, windows: false);
        Assert.That(Value(t, "window/size/mode"), Is.EqualTo("3"));
        Assert.That(Value(t, "window/size/borderless"), Is.EqualTo("true"));
        Assert.That((Value(t, "window/size/window_width_override"), Value(t, "window/size/window_height_override")), Is.EqualTo(("1920", "1080")));
        Assert.That(Value(t, "window/size/always_on_top"), Is.EqualTo("false"));
    }

    [TestCase(0, "true")]
    [TestCase(2, "false")]
    public void OnWindowsTheBorderlessModesStartAsThePopupOverTheScreen(int screenMode, string topmost)
    {
        var t = StartupDisplayFile.Render(screenMode, 1600, 900, 0, true, 1920, 1080, windows: true, placed: (2560, 0, 1920, 1080));
        Assert.That(Value(t, "window/size/mode"), Is.EqualTo("0"));
        Assert.That(Value(t, "window/size/borderless"), Is.EqualTo("true"));
        Assert.That(Value(t, "window/size/always_on_top"), Is.EqualTo(topmost), "topmost unless the full window");
        Assert.That((Value(t, "window/size/window_width_override"), Value(t, "window/size/window_height_override")), Is.EqualTo(("1920", "1080")), "the screen, not the chosen size");
        Assert.That(Value(t, "window/size/initial_position_type"), Is.EqualTo("0"), "the engine centres on the work area, beside the screen's corner");
        Assert.That(Value(t, "window/size/initial_position"), Is.EqualTo("Vector2i(2560, 0)"));
        Assert.That(t, Does.Not.Contain("initial_screen"));
        var second = StartupDisplayFile.Render(screenMode, 1600, 900, 0, true, 1920, 1080, windows: true, initialScreen: 1, primary: false, placed: (0, 0, 1920, 1080));
        Assert.That(Value(second, "window/size/always_on_top"), Is.EqualTo("false"), "not over the other monitor's windows");
    }

    /// <summary>A stored place is wrong as soon as another monitor is switched off: the window then hung over the screen's right edge.</summary>
    [Test]
    public void OnWindowsNoPlaceIsStoredWhereTheEnginesCentringGivesTheSame()
    {
        Assert.That(StartupDisplayFile.CentresAt((1920, 0), (1920, 0)), Is.True, "task bar at the bottom, at the right or hidden");
        Assert.That(StartupDisplayFile.CentresAt((0, 0), (48, 0)), Is.False, "task bar at the left");
        var primary = StartupDisplayFile.Render(2, 1920, 1080, 0, true, 1920, 1080, windows: true, placed: (1920, 0, 1920, 1080), centred: true);
        Assert.That(Value(primary, "window/size/initial_position_type"), Is.EqualTo("1"));
        Assert.That(primary, Does.Not.Contain("initial_position="));
        Assert.That((Value(primary, "window/size/window_width_override"), Value(primary, "window/size/window_height_override")), Is.EqualTo(("1920", "1080")));
        var chosen = StartupDisplayFile.Render(2, 1920, 1080, 0, true, 1920, 1080, windows: true, initialScreen: 1, primary: false, placed: (1920, 0, 1920, 1080), centred: true);
        Assert.That((Value(chosen, "window/size/initial_position_type"), Value(chosen, "window/size/initial_screen")), Is.EqualTo(("3", "1")));
        Assert.That(chosen, Does.Not.Contain("initial_position="));
    }

    [Test]
    public void AFirstWindowPartlyOutsideComesBackToTheScreen()
    {
        (int, int, int, int) one = (0, 0, 1920, 1080), work = (0, 0, 1920, 1032), left = (0, 0, 1920, 1080), right = (1920, 0, 1920, 1080);
        // the primary monitor was the right one of two; now it is the only one, and the engine leaves a third of the window on it
        Assert.That(ScreenModes.FirstPlace((1280, 0, 1920, 1080), true, one, work, [one]), Is.EqualTo(one));
        Assert.That(ScreenModes.FirstPlace(one, true, one, work, [one]), Is.Null);
        Assert.That(ScreenModes.FirstPlace((1280, 0, 2560, 1440), true, one, work, [one]), Is.EqualTo(one), "the size of the monitor that is gone");
        Assert.That(ScreenModes.FirstPlace(left, true, right, (1920, 0, 1920, 1032), [left, right]), Is.EqualTo(right), "over the other monitor");
        Assert.That(ScreenModes.FirstPlace((1400, 200, 1280, 720), false, one, work, [one]), Is.EqualTo((320, 180, 1280, 720)));
        Assert.That(ScreenModes.FirstPlace((2000, 100, 1280, 720), false, one, work, [left, right]), Is.Null, "whole on another monitor");
        Assert.That(ScreenModes.FirstPlace((0, 0, 1280, 720), false, one, work, [one]), Is.Null, "a place a run was given");
    }

    /// <summary>The monitor that is there may be smaller than the one the window was made on, and Windows adds the frame to its size.</summary>
    [TestCase(1280, 720, 0, 0)]
    [TestCase(1920, 1080, 0, 0)]
    [TestCase(2544, 1361, 0, 0)]    // what a 2560 x 1440 monitor left of its size
    [TestCase(3840, 2160, 0, 0)]
    [TestCase(1904, 1001, 0, 48)]    // the task bar at the top
    [TestCase(1904, 1001, 62, 0)]    // at the left
    [TestCase(1904, 1001, -1920, 0)]
    public void AFramedFirstWindowComesBackWholeWithItsFrame(int width, int height, int x, int y)
    {
        (int X, int Y, int Width, int Height) screen = (Math.Min(x, 0), 0, 1920, 1080);
        var work = (X: x, Y: y, Width: screen.Width - (x - screen.X), Height: 1032);
        var frame = (Left: 8, Top: 31, Width: 16, Height: 39);
        var (px, py, pw, ph) = ScreenModes.FirstPlace((screen.X + 1500, 700, width, height), false, screen, work, [screen], frame)!.Value;
        Assert.That((px - frame.Left, py - frame.Top), Is.EqualTo((Math.Max(px - frame.Left, screen.X), Math.Max(py - frame.Top, 0))), "title bar and left edge");
        Assert.That(px - frame.Left + pw + frame.Width, Is.LessThanOrEqualTo(screen.X + screen.Width));
        Assert.That(py - frame.Top + ph + frame.Height, Is.LessThanOrEqualTo(screen.Height));
        Assert.That((px, py, pw, ph), Is.EqualTo(ScreenModes.FramedPlace(width, height, screen, work, frame)), "where the start puts it: it does not move again");
        Assert.That(ScreenModes.FirstPlace((px, py, pw, ph), false, screen, work, [screen], frame), Is.Null);
    }

    [Test]
    public void OnWindowsAFramedWindowStartsWhereTheGamePutsIt()
    {
        var t = StartupDisplayFile.Render(1, 1920, 1080, 0, true, 1920, 1080, windows: true, placed: (8, 31, 1904, 1001));
        Assert.That((Value(t, "window/size/window_width_override"), Value(t, "window/size/window_height_override")), Is.EqualTo(("1904", "1001")));
        Assert.That((Value(t, "window/size/mode"), Value(t, "window/size/borderless"), Value(t, "window/size/always_on_top")), Is.EqualTo(("0", "false", "false")));
        Assert.That(Value(t, "window/size/initial_position"), Is.EqualTo("Vector2i(8, 31)"));
        // its frame not known (the window has none now): the engine centres it
        var unknown = StartupDisplayFile.Render(1, 1280, 720, 0, true, 1920, 1080, windows: true);
        Assert.That(Value(unknown, "window/size/initial_position_type"), Is.EqualTo("1"));
        Assert.That(unknown, Does.Not.Contain("initial_position="));
    }

    [TestCase(0, "0")]
    [TestCase(1, "1")]
    [TestCase(2, "2")]
    [TestCase(7, "0")]
    public void MultisamplingIsTheEnginesIndexOfTheOptionsAntialiasing(int index, string msaa)
        => Assert.That(Value(StartupDisplayFile.Render(1, 1280, 720, index, true, 1920, 1080, false), "anti_aliasing/quality/msaa_3d"), Is.EqualTo(msaa));

    [Test]
    public void PathTracingTurnsOnTheEnginesSwitchOnlyWhenOn()
    {
        var on = StartupDisplayFile.Render(1, 1280, 720, 0, true, 1920, 1080, false, pathTracing: true);
        var off = StartupDisplayFile.Render(1, 1280, 720, 0, true, 1920, 1080, false);
        Assert.That(Value(on, "pathtracing/enabled"), Is.EqualTo("true"));
        // under [rendering], the engine's section of the setting
        Assert.That(on.IndexOf("pathtracing/enabled", StringComparison.Ordinal), Is.GreaterThan(on.IndexOf("[rendering]", StringComparison.Ordinal)));
        Assert.That(off, Does.Not.Contain("pathtracing"));
        Assert.That(off, Is.EqualTo(StartupDisplayFile.Render(1, 1280, 720, 0, true, 1920, 1080, false, pathTracing: false)));
    }

    [Test]
    public void TheTextIsTheSameForTheSameOptions()
        => Assert.That(StartupDisplayFile.Render(1, 1280, 720, 1, true, 1920, 1080, false), Is.EqualTo(StartupDisplayFile.Render(1, 1280, 720, 1, true, 1920, 1080, false)));

    static string Folder() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "startup-display-" + Guid.NewGuid().ToString("N"))).FullName;

    // How many whole writes and reads must overlap. The two threads end only when both counts are met, so the proof does
    // not depend on which thread the scheduler runs faster (a loaded machine ran the reader a few times only, or not at all
    // before the writer was done, when the test ended on the writer alone and asserted a read count).
    const int OverlapWrites = 150, OverlapReads = 50;

    [Test]
    public void AReaderNeverSeesAHalfWrittenFile()
    {
        var dir = Folder();
        try
        {
            var path = Path.Combine(dir, "startup_display.cfg");
            var a = string.Concat(Enumerable.Repeat("window/size/mode=0\n", 20000));
            var b = string.Concat(Enumerable.Repeat("window/size/mode=3\n", 20000));
            StartupDisplayFile.WriteAtomic(path, a);
            int writes = 0, reads = 0, torn = 0;
            bool readerDone = false;
            using var firstRead = new ManualResetEventSlim();
            // Its own thread, not a pool one: a pool busy with other fixtures must not delay the writer's start.
            var writer = Task.Factory.StartNew(() =>
            {
                firstRead.Wait();   // the writer starts after the reader has read the file once
                while (!Volatile.Read(ref readerDone) && (writes < OverlapWrites || Volatile.Read(ref reads) < OverlapReads))
                {
                    StartupDisplayFile.WriteAtomic(path, writes % 2 == 0 ? b : a);
                    writes++;
                }
            }, TaskCreationOptions.LongRunning);
            try
            {
                while (!writer.IsCompleted)
                {
                    var t = File.ReadAllText(path);   // an exception here (a missing file during the replace) fails the test
                    Volatile.Write(ref reads, reads + 1);
                    if (t != a && t != b) torn++;
                    firstRead.Set();
                }
            }
            finally
            {
                Volatile.Write(ref readerDone, true);
                firstRead.Set();   // a reader that threw before its first read must not leave the writer waiting
                writer.Wait();   // rethrows a failed write
            }
            Assert.That(torn, Is.Zero, $"{torn} of {reads} reads saw an empty or partly written file");
            Assert.That(writes, Is.GreaterThanOrEqualTo(OverlapWrites), "the writer ran for the whole run");
            Assert.That(reads, Is.GreaterThanOrEqualTo(OverlapReads), "the reader ran for the whole run");
            Assert.That(Directory.GetFiles(dir), Is.EqualTo(new[] { path }), "no file of its own left behind");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Test]
    public void AFailedWriteLeavesNoFileOfItsOwn()
    {
        var dir = Folder();
        try
        {
            var path = Path.Combine(dir, "startup_display.cfg");
            Directory.CreateDirectory(path);   // a folder where the file goes: the rename fails after the text is written
            Assert.That(() => StartupDisplayFile.WriteAtomic(path, "x"), Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(Directory.GetFiles(dir), Is.Empty);
        }
        finally { Directory.Delete(dir, true); }
    }
}
