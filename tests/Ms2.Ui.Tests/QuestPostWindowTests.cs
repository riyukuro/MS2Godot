using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The quest postbox drawn by the engine: its rows, its presses, its scroll bar, and that
/// <see cref="QuestPostBoxDialogController"/> runs it as it runs the movie.</summary>
[DataFixture]
public class QuestPostWindowTests
{
    static QuestPostRow[] Quests(int n, int from = 1) => Enumerable.Range(from, n).Select(q => new QuestPostRow(q, "quest " + q, "Lv. " + q, "epic")).ToArray();

    static (QuestPostWindow Window, List<int> Picked) New(int rows)
    {
        var picked = new List<int>();
        var w = new QuestPostWindow { Picked = picked.Add };
        w.SetRows(Quests(rows));
        return (w, picked);
    }

    static (double X, double Y) Of(QuestPostWindow w, int shown) => (w.RowBox(shown).X + 20, w.RowBox(shown).Y + 5);
    static void Click(QuestPostWindow w, double x, double y) { w.MouseDown(x, y); w.MouseUp(x, y); }
    static void Click(QuestPostWindow w, int shown) => Click(w, Of(w, shown).X, Of(w, shown).Y);

    [Test]
    public void AClickPicksTheQuestUnderIt()
    {
        var (w, picked) = New(3);
        Click(w, 1);
        Assert.That(picked, Is.EqualTo(new[] { 2 }));
        Assert.That(w.StateOf(new(QuestPostPart.Row, 1)), Is.EqualTo("selected_over"), "the picked row stays lit");
        Click(w, 3);
        Click(w, 200, 20);
        Click(w, 200, 460);
        Assert.That(picked, Has.Count.EqualTo(1), "no quest there");
        int closed = 0;
        w.CloseAsked = () => closed++;
        Click(w, 420, 20);
        Assert.That(closed, Is.EqualTo(1));
    }

    [Test]
    public void APressIsForTheQuestItBeganOn()
    {
        var (w, picked) = New(3);
        var (x, y) = Of(w, 0);
        w.MouseDown(x, y);
        w.MouseUp(x, y + 34);
        w.MouseDown(x, y);
        w.SetRows(Quests(3, 11));
        w.MouseUp(x, y);
        w.MouseDown(x, y);
        w.MouseGone();
        w.MouseUp(x, y);
        w.MouseUp(x, y);
        w.SetRows(Quests(20));
        w.MouseDown(x, y);
        w.Wheel(x, y, -1);
        w.MouseUp(x, y);
        Assert.That(picked, Is.Empty);
    }

    [Test]
    public void TheListScrollsByWheelButtonsAndThumbAndPicksWhatIsInView()
    {
        var (w, picked) = New(20);
        Assert.That((w.Scroll.Last, w.StateOf(new(QuestPostPart.ScrollUp)), w.StateOf(new(QuestPostPart.ScrollDown))), Is.EqualTo((9, "disabled", "up")));
        Click(w, 425, 52 + 25 + 319 + 10);
        Assert.That(w.Scroll.First, Is.EqualTo(1), "one row by its lower arrow");
        w.Wheel(100, 100, -1);
        int first = w.Scroll.First;
        Assert.That(first, Is.GreaterThan(1));
        Assert.That(w.Wheel(100, 460, -1), Is.False, "below the list");
        Click(w, 2);
        Assert.That(picked, Is.EqualTo(new[] { first + 3 }));
        w.Scroll.MoveTo(99);
        Click(w, 10);
        Assert.That(picked[^1], Is.EqualTo(20), "the last quest is reached");
        Assert.That(w.HitTest(425, 52 + 25 + 319 + 10).Part, Is.EqualTo(QuestPostPart.ScrollDown));
        w.SetRows(Quests(4));
        Assert.That((w.Scroll.First, w.Scroll.Last, w.Selected, w.StateOf(new(QuestPostPart.ScrollDown))), Is.EqualTo((0, 0, -1, "disabled")));
    }

    [Test]
    public void ForFingersTheRowsAreHighAndEveryQuestIsReached()
    {
        var (w, picked) = New(8);
        w.Fingers = true;
        Assert.That((w.ShownRows, w.Scroll.Last), Is.EqualTo((6, 2)));
        var last = w.RowBox(w.ShownRows - 1);
        Assert.That(last.Y + last.H, Is.LessThan(434), "the line under the list");
        Assert.That(last.H, Is.EqualTo(60));
        w.Wheel(100, 100, -2);
        Click(w, 5);
        Assert.That(picked, Is.EqualTo(new[] { 8 }));
        Assert.That(w.HitTest(425, 200).Part, Is.Not.EqualTo(QuestPostPart.ScrollTrack), "no bar for fingers");
        int closed = 0;
        w.CloseAsked = () => closed++;
        Click(w, 452, 49);
        Assert.That(closed, Is.EqualTo(1), "the whole corner closes");
        w.Fingers = false;
        Assert.That((w.ShownRows, w.Scroll.First), Is.EqualTo((11, 0)));
    }

