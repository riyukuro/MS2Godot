using System.Linq.Expressions;
using System.Reflection;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every window and part of the screen against its movie: what can be moved, by which places, how far, and that a place the player
/// chose stays (MovableParts.tsv). A window drawn by the engine without a row there fails, so a new one is not forgotten. The windows
/// are pressed and dragged with the mouse, the engine's and the movie's alike. In parts, so that they run beside each other.
/// </summary>
[DataFixture] public class MovablePartsTests0 : MovablePartsTests { protected override int Part => 0; }
[DataFixture] public class MovablePartsTests1 : MovablePartsTests { protected override int Part => 1; }
[DataFixture] public class MovablePartsTests2 : MovablePartsTests { protected override int Part => 2; }
[DataFixture] public class MovablePartsTests3 : MovablePartsTests { protected override int Part => 3; }

public abstract class MovablePartsTests
{
    const int Parts = 4;
    protected abstract int Part { get; }

    // ---- the list

    sealed record Row(string Controller, string Host, string Moves)
    {
        public bool Native => Host != "movie";
        public override string ToString() => $"{Controller} ({Host})";
    }

    static readonly Row[] Rows = File.ReadAllLines(Path.Combine(StreamerModeModelTests.Tree(), "tests", "Ms2.Ui.Tests", "MovableParts.tsv"))
        .Where(l => l.Length > 0 && l[0] != '#').Select(l => l.Split('\t')).Select(p => new Row(p[0], p[1], p[2])).ToArray();

    static string Short(Type controller) => controller.Name.EndsWith("Controller") ? controller.Name[..^10] : controller.Name;

    /// <summary>Hosts made for the phone (pages that cover the stage and do not move) and the base of the parts without a class of their own.</summary>
    static bool Counts(Type host) => !host.IsAbstract && !host.ContainsGenericParameters && typeof(INativeWindowHost).IsAssignableFrom(host) && !host.Name.StartsWith("Phone");

    /// <summary>Hosts no dialog's controller has.</summary>
    static readonly string[] Apart =
    {
        "CreateWindowHost",   // the boxes of the character creation, which stand where they are in the movie too
        "NativePartHost",     // carries a screen part, which has the row
        "NativeMainInfo", "NativeBarControls", "BuffStrip",   // on the main bar, which has the row
    };

    [Test]
    public void EveryPartOfTheScreenHasARow()
    {
        if (Part != 0) return;
        var controllers = Rows.Select(r => r.Controller).ToHashSet();
        var hosts = Rows.Select(r => r.Host).Concat(Apart).ToHashSet();
        var missing = DialogDepthLayerTests.Controllers().Select(Short).Where(c => !controllers.Contains(c)).ToList();
        missing.AddRange(typeof(UiController).Assembly.GetTypes().Where(Counts).Select(t => t.Name).Where(n => !hosts.Contains(n)));
        missing.AddRange(typeof(UiController).Assembly.GetTypes().Where(t => t.GetMethod("NewHost", BindingFlags.Static | BindingFlags.Public) != null).Select(t => t.Name).Where(n => !hosts.Contains(n)));
        missing.AddRange(typeof(UiController).Assembly.GetTypes().Where(t => !t.IsAbstract && typeof(NativeHudPart).IsAssignableFrom(t)).Select(t => t.Name).Where(n => !hosts.Contains(n)));
        Assert.That(missing.Distinct(), Is.Empty, "a row in MovableParts.tsv says how each of these moves in the original");
        var names = DialogDepthLayerTests.Controllers().Select(Short).ToHashSet();
        Assert.That(Rows.Where(r => !names.Contains(r.Controller)), Is.Empty, "a row whose controller is gone");
        Assert.That(Rows.GroupBy(r => (r.Controller, r.Host)).Where(g => g.Count() > 1).Select(g => g.Key), Is.Empty);
    }

