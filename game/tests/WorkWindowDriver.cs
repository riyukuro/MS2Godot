using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>What the checks of a drawn window have in common: a HudScene without a session, the mouse and the finger, shots, the cost at
/// rest and steps by name. Arguments: --size WxH, --phone, --text N, --scale N, --shot-dir DIR, --steps FILE.</summary>
public abstract partial class WorkWindowDriver : Node
{
    protected const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    protected static bool OnPhone => EnchantWindowCheck.Has("--phone");

    protected readonly List<string> Asked = new();
    readonly List<string> fails = new();
    protected HudScene Hud { get; private set; }
    protected string ShotDir { get; private set; }
    Vector2 mouse;

    protected abstract string What { get; }
    /// <summary>What the shots' names begin with.</summary>
    protected virtual string ShotName => "";
    protected abstract string[] Steps { get; }
    /// <summary>The open window's view.</summary>
    protected abstract MovieDialog Movie { get; }
    /// <summary>The controller of the open window.</summary>
    protected virtual object Shown => null;
    protected virtual double Fit => 1;
    /// <summary>Nothing in the open window moves by itself.</summary>
    protected virtual bool Rests => true;
    protected virtual PhoneWindow Page => null;
    PhoneArea AreaOf(string name) => Page is not PhoneUpgradeWindow page || name == "popup" ? Page.Popup : name switch { "item" => page.Item, "items" => page.Items, _ => page.Materials };
    private protected virtual PhoneSet PageSet => null;
    /// <summary>What a check does before its first step.</summary>
    protected virtual Task Begin() => Task.CompletedTask;
    /// <summary>The steps from this word on are not for the data that is loaded.</summary>
    protected virtual bool Ends(string step) => false;
    /// <summary>One step by its name and words; false for a name it does not know.</summary>
    protected abstract Task<bool> Step(string name, string[] words);

    /// <summary>Starts the game's screen for a check, with the arguments' size and options, and the check beside it.</summary>
    public static void Start(Node from, WorkWindowDriver driver)
    {
        var size = new Vector2I(1600, 900);
        if (EnchantWindowCheck.Arg("--size")?.Split('x') is [var w, var h]) size = new Vector2I(int.Parse(w), int.Parse(h));
        if (OnPhone) (Settings.OriginalInventory, Settings.TouchWindows) = (false, Ms2.Formats.Options.TouchOptions.Mode.On);
        if (EnchantWindowCheck.Arg("--text") is { } text) Settings.TextSize = int.Parse(text);
        if (EnchantWindowCheck.Arg("--scale") is { } scale) Settings.UiScale = int.Parse(scale);
        ScreenMode.ApplyRequest(new Ms2.Formats.Options.WindowRequest(false, false, size.X, size.Y));
        driver.Name = driver.GetType().Name;
        from.GetTree().Root.CallDeferred(Node.MethodName.AddChild, driver);
        from.GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }

    protected void Check(bool ok, string what)
    {
        if (ok) return;
        fails.Add(what);
        GD.Print($"{What} FAIL: {what}");
    }

