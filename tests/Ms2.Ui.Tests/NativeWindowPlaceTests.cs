using System.Reflection;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Where the engine's windows stand beside their movies: a dialog keeps, stores and takes back a place only when its movie has a
/// "m_dragBar" (UIDialog::vfunc_52, uidialog.cpp:220). Every other one is put in its place on each layout, so nothing stored for another
/// window size may move it.
/// </summary>
[DataFixture]
public class NativeWindowPlaceTests
{
    static readonly PerDataSet<(PackSet Packs, MovieSource Movies, GameTables Tables)> data = new();

    static void Init()
    {
        if (data.Value.Packs != null) return;
        var packs = TestData.Packs(DataSets.Dir());
        data.Value = (packs, TestData.Movies(packs), GameTables.Shared(packs, "en"));
    }

    sealed class MemoryFolder : ICharacterFolder
    {
        public readonly Dictionary<string, string> Files = new();
        public string Read(string file) => Files.TryGetValue(file, out var t) ? t : null;
        public void Write(string file, string text) => Files[file] = text;
    }

    static (int W, int H) StageOf(int windowW, int windowH)
    {
        float f = GameOption.Interface.ScaledViewportFactor(windowW, windowH, 1f, 100);
        return ((int)Math.Floor((windowW + 2) * f), (int)Math.Floor((windowH + 2) * f));
    }

    static readonly (int W, int H) Old = StageOf(1024, 768);
    static readonly (int W, int H)[] Stages = { StageOf(1280, 720), StageOf(1440, 900), StageOf(1920, 1080) };