    /// <summary>A page of the phone fills the screen: none of them takes its window along with the finger.</summary>
    [Test]
    public void NoPageOfThePhoneMoves()
    {
        if (Part != 0) return;
        var pages = Directory.GetFiles(Path.Combine(StreamerModeModelTests.Tree(), "src", "Ms2.Ui"), "Phone*.cs", SearchOption.AllDirectories);
        Assert.That(pages, Has.Length.GreaterThan(50), "the pages are still found");
        Assert.That(pages.Where(f => File.ReadAllText(f).Contains("StartWindowDrag")).Select(Path.GetFileName), Is.Empty);
    }

    // ---- a window on its stage

    sealed class Folder : ICharacterFolder
    {
        readonly Dictionary<string, string> files = new();
        public string Read(string file) => files.GetValueOrDefault(file);
        public void Write(string file, string text) => files[file] = text;
    }

    static object Any(Type t, int depth = 0)
    {
        if (t == typeof(string)) return "x";
        if (t == typeof(DungeonSearchPlaces)) return DungeonSearchWindowTests.Wide;
        if (t == typeof(PopupRewardPlaces)) return PopupRewardWindowTests.Wide;
        if (t.IsValueType) return Activator.CreateInstance(t);
        if (typeof(Delegate).IsAssignableFrom(t) && !t.IsAbstract)
        {
            var call = t.GetMethod("Invoke");
            return Expression.Lambda(t, call.ReturnType == typeof(void) ? Expression.Empty() : Expression.Default(call.ReturnType),
                call.GetParameters().Select(p => Expression.Parameter(p.ParameterType))).Compile();
        }
        if (t.IsArray) return Array.CreateInstance(t.GetElementType(), 0);
        if (t.IsAbstract || depth > 2) return null;
        try { return New(t, depth + 1); } catch (Exception) { return null; }
    }

