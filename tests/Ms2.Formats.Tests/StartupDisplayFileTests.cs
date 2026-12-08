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
    public void OnWindowsTheBorderlessModesStartAsThePopupCentredOnThePrimary(int screenMode, string topmost)
    {
        var t = StartupDisplayFile.Render(screenMode, 1600, 900, 0, true, 1920, 1080, windows: true);
        Assert.That(Value(t, "window/size/mode"), Is.EqualTo("0"));
        Assert.That(Value(t, "window/size/borderless"), Is.EqualTo("true"));
        Assert.That(Value(t, "window/size/always_on_top"), Is.EqualTo(topmost), "topmost unless the full window");
        Assert.That((Value(t, "window/size/window_width_override"), Value(t, "window/size/window_height_override")), Is.EqualTo(("1600", "900")));
        Assert.That(Value(t, "window/size/initial_position_type"), Is.EqualTo("1"), "an absolute position is the whole desktop's, not the primary's");
        Assert.That(t, Does.Not.Contain("initial_position="), "no absolute position, it goes stale with the monitor layout");
    }

    [TestCase(0, "0")]
    [TestCase(1, "1")]
    [TestCase(2, "2")]
    [TestCase(7, "0")]
    public void MultisamplingIsTheEnginesIndexOfTheOptionsAntialiasing(int index, string msaa)
        => Assert.That(Value(StartupDisplayFile.Render(1, 1280, 720, index, true, 1920, 1080, false), "anti_aliasing/quality/msaa_3d"), Is.EqualTo(msaa));

    [Test]
    public void TheTextIsTheSameForTheSameOptions()
        => Assert.That(StartupDisplayFile.Render(1, 1280, 720, 1, true, 1920, 1080, false), Is.EqualTo(StartupDisplayFile.Render(1, 1280, 720, 1, true, 1920, 1080, false)));

    static string Folder() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "startup-display-" + Guid.NewGuid().ToString("N"))).FullName;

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
            int writes = 0;
            var writer = Task.Run(() =>
            {
                for (; writes < 150; writes++) StartupDisplayFile.WriteAtomic(path, writes % 2 == 0 ? b : a);
            });
            int reads = 0, torn = 0;
            while (!writer.IsCompleted)
            {
                var t = File.ReadAllText(path);
                reads++;
                if (t != a && t != b) torn++;
            }
            writer.Wait();
            Assert.That(torn, Is.Zero, $"{torn} of {reads} reads saw an empty or partly written file");
            Assert.That(reads, Is.GreaterThan(10));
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
