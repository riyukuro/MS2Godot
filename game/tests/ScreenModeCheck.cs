using Godot;
using Ms2.Formats.Options;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/screen_mode.tscn, on a display, with --options-file): applies the screen modes the options offer in turn
/// (full screen, window, full window; a size equal to, lower than and higher than the screen; from a window and from a full
/// screen, and back) through ScreenMode.ApplyRequest, as the options dialog's apply does, and prints what the window is after
/// each. With the user argument --shots dir it also takes a whole-screen shot of each step with the desktop's screenshot tool,
/// for the A/B proof (no panel, no bars). Quits with 0 when every step's window covers the screen in the full modes.
/// With --steps w1280x720,f1920x1080,w1920x1080 (window w, full screen f, full window m, of w x h) and --hold ms it runs just those
/// steps and reports each one's frame rate and frame time; a framed window that reaches past the work area, or one that stays
/// at a few frames a second where the first window step did not (<see cref="TooSlow"/>), fails (GitHub issue #10: the window
/// came back from full screen at 2 fps). On a display that has no full screen
/// (<see cref="FullScreenProbe"/>) the full modes' steps are left out and named; the windowed steps still run.
/// With --mouse the scene lies in window pixels as the game's own do and shows a frame and a cross at the content's edges; in each
/// step the pointer is put on three places of the window and must be read at the content's own w x h (<see cref="MouseStep"/>).
/// The desktop's size must be the same after every step: no mode switches the display.
/// </summary>
public partial class ScreenModeCheck : Node
{
    static readonly (string Name, WindowRequest Req)[] Steps =
    {
        ("window 1280x720", new WindowRequest(false, false, 1280, 720)),
        ("full screen 1920x1080 (equal)", new WindowRequest(true, false, 1920, 1080)),
        ("window 1920x1080 (equal)", new WindowRequest(false, false, 1920, 1080)),
        ("full screen 1280x720 (lower)", new WindowRequest(true, false, 1280, 720)),
        ("full window 1920x1080 (equal)", new WindowRequest(false, true, 1920, 1080)),
        ("window 1280x720 (back)", new WindowRequest(false, false, 1280, 720)),
        ("full window 1280x720 (lower)", new WindowRequest(false, true, 1280, 720)),
        ("full screen 2560x1440 (higher)", new WindowRequest(true, false, 2560, 1440)),
        ("window 2560x1440 (higher)", new WindowRequest(false, false, 2560, 1440)),
        ("full window 2560x1440 (higher)", new WindowRequest(false, true, 2560, 1440)),
        ("window 1280x720 (end)", new WindowRequest(false, false, 1280, 720)),
    };

    (string Name, WindowRequest Req)[] steps = Steps;
    string shots;
    readonly FullScreenProbe probe = new();
    int step = -1, failures, skipped;
    ulong due, holdMs = 3000, stepStart, stepFrames;
    readonly List<(string Name, double Fps, double Ms)> rates = new();