    // ---- every window of the engine that stands for a dialog's movie

    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    /// <summary>A value to make a controller or a window with: sizes are not 0.</summary>
    static object Made(Type t, int depth = 0)
    {
        if (t == typeof(string)) return "";
        if (t == typeof(double)) return 100d;
        if (t.IsValueType) return Activator.CreateInstance(t);
        if (typeof(Delegate).IsAssignableFrom(t) || t.IsInterface || t.IsAbstract || depth > 4) return null;
        foreach (var k in t.GetConstructors().OrderBy(k => k.GetParameters().Length))
            try { return k.Invoke(k.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : Made(p.ParameterType, depth + 1)).ToArray()); }
            catch (Exception) { }
        return null;
    }

    /// <summary>The controller's member that takes the window's view, where the host leaves joining them to its caller.</summary>
    static PropertyInfo ViewOf(Type controller, Type view) => controller.GetProperties(Any).FirstOrDefault(p => p.CanWrite && p.PropertyType == view);

    static readonly Type[] Controllers = typeof(UiController).Assembly.GetTypes().Where(t => typeof(UiController).IsAssignableFrom(t) && !t.IsAbstract).ToArray();

    /// <summary>Hosts made from the movie's name or from a window of their caller: a phone's pages, which cover the stage, and windows
    /// outside of the dialogs.</summary>
    static readonly string[] Apart = { nameof(CreateWindowHost), nameof(MessageBoxWindowHost) };

    static IEnumerable<(ConstructorInfo Host, Type Controller)> Windows()
    {
        foreach (var t in typeof(NativeWindowHost).Assembly.GetTypes().Where(t => typeof(NativeWindowHost).IsAssignableFrom(t) && !t.IsAbstract).OrderBy(t => t.Name))
        {
            if (t.Name.Contains("Phone") || Apart.Contains(t.Name)) continue;
            var k = t.GetConstructors().Single();
            var ps = k.GetParameters();
            var view = ps.Skip(1).Select(p => p.ParameterType).FirstOrDefault(p => typeof(WindowView).IsAssignableFrom(p));
            var needs = ps.Where(p => !p.HasDefaultValue && (p.ParameterType.IsInterface || typeof(UiController).IsAssignableFrom(p.ParameterType))).Select(p => p.ParameterType).ToArray();
            foreach (var c in Controllers)
                if (needs.All(n => n.IsAssignableFrom(c)) && (view == null || ps[0].ParameterType != typeof(UiController) || ViewOf(c, view) != null)) yield return (k, c);
        }
    }

    sealed class Shown
    {
        public UiController C;
        public UiHost Host;
        public NativeWindowHost Window;
        public double Get(string n) => Rt.ToNumber(Host.Get(Host.Entity, n));
        public (double X, double Y) At => (Get("x"), Get("y"));
        public bool HasBar => C.IsDraggable;
        public void Wait() { for (int i = 0; i < 60; i++) { Host.Player.Tick(); Window?.Advance(0.05); } }
        /// <summary>The steps of a new window size (GFxManager::ResizeMovies, UISwfEntityManager::vfunc_5 and vfunc_1).</summary>
        public void Size((int W, int H) from, (int W, int H) to)
        {
            (Host.Player.StageW, Host.Player.StageH, Host.ClientStageW, Host.ClientStageH) = (to.W, to.H, to.W, to.H);
            C.RestoreDevice(from.W, from.H, to.W, to.H);
            C.LayoutAndClear(to.W, to.H);
        }
    }

    static Shown Open(ConstructorInfo k, Type controller, bool native, (int W, int H) stage, ICharacterFolder folder = null)
    {
        var s = new Shown { C = (UiController)Made(controller) };
        if (s.C == null) return null;
        Player p;
        try
        {
            if (native)
            {
                object view = null;
                object Arg(ParameterInfo q) => q.HasDefaultValue ? q.DefaultValue : q.ParameterType.IsInstanceOfType(s.C) ? s.C
                    : typeof(WindowView).IsAssignableFrom(q.ParameterType) ? view = Made(q.ParameterType) : Made(q.ParameterType);
                s.Window = (NativeWindowHost)k.Invoke(k.GetParameters().Select(Arg).ToArray());
                if (view != null) ViewOf(controller, view.GetType())?.SetValue(s.C, view);
                p = s.Window.Player;
                p.Translate = x => x;
            }
            else (_, p) = data.Value.Movies.Open(s.C.Movie, r => r.Budget = 20_000_000, s.C.Libraries);
        }
        catch (Exception) { return null; }
        if (p == null) return null;
        (p.StageW, p.StageH) = stage;
        s.Host = new UiHost(p, s.C, new UiModel(data.Value.Tables)) { ClientStageW = stage.W, ClientStageH = stage.H, Folder = folder };
        // a controller without its game stops somewhere in what it fills in: its window stands by then
        try { s.Host.Load(); } catch (Exception) { }
        return s.Host.Entity == null ? null : s;
    }

    static string Name(ConstructorInfo k, Type c) => k.DeclaringType!.Name + " of " + c.Name;

    /// <summary>Windows with a title bar that their movie's dialog has under another name: they keep and store their place themselves.</summary>
    static readonly string[] OwnPlace = { nameof(ChatWindowHost) };

    [Test, GameData]
    public void AWindowHasADragBarExactlyWhereItsMovieHasOne()
    {
        Init();
        var wrong = new List<string>();
        int compared = 0, without = 0;
        foreach (var (k, c) in Windows())
        {
            if (OwnPlace.Contains(k.DeclaringType!.Name)) continue;
            var movie = Open(k, c, false, Stages[^1]);
            var own = Open(k, c, true, Stages[^1]);
            if (movie == null || own == null || movie.C.IsHudPiece) { TestContext.Out.WriteLine("not compared: " + Name(k, c)); continue; }
            compared++;
            if (!movie.HasBar) without++;
            if (movie.HasBar != own.HasBar) wrong.Add($"{Name(k, c)}: movie {movie.HasBar}, window {own.HasBar}");
        }
        TestContext.Out.WriteLine($"{compared} windows compared, {without} without a drag bar");
        Assert.That(wrong, Is.Empty);
        Assert.That(compared, Is.AtLeast(70), "the sweep still finds the windows");
        Assert.That(without, Is.AtLeast(14));
    }

    /// <summary>A dialog without a drag bar stands where a new one does: after another window size, with it open or closed in between,
    /// and in the middle of its opening.</summary>
    [Test, GameData]
    public void AWindowWithoutADragBarStandsInItsPlaceAtEverySize()
    {
        Init();
        var wrong = new List<string>();
        int seen = 0;
        foreach (var (k, c) in Windows())
        {
            if (Open(k, c, true, Old) is not { } probe || probe.C.IsHudPiece || probe.HasBar) continue;
            seen++;
            var folder = new MemoryFolder();
            var first = Open(k, c, true, Old, folder);
            first.Wait();
            // what a window that counted as one with a bar has left in the player's folder
            var (x, y) = first.At;
            var s = new DialogSettings(first.C.TypeName);
            DialogTransform.Write(s, (float)x + 60, (float)y + 40, true, Old.W, Old.H);
            var from = Old;
            foreach (var stage in Stages)
            {
                var fresh = Open(k, c, true, stage);
                fresh.Wait();
                first.Size(from, stage);
                first.Wait();
                Check("resized", first);
                folder.Files[first.C.TypeName + ".xml"] = s.ToString();
                var again = Open(k, c, true, stage, folder);
                again.Wait();
                Check("opened with a stored place", again);
                var opening = Open(k, c, true, from);
                opening.Window.Advance(0.05);
                opening.Size(from, stage);
                opening.Wait();
                Check("resized while it opens", opening);
                from = stage;

                void Check(string how, Shown w)
                {
                    var (wx, wy) = w.At;
                    var (fx, fy) = fresh.At;
                    if (Math.Abs(wx - fx) > 1 || Math.Abs(wy - fy) > 1) wrong.Add($"{Name(k, c)} {how}, {stage.W}x{stage.H}: at {wx:0.#},{wy:0.#}, a new one at {fx:0.#},{fy:0.#}");
                }
            }
        }
        TestContext.Out.WriteLine($"{seen} windows without a drag bar");
        Assert.That(seen, Is.AtLeast(14));
        Assert.That(wrong, Is.Empty);
    }

    /// <summary>What a dialog without a bar centres on its stage is in the middle in the engine's window too.</summary>
    [Test, GameData]
    public void AWindowWhoseMovieIsCentredWithoutADragBarIsCentred()
    {
        Init();
        var wrong = new List<string>();
        int seen = 0;
        foreach (var (k, c) in Windows())
            foreach (var stage in Stages)
            {
                if (Open(k, c, false, stage) is not { HasBar: false } movie || movie.C.IsHudPiece) break;
                movie.Wait();
                if (!Middle(movie, stage)) break;
                if (Open(k, c, true, stage) is not { } own) break;
                own.Wait();
                seen++;
                if (!Middle(own, stage)) wrong.Add($"{Name(k, c)}, {stage.W}x{stage.H}: {own.At}");
            }
        TestContext.Out.WriteLine($"{seen} places");
        Assert.That(wrong, Is.Empty);
        Assert.That(seen, Is.AtLeast(3 * Stages.Length));

        static bool Middle(Shown s, (int W, int H) stage) =>
            Math.Abs(s.At.X + s.Get("width") / 2 - stage.W / 2.0) <= 1 && Math.Abs(s.At.Y + s.Get("height") / 2 - stage.H / 2.0) <= 1;
    }

    /// <summary>A window with a title bar whose movie is centred opens with what it shows in the middle, whatever its movie hides beside or
    /// below it, and where the player left it when it has a place of its own.</summary>
    [Test, GameData]
    public void AWindowWithATitleBarOpensInTheMiddleByWhatItShows()
    {
        Init();
        var wrong = new List<string>();
        int seen = 0, keeps = 0;
        foreach (var (k, c) in Windows())
            foreach (var stage in Stages)
            {
                if (OwnPlace.Contains(k.DeclaringType!.Name)) break;
                if (Open(k, c, false, stage) is not { HasBar: true } movie || movie.C.IsHudPiece) break;
                movie.Wait();
                if (Math.Abs(movie.At.X + movie.Get("width") / 2 - stage.W / 2.0) > 1 || Math.Abs(movie.At.Y + movie.Get("height") / 2 - stage.H / 2.0) > 1) break;
                if (Open(k, c, true, stage) is not { HasBar: true } own) break;
                own.Wait();
                var p = ((AsContainer)own.Window.Entity).Children.Single(o => o.name == "m_panel");
                if (p.width < 50 || p.height < 50) break;       // it has no size before it has its content
                seen++;
                var (x, y) = own.Window.Entity.LocalToGlobal(p.x + p.width / 2, p.y + p.height / 2);
                double dx = x - stage.W / 2.0, dy = y - stage.H / 2.0;
                if (!ByTheMovie.Contains(k.DeclaringType!.Name) && (Math.Abs(dx) > OffMiddle || Math.Abs(dy) > OffMiddle)) wrong.Add($"{Name(k, c)}, {stage.W}x{stage.H}: {dx:0.#},{dy:0.#} off the middle");

                var folder = new MemoryFolder();
                var s = new DialogSettings(own.C.TypeName);
                DialogTransform.Write(s, 40, 30, true, stage.W, stage.H);
                folder.Files[own.C.TypeName + ".xml"] = s.ToString();
                var kept = Open(k, c, false, stage, folder);
                kept.Wait();
                if (Math.Abs(kept.At.X - 40) > 1 || Math.Abs(kept.At.Y - 30) > 1) continue;     // the dialog takes no stored place back
                keeps++;
                var left = Open(k, c, true, stage, folder);
                left.Wait();
                if (Math.Abs(left.At.X - 40) > 1 || Math.Abs(left.At.Y - 30) > 1) wrong.Add($"{Name(k, c)}, {stage.W}x{stage.H}: left at 40,30, opens at {left.At}");
            }
        TestContext.Out.WriteLine($"{seen} places, {keeps} stored ones");
        foreach (var w in wrong) TestContext.Out.WriteLine(w);
        Assert.That(wrong, Is.Empty);
        Assert.That((seen, keeps), Is.GreaterThanOrEqualTo((150, 130)), "the sweep still finds the windows");
    }

    /// <summary>As far as a window's rim and shadow may put it off the middle.</summary>
    const double OffMiddle = 10;
    /// <summary>These are still placed by their movie's size, which puts them 11 to 29 units off the middle.</summary>
    static readonly string[] ByTheMovie = { nameof(SkillWindowHost), nameof(Shop.MarketBillWindowHost), nameof(KeySettingSelectWindowHost) };

    /// <summary>The ready ways to spend skill points are in the middle by the buttons there are.</summary>
    [Test, GameData]
    public void TheSkillPresetsOpenInTheMiddleWithAnyNumberOfThem([Values(1, 2, 3)] int count)
    {
        Init();
        var stage = Stages[^1];
        var c = new SkillBookAutoDistributeController { Presets = Enumerable.Repeat(new Ms2.Ui.Skills.AutoDistributePreset("", "", 0, [], []), count).ToArray() };
        var view = new SkillPresetView();
        c.Native = view;
        var w = new SkillPresetWindowHost(c, view, null);
        (w.Player.StageW, w.Player.StageH) = stage;
        w.Player.Translate = x => x;
        var h = new UiHost(w.Player, c, new UiModel(data.Value.Tables) { HasLocalPlayer = true }) { ClientStageW = stage.W, ClientStageH = stage.H };
        h.Load();
        for (int i = 0; i < 60; i++) w.Advance(0.05);
        var p = ((AsContainer)w.Entity).Children.Single(o => o.name == "m_panel");
        Assert.That(view.Presets, Has.Count.EqualTo(count));
        Assert.That(w.Entity.y + p.height / 2, Is.EqualTo(stage.H / 2.0).Within(1));
        Assert.That(w.Entity.x + p.width / 2, Is.EqualTo(stage.W / 2.0).Within(1));
    }

    /// <summary>The guide's event box reaches over the window's right edge, with its close button: a small stage has that on it too.</summary>
    [Test, GameData]
    public void TheGuidesEventBoxOpensOnTheStage()
    {
        Init();
        var (k, c) = Windows().First(w => w.Host.DeclaringType == typeof(LevelUpGuideWindowHost));
        foreach (var stage in Stages.Prepend(Old))
        {
            var own = Open(k, c, true, stage);
            own.Wait();
            var (right, _) = own.Window.Entity.LocalToGlobal(LevelUpGuideWindow.BoxX + LevelUpGuideWindow.BoxW, 0);
            Assert.That(right, Is.LessThanOrEqualTo(stage.W), $"{stage}");
        }
    }

    /// <summary>Two dialogs with one settings file would take each other's place (GetTypeName is every dialog's own).</summary>
    [Test]
    public void EveryDialogHasASettingsFileOfItsOwn()
    {
        var shared = Controllers.Select(t => (Type: t, C: (UiController)Made(t))).Where(p => p.C is { IsHudPiece: false, TypeName: "Dialog" })
            .Select(p => p.Type.Name).ToArray();
        Assert.That(shared, Is.EquivalentTo(new[] { nameof(PhoneHouseController) }), "the phone's page of the house has no place of its own: it covers the stage");
    }
}
