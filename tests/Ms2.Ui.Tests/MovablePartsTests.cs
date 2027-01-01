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

public abstract partial class MovablePartsTests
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

    /// <summary>What is wrong with the list, each with what to write.</summary>
    static List<string> Problems(IReadOnlyList<Row> rows)
    {
        const string File = "tests/Ms2.Ui.Tests/MovableParts.tsv";
        const string How = "\"bar\" when the original's can be dragged and opens where it was left, \"forgets\" when it opens in its first place again, \"fixed\" when it cannot be dragged, \"none\" without a movie (the head of the file has them all)";
        var types = typeof(UiController).Assembly.GetTypes();
        var names = DialogDepthLayerTests.Controllers().Select(Short).ToHashSet();
        var made = types.Where(t => Counts(t) || t.GetMethod("NewHost", BindingFlags.Static | BindingFlags.Public) != null || !t.IsAbstract && typeof(NativeHudPart).IsAssignableFrom(t)).Select(t => t.Name).ToHashSet();
        var (controllers, hosts) = (rows.Select(r => r.Controller).ToHashSet(), rows.Select(r => r.Host).ToHashSet());
        var said = new List<string>();
        foreach (string c in names.Where(c => !controllers.Contains(c)).Order())
            said.Add($"{c}Controller has no row in {File}. Add \"{c}<tab>movie<tab>rule\", or the class of its window in place of \"movie\" when the engine draws it. The rule: {How}.");
        foreach (string h in made.Where(h => !hosts.Contains(h) && !Apart.Contains(h)).Order())
            said.Add($"{h} has no row in {File}. Put its name in the second column of its controller's row (it says \"movie\" there until now), or add a row \"controller<tab>{h}<tab>rule\". The rule: {How}. A class that is only a piece of another part goes to {nameof(Apart)} in this test.");
        foreach (var r in rows.Where(r => !names.Contains(r.Controller)))
            said.Add($"The row \"{r.Controller}\" in {File} has no {r.Controller}Controller any more. Write its new name, or take the row out.");
        foreach (var r in rows.Where(r => r.Native && !made.Contains(r.Host)))
            said.Add($"The row \"{r.Controller}\" in {File} names {r.Host}, which draws no window any more. Write its new name, or \"movie\" when only the movie draws it.");
        foreach (var r in rows.Where(r => !Rules.Contains(r.Moves)))
            said.Add($"The row \"{r.Controller}\" in {File} has the rule \"{r.Moves}\". There are: {string.Join(", ", Rules)}.");
        foreach (var g in rows.GroupBy(r => (r.Controller, r.Host)).Where(g => g.Count() > 1))
            said.Add($"{g.Key.Controller} with {g.Key.Host} stands in {File} {g.Count()} times. Take the others out.");
        return said;
    }

    static readonly string[] Rules = { "bar", "kept", "forgets", "fixed", "part", "none" };

    [Test]
    public void EveryPartOfTheScreenHasARow()
    {
        if (Part == 0) Assert.That(Problems(Rows), Is.Empty);
    }

    /// <summary>A new window, one that is gone and one with another name are each found, and the message names the class and the file.</summary>
    [Test]
    public void TheListSaysWhatToWrite()
    {
        if (Part != 0) return;
        var row = Rows.First(r => r.Host == "LootOptionWindowHost");
        Row[] With(params Row[] more) => Rows.Where(r => r != row).Concat(more).ToArray();
        // what is missing in the list now is said by the test above
        var known = Problems(Rows).ToHashSet();
        List<string> New(Row[] rows) => Problems(rows).Where(p => !known.Contains(p)).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(New(With()), Has.Count.EqualTo(2).And.Some.StartsWith("ItemGetOptionDialogController has no row in tests/").And.Some.StartsWith("LootOptionWindowHost has no row in tests/"));
            Assert.That(New(With(row with { Host = "movie" })), Has.Count.EqualTo(1).And.Some.StartsWith("LootOptionWindowHost has no row"));
            Assert.That(New(With(row, new("GoneDialog", "movie", "bar"))), Has.Count.EqualTo(1).And.Some.Contains("no GoneDialogController any more"));
            Assert.That(New(With(row, new("ItemGetOptionDialog", "OldWindowHost", "bar"))), Has.Count.EqualTo(1).And.Some.Contains("names OldWindowHost, which draws no window any more"));
            Assert.That(New(With(row with { Moves = "moves" })), Has.Count.EqualTo(1).And.Some.Contains("There are: bar, kept"));
            Assert.That(New(With(row, row)), Has.Count.EqualTo(1).And.Some.Contains("2 times"));
        });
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

    sealed class Folder : ICharacterFolder, IDisposable
    {
        readonly Dictionary<string, string> files = new();
        public string Read(string file) => files.GetValueOrDefault(file);
        public void Write(string file, string text) => files[file] = text;

        /// <summary>An offer's window has its place on the offer, which the badges' dialog writes.</summary>
        public readonly AdPushEntityLimitedBundle Offer = new(1, new() { Premium = new() { Id = 1, Type = 3, Name = "x", Price = 2, SalePrice = 1, Currency = 1, EndDate = 4_000_000_000 } });

        /// <summary>For the group chats' windows, which write files of their own.</summary>
        public readonly Lazy<string> Dir = new(() => Directory.CreateTempSubdirectory("ms2-moves-").FullName);
        public void Dispose() { if (Dir.IsValueCreated) Directory.Delete(Dir.Value, true); }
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
        if (type == typeof(WatchWindowHost))    // one for two controllers
        {
            var watch = new WatchView("x", "x");
            if (c is ObserveDialogController party) { party.Native = watch; return new WatchWindowHost(c.Movie, WatchWindow.OfParty(watch), static () => { }); }
            ((SurvivalObserverDialogController)c).Native = watch;
            return new WatchWindowHost(c.Movie, WatchWindow.OfSurvival(watch), static () => { });
        }
        object view = null;
        var k = type.GetConstructors().First(k => k.GetParameters()[0].ParameterType.IsInstanceOfType(c));
        var host = (INativeWindowHost)k.Invoke(k.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue
            : p.ParameterType.IsInstanceOfType(c) ? c
            : p.ParameterType == typeof(EmoteView) ? view = new EmoteView(c is CoupleActionDialogController, DataSets.Var == "MS2_GMS2_DATA")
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
        public void Drag(double x, double y, double dx, double dy, int steps = 1, bool slow = false)
        {
            H.Player.MouseMove(x, y);
            H.Player.MouseButton(true);
            if (slow) { H.Player.MouseMove(x + Math.Sign(dx) * 5, y + Math.Sign(dy) * 5); Wait(1); }     // some movies begin to go only after the first few units, and stay behind by them
            for (int i = 1; i <= steps; i++) H.Player.MouseMove(x + dx * i / steps, y + dy * i / steps);
            Wait(1);
            H.Player.MouseButton(false);
            Wait(1);
        }

        public (double X, double Y) MoveTo((double X, double Y) grip, double x, double y)
        {
            var at = At;
            Drag(at.X + grip.X, at.Y + grip.Y, x - at.X, y - at.Y, 4, true);
            return At;
        }

        public void PutAt((double X, double Y) at) { H.Set(H.Entity, "x", at.X); H.Set(H.Entity, "y", at.Y); }

        /// <summary>The steps of a new window size, or those of the display's whole interface (<paramref name="restored"/>: also for another
        /// interface scale, which gives the same window another stage).</summary>
        public void Size(double oldW, double oldH, double w, double h, bool restored = false)
        {
            (H.Player.StageW, H.Player.StageH, H.ClientStageW, H.ClientStageH) = (w, h, w, h);
            if (restored) { C.RestoreDevice(oldW, oldH, w, h); C.LayoutAndClear(w, h); }
            else C.Resize(oldW, oldH, w, h);
            Wait(2);
        }
    }

    const double FullW = 1920, FullH = 1080, LowW = 1280, LowH = 720;

    Shown Open(Row row, bool native, Folder folder = null, double w = FullW, double h = FullH, bool snap = false, Action<UiController> with = null)
    {
        var packs = TestData.Packs(DataSets.Dir());
        var model = new UiModel(GameTables.Shared(packs, "en")) { Keys = keys.TryGetValue(DataSets.Dir(), out var k) ? k : keys[DataSets.Dir()] = new KeyTable(packs, "en"), WindowEdgeSnap = () => snap };
        UiFixture.Apply(model);
        model.HasLocalPlayer = true;
        var type = DialogDepthLayerTests.Controllers().Single(t => Short(t) == row.Controller);
        var c = type == typeof(MessengerController)
            ? new MessengerController(model.Tables.DefaultMessengers[0], "messengerdialog0.xml", true, new MessengerBrowser { Model = model, ServerTime = () => 0 })
            : type == typeof(AchieveController) ? AchieveDialogTests.Make().Dialog
            : type == typeof(GroupMessengerController) ? new GroupMessengerController(new GroupMessengerBrowserController { SettingsDir = () => folder?.Dir.Value }, 1, 0, false)
            : (UiController)New(type);
        if (c is WriteMusicDialogController music) (music.Session = new WriteMusicSession { ShowBox = _ => { }, Notice = _ => { } }).Attach(new InstrumentManager());
        // an offer's window is nothing without its offer
        if (c is AdPushLimitedDialogController offer) offer.SetOwner((folder ??= new Folder()).Offer);
        with?.Invoke(c);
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
        // it takes no mouse before the server has answered that it opened
        if (c is ItemRemakeOptionDialogController { InputLocked: true } remake) remake.OnPacket(new Ms2.Net.Packets.ChangeAttributesPacket(6) { Result = 0 }, null);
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
        foreach (var row in Rows.Where(r => r.Native && r.Moves is not ("fixed" or "none" or "part")))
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
        var grips = places.OrderBy(p => Math.Abs(p.X - w / 2)).ThenBy(p => p.Y).ToArray();
        var grip = grips[0];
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
                if (s.Gone || s.C.IsClosed)
                {
                    // one of the last presses; on the very edge of the button it may miss at a place between two pixels, so a little inside where that closes too
                    var c = tried.TakeLast(12).First(t => Closes(Open(row, true), x0 + t.X, y0 + t.Y));
                    close = Closes(Open(row, true), x0 + c.X - 3, y0 + c.Y) ? (c.X - 1.5, c.Y) : c;
                }
                else if (s.At != (x0, y0)) s.PutAt((x0, y0));
            }

        // the last two pairs: a wide screen and one of 4:3, each at the smallest and the largest interface
        foreach (var ((fw, fh), (tw, th), wide) in new[] { ((FullW, FullH), (LowW, LowH), false), ((LowW, LowH), (FullW, FullH), false), ((2560.0, 1080.0), (1024.0, 768.0), true), ((1024.0, 768.0), (2560.0, 1080.0), true) })
            foreach (double side in new[] { -3000.0, 5000 })
                foreach (string way in wide ? new[] { "restored", "new start" } : new[] { "resized", "restored", "new start" })
                {
                    bool restart = way == "new start";
                    using var folder = new Folder();
                    var a = Open(row, true, folder, fw, fh);
                    double k = a.C.WindowClampWidth() / w;
                    a.MoveTo((grip.X * k, grip.Y * k), side, 3000);
                    if (restart) { a.C.CloseAtOnce(); a = Open(row, true, folder, tw, th); }
                    else a.Size(fw, fh, tw, th, way == "restored");
                    string what = $"{fw}x{fh} to {tw}x{th}, {(side < 0 ? "left" : "right")}, {way}";
                    k = a.C.WindowClampWidth() / w;
                    var p = a.At;
                    double across = w * k, spare = Math.Min(0, tw - across);      // one wider than the screen may stand past either side
                    if (p.X < spare - 1 || p.Y < -1 || spare == 0 && p.X + across > tw + 1 || p.Y + Math.Min(Math.Min(a.C.WindowTitleBarHeight(), 60), Counted(a.C) ?? 60) > th + 1) { bad.Add($"{what}: at {p.X:0.#},{p.Y:0.#}, its bar is not on the screen"); continue; }
                    double up = p.Y < 40 ? 40 : -40;     // a window that counts its lines after it is placed goes farther up, to where it may be
                    var held = grips.Where(g => p.X + g.X * k > 0 && p.X + g.X * k < tw - 1 && p.Y + g.Y * k < th - 1).Append(grip).First();
                    a.Drag(p.X + held.X * k, p.Y + held.Y * k, 0, up);
                    if ((a.At.Y - p.Y) / up < 0.96) bad.Add($"{what}: its bar does not take the mouse at {p.X:0.#},{p.Y:0.#}");
                    a.PutAt(p);
                    if (close is not { } c) continue;
                    if (spare < 0) { a.Drag(p.X + held.X * k, p.Y + held.Y * k, -3000, 0); p = a.At; }      // its button is where it can be dragged to
                    if (!Closes(a, p.X + c.X * k, p.Y + c.Y * k)) bad.Add($"{what}: its close button does not take the mouse at {p.X:0.#},{p.Y:0.#}");
                }
        return close != null;
    }

    // ---- where it can be held

    static float? Counted(UiController c) => (float?)typeof(UiController).GetProperty("CountedHeight", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(c);

    static (double X, double Y) First(IEnumerable<(int X, int Y)> grips, double width) =>
        grips.OrderBy(p => p.Y).ThenBy(p => Math.Abs(p.X - width / 2)).Select(p => ((double)p.X, (double)p.Y)).First();

    /// <summary>A place a window goes with the mouse by, also one that goes only sideways; null: it stands.</summary>
    static (double X, double Y)? Grip(Func<Shown> open, out Shown first)
    {
        var s = first = open();
        if (s == null) return null;
        var (at, shut) = (s.At, s.C.IsClosed);
        var all = ((AsDisplayObject)s.H.Entity).GetBounds(null);
        double left = Math.Max(all.X, 0) - at.X, right = Math.Min(all.X + all.W, FullW) - at.X, top = Math.Max(all.Y, 0) - at.Y, bottom = Math.Min(all.Y + all.H, FullH) - at.Y;
        double mx = at.X > FullW / 2 ? -60 : 60, my = at.Y > FullH / 2 ? -44 : 44;     // to where there is room, and out of the reach of an edge that pulls
        int closed = 0;
        for (double y = top + 3; y < bottom; y += y < top + 110 ? 12 : 48)
            for (double x = left + 12; x < right; x += 48)
            {
                try { s.Drag(at.X + x, at.Y + y, mx, my, slow: true); } catch (Exception) { }
                if (s.Gone || s.C.IsClosed && !shut)
                {
                    if (++closed > 40) return null;
                    s = open();
                    continue;
                }
                var (dx, dy) = (s.At.X - at.X, s.At.Y - at.Y);
                bool across = Math.Abs(dx - mx) < 7, down = Math.Abs(dy - my) < 7;
                if (across && (down || Math.Abs(dy) < 1) || down && Math.Abs(dx) < 1) return (x, y);     // an edge can hold it one way
                if (s.At != at) s.PutAt(at);
            }
        return null;
    }

    /// <summary>The places of a window it moves by, from its own corner, and those that were pressed. A press that closes it leaves out what lies around.</summary>
    static (HashSet<(int X, int Y)> Grips, HashSet<(int X, int Y)> Pressed) Grips(Func<Shown> open, double width, double height, double from = 4, bool any = false)
    {
        var s = open();
        var (at, shut) = (s.At, s.C.IsClosed);
        var closes = new List<(int X, int Y)>();
        HashSet<(int, int)> grips = new(), pressed = new();
        int by = at.X + width + 17 > FullW ? -17 : 17;      // a window at the right edge goes only away from it
        for (int y = (int)from; y < height; y += y < 60 ? 8 : 36)
            for (int x = 12; x < width; x += 36)
            {
                double sx = at.X + x, sy = at.Y + y;
                if (sx < 0 || sy < 0 || sx >= FullW || sy >= FullH || closes.Any(q => Math.Abs(q.X - x) < 40 && Math.Abs(q.Y - y) < 40)) continue;
                try { s.Drag(sx, sy, by, 11); } catch (Exception) { }
                bool gone = s.Gone || s.C.IsClosed && !shut;
                if (gone)
                {
                    closes.Add((x, y));
                    if (closes.Count > 25) return (grips, pressed);
                    s = open();
                    continue;
                }
                pressed.Add((x, y));
                if (any ? s.At != at : Math.Abs(s.At.X - at.X - by) < 1.5 && Math.Abs(s.At.Y - at.Y - 11) < 1.5) grips.Add((x, y));
                if (s.At != at) s.PutAt(at);
            }
        return (grips, pressed);
    }

    /// <summary>Places the movie can be held by and ours cannot, for a reason.</summary>
    static bool Elsewhere(Row row, (int X, int Y) p, double width, double bar) =>
        p.Y >= bar && p.Y <= bar + 1                                // the bar's last line
        || row.Controller == "ItemGetOptionDialog" && p.X > 190     // in ours a row is its checkbox to its end
        || row.Controller == "ItemAutoUseOption" && p.X >= 99 && p.Y is > 90 and < 124   // a choice that is off keeps the mouse
        || row.Controller == "IndividualPvPDialog" && p.Y > 46 && p.X < 273   // the first arena's button takes the mouse up to its edge
        || p.X > width - 44                                            // the close button and the frame's end, a few units apart
        || row.Controller == "RevivalDialog" && p.Y > 60            // its buttons stand by how many there are
        || row.Controller == "HousingPointDialog" && p.Y is > 83 and < 107      // the sign that explains stands after the title, as wide as it is drawn
        || row.Controller == "CommunityQuery" && p.Y is > 90 and < 101   // the name's box is a little higher in ours
        || row.Controller == "CartoonDialog" && p.X >= 1102 && p.Y is (>= 82 and < 130) or (>= 520 and < 568) or (>= 618 and < 666);   // in ours a button is a button in all its box, the movie's lets a few points between its drawn parts through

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

    /// <summary>What the list says of the windows only the movie draws, and of those that stand, asked of the movie itself: whether the mouse
    /// takes it along, and whether it opens again where it was left.</summary>
    [Test, GameData]
    public void AMovieMovesAsTheListSays() => Sweep(r => r.Moves is not ("part" or "none") && (!r.Native || r.Moves == "fixed"), 15, (row, bad) =>
    {
        var grip = Grip(() => Open(row, false), out var movie);
        if (movie == null) return false;    // not in this version of the game
        if ((grip != null) != (row.Moves != "fixed")) { bad.Add(grip is { } g ? $"the original's moves, held at {g.X:0},{g.Y:0}" : "the original's does not move"); return true; }
        if (grip is not { } hold) return true;
        using var folder = new Folder();
        var first = Open(row, false, folder);
        var place = first.At;
        var left = first.MoveTo(hold, 57, 43);
        first.C.CloseAtOnce();
        var again = Open(row, false, folder).At;
        var wanted = row.Moves == "forgets" ? place : left;
        if (Math.Abs(again.X - wanted.X) > 1.5 || Math.Abs(again.Y - wanted.Y) > 1.5) bad.Add($"opened again at {again.X:0.#},{again.Y:0.#}, left at {left.X:0.#},{left.Y:0.#}, first at {place.X:0.#},{place.Y:0.#}");
        return true;
    });

    /// <summary>The pointer over a place a window is held by, while it is dragged, after it is let go there, and beside the window.</summary>
    static string WhileDragged(Shown s, (double X, double Y) grip)
    {
        var pointer = new MoviePointer(s.H.Player);
        var p = s.H.Player;
        var said = new List<uint>();
        void Move(double x, double y) { p.MouseMove(x, y); s.Wait(2); said.Add(pointer.Type); }
        var at = s.At;
        double sx = at.X > FullW / 2 ? -1 : 1, sy = at.Y > FullH / 2 ? -1 : 1;     // to where there is room
        var (x, y) = (at.X + grip.X, at.Y + grip.Y);
        Move(x, y);
        p.MouseButton(true);
        for (int i = 1; i <= 3; i++) Move(x + 20 * i * sx, y + 15 * i * sy);
        p.MouseButton(false);
        Move(x + 60 * sx, y + 45 * sy);
        Move(sx > 0 ? FullW - 2 : 2, FullH - 2);
        return string.Join(" ", said);
    }

    /// <summary>The pointer over each of the places.</summary>
    static uint[] Over(Shown s, (int X, int Y)[] places)
    {
        var pointer = new MoviePointer(s.H.Player);
        var at = s.At;
        return places.Select(g => { s.H.Player.MouseMove(at.X + g.X, at.Y + g.Y); s.Wait(1); return pointer.Type; }).ToArray();
    }

    /// <summary>The pointer with the four arrows over what a window or a part of the screen is dragged by, and as long as it is, where the
    /// original has it.</summary>
    [Test, GameData]
    public void TheBarHasTheMoviesPointer() => Sweep(r => r.Native && r.Moves is not ("fixed" or "none") && r.Controller is not ("MainPlayerInfo" or "Minimap" or "Messenger"), 15, (row, bad) =>
    {
        if (Open(row, false) is not { } movie || Open(row, true) is not { } ours) return false;     // not in this version of the game
        double w = Math.Min(ours.C.WindowClampWidth(), movie.C.WindowClampWidth()), h = ours.C.WindowClampHeight();
        var both = Grips(() => Open(row, false), w, h).Grips.Intersect(Grips(() => Open(row, true), w, h).Grips).OrderBy(p => p.Y).ThenBy(p => p.X).ToArray();
        (double, double) byTheirs, byOurs;
        if (both.Length > 0)
        {
            var (a, b) = (Over(Open(row, false), both), Over(Open(row, true), both));
            for (int i = 0; i < both.Length; i++) if (a[i] != b[i]) bad.Add($"at {both[i]} the original's pointer is {a[i]}, ours {b[i]}");
            byTheirs = byOurs = both[both.Length / 2];
        }
        // a part whose size is not a window's is held at one place, and one without what it shows not at all
        else if (Grip(() => Open(row, false), out _) is { } t && Grip(() => Open(row, true), out _) is { } o) (byTheirs, byOurs) = (t, o);
        else return false;
        string of = WhileDragged(Open(row, false), byTheirs), mine = WhileDragged(Open(row, true), byOurs);
        TestContext.Out.WriteLine($"{row}: {both.Length} places, dragged {of} / {mine}");
        if (of != mine) bad.Add($"dragged, the original's pointer is {of}, ours {mine}");
        return true;
    });

    /// <summary>A drag that does not end by letting the button go over the window: the window stays where it is then, does not follow the mouse
    /// any more, keeps that place, and can be dragged again. Each game version has every second window: how it is let go is not in the data.</summary>
    [Test, GameData]
    public void ADragThatIsCutOffIsOver() => Sweep(r => r.Moves is not ("part" or "none" or "fixed") && Array.IndexOf(Rows, r) % 2 == DataSets.Index % 2, 8, (row, bad) =>
    {
        if (Grip(() => Open(row, row.Native), out var s) is not { } g) { if (s != null) bad.Add("does not move"); return s != null; }
        using var folder = new Folder();
        var a = Open(row, row.Native, folder);
        var home = a.At;
        foreach (string how in new[] { "the game loses the mouse", "the press comes twice", "the right button", "the middle button", "it closes", "the window changes its size" })
        {
            if (a.Gone) a = Open(row, row.Native, folder);
            if (a.C.IsClosed && how is not ("the game loses the mouse" or "the press comes twice")) continue;   // made without what it shows
            var from = a.At;
            var p = a.H.Player;
            var (mx, my) = (from.X + g.X, from.Y + g.Y);
            double sx = from.X > 960 ? -1 : 1, sy = from.Y > 300 ? -1 : 1;       // to where there is room
            p.MouseMove(mx, my);
            p.MouseButton(true);
            p.MouseMove(mx + 5 * sx, my + 5 * sy);
            a.Wait(1);
            p.MouseMove(mx + 64 * sx, my + 48 * sy);
            a.Wait(1);
            var there = a.At;
            if (there == from) { bad.Add(how + ": not taken along"); continue; }
            switch (how)
            {
                case "the game loses the mouse": p.MouseButton(false, covered: true); break;
                case "the right button":    // main.gfx makes an event of its own of it: the window goes on with the mouse
                    p.MouseButton(true, Player.RightButton); a.Wait(1); p.MouseButton(false, Player.RightButton); a.Wait(1);
                    if (a.Gone || a.C.IsClosed) { bad.Add(how + ": closes"); continue; }
                    p.MouseMove(mx + 96 * sx, my + 80 * sy);
                    a.Wait(1);
                    if (a.At == there) bad.Add(how + ": it is let go");
                    p.MouseButton(false);
                    there = a.At;
                    break;
                case "the middle button":   // its mouseUp is the left one's to a movie: the window stays, though the left one is still down
                    p.MouseButton(true, Player.MiddleButton); a.Wait(1); p.MouseButton(false, Player.MiddleButton); a.Wait(1);
                    if (a.Gone || a.C.IsClosed) { bad.Add(how + ": closes"); continue; }
                    p.MouseMove(mx + 96 * sx, my + 80 * sy);
                    a.Wait(1);
                    if (a.At != there) bad.Add(how + ": it goes on");
                    p.MouseButton(false);
                    break;
                case "it closes":
                    a.C.CloseAtOnce();
                    a = Open(row, row.Native, folder);
                    p = a.H.Player;
                    there = row.Moves == "forgets" ? home : there;
                    break;
                case "the window changes its size":
                    a.Size(FullW, FullH, LowW, LowH);
                    p.MouseButton(false);
                    there = a.At;
                    if (there.X < -1 || there.Y < -1 || there.X > LowW - 40 || there.Y > LowH - 39) bad.Add($"{how}: at {there.X:0.#},{there.Y:0.#}");
                    break;
                default: p.MouseButton(true); a.Wait(1); p.MouseButton(false); break;
            }
            if (a.Gone) { bad.Add(how + ": it is gone"); continue; }
            a.Wait(1);
            p.MouseMove(mx + 200 * sx, my + 120 * sy);
            a.Wait(2);
            if (p.DraggedSprite != null) bad.Add(how + ": the drag goes on");
            if (Math.Abs(a.At.X - there.X) > 1.5 || Math.Abs(a.At.Y - there.Y) > 1.5) bad.Add($"{how}: at {a.At.X:0.#},{a.At.Y:0.#}, was let go at {there.X:0.#},{there.Y:0.#}");
            if (how != "the game loses the mouse") continue;
            there = a.At;
            a.C.CloseAtOnce();
            a = Open(row, row.Native, folder);
            var again = a.At;
            var wanted = row.Moves == "forgets" ? home : there;
            if (Math.Abs(again.X - wanted.X) > 1.5 || Math.Abs(again.Y - wanted.Y) > 1.5) bad.Add($"{how}: opened again at {again.X:0.#},{again.Y:0.#}, wanted {wanted.X:0.#},{wanted.Y:0.#}");
        }
        return true;
    });

    /// <summary>The window of what is picked up is lower with fewer lines: left low, it opens there again and not farther up or down.</summary>
    [Test, GameData]
    public void AWindowWithFewerLinesOpensWhereItWasLeftLow()
    {
        if (Part != 0) return;
        static void Fewer(UiController c) { var d = (ItemGetOptionDialogController)c; (d.Feature, d.RegionCn) = (_ => false, () => true); }
        var row = Rows.First(r => r.Host == "LootOptionWindowHost");
        using var folder = new Folder();
        var first = Open(row, true, folder, with: Fewer);
        Assert.That(first.C.WindowClampHeight(), Is.LessThan(LootOptionWindow.Whole - 2 * LootOptionWindow.Step + 1), "it has fewer lines");
        var left = first.MoveTo((100, 12), 100, 3000);
        Assert.That(left.Y, Is.EqualTo(WindowDragPolicy.ClampBounds(FullW, FullH, first.C.WindowClampWidth(), first.C.WindowClampHeight(), first.C.WindowTitleBarHeight()).MaxY).Within(1));
        first.C.CloseAtOnce();
        var again = Open(row, true, folder, with: Fewer).At;
        Assert.That(again.X, Is.EqualTo(left.X).Within(1));
        Assert.That(again.Y, Is.EqualTo(left.Y).Within(1));
        // a place of all lines, lower than this one may stand
        using var other = new Folder();
        first = Open(row, true, other);
        var full = first.MoveTo((100, 12), 100, 3000);
        first.C.CloseAtOnce();
        var less = Open(row, true, other, with: Fewer);
        Assert.That(less.At.Y, Is.EqualTo(full.Y).Within(1), "higher than its own lowest: it stays");
    }

    /// <summary>The house's info stands in a corner whose edges hold it: it goes along only when it is pulled away far enough, goes back to
    /// an edge it comes near to, and stands in its first place when it is opened again. The same pulls on the movie give the same places.</summary>
    [Test, GameData]
    public void TheHouseInfoDocksAsItsMovie()
    {
        if (Part != 0) return;
        var row = Rows.First(r => r.Host == "HomeInfoWindowHost");
        foreach (var (dx, dy, x, y) in new[] { (-40.0, 20.0, 1622.0, 0.0), (-300, 20, 1322, 0), (-40, 200, 1622, 200), (-300, 200, 1322, 200), (-1590, 200, 0, 200), (-3000, -300, 0, 0) })
            foreach (bool native in new[] { false, true })
            {
                using var folder = new Folder();
                var s = Open(row, native, folder);
                Assert.That(s.At, Is.EqualTo((1622.0, 0.0)), "its first place");
                s.Drag(s.At.X + 12, 3, dx, dy, 60, true);     // above the channel's box
                string what = $"{(native ? "ours" : "the original's")} pulled by {dx},{dy}: at {s.At.X:0.#},{s.At.Y:0.#}, wanted {x},{y}";
                // the movie begins to go a few units late
                Assert.That(Math.Abs(s.At.X - x), Is.LessThan(native ? 1 : 30), what);
                Assert.That(Math.Abs(s.At.Y - y), Is.LessThan(native ? 1 : 30), what);
                s.C.CloseAtOnce();
                Assert.That(Open(row, native, folder).At, Is.EqualTo((1622.0, 0.0)), "opened again");
            }
        var low = Open(row, true);
        low.Drag(low.At.X + 12, 3, -300, 3000, 60, true);
        Assert.That(low.At.Y, Is.EqualTo(FullH - DockPolicy.Below(low.H.Model) - low.C.WindowClampHeight()).Within(1), "all of it stays over the exp bars");
    }

    void Sweep(Func<Row, bool> which, int least, Func<Row, List<string>, bool> check)
    {
        var wrong = new List<string>();
        int at = 0, seen = 0;
        foreach (var row in Rows.Where(which))
        {
            if (at++ % Parts != Part || row.Controller is "MessageBox" or "GameOption") continue;   // OptionWindowTests, MessageBoxTests
            var bad = new List<string>();
            try { if (check(row, bad)) seen++; }
            catch (Exception e) { bad.Add(e.GetType().Name + " " + e.Message.Split('\n')[0] + " " + string.Join(" < ", (e.StackTrace ?? "").Split('\n').Take(4).Select(l => l.Trim()))); }
            wrong.AddRange(bad.Select(b => row + ": " + b));
        }
        foreach (string w in wrong) TestContext.Out.WriteLine("BAD " + w);
        Assert.That(wrong, Is.Empty);
        Assert.That(seen, Is.AtLeast(least), "the sweep still finds the windows");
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
        double low = 0;     // where the original's stops at the bottom
        if (Open(row, false) is { } movie)
        {
            // a movie whose picture does not begin at its own corner is only asked whether it moves
            bool apart = row.Host is "OpenBoxWindowHost" or "PopupRewardWindowHost";
            var theirs = Grips(() => Open(row, false), apart ? movie.C.WindowClampWidth() : Math.Min(w, movie.C.WindowClampWidth()), h, apart ? -52 : 4, apart);
            if (theirs.Grips.Count == 0) bad.Add("the original's does not move");
            else low = Open(row, false).MoveTo(First(theirs.Grips, w), 100, 3000).Y;
            var lost = theirs.Grips.Where(p => !apart && own.Pressed.Contains(p) && !own.Grips.Contains(p) && !Elsewhere(row, p, w, bar)).ToList();
            if (lost.Count > 0) bad.Add($"cannot be held at {lost.Count} of {theirs.Grips.Count} places of the original's: {string.Join("; ", lost.GroupBy(p => p.Y).Select(g => $"y {g.Key} x {g.Min(p => p.X)}..{g.Max(p => p.X)}"))}");
        }

        // how far, and that it stays where it is dropped
        var grip = First(own.Grips, w);
        var edges = WindowDragPolicy.ClampBounds(FullW, FullH, (float)w, (float)h, (float)bar, counted: Counted(s.C));
        if (Counted(s.C) is { } counted && low > 0 && edges.MaxY > low + 1) bad.Add($"the original's goes down to {low:0.#}, ours to {edges.MaxY:0.#}: the CountedHeight {counted:0.#} is not the original's");
        if (edges.MaxY < low - 1) bad.Add($"the original's goes down to {low:0.#}, ours to {edges.MaxY:0.#}: a place it was left at there is lost (CountedHeight)");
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
                using var folder = new Folder();
                var first = Open(row, true, folder, sw, sh);
                var place = first.At;
                var left = first.MoveTo(grip, x, y);
                first.C.CloseAtOnce();
                var again = Open(row, true, folder, sw, sh);
                Same($"opened again at {sw}x{sh}, left at {left.X:0.#},{left.Y:0.#}", again.At, row.Moves == "forgets" ? place : left);
                if (sw != FullW || row.Moves == "forgets" || again.C.IsClosed) continue;
                // another window size: the same share of the stage, as far as the window may go there
                again.Size(sw, sh, LowW, LowH);
                var room = WindowDragPolicy.ClampBounds(LowW, LowH, again.C.WindowClampWidth(), again.C.WindowClampHeight(), again.C.WindowTitleBarHeight(), counted: Counted(again.C));
                var there = row.Controller is "GroupMessenger" or "GroupMessengerBrowser" ? (X: left.X, Y: left.Y <= FullH / 2 ? left.Y : left.Y - FullH + LowH)      // as far from the nearest corner
                    : (X: left.X * LowW / sw, Y: left.Y * LowH / sh);
                Same($"on a smaller stage, left at {left.X:0.#},{left.Y:0.#}", again.At, (Math.Min(there.X, room.MaxX), Math.Min(there.Y, room.MaxY)), 40 * (1 - LowH / sh));
            }

        void Same(string what, (double X, double Y) is_, (double X, double Y) wanted, double within = 1)
        {
            if (Math.Abs(is_.X - wanted.X) > within || Math.Abs(is_.Y - wanted.Y) > within) bad.Add($"{what}: at {is_.X:0.#},{is_.Y:0.#}, wanted {wanted.X:0.#},{wanted.Y:0.#}");
        }
    }
}