    static object New(Type t, int depth = 0)
    {
        foreach (var k in t.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).OrderBy(k => k.GetParameters().Length))
            try { return k.Invoke(k.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue ?? (p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null) : Any(p.ParameterType, depth)).ToArray()); }
            catch (Exception) { }
        throw new MissingMethodException(t.Name);
    }

    static INativeWindowHost Host(string name, UiController c)
    {
        var type = typeof(UiController).Assembly.GetTypes().Single(t => t.Name == name);
        if (type.GetMethod("NewHost", BindingFlags.Static | BindingFlags.Public) is { } made)
            return (INativeWindowHost)made.Invoke(null, made.GetParameters().Select((p, i) => i == 0 ? c : Any(p.ParameterType)).ToArray());
        object view = null;
        var k = type.GetConstructors().First(k => k.GetParameters()[0].ParameterType.IsInstanceOfType(c));
        var host = (INativeWindowHost)k.Invoke(k.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue
            : p.ParameterType.IsInstanceOfType(c) ? c
            : typeof(WindowView).IsAssignableFrom(p.ParameterType) ? view = New(p.ParameterType) : Any(p.ParameterType)).ToArray());
        if (view != null) c.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).First(p => p.CanWrite && p.PropertyType == view.GetType()).SetValue(c, view);
        return host;
    }

    // one of its own: the parts run beside each other, and the model fills it
    readonly Dictionary<string, KeyTable> keys = new();

    sealed class Shown
    {
        public UiHost H;
        public NativeWindowHost Window;
        public UiController C => H.Controller;
        public bool Gone => H.Player == null || H.Entity == null;
        public (double X, double Y) At => (Rt.ToNumber(H.Get(H.Entity, "x")), Rt.ToNumber(H.Get(H.Entity, "y")));

        public void Wait(int ticks) { for (int i = 0; i < ticks; i++) { Window?.Advance(0.05); H.Player.Tick(); } }

        /// <summary>The left button goes down at a place of the stage, the mouse goes on by this much, and the button comes up.</summary>
        public void Drag(double x, double y, double dx, double dy, int steps = 1)
        {
            H.Player.MouseMove(x, y);
            H.Player.MouseButton(true);
            for (int i = 1; i <= steps; i++) H.Player.MouseMove(x + dx * i / steps, y + dy * i / steps);
            Wait(1);
            H.Player.MouseButton(false);
            Wait(1);
        }

        public (double X, double Y) MoveTo((double X, double Y) grip, double x, double y)
        {
            var at = At;
            Drag(at.X + grip.X, at.Y + grip.Y, x - at.X, y - at.Y, 4);
            return At;
        }

        public void PutAt((double X, double Y) at) { H.Set(H.Entity, "x", at.X); H.Set(H.Entity, "y", at.Y); }

        /// <summary>The steps of a new window size.</summary>
        public void Size(double oldW, double oldH, double w, double h)
        {
            (H.Player.StageW, H.Player.StageH, H.ClientStageW, H.ClientStageH) = (w, h, w, h);
            C.Resize(oldW, oldH, w, h);
            Wait(2);
        }
    }

    const double FullW = 1920, FullH = 1080, LowW = 1280, LowH = 720;

    Shown Open(Row row, bool native, Folder folder = null, double w = FullW, double h = FullH, bool snap = false)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var model = new UiModel(GameTables.Shared(packs, "en")) { Keys = keys.TryGetValue(DataSets.Dir(), out var k) ? k : keys[DataSets.Dir()] = new KeyTable(packs, "en"), WindowEdgeSnap = () => snap };
        UiFixture.Apply(model);
        model.HasLocalPlayer = true;
        var type = DialogDepthLayerTests.Controllers().Single(t => Short(t) == row.Controller);
        var c = type == typeof(MessengerController)
            ? new MessengerController(model.Tables.DefaultMessengers[0], "messengerdialog0.xml", true, new MessengerBrowser { Model = model, ServerTime = () => 0 })
            : type == typeof(AchieveController) ? AchieveDialogTests.Make().Dialog
            : (UiController)New(type);
        var s = new Shown();
        Player p;
        if (native)
        {
            var host = Host(row.Host, c);
            (s.Window, p) = (host as NativeWindowHost, host.Player);
        }
        else try { p = TestData.SweepSource(packs, c.Movie).Open(c.Movie, r => { r.Budget = 60_000_000; r.FixedWallClock = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc); }).Item2; }
        catch (FileNotFoundException) { return null; }   // a window of ours, or of another version of the game
        (p.StageW, p.StageH) = (w, h);
        s.H = new UiHost(p, c, model) { Folder = folder ?? new Folder(), ClientStageW = w, ClientStageH = h };
        if (c is CommunityQueryController query) query.OnQuery(0, 1, "x");
        // a controller without its game stops somewhere in what it fills in: its window stands by then
        try { s.H.Load(); } catch (Exception) { }
        if (s.H.Entity == null) return null;
        s.H.SetVisible(s.H.Entity, true);   // some wait for an answer of the server
        s.Wait(30);
        return s.H.Entity == null ? null : s;
    }

    // ---- a screen of another size

    /// <summary>A place low and far to a side, chosen on one screen, still leaves the title bar and the close button in reach on another:
    /// when the window changes its size, and at a new start. The bar is dragged and the button pressed there.</summary>
    [Test, GameData]
    public void TheTitleBarAndTheCloseButtonStayInReachOnAnotherScreen()
    {
        var wrong = new List<string>();
        int at = 0, pressed = 0;
        foreach (var row in Rows.Where(r => r.Native && r.Moves is ("bar" or "forgets")))
        {
            if (at++ % Parts != Part) continue;
            if (row.Controller is "MessageBox" or "GameOption") continue;   // OptionWindowTests, MessageBoxTests
            var bad = new List<string>();
            try { if (InReach(row, bad)) pressed++; }
            catch (Exception e) { bad.Add(e.GetType().Name + " " + e.Message.Split('\n')[0]); }
            wrong.AddRange(bad.Select(b => row + ": " + b));
        }
        TestContext.Out.WriteLine($"{pressed} close buttons pressed");
        foreach (string w in wrong) TestContext.Out.WriteLine(w);
        Assert.That(wrong, Is.Empty);
        Assert.That(pressed, Is.AtLeast(5), "the sweep still finds the close buttons");
    }

    bool InReach(Row row, List<string> bad)
    {
        var s = Open(row, true);
        if (s == null) { bad.Add("does not open"); return false; }
        double w = s.C.WindowClampWidth(), bar = s.C.WindowTitleBarHeight();
        if (s.C.IsClosed) return false;     // made without what it shows: nothing of it is on the screen when that changes
        var places = Grips(() => Open(row, true), w, Math.Min(bar, 60)).Grips;
        if (places.Count == 0) { bad.Add("does not move"); return false; }
        var grip = places.OrderBy(p => Math.Abs(p.X - w / 2)).ThenBy(p => p.Y).First();
        (double X, double Y)? close = null;
        var (x0, y0) = s.At;
        var tried = new List<(double X, double Y)>();
        static bool Closes(Shown a, double x, double y) { a.Drag(x, y, 0, 0); a.Wait(12); return a.Gone || a.C.IsClosed; }   // it is closed when its motion is over
        for (double y = 6; y < Math.Max(bar, 60) && close == null; y += 8)
            for (double x = w - 6; x > w - 90 && close == null; x -= 8)
            {
                if (x0 + x >= FullW || y0 + y >= FullH || y0 + y < 0) continue;
                s.Drag(x0 + x, y0 + y, 0, 0);
                tried.Add((x, y));
                if (s.Gone || s.C.IsClosed) close = tried.TakeLast(12).First(t => Closes(Open(row, true), x0 + t.X, y0 + t.Y));   // one of the last presses
                else if (s.At != (x0, y0)) s.PutAt((x0, y0));
            }

        foreach (var ((fw, fh), (tw, th)) in new[] { ((FullW, FullH), (LowW, LowH)), ((LowW, LowH), (FullW, FullH)) })
            foreach (double side in new[] { -3000.0, 5000 })
                foreach (bool restart in new[] { false, true })
                {
                    var folder = new Folder();
                    var a = Open(row, true, folder, fw, fh);
                    double k = a.C.WindowClampWidth() / w;
                    a.MoveTo((grip.X * k, grip.Y * k), side, 3000);
                    if (restart) { a.C.CloseAtOnce(); a = Open(row, true, folder, tw, th); }
                    else a.Size(fw, fh, tw, th);
                    string what = $"{fw}x{fh} to {tw}x{th}, {(side < 0 ? "left" : "right")}, {(restart ? "new start" : "resized")}";
                    k = a.C.WindowClampWidth() / w;
                    var p = a.At;
                    if (p.X < -1 || p.Y < -1 || p.X + w * k > tw + 1 || p.Y + Math.Min(a.C.WindowTitleBarHeight(), 60) > th + 1) { bad.Add($"{what}: at {p.X:0.#},{p.Y:0.#}, its bar is not on the screen"); continue; }
                    double up = p.Y < 40 ? 40 : -40;     // a window that counts its lines after it is placed goes farther up, to where it may be
                    a.Drag(p.X + grip.X * k, p.Y + grip.Y * k, 0, up);
                    if ((a.At.Y - p.Y) / up < 0.96) bad.Add($"{what}: its bar does not take the mouse at {p.X:0.#},{p.Y:0.#}");
                    a.PutAt(p);
                    if (close is not { } c) continue;
                    if (!Closes(a, p.X + c.X * k, p.Y + c.Y * k)) bad.Add($"{what}: its close button does not take the mouse at {p.X:0.#},{p.Y:0.#}");
                }
        return close != null;
    }

    // ---- where it can be held

    /// <summary>The places of a window it moves by, from its own corner, and those that were pressed. A press that closes it leaves out what lies around.</summary>
    static (HashSet<(int X, int Y)> Grips, HashSet<(int X, int Y)> Pressed) Grips(Func<Shown> open, double width, double height, double from = 4, bool any = false)
    {
        var s = open();
        var (at, shut) = (s.At, s.C.IsClosed);
        var closes = new List<(int X, int Y)>();
        HashSet<(int, int)> grips = new(), pressed = new();
        for (int y = (int)from; y < height; y += y < 60 ? 8 : 36)
            for (int x = 12; x < width; x += 36)
            {
                double sx = at.X + x, sy = at.Y + y;
                if (sx < 0 || sy < 0 || sx >= FullW || sy >= FullH || closes.Any(q => Math.Abs(q.X - x) < 40 && Math.Abs(q.Y - y) < 40)) continue;
                try { s.Drag(sx, sy, 17, 11); } catch (Exception) { }
                bool gone = s.Gone || s.C.IsClosed && !shut;
                if (gone)
                {
                    closes.Add((x, y));
                    if (closes.Count > 25) return (grips, pressed);
                    s = open();
                    continue;
                }
                pressed.Add((x, y));
                if (any ? s.At != at : Math.Abs(s.At.X - at.X - 17) < 1.5 && Math.Abs(s.At.Y - at.Y - 11) < 1.5) grips.Add((x, y));
                if (s.At != at) s.PutAt(at);
            }
        return (grips, pressed);
    }

    /// <summary>Places the movie can be held by and ours cannot, for a reason.</summary>
    static bool Elsewhere(Row row, (int X, int Y) p, double width, double bar) =>
        p.Y >= bar && p.Y <= bar + 1                                // the bar's last line
        || row.Controller == "ItemGetOptionDialog" && p.X > 190     // in ours a row is its checkbox to its end
        || row.Controller == "ItemAutoUseOption" && p.X >= 99 && p.Y is > 90 and < 124   // a choice that is off keeps the mouse
        || p.X > width - 44                                            // the close button and the frame's end, a few units apart
        || row.Controller == "RevivalDialog" && p.Y > 60            // its buttons stand by how many there are
        || row.Controller == "CommunityQuery" && p.Y is > 90 and < 101;   // the name's box is a little higher in ours

    [Test, GameData]
    public void AWindowMovesAsInItsMovie()
    {
        var wrong = new List<string>();
        int at = 0, seen = 0;
        foreach (var row in Rows.Where(r => r.Native && r.Moves != "part"))
        {
            if (at++ % Parts != Part) continue;
            if (row.Controller is "MessageBox" or "GameOption") continue;   // made with their form and their box: OptionWindowTests, MessageBoxTests
            var bad = new List<string>();
            try { Check(row, bad); }
            catch (Exception e) { bad.Add(e.GetType().Name + " " + e.Message.Split('\n')[0] + " " + e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("MovableParts"))?.Trim()); }
            seen++;
            wrong.AddRange(bad.Select(b => row + ": " + b));
        }
        foreach (string w in wrong) TestContext.Out.WriteLine(w);
        Assert.That(wrong, Is.Empty);
        Assert.That(seen, Is.AtLeast(20), "the sweep still finds the windows");
    }

    void Check(Row row, List<string> bad)
    {
        var s = Open(row, true);
        if (s == null) { bad.Add("does not open"); return; }
        if (row.Moves == "fixed")
        {
            var whole = ((AsDisplayObject)s.H.Entity).GetBounds(null);
            var held = Grips(() => Open(row, true), Math.Min(whole.X + whole.W, FullW) - s.At.X, Math.Min(whole.Y + whole.H, FullH) - s.At.Y).Grips;
            if (held.Count > 0) bad.Add($"moves, which the original's does not: held at {held.First()}");
            return;
        }
        double w = s.C.WindowClampWidth(), h = s.C.WindowClampHeight(), bar = s.C.WindowTitleBarHeight();

        // by which places
        var own = Grips(() => Open(row, true), w, h);
        if (own.Grips.Count == 0) { bad.Add("does not move"); return; }
        if (Open(row, false) is { } movie)
        {
            // a movie whose picture does not begin at its own corner is only asked whether it moves
            bool apart = row.Host is "OpenBoxWindowHost" or "PopupRewardWindowHost";
            var theirs = Grips(() => Open(row, false), apart ? movie.C.WindowClampWidth() : Math.Min(w, movie.C.WindowClampWidth()), h, apart ? -52 : 4, apart);
            if (theirs.Grips.Count == 0) bad.Add("the original's does not move");
            var lost = theirs.Grips.Where(p => !apart && own.Pressed.Contains(p) && !own.Grips.Contains(p) && !Elsewhere(row, p, w, bar)).ToList();
            if (lost.Count > 0) bad.Add($"cannot be held at {lost.Count} of {theirs.Grips.Count} places of the original's: {string.Join("; ", lost.GroupBy(p => p.Y).Select(g => $"y {g.Key} x {g.Min(p => p.X)}..{g.Max(p => p.X)}"))}");
        }

        // how far, and that it stays where it is dropped
        var grip = own.Grips.OrderBy(p => p.Y).ThenBy(p => Math.Abs(p.X - w / 2)).Select(p => ((double)p.X, (double)p.Y)).First();
        var edges = WindowDragPolicy.ClampBounds(FullW, FullH, (float)w, (float)h, (float)bar);
        Same("the left edge", s.MoveTo(grip, -3000, 200), (0, 200));
        Same("the top edge", s.MoveTo(grip, 100, -3000), (100, 0));
        Same("the right edge", s.MoveTo(grip, 5000, 200), (edges.MaxX, 200));
        Same("the bottom edge", s.MoveTo(grip, 100, 3000), (100, edges.MaxY));
        Same("a place", s.MoveTo(grip, 133, 122), (133, 122));
        var snapping = Open(row, true, snap: true);
        Same("near the corner, where edges pull", snapping.MoveTo(grip, 9, 9), (0, 0));
        Same("farther off", snapping.MoveTo(grip, 20, 20), (20, 20));

        // the place is kept, also one that leaves the lower half of the window below the stage's edge
        foreach (var (sw, sh) in new[] { (FullW, FullH), (LowW, LowH) })
            foreach (var (x, y) in new[] { (57.0, 43.0), (31.0, 3000.0) })
            {
                var folder = new Folder();
                var first = Open(row, true, folder, sw, sh);
                var place = first.At;
                var left = first.MoveTo(grip, x, y);
                first.C.CloseAtOnce();
                var again = Open(row, true, folder, sw, sh);
                Same($"opened again at {sw}x{sh}, left at {left.X:0.#},{left.Y:0.#}", again.At, row.Moves == "forgets" ? place : left);
                if (sw != FullW || row.Moves == "forgets" || again.C.IsClosed) continue;
                // another window size: the same share of the stage, as far as the window may go there
                again.Size(sw, sh, LowW, LowH);
                var room = WindowDragPolicy.ClampBounds(LowW, LowH, again.C.WindowClampWidth(), again.C.WindowClampHeight(), again.C.WindowTitleBarHeight());
                Same($"on a smaller stage, left at {left.X:0.#},{left.Y:0.#}", again.At, (Math.Min(left.X * LowW / sw, room.MaxX), Math.Min(left.Y * LowH / sh, room.MaxY)), 40 * (1 - LowH / sh));
            }

        void Same(string what, (double X, double Y) is_, (double X, double Y) wanted, double within = 1)
        {
            if (Math.Abs(is_.X - wanted.X) > within || Math.Abs(is_.Y - wanted.Y) > within) bad.Add($"{what}: at {is_.X:0.#},{is_.Y:0.#}, wanted {wanted.X:0.#},{wanted.Y:0.#}");
        }
    }
}