    protected async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    protected async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    protected double longest;
    /// <summary>The time the frames took since it was last set to 0: on a busy machine more than the steps waited.</summary>
    protected double Passed;
    public override void _Process(double delta) => (longest, Passed) = (Math.Max(longest, delta), Passed + delta);
    protected T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)!.GetValue(Hud) as T;
    protected object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private)!.Invoke(Hud, args);
    protected Ms2.Ui.GameTables Tables => Field<Ms2.Ui.UiModel>("hudModel").Tables;

    public override async void _Ready()
    {
        ShotDir = EnchantWindowCheck.Arg("--shot-dir");
        try
        {
            for (int i = 0; i < 2000 && Hud == null; i++) { await Frames(1); Hud = GetTree().CurrentScene as HudScene; }
            await Seconds(1.5);
            if (OnPhone)
            {
                // the game does this some frames after the field is in
                PhoneUi.Prepare(Field<UiAssets>("assets"), GetWindow());
                await Seconds(3);
            }
            await Begin();
            await RunSteps(EnchantWindowCheck.Arg("--steps") is { } file ? File.ReadAllLines(file) : Steps);
        }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print(fails.Count == 0 ? What + ": OK" : $"{What}: FAIL ({fails.Count})");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    protected static double Num(string[] a, int i, double none = 1) => a.Length > i ? double.Parse(a[i], CultureInfo.InvariantCulture) : none;
    protected static int Int(string[] a, int i, int none = 1) => (int)Num(a, i, none);

    async Task RunSteps(string[] lines)
    {
        foreach (var line in lines.SelectMany(l => l.Split(',')).Select(l => l.Trim()).Where(l => l.Length > 0 && l[0] != '#'))
        {
            var a = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Asked.Clear();
            (FirstUseCensus.Step, StallRecorder.Step) = (line, line);
            if (Ends(a[0])) return;
            switch (a[0])
            {
                case "language":        // the game's from here on; the window has to be opened again for it
                    await Step("close", []);
                    await Seconds(0.6);
                    Check(EnchantWindowCheck.Speak(Int(a, 1)), "the data has no language " + a[1]);
                    break;
                case "wait": await Seconds(Num(a, 1)); break;
                case "shot": await Shot(a[1]); break;
                case "series": await Series(a[1], Int(a, 2), Int(a, 3)); break;
                case "away": Away(); break;
                case "click": await Click(Num(a, 1), Num(a, 2)); break;
                case "wheel": await Wheel(Num(a, 1), Num(a, 2), Int(a, 3)); break;
                case "end": await ToTheEnd(a[1]); break;
                case "point": Move(At(Num(a, 1), Num(a, 2))); break;
                case "tap" or "taptwice":
                    await Tap(AreaOf(a[1]), string.Join(' ', a[2..]), a[0] == "tap" ? 1 : 2);
                    break;
                case "look": await Look(a[1..]); break;
                case "measure" when Page == null: OnScreen(); break;
                case "measure": await Measured(); break;
                case "cost": await Cost(a[1]); break;
                case "frames": await FrameCost(a[1]); break;
                case "hide" or "unhide": Movie.Visible = a[0] == "unhide"; break;
                case "twenty": await Twenty(a[1..]); break;
                case "icons": Away(); await Frames(3); if (!OnPhone && !Settings.OriginalInventory) await IconsAgain.Check(Movie, Field<UiAssets>("assets"), a[1], Int(a, 2), Frames, Check); break;
                case "leak": await WindowLeak.Run(GetTree().Root, Seconds, () => Step("open", a[1..]), () => _ = Step("close", []), () => [Shown, Movie, Movie?.View?.Native], Check); break;
                default: Check(await Step(a[0], a[1..]), "unknown step " + line); break;
            }
            if (a[0] is not ("wait" or "shot" or "series")) await Frames(4);
            GD.Print("STEP " + line + (Asked.Count > 0 ? "   " + string.Join("; ", Asked) : "") + (longest > 0.05 ? $"   (a frame of {longest * 1000:0} ms)" : ""));
            longest = 0;
        }
    }

    // ---- pictures

    async Task Shot(string name)
    {
        await Frames(3);
        if (ShotDir == null) return;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        image?.SavePng(Path.Combine(ShotDir, ShotName + name + ".png"));
    }

    /// <summary>Shots of a film, one every so many frames, saved when all are taken.</summary>
    async Task Series(string name, int count, int every)
    {
        var shots = new List<(Image Picture, long At)>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < count; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            shots.Add((GetViewport().GetTexture().GetImage(), watch.ElapsedMilliseconds));
            await Frames(every);
        }
        GD.Print($"   {name}: ms " + string.Join(", ", shots.Select(s => s.At)));
        for (int i = 0; i < count; i++)
        {
            if (ShotDir != null) shots[i].Picture.SavePng(Path.Combine(ShotDir, $"{ShotName}{name}{i:00}.png"));
            shots[i].Picture.Dispose();
        }
    }

    // ---- the mouse

    protected Vector2 At(double x, double y)
    {
        var e = (AsDisplayObject)Movie.Host.Entity;
        double scale = Movie.View.Native != null ? Fit : e.scaleX;
        return Movie.View.GetGlobalTransformWithCanvas() * new Vector2((float)(e.x + x * scale), (float)(e.y + y * scale));
    }

    protected void Move(Vector2 p)
    {
        GetViewport().WarpMouse(p);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p, Relative = p - mouse });
        mouse = p;
    }

    protected void Button(MouseButton b, bool down) => Input.ParseInputEvent(new InputEventMouseButton
    {
        Position = mouse, GlobalPosition = mouse, ButtonIndex = b, Pressed = down, ButtonMask = down && b == MouseButton.Left ? MouseButtonMask.Left : 0,
    });

    protected async Task Click(double x, double y, int times = 1, MouseButton with = MouseButton.Left)
    {
        Move(At(x, y)); await Frames(3);
        for (int i = 0; i < times; i++) { Button(with, true); await Frames(2); Button(with, false); await Frames(2); }
    }

    async Task Wheel(double x, double y, int steps)
    {
        Move(At(x, y)); await Frames(3);
        var b = steps > 0 ? MouseButton.WheelDown : MouseButton.WheelUp;
        for (int i = Math.Abs(steps); i > 0; i--) { Button(b, true); Button(b, false); await Frames(1); }
    }

    /// <summary>A phone page's list, shown from its last row.</summary>
    async Task ToTheEnd(string area)
    {
        if (!OnPhone) return;
        Page.Settle();
        var of = AreaOf(area);
        if (of.List.Parts.Count > 0) of.List.Show(of.List.Parts.MaxBy(static p => p.Box.Bottom));
        Page.Mark(of);
        await Frames(3);
    }

    protected void Away() => Move(OnPhone ? new Vector2(3, GetViewport().GetVisibleRect().Size.Y - 2) : new Vector2(3, 3));

    // ---- the finger

    protected async Task Tap(PhoneArea area, string name, int times = 1)
    {
        Page.Settle();
        if (area.Find(name) is not { } p) { Check(false, name + " is not there"); return; }
        bool still = area.Parts.Contains(p);
        if (!still) { area.List.Show(p); Page.Mark(area); await Frames(2); }
        var b = still ? p.Box : p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset);
        Move(GetWindow().GetFinalTransform().AffineInverse() * new Vector2(b.X + b.W / 2f, b.Y + b.H / 2f)); await Frames(3);
        for (int i = 0; i < times; i++) { Button(MouseButton.Left, true); await Frames(1); Button(MouseButton.Left, false); await Frames(2); }
    }

    /// <summary>Another screen size, text size and window scale (percent): "look 1280x720 100 150".</summary>
    async Task Look(string[] a)
    {
        if (a[0].Split('x') is [var w, var h]) ScreenMode.ApplyRequest(new Ms2.Formats.Options.WindowRequest(false, false, int.Parse(w), int.Parse(h)));
        (Settings.TextSize, Settings.UiScale) = (Int(a, 1, 100), Int(a, 2, 100));
        UiScale.SetExtraScale(Settings.UiScale);
        await Seconds(1);
    }

    /// <summary>"measure" for a window that is no page: that all of it that can be pressed is on the screen.</summary>
    protected virtual void OnScreen() { }

    async Task Measured()
    {
        for (int i = 0; i < 300 && Page.Counting && Page.Note.Hidden; i++) await Frames(1);
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        var c = PhoneMeasure.Of(Page, PageSet.Ink, PageSet.Art, image);
        GD.Print($"   {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
        foreach (var fault in c.Faults) Check(false, fault);
    }

    // ---- what stays behind

    /// <summary>Opens and closes a window twenty times, in turn a while apart and in one frame: no node, picture or handler stays.</summary>
    async Task Twenty(string[] open)
    {
        async Task Opened(bool rests)
        {
            Check(await Step("open", open), "it does not open");
            if (rests) await Seconds(0.3);
            await Step("put", ["0"]);
            await Step("close", []);
            if (rests) await Seconds(0.5);
        }
        async Task<(double Nodes, double Orphans, double Pictures, int Handlers)> Left()
        {
            await Seconds(1);
            for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await Seconds(0.2); }
            return (Performance.GetMonitor(Performance.Monitor.ObjectNodeCount), Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount),
                Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed), Handlers());
        }
        // the hud loads the last of its own things some seconds after the start: that is not the window's
        double nodes = -1;
        for (int same = 0, i = 0; same < 6 && i < 40; i++)
        {
            await Seconds(1);
            double now = Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
            same = now == nodes ? same + 1 : 0;
            nodes = now;
        }
        await Opened(true);
        await Opened(false);
        var before = await Left();
        for (int i = 0; i < 20; i++) await Opened(i % 2 == 0);
        var after = await Left();
        // a page the engine makes once (its glyphs', its own buffers') may come late: what stays behind grows every time
        if (after.Pictures > before.Pictures)
        {
            GD.Print($"   textures {before.Pictures / 1024:0} > {after.Pictures / 1024:0} KB: twenty more");
            before.Pictures = after.Pictures;
            for (int i = 0; i < 20; i++) await Opened(i % 2 == 0);
            after = await Left();
        }
        GD.Print($"   twenty {string.Join(' ', open)}: nodes {before.Nodes} > {after.Nodes}, orphans {before.Orphans} > {after.Orphans}, textures {before.Pictures / 1024:0} > {after.Pictures / 1024:0} KB, handlers {before.Handlers} > {after.Handlers}");
        Check(after.Nodes <= before.Nodes, "nodes stay behind");
        Check(after.Orphans <= before.Orphans, "nodes without a tree stay behind");
        Check(after.Pictures <= before.Pictures, "textures stay behind");
        Check(after.Handlers <= before.Handlers, "handlers stay behind");
    }

    /// <summary>Who listens to the hud and to what it holds.</summary>
    int Handlers()
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        int Of(object o, int deep)
        {
            if (o == null || !seen.Add(o)) return 0;
            int n = 0;
            for (var t = o.GetType(); t != null && t.Namespace?.StartsWith("Ms2") == true; t = t.BaseType)
                foreach (var f in t.GetFields(Private | BindingFlags.Public | BindingFlags.DeclaredOnly))
                    if (typeof(Delegate).IsAssignableFrom(f.FieldType)) n += (f.GetValue(o) as Delegate)?.GetInvocationList().Length ?? 0;
                    else if (deep > 0 && f.FieldType.IsClass && f.FieldType.Namespace?.StartsWith("Ms2") == true) n += Of(f.GetValue(o), deep - 1);
            return n;
        }
        return Of(Hud, 2);
    }

    // ---- the cost at rest

    /// <summary>What a whole frame takes with no limit on them, the drawing on the processor and on the graphics card with it.</summary>
    async Task FrameCost(string name)
    {
        Away();
        var root = GetViewport().GetViewportRid();
        var (vsync, most) = (DisplayServer.WindowGetVsyncMode(), Engine.MaxFps);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        RenderingServer.ViewportSetMeasureRenderTime(root, true);
        await Seconds(0.5);
        var (frame, cpu, gpu) = (new double[600], new double[600], new double[600]);
        long last = System.Diagnostics.Stopwatch.GetTimestamp();
        for (int i = 0; i < frame.Length; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            (frame[i], last) = ((now - last) * 1000.0 / System.Diagnostics.Stopwatch.Frequency, now);
            (cpu[i], gpu[i]) = (RenderingServer.ViewportGetMeasuredRenderTimeCpu(root), RenderingServer.ViewportGetMeasuredRenderTimeGpu(root));
        }
        double calls = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        RenderingServer.ViewportSetMeasureRenderTime(root, false);
        DisplayServer.WindowSetVsyncMode(vsync);
        Engine.MaxFps = most;
        foreach (var times in new[] { frame, cpu, gpu }) Array.Sort(times);
        GD.Print(FormattableString.Invariant($"   frames {name}: {frame[300]:0.00} ms in the middle, {frame[570]:0.00} at 95 %, {frame[599]:0.0} the longest; drawing {cpu[300]:0.00} ms on the processor, {gpu[300]:0.00} on the card; {calls} draw calls"));
    }

    async Task Cost(string name)
    {
        Away();
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await Seconds(0.3); }
        var view = Movie?.View;
        var canvas = view?.Native as Node;
        int ran = 0;
        var frames = new long[240];   // each by itself: a picture that arrives in one of them is not what the window costs
        long start = GC.GetAllocatedBytesForCurrentThread(), last = start;
        for (int i = 0; i < 240; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (canvas?.IsProcessing() == true) ran++;
            long now = GC.GetAllocatedBytesForCurrentThread();
            (frames[i], last) = (now - last, now);
        }
        Array.Sort(frames);
        GD.Print($"   cost {name}: {(view == null ? "no window" : canvas == null ? "the original window" : $"ran in {ran} of 240 frames")}, {(GC.GetAllocatedBytesForCurrentThread() - start) / 240} B a frame, {frames[120]} B in the middle one, {frames[239]} B in the largest");
        if (canvas != null && Rests) Check(ran == 0, $"the resting window ran in {ran} of 240 frames");
        else if (canvas != null)
        {
            // what the screen around it makes is not the window's: its own frames alone
            var own = new long[60];
            for (int i = 0; i < own.Length; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                canvas._Process(1 / 60.0);
                own[i] = GC.GetAllocatedBytesForCurrentThread() - before;
            }
            Array.Sort(own);
            Check(own[30] == 0, $"the moving window makes {own[30]} bytes in a frame");
        }
    }
}