    public override void _Ready()
    {
        var a = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < a.Length; i++)
        {
            if (a[i] == "--shots") shots = a[i + 1];
            // --steps w1280x720,f1920x1080,w1280x720: window (w), full screen (f) or full window (m) of w x h, in turn
            if (a[i] == "--steps") steps = a[i + 1].Split(',').Select(Parse).ToArray();
            if (a[i] == "--hold") holdMs = ulong.Parse(a[i + 1]);
        }
        desktop = DisplayServer.ScreenGetSize(DisplayServer.GetPrimaryScreen());
        if (a.Contains("--mouse")) { AddChild(edges = new Edges()); ScreenMode.UseWindowPixels(GetWindow()); }
        if (shots != null) Directory.CreateDirectory(shots);
    }

    Vector2I desktop;
    Edges edges;
    int mouseAt = -1;
    static readonly Vector2[] MousePlaces = { new(0.25f, 0.75f), new(0.5f, 0.5f), new(0.9f, 0.1f) };

    /// <summary>The content's w x h with a line along its edges and a cross through it, so a cut or shifted picture shows.</summary>
    partial class Edges : Control
    {
        public Vector2 Pointer;
        public override void _Process(double delta) => QueueRedraw();
        public override void _Draw()
        {
            Vector2 size = ScreenMode.PixelSize(GetWindow());
            DrawRect(new Rect2(Vector2.Zero, size), Colors.DarkSlateGray);
            DrawRect(new Rect2(2, 2, size.X - 4, size.Y - 4), Colors.Yellow, false, 4);
            DrawLine(Vector2.Zero, size, Colors.Gray, 2);
            DrawLine(new Vector2(size.X, 0), new Vector2(0, size.Y), Colors.Gray, 2);
            DrawCircle(size / 2, size.Y / 4, Colors.SteelBlue);
            DrawCircle(Pointer, 10, Colors.Red);
            DrawString(GetThemeDefaultFont(), new Vector2(40, 80), $"content {size.X} x {size.Y}, window {DisplayServer.WindowGetSize()}", fontSize: 32);
        }
    }

    /// <summary>One place of the pointer after the other: put it there in window pixels, and some frames later ask the game where it is.
    /// The content w x h is scaled into the window with its aspect kept and centred.</summary>
    void MouseStep()
    {
        if (edges == null || step < 0) return;
        ulong run = Time.GetTicksMsec() - stepStart, slot = holdMs / (ulong)(MousePlaces.Length + 1);
        int at = (int)(run / slot) - 1;
        if (at == mouseAt || at >= MousePlaces.Length) return;
        if (mouseAt >= 0) MouseReport();
        mouseAt = at;
        if (at < 0) return;
        var size = DisplayServer.WindowGetSize();
        DisplayServer.WarpMouse((Vector2I)(MousePlaces[at] * size));
    }

    void MouseReport()
    {
        if (edges == null || mouseAt < 0) return;
        Vector2 real = DisplayServer.WindowGetSize(), content = ScreenMode.PixelSize(GetWindow());
        float scale = Math.Min(real.X / content.X, real.Y / content.Y);
        var put = (Vector2)(Vector2I)(MousePlaces[mouseAt] * real);
        var want = (put - (real - content * scale) / 2) / scale;
        var got = edges.Pointer = edges.GetViewport().GetMousePosition();
        var os = DisplayServer.MouseGetPosition() - DisplayServer.WindowGetPosition();
        bool ok = got.DistanceTo(want) <= 1f + 1f / scale;
        if (!ok) failures++;
        GD.Print($"screen mode: {(ok ? "" : "FAIL ")}[{steps[step].Name}] pointer at window {put} (the system says {os}): the content reads {got}, expected {want}");
    }

    static (string, WindowRequest) Parse(string t)
    {
        var d = t.Substring(1).Split('x');
        int w = int.Parse(d[0]), h = int.Parse(d[1]);
        return (t, new WindowRequest(t[0] == 'f', t[0] == 'm', w, h));
    }

    double slowest, windowedFps, windowedPixels; int slow, again;

    /// <summary>
    /// The fault is a window that stays at about 2 frames a second. A busy PC is not that: the same 1280 x 720 window ran at
    /// 17 and at 46 fps in one run. So the bound is half of the first window's rate and at most 8 fps, less for the extra pixels
    /// of a larger window (a software display copies every frame: 25 fps at 1280 x 720 was 8 at 1920 x 1080), and a window
    /// under it is measured twice more before it fails.
    /// </summary>
    bool TooSlow(double fps, double pixels) =>
        windowedFps > 0 && fps < Math.Min(8, windowedFps * 0.5) * Math.Min(1.0, windowedPixels / pixels);

    bool MeasureAgain()
    {
        var now = Time.GetTicksMsec();
        double fps = (Engine.GetProcessFrames() - stepFrames) * 1000.0 / (now - stepStart);
        var real = DisplayServer.WindowGetSize();
        if (again >= 2 || steps[step].Req.Borderless || !TooSlow(fps, (double)real.X * real.Y)) { again = 0; return false; }
        again++;
        GD.Print($"screen mode: [{steps[step].Name}] {fps:0.0} fps, measured again");
        stepStart = now;
        stepFrames = Engine.GetProcessFrames();
        due = now + holdMs;
        slowest = 0; slow = 0;
        return true;
    }

    public override void _Process(double delta)
    {
        if (!probe.Done)
        {
            probe.Step();
            if (!probe.Done) return;
            due = Time.GetTicksMsec() + 2000;
            if (!probe.Works)
            {
                skipped = steps.Count(s => s.Req.Borderless);
                steps = steps.Where(s => !s.Req.Borderless).ToArray();
                if (probe.Missing) { failures++; GD.Print("screen mode: FAIL the display has a window manager and gives no full screen"); }
                if (skipped > 0) GD.Print($"screen mode: {skipped} full screen steps {FullScreenProbe.SkipText}");
            }
        }
        if (delta > slowest) slowest = delta;
        if (delta > 0.1) slow++;
        MouseStep();
        if (Time.GetTicksMsec() < due) return;
        if (step >= 0 && MeasureAgain()) return;
        if (step >= 0) { MouseReport(); Report(); }
        mouseAt = -1;
        if (++step >= steps.Length)
        {
            GD.Print($"screen mode: {(failures == 0 ? "ok" : "FAIL")}, {failures} failures{(skipped > 0 ? $", {skipped} steps skipped" : "")}");
            SetProcess(false);
            GetTree().Quit(failures == 0 ? 0 : 1);
            return;
        }
        ScreenMode.ApplyRequest(steps[step].Req);
        stepStart = Time.GetTicksMsec();
        stepFrames = Engine.GetProcessFrames();
        due = stepStart + holdMs;
    }

    void Report()
    {
        var (name, r) = steps[step];
        var w = GetWindow();
        double secs = (Time.GetTicksMsec() - stepStart) / 1000.0, frames = Engine.GetProcessFrames() - stepFrames;
        rates.Add((name, frames / secs, secs * 1000.0 / Math.Max(frames, 1)));
        GD.Print($"screen mode: [{name}] {frames / secs:0.0} fps, {secs * 1000.0 / Math.Max(frames, 1):0.0} ms a frame over {secs:0.0} s, slowest frame {slowest * 1000.0:0} ms, {slow} frames over 100 ms");
        slowest = 0; slow = 0;
        var screen = DisplayServer.ScreenGetSize(DisplayServer.GetPrimaryScreen());
        var real = DisplayServer.WindowGetSize();
        bool full = r.Borderless;
        GD.Print($"screen mode: [{name}] mode {w.Mode} borderless {w.Borderless} top {w.AlwaysOnTop} size {w.Size} real {real} pos {w.Position} " +
                 $"content {ScreenMode.PixelSize(w)} emulated {ScreenMode.Emulated} visible {w.GetVisibleRect()} screen {screen}");
        if (screen != desktop) { failures++; GD.Print($"screen mode: FAIL [{name}] the desktop is {screen}, it was {desktop}"); }
        if (full && real != screen) { failures++; GD.Print($"screen mode: FAIL [{name}] the window is {real}, not the screen {screen}"); }
        if (OperatingSystem.IsWindows())
        {
            // the engine derives the window's state from its rectangle there, and ignores a size or a position in the wrong one
            var at = DisplayServer.WindowGetPosition();
            var origin = DisplayServer.ScreenGetPosition(DisplayServer.GetPrimaryScreen());
            if (full && at != origin) { failures++; GD.Print($"screen mode: FAIL [{name}] the window is at {at}, the screen at {origin}"); }
            if (w.Borderless != full || w.AlwaysOnTop != r.Fullscreen) { failures++; GD.Print($"screen mode: FAIL [{name}] borderless {w.Borderless}, on top {w.AlwaysOnTop}"); }
            // what the clock's timer costs once a second while nothing changes
            const int Calls = 1000;
            ScreenMode.FollowScreen();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            ulong began = Time.GetTicksUsec();
            for (int i = 0; i < Calls; i++) ScreenMode.FollowScreen();
            double usec = (Time.GetTicksUsec() - began) / (double)Calls;
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            GD.Print($"screen mode: [{name}] following the screen costs {usec:0.0} us and {bytes / (double)Calls:0.0} bytes a second");
            if (bytes >= Calls || usec > 500) { failures++; GD.Print($"screen mode: FAIL [{name}] following the screen costs too much"); }
            bool? active = WindowOrder.Active;
            bool top = WindowOrder.TopMostNow;
            GD.Print($"screen mode: [{name}] the game has the focus: {active}, above all windows: {top}");
            if (active is { } on && top != (r.Fullscreen && !r.Maximize && on)) { failures++; GD.Print($"screen mode: FAIL [{name}] above all windows {top}, focus {on}"); }
            if (!full && w.Mode != Window.ModeEnum.Windowed) { failures++; GD.Print($"screen mode: FAIL [{name}] the framed window is {w.Mode}"); }
        }
        if (!full)
        {
            // GitHub issue #10: a framed window must fit the work area with its frame (a client the size of the screen plus a
            // title bar ran at about 2 frames a second on a window manager that does not clamp it after the full-screen state)
            var work = DisplayServer.ScreenGetUsableRect(DisplayServer.GetPrimaryScreen());
            var outer = w.GetSizeWithDecorations();
            if (outer.X > work.Size.X || outer.Y > work.Size.Y)
            { failures++; GD.Print($"screen mode: FAIL [{name}] the framed window is {outer}, past the work area {work.Size}"); }
            double fps = rates[^1].Fps, pixels = (double)real.X * real.Y;
            if (windowedFps == 0) { windowedFps = fps; windowedPixels = pixels; }
            else if (TooSlow(fps, pixels))
            { failures++; GD.Print($"screen mode: FAIL [{name}] {fps:0.0} fps, the window ran at {windowedFps:0.0} fps before"); }
        }
        if (shots != null)
        {
            var file = System.IO.Path.Combine(System.IO.Path.GetFullPath(shots), $"{step:00}.png");
            OS.Execute("spectacle", new[] { "-b", "-n", "-f", "-o", file });
        }
    }
}
