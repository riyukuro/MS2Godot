using System.Runtime.CompilerServices;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The whole list: a click inside any dialog never reaches the field. The game's mouse handling returns while the UI movie's
/// sampled hit flag is set (CMouseController::OnMouseMessage @0x140ad1da0, mousecontroller.cpp:336-344, reading
/// GFxManager::FUN_1422aeed0(2)); the flag is the movie's HitTest_ShapesNoInvisible at the cursor, taken every 50 ms
/// (CUIService::FUN_141aec760, uiservice.cpp:2896-2910). Here that sample is <see cref="Player.HitTestShapes"/> (what each
/// movie view's sample calls) and the press/release rule is <see cref="MouseReleaseGate"/> (what the click to move runs).
/// Every dialog controller whose movie has a Window (the dialogs of DialogDepthLayerTests, which sit above one another by
/// their layers) is loaded, its window shown, and every visible part of the window that draws at its own centre is pressed
/// there: the sample is "over" and the click does not walk. A point where no dialog draws still walks.
/// </summary>
[DataFixture]
public class DialogClickHoldsFieldTests
{
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    static void Init()
    {
        if (src == null) src = TestData.Movies(TestData.Packs(DataSets.Dir()));
    }

    const string WindowClass = "scaleform.ms2.controls.dialog.Window";

    static AsDisplayObject FirstWindow(Player p)
    {
        if (p.RT.GetClass(WindowClass) is not { } w) return null;
        AsDisplayObject Walk(AsDisplayObject o)
        {
            if (p.RT.IsType(o, w)) return o;
            if (o is AsContainer c) foreach (var ch in c.Children) if (Walk(ch) is { } f) return f;
            return null;
        }
        return Walk(p.Stage);
    }

    static UiController Make(Type t) => t == typeof(CartoonDialogController)
        ? new CartoonDialogController(new CartoonBook(() => null!))
        : (UiController)RuntimeHelpers.GetUninitializedObject(t);

    /// <summary>
    /// Whether <paramref name="o"/> draws at the stage point by its parts' own rectangles, independent of the movie's hit test:
    /// a visible, hit-enabled leaf (shape, bitmap, text) whose local bounds hold the point (so a rotated part is tested in its own
    /// space), or a container with such a child or a script drawing there. A clip-depth mask draws nothing and never hits
    /// (CalcDisplayListHitTestMaskArray); a part under a script mask counts only where the mask is; a part whose siblings hold a
    /// clip-depth mask is left out (<paramref name="unsure"/>), as its mask's reach is the depth list's.
    /// </summary>
    static bool Draws(AsDisplayObject o, double gx, double gy, ref bool unsure)
    {
        if (!o.IsVisible || o.HitTestDisabled || o.ClipDepth is > 0) return false;
        var (lx, ly) = o.GlobalToLocal(gx, gy);
        if (o.MaskObject is { } m)
        {
            var (mx, my) = m.GlobalToLocal(gx, gy);
            if (!m.MemoBounds().Contains(mx, my)) return false;
        }
        if (o is AsContainer c)
        {
            foreach (var k in c.Children) if (k.ClipDepth is > 0) { unsure = true; return false; }
            foreach (var k in c.Children) if (Draws(k, gx, gy, ref unsure)) return true;
            return o is AsSprite { GraphicsOrNull: { } g } && g.Bounds.Contains(lx, ly);
        }
        return o.MemoBounds().Contains(lx, ly);
    }

    [Test]
    [GameData]
    public void AClickInsideEveryDialogWindowDoesNotWalk()
    {
        Init();
        var types = typeof(UiController).Assembly.GetTypes().Where(t => !t.IsAbstract && typeof(UiController).IsAssignableFrom(t)).OrderBy(t => t.Name);
        int dialogs = 0, windows = 0, points = 0, unsureParts = 0;
        var failures = new List<string>();
        var bare = new List<string>();
        foreach (var t in types)
        {
            UiController c;
            string movie;
            try { c = Make(t); movie = c.Movie; }
            catch (Exception) { continue; }
            if (string.IsNullOrEmpty(movie) || !c.IsDialogEntity) continue;
            dialogs++;
            var (_, p) = src.Open(movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.HostLayer = c.LoadLayer;
            if (!p.Start()) { failures.Add($"{t.Name}: {movie} did not start"); continue; }
            for (int i = 0; i < 10; i++) p.Tick();
            if (FirstWindow(p) is not AsContainer w) continue;
            windows++;
            // the controller shows the dialog: the window and the clips holding it are visible
            for (AsDisplayObject x = w; x != null; x = x.Parent) x.IsVisible = true;
            int before = points;
            foreach (var part in w.Children)
            {
                var b = part.GetBounds(null);
                if (b.W <= 0 || b.H <= 0) continue;
                double px = b.X + b.W / 2, py = b.Y + b.H / 2;
                bool unsure = false;
                if (!Draws(part, px, py, ref unsure)) { if (unsure) unsureParts++; continue; }
                points++;
                bool over = p.HitTestShapes(px, py);
                var gate = new MouseReleaseGate();
                gate.Press(over);
                bool walked = gate.Release(over, moving: false);
                if (!over || walked)
                    failures.Add($"{t.Name} ({movie}): {part.name} at ({px:0}, {py:0}): sample {(over ? "over" : "not over")}, walked {walked}");
            }
            if (points == before) bare.Add(t.Name);
        }
        // a click where no dialog draws walks: the flag is clear at the press and the release
        var field = new MouseReleaseGate();
        field.Press(false);
        Assert.That(field.Release(false), Is.True, "a click on the ground walks");
        TestContext.Out.WriteLine($"dialogs {dialogs}, with a window {windows}, points {points}, parts left out (clip-depth siblings) {unsureParts}, " +
            $"failures {failures.Count}, windows with no part drawn before the controller fills them {bare.Count}: {string.Join(", ", bare)}");
        Assert.That(failures, Is.Empty, string.Join("\n", failures));
        Assert.That(windows, Is.GreaterThanOrEqualTo(85), "dialogs with a window checked");
        Assert.That(points, Is.GreaterThanOrEqualTo(1000), "window parts pressed");
    }
}
