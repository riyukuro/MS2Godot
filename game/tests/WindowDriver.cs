using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>
/// What the display checks of the native windows share: a HudScene without a session, real presses, pictures, and the measuring of what is
/// drawn. A check's node starts its driver with <see cref="Start"/>; args after `--`: --size WxH, --text PERCENT, --ui PERCENT, --shot-dir DIR,
/// --langs all or kr,en, --window-ui=classic|native. Quits with 0 when all of it holds.
/// </summary>
public abstract partial class WindowDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    protected abstract string Title { get; }
    /// <summary>The windows for fingers are the ones looked at.</summary>
    protected virtual bool Fingers => false;
    protected abstract Task Walk();
    /// <summary>The scene the window is opened in.</summary>
    protected virtual string Scene => "res://ui/hud.tscn";

    protected HudScene hud;
    readonly List<string> fails = new();
    protected int Fails => fails.Count;
    Vector2I wanted;
    string shotDir;
    int shot;
    Vector2 mouse;

    public static void Start(Node check, WindowDriver driver, string size)
    {
        if ((Arg("--size") ?? size).Split('x') is [var w, var h]) driver.wanted = new Vector2I(int.Parse(w), int.Parse(h));
        Settings.TextSize = int.Parse(Arg("--text") ?? "100");
        Settings.UiScale = int.Parse(Arg("--ui") ?? "100");
        ScreenMode.ApplyRequest(new WindowRequest(false, false, driver.wanted.X, driver.wanted.Y));
        check.GetTree().Root.CallDeferred(Node.MethodName.AddChild, driver);
        check.GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, driver.Scene);
    }

    public static string Arg(string name) => OS.GetCmdlineUserArgs().SkipWhile(a => a != name).Skip(1).FirstOrDefault();

    public override void _Ready()
    {
        shotDir = Arg("--shot-dir");
        if (shotDir != null) Directory.CreateDirectory(shotDir);
        _ = Guarded();
    }

    async Task Guarded()
    {
        try
        {
            // before the game's screen is in: it makes the phone windows' pictures ahead only when they are the chosen ones
            if (Fingers) (Settings.OriginalInventory, Settings.TouchWindows) = (false, TouchOptions.Mode.On);
            await Enter(null);
            var have = ScreenMode.PixelSize(GetWindow());
            Check((int)have.X == wanted.X && (int)have.Y == wanted.Y, $"the window is {have}, not {wanted}");
            GetViewport().Disable3D = true;
            if (Fingers) (Settings.OriginalInventory, Settings.TouchWindows) = (false, TouchOptions.Mode.On);
            if (Arg("--langs") is { } langs) await Languages(langs.Split(',')); else await Walk();
        }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print($"{Title}: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    /// <summary>Waits until the scene stands that comes after this one, or the first one.</summary>
    protected virtual async Task Enter(Node before)
    {
        for (int i = 0; i < 6000 && ((hud = GetTree().CurrentScene as HudScene) == null || hud == before); i++) await Frames(1);
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Frames(1);
        await Seconds(1.5);
        GetViewport().Disable3D = true;
    }

    /// <summary>Takes away what stands behind or over the window for a while and changes: the name of the field with its light, and
    /// what the npcs say. A check that measures drawn letters or pictures would find these too.</summary>
    protected void Quiet()
    {
        if (Field<MovieDialog>("systemText") is { } name) name.Visible = false;
        foreach (var said in GetTree().Root.FindChildren("*", nameof(CanvasLayer), true, false).OfType<World.NpcEmoticons>()) said.Visible = false;       // perf-ok: once, in a check
    }

    /// <summary>The window in one language after the other, each with a HUD of its own: the languages the data has no choice
    /// of too, our own texts are there and the client's where the data has them.</summary>
    async Task Languages(string[] only)
    {
        _ = GameOptions.Language;                                          // the options are read
        void Set(string field, object value) => typeof(GameOptions).GetField(field, BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, value);
        Set("offered", Enumerable.Range(0, 8).ToArray());
        Set("askLanguage", false);                                         // nobody has picked one in the run's own folder
        int seen = 0;
        for (int i = 0; i < 8; i++)
        {
            string name = GameOptionLocale.StringDirectory(i);
            if (!only.Contains("all") && !only.Contains(name) || !GameOptions.CanSwitchLanguage(i)) continue;
            GameOptions.SwitchLanguageNow(i);
            var before = GetTree().CurrentScene;
            GetTree().ChangeSceneToFile(Scene);
            await Enter(before);
            string was = tag;
            tag = name + "-";
            await Looks();
            tag = was;
            seen++;
        }
        GD.Print($"   {seen} languages");
        Check(seen > 0, "no language was looked at");
    }

    /// <summary>What there is to see in every language (<c>--langs all</c>).</summary>
    protected virtual Task Looks() => Walk();

    protected string tag = "";

    protected void Check(bool ok, string what)
    {
        if (ok) return;
        what = tag + what;
        fails.Add(what);
        GD.Print($"{Title} FAIL: {what}");
    }

    protected async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    protected async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);
    protected async Task<bool> Until(Func<bool> done, double seconds = 3)
    {
        for (var w = Stopwatch.StartNew(); w.Elapsed.TotalSeconds < seconds; await Frames(1)) if (done()) return true;
        return done();
    }
    protected T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)?.GetValue(hud) as T;
    protected void SetField(string name, object value) => typeof(HudScene).GetField(name, Private)!.SetValue(hud, value);
    protected object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private | BindingFlags.Public)!.Invoke(hud, args);

    /// <summary>The field is one that has a way out (a dungeon), or not.</summary>
    protected void MapType(bool leave) => typeof(HudScene).GetField("menuMapType", Private)!.SetValue(hud, (int?)(leave ? 5 : 0));

    // ---- presses

    protected async Task Move(Vector2 to)
    {
        GetViewport().WarpMouse(to);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = to, GlobalPosition = to, Relative = to - mouse });
        mouse = to;
        await Frames(2);
    }
    protected Task Away() => Move(Fingers ? GetViewport().GetVisibleRect().End - Vector2.One : new Vector2(3, 3));

    protected async Task Click(Vector2 at, int times = 1, MouseButton button = MouseButton.Left)
    {
        await Move(at);
        for (int i = 0; i < 2 * times; i++)
        {
            bool down = i % 2 == 0;
            Input.ParseInputEvent(new InputEventMouseButton
            {
                Position = at, GlobalPosition = at, ButtonIndex = button, Pressed = down,
                ButtonMask = !down ? 0 : button == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left,
            });
            await Frames(2);
        }
    }

    protected async Task Press(Key key, long unicode = 0)
    {
        foreach (bool down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = down ? unicode : 0, Pressed = down });
            await Frames(1);
        }
    }

    /// <summary>Presses a part of a phone's window where it stands on the screen.</summary>
    protected async Task Tap(PhoneWindow win, PhoneArea area, string name, int times = 1)
    {
        win.Settle();
        if (area.Find(name) is not { } p) { Check(false, $"{name} is not there: {string.Join(", ", area.Parts.Select(q => q.Name))}"); return; }
        bool swipes = !area.Parts.Contains(p);
        if (swipes) { area.List.Show(p); win.Mark(area); win.Settle(); p = area.Find(name); }
        var b = swipes ? p.Box.Moved(area.List.View.X, area.List.View.Y - area.List.Scroll.Offset) : p.Box;
        await Click(GetWindow().GetFinalTransform().AffineInverse() * new Vector2(b.X + b.W / 2f, b.Y + b.H / 2f), times);
        await Seconds(0.45);        // the next tap there is not a second one
    }

    // ---- pictures and places

    async Task<Image> Picture()
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        return GetViewport().GetTexture().GetImage();
    }

    protected async Task Shot(string name)
    {
        await Frames(3);
        if (shotDir == null) return;
        using var image = await Picture();
        image?.SavePng(Path.Combine(shotDir, $"{(Fingers ? "phone" : Settings.OriginalInventory ? "movie" : "own")}-{++shot:00}-{tag}{name}-{Settings.TextSize}.png"));
    }

    /// <summary>The window is a card somewhere on the screen: the check looks itself where it stands.</summary>
    protected virtual bool IsCard => false;

    /// <summary>A fault that says nothing of this window: the rules of columns in a frame, asked of a page that has neither.</summary>
    protected virtual bool Accepted(string fault) => false;

    /// <summary>A phone's window as it is drawn: its picture is kept and every part of it measured.</summary>
    internal async Task Look(string name, PhoneWindow win, PhoneSet set)
    {
        await Away();
        await Seconds(0.3);
        await Shot(name);
        using var image = await Picture();
        var c = PhoneMeasure.Of(win, set.Ink, set.Art, image);
        GD.Print($"   {tag}{name}: {c.Buttons} buttons, {c.Texts} texts, {c.Pictures} pictures, {c.Rows} rows, {c.Faults.Count} faults");
        foreach (var f in c.Faults.Where(f => !Accepted($"{name}: {f}") && (win.Note.Hidden || !f.Contains("something of it shows"))
            && !(IsCard && (f.Contains("/ area: begins at") || f.Contains("/ area: ends at"))))) Check(false, $"{name}: {f}");
    }

    /// <summary>Where a place of a window stands on the screen.</summary>
    protected static Vector2 At(MovieDialog movie, double x, double y)
    {
        var (sx, sy) = ((AsDisplayObject)movie.Host.Entity).LocalToGlobal(x, y);
        return movie.View.GetGlobalTransformWithCanvas() * new Vector2((float)sx, (float)sy);
    }
    protected static Vector2 At(MovieDialog movie, (double X, double Y, double Width, double Height) box) => At(movie, box.X + box.Width / 2, box.Y + box.Height / 2);

    /// <summary>The boxes of what is drawn in parts of a window, in the window's own measure, and how near two edges can be told apart.</summary>
    protected async Task<(Func<string, double, double, double, double, int, Rect2> Ink, double Near)> Drawn(MovieDialog movie)
    {
        await Away();
        await Seconds(0.7);
        using var image = await Picture();
        var ink = new DrawnInk(image);
        float pixel = At(movie, 1, 0).X - At(movie, 0, 0).X;
        return ((what, x, y, w, h, step) =>
        {
            Vector2 from = At(movie, x, y), corner = At(movie, 0, 0);
            if (ink.Box(new Rect2(from, At(movie, x + w, y + h) - from), step) is { } b) return new Rect2((b.Position - corner) / pixel, b.Size / pixel);
            Check(false, what + ": nothing is drawn");
            return new Rect2((float)x, (float)y, (float)w, (float)h);
        }, Math.Max(1, 1 / pixel) + 0.01);
    }

    protected void Same(string what, double a, double b, double by) => Check(Math.Abs(a - b) <= by, FormattableString.Invariant($"{what}: {a:0.0} and {b:0.0} are too far apart"));

    // ---- what it costs

    /// <summary>How long this thread has worked and how long it stood in line for a processor, in ms (Linux; elsewhere nothing).</summary>
    protected static (double Worked, double InLine) Thread()
    {
        const string stat = "/proc/thread-self/schedstat";
        if (!File.Exists(stat)) return default;
        var n = File.ReadAllText(stat).Split(' ');
        return (double.Parse(n[0]) / 1e6, double.Parse(n[1]) / 1e6);
    }

    /// <summary>What opening costs, the first time and again. A slow one says where its time went: work, a busy PC, or a wait for another
    /// thread or the disk.</summary>
    protected async Task Cost(Action open, Action close, int times = 6)
    {
        var all = new List<string>();
        for (int i = 0; i < times; i++)
        {
            await Seconds(0.3);
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            var before = Thread();
            var w = Stopwatch.StartNew();
            open();
            double ms = w.Elapsed.TotalMilliseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            var (worked, inLine) = (Thread().Worked - before.Worked, Thread().InLine - before.InLine);
            string where = ms < 5 ? "" : FormattableString.Invariant($" (work {worked:0.0}, in line {inLine:0.0}, waiting {Math.Max(0, ms - worked - inLine):0.0})");
            all.Add(FormattableString.Invariant($"{ms:0.0} ms {bytes / 1024} KB{where}"));
            await Seconds(0.3);
            close();
            await Seconds(0.2);
        }
        GD.Print("   cost: " + string.Join(", ", all));
    }

    /// <summary>Opened and closed twenty times a window leaves nothing behind: no node in the tree or out of it, no texture, and no controller
    /// that a handler still holds.</summary>
    protected async Task LeavesNothing(string what, Func<UiController> open, Action close)
    {
        const int times = 20;
        long Of(Performance.Monitor m) => (long)Performance.GetMonitor(m);
        async Task<(long Windows, long Orphans, long Resources, long Texture)> Kept()
        {
            await Seconds(0.8);     // a window that fades is gone by then
            for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await Frames(2); }
            return (Count(GetTree().Root), Of(Performance.Monitor.ObjectOrphanNodeCount),
                Of(Performance.Monitor.ObjectResourceCount), Of(Performance.Monitor.RenderTextureMemUsed) / 1024);
        }
        static long Count(Node n)
        {
            long windows = n is MovieDialog ? 1 : 0;
            for (int i = 0; i < n.GetChildCount(); i++) windows += Count(n.GetChild(i));
            return windows;
        }
        var seen = new List<WeakReference>();
        async Task Turn(int i)
        {
            seen.Add(new WeakReference(open()));
            await Frames(i % 4 == 0 ? 0 : 3 * i % 11);
            close();
            await Frames(i % 3);
        }
        for (int i = 0; i < 4; i++) await Turn(i);
        // the game around it makes a picture of its own now and then: what the window leaves grows in every round
        var (before, after) = (default((long Windows, long Orphans, long Resources, long Texture)), await Kept());
        bool grew = true;
        for (int round = 0; grew && round < 3; round++)
        {
            before = after;
            seen.Clear();
            for (int i = 0; i < times; i++) await Turn(i);
            after = await Kept();
            grew = after.Windows != before.Windows || after.Orphans > before.Orphans || after.Resources - before.Resources >= times || after.Texture - before.Texture >= 512;
        }
        int held = seen.Count(w => w.IsAlive);
        GD.Print($"   {what}, {times} times more: {before} then {after} (windows, nodes without a tree, resources, KB of textures), {held} controllers held");
        Check(!grew, $"{what}: nodes, textures or other resources are left, {before} then {after}");
        Check(held <= 2, $"{what}: {held} closed ones are still held");
    }

    /// <summary>Waits until the phone windows' pictures are made, which a worker does behind the first pictures of the field, and
    /// says how long that took from here: a window opened before waits for them.</summary>
    protected async Task Pictures()
    {
        var w = Stopwatch.StartNew();
        bool made = await Until(() => PhoneUi.Made && !PhoneUi.Working, 60);
        Check(made, "the phone windows' pictures are made without a window that asks for them");
        GD.Print(FormattableString.Invariant($"   the phone windows' pictures: ready after {w.Elapsed.TotalSeconds:0.0} s more"));
    }

    /// <summary>An open window that nobody touches does not work and draws nothing.</summary>
    protected async Task Rests(Node canvas, Func<bool> dirty)
    {
        await Away();
        await Seconds(1);
        int busy = 0;
        for (int i = 0; i < 60; i++) { await Frames(1); if (dirty() || canvas.IsProcessing()) busy++; }
        Check(busy == 0, $"{busy} of 60 frames work though nothing changes");
    }
}