    [Test]
    public void NothingIsDrawnAgainWhileNothingChanges()
    {
        var (w, _) = New(3);
        int asked = 0;
        w.Changed = () => asked++;
        w.Drawn();
        var (x, y) = Of(w, 1);
        w.MouseMove(x, y);
        Assert.That((asked, w.Dirty, w.RowsChanged), Is.EqualTo((1, true, false)), "only the light");
        w.Drawn();
        for (int i = 0; i < 10; i++) { w.MouseMove(x + i, y); w.Advance(0.1); }
        Assert.That((asked, w.Dirty), Is.EqualTo((1, false)));
    }

    // ---- with the controller

    static readonly PerDataSet<PackSet> data = new();
    static PackSet Packs => data.Value ??= TestData.Packs(DataSets.Dir());
    static readonly Dictionary<int, int> Types = new() { [1] = 1, [2] = 0, [3] = 2, [4] = 0, [5] = 4 };

    static QuestPostBoxDialogController Controller(List<int> quests) => new()
    {
        PostboxQuests = () => quests, QuestType = q => Types.GetValueOrDefault(q, 11), QuestTitle = q => "quest " + q,
        QuestLevel = q => 10 * q, UsesPostbox = Types.ContainsKey,
    };

    static QuestPostHost Load(QuestPostBoxDialogController c)
    {
        var shell = new QuestPostHost(c);
        var p = shell.Player;
        (p.StageW, p.StageH) = (1920, 1080);
        var h = new UiHost(p, c, new UiModel(GameTables.Shared(Packs, "en")) { HasLocalPlayer = true });
        Assert.That(h.Load(), Is.True);
        for (int i = 0; i < 10; i++) p.Tick();
        c.Layout(p.StageW, p.StageH);
        return shell;
    }

    static void Run(QuestPostHost shell, double seconds) { for (double t = 0; t < seconds; t += 1 / 60.0) shell.Advance(1 / 60.0); }

    [Test]
    [GameData]
    public void ItListsThePostboxAndAPickedQuestThatStartsClosesIt()
    {
        var c = Controller([1, 2, 3, 4, 5]);
        var picked = new List<int>();
        c.PostSelected += picked.Add;
        var shell = Load(c);
        Run(shell, 0.6);
        Assert.That((shell.Entity.x, shell.Entity.y), Is.EqualTo((733d, 305d)).Within(1), "measured on the movie at 1920x1080");
        Assert.That(shell.Window.Rows.Select(r => (r.Quest, r.Icon)), Is.EqualTo(new[] { (4, "epic"), (2, "epic"), (3, "event"), (1, "world"), (5, "world") }));
        Assert.That(shell.Window.Rows[0].Level, Does.Contain("40"));
        var row = shell.Window.RowBox(2);
        var (x, y) = shell.Entity.LocalToGlobal(row.X + 50, row.Y + 10);
        shell.Player.Click(x, y);
        Assert.That(picked, Is.EqualTo(new[] { 3 }));
        c.OnQuestStarted(99);
        Run(shell, 0.6);
        Assert.That(c.IsClosed, Is.False, "not a postbox quest");
        c.OnQuestStarted(3);
        Run(shell, 0.6);
        Assert.That(c.IsClosed, Is.True);
    }

    [Test]
    [GameData]
    public void ItsBarMovesItAndAPhoneKeepsItInPlace([Values] bool fingers)
    {
        var shell = Load(Controller([1, 2]));
        Run(shell, 0.6);
        shell.Window.Fingers = fingers;
        var (was, p) = ((shell.Entity.x, shell.Entity.y), shell.Player);
        var (x, y) = shell.Entity.LocalToGlobal(200, 20);
        Assert.That(shell.Window.HitTest(200, 20).Part, Is.EqualTo(QuestPostPart.Bar));
        p.MouseMove(x, y);
        p.MouseButton(true);
        p.MouseMove(x + 60, y + 40);
        p.Tick();
        p.MouseButton(false);
        Assert.That((shell.Entity.x, shell.Entity.y), Is.EqualTo(fingers ? was : (was.x + 60, was.y + 40)));
    }

    [Test]
    [GameData]
    public void ThePadReachesEveryRowAndTheCloseButton()
    {
        var shell = Load(Controller([1, 2, 3, 4, 5]));
        Run(shell, 0.6);
        var focus = PadWalk.On(shell);
        PadWalk.ReachesAll(focus);
        PadWalk.CostsNothing(focus);
        Assert.That(((Ms2.Ui.Pad.IPadWindow)shell).FirstPlace.Kind, Is.EqualTo((int)QuestPostPart.Row));
    }
}
