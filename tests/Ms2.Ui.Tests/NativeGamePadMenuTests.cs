using Ms2.Avm2.Flash;
using Ms2.Formats;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The pad's menu bar drawn without its movie: what the controller hands it, where the cursor goes, where the entries stand.</summary>
[DataFixture]
public class NativeGamePadMenuTests
{
    sealed class Rig
    {
        public GamePadMenuController C;
        public Player P;
        public long Now = 1000;
        public readonly List<string> Asked = [];
        public NativeGamePadMenu N => C.Native;
        public void Go(int frames) { for (int i = 0; i < frames; i++) { Now += 17; C.Tick(Now); N?.Step(); } }
    }

    static Rig New(bool events = false, double w = 1920, double h = 1080, bool movie = false)
    {
        var model = HudTests.Model();
        var g = new Rig();
        g.C = new GamePadMenuController
        {
            Table = GameMenuTable.Load(TestData.Packs(DataSets.Dir()), model.IsFeatureEnabled), EnabledBy = _ => true, FilterPasses = _ => events, Clock = () => g.Now,
        };
        // the movie writes an empty line for an entry that has no definition with these features; the drawn bar leaves it out
        foreach (var top in g.C.Table.TopItems(GamePadMenuController.MenuSet)) top.Children.RemoveAll(k => g.C.Table.Find(k.Id) == null);
        g.C.MenuAction += d => g.Asked.Add(d.Name);
        g.C.ToggleDialog += id => g.Asked.Add("dialog " + id);
        if (movie) { HudTests.Load(g.C, model); return g; }
        NativeGamePadMenu.NewHost(g.C);
        g.P = g.C.PartHost.Player;
        (g.P.StageW, g.P.StageH) = (w, h);
        Assert.That(new UiHost(g.P, g.C, model).Load(), Is.True);
        g.C.LayoutAndClear(w, h);
        return g;
    }

    [Test, GameData]
    public void TheGroupsComeOneByOneAndTheLastRowOfTheFirstIsChosen()
    {
        var g = New();
        int all = g.C.PendingMenus.Count;
        Assert.That((g.N.Count, g.N.Groups.Count, g.N.Open), Is.EqualTo((all, 0, (NativeGamePadMenu.Group)null)));
        for (int i = 1; i <= all; i++)
        {
            g.Now += GamePadMenuController.MoveMs;
            g.C.Tick(g.Now);
            Assert.That(g.N.Groups, Has.Count.EqualTo(i));
        }
        Assert.That(g.N.Open, Is.SameAs(g.N.Groups[0]));
        Assert.That(g.N.Current, Is.EqualTo(g.N.Open.Rows[^1].Name));
        Assert.That(g.N.Groups.Select(o => o.Rows.Length), Is.EqualTo(g.C.Pages.Values));
    }

    [Test, GameData]
    public void TheEntriesNameTheirKeysOnlyWhileAKeyboardIsInUse()
    {
        bool keys = true;
        var g = New();
        g.C.NamesKeys = () => keys;
        g.Go(60);
        var rows = g.N.Groups.SelectMany(o => o.Rows).ToList();
        var bound = rows.Where(r => r.Key.Length > 0).ToList();
        Assert.That(bound, Is.Not.Empty);
        Assert.That(bound.Select(g.N.WordsOf), Is.EqualTo(bound.Select(r => $"{r.Caption} [{r.Key}]")));
        g.N.TakeAnew();
        keys = false;
        g.Go(1);
        Assert.That(rows.Select(g.N.WordsOf), Is.EqualTo(rows.Select(r => r.Caption)));
        Assert.That(g.N.TakeAnew(), Is.True);
        g.Go(1);
        Assert.That(g.N.TakeAnew(), Is.False);
    }

    /// <summary>Both forms stand at the same place after every key, but where the client's cursor is on no row.</summary>
    [Test, GameData]
    public void TheCursorGoesAsInTheMovie()
    {
        Rig drawn = New(), movie = New(movie: true);
        foreach (var g in new[] { drawn, movie }) g.Go(60);
        var random = new Random(7);
        for (int i = 0; i < 300; i++)
        {
            int key = random.Next(GamePadKeys.DpadUp, GamePadKeys.DpadRight + 1);
            drawn.C.MoveCursor(key);
            movie.C.MoveCursor(key);
            if (movie.C.Item < 0) movie.C.MoveCursor(GamePadKeys.DpadUp);
            Assert.That((drawn.C.Page, drawn.C.Item), Is.EqualTo((movie.C.Page, movie.C.Item)), $"key {i}");
            Assert.That(drawn.N.Open.Rows.Count(r => r.Chosen), Is.EqualTo(1));
            Assert.That(drawn.N.Open.Rows[drawn.C.Item].Chosen, Is.True);
        }
    }

    [Test, GameData]
    public void TheConfirmKeyRunsTheEntryOnceAndCloses()
    {
        var g = New();
        g.C.Model.Keys = new KeyTable(TestData.Packs(DataSets.Dir()), "en");
        Assert.That(g.C.KeyPressed(0x39), Is.True, "taken while the groups come");
        Assert.That((g.Asked.Count, g.C.IsClosed), Is.EqualTo((0, false)));
        g.Go(60);
        g.C.SetMenuEnable(g.C.Table.FindByName(g.N.Current).Id, 0);
        g.C.KeyPressed(0x39);
        Assert.That((g.Asked.Count, g.C.IsClosed), Is.EqualTo((0, false)), "an entry that is off does nothing");
        g.C.KeyPressed(GamePadKeys.DpadUp);
        Assert.That(g.C.KeyPressed(0x39), Is.True);
        Assert.That(g.C.KeyPressed(0x39), Is.False, "it is closed");
        Assert.That((g.Asked.Count, g.C.IsClosed), Is.EqualTo((1, true)));
    }

    /// <summary>The guide switches an entry off before the bar comes, while it stands and when its group has not come yet.</summary>
    [Test, GameData]
    public void AnEntryIsSwitchedOffAndOn()
    {
        var g = New();
        var last = g.C.Table.TopItems(GamePadMenuController.MenuSet)[^1].Children[0];
        g.C.SetMenuEnable(last.Id, 0);
        g.Go(60);
        string name = g.C.Table.Find(last.Id).Name;
        Assert.That(g.N.Groups[^1].Rows.Any(r => r.Name == name), Is.False, "as in the movie: what is off when the bar is built is not in it");
        var row = g.N.Groups[0].Rows[0];
        int id = g.C.Table.FindByName(row.Name).Id;
        g.C.SetMenuEnable(id, 0);
        Assert.That((row.Enabled, row.Look), Is.EqualTo((false, "disabled")));
        g.C.SetMenuEnable(id, 1);
        Assert.That((row.Enabled, row.Look), Is.EqualTo((true, "up")));
    }

    [Test, GameData]
    public void AGroupWithoutEntriesIsPassedAndAsksNothing()
    {
        var g = New();
        var second = g.C.Table.TopItems(GamePadMenuController.MenuSet).Where(t => g.C.Table.Find(t.Id) != null).ElementAt(1);
        foreach (var entry in second.Children) g.C.SetMenuEnable(entry.Id, 0);
        g.C.Model.Keys = new KeyTable(TestData.Packs(DataSets.Dir()), "en");
        g.Go(60);
        g.C.MoveCursor(GamePadKeys.DpadRight);
        Assert.That((g.N.Open.Rows.Length, g.N.Current), Is.EqualTo((0, (string)null)));
        foreach (int key in new[] { GamePadKeys.DpadUp, GamePadKeys.DpadDown, 0x39 }) g.C.KeyPressed(key);
        Assert.That((g.C.Page, g.Asked.Count, g.C.IsClosed), Is.EqualTo((1, 0, false)));
        g.C.MoveCursor(GamePadKeys.DpadRight);
        Assert.That(g.N.Current, Is.Not.Null);
    }

    /// <summary>Every entry of every list is on the screen, whatever its size and shape, and at rest nothing runs.</summary>
    [Test, GameData]
    public void EveryEntryIsOnTheScreen([Values(1, 1.8, 2.8)] double unit, [Values(1280, 1840, 3840)] int w)
    {
        var g = New(events: true, w: w * unit, h: (w == 3840 ? 2160 : w == 1840 ? 1034 : 720) * (unit > 1 ? unit * .8 : 1));
        g.N.Unit = unit;
        g.Go(200);
        for (int page = 0; page < g.N.Groups.Count; page++)
        {
            var boxes = Enumerable.Range(0, g.N.Open.Rows.Length).Select(i => g.N.Box(new(page, i))).ToList();
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i];
                Assert.That(b.X >= 0 && b.Y >= 0 && b.X + b.W <= g.N.Stage.W && b.Y + b.H <= g.N.Stage.H, $"{g.N.Open.Name} {i} {b} on {g.N.Stage}");
                Assert.That(boxes.Skip(i + 1).All(o => b.X + b.W <= o.X + .01 || o.X + o.W <= b.X + .01 || b.Y + b.H <= o.Y + .01 || o.Y + o.H <= b.Y + .01), $"{g.N.Open.Name} {i}");
            }
            // the last one is the lowest at the right: the cursor begins there
            Assert.That(boxes[^1].X + boxes[^1].Y, Is.EqualTo(boxes.Max(b => b.X) + boxes.Max(b => b.Y)).Within(.01));
            g.C.MoveCursor(GamePadKeys.DpadRight);
            g.Go(80);
        }
        g.N.Drawn();
        g.Go(30);
        Assert.That(g.N.Dirty, Is.False);
    }

    [Test, GameData]
    public void AFingerTapsWhatTheMousePasses()
    {
        var g = New();
        g.Go(120);
        void Click(int group, int row) { var b = g.N.Box(new(group, row)); var (x, y) = g.N.Root.LocalToGlobal(b.X + b.W / 2, b.Y + b.H / 2); g.P.Click(x, y); }
        Click(2, -1);
        Click(0, 0);
        Assert.That((g.C.Page, g.Asked.Count), Is.EqualTo((0, 0)), "a mouse goes through it");
        g.N.Fingers = true;
        Click(2, -1);
        Assert.That((g.C.Page, g.C.Item, g.Asked.Count), Is.EqualTo((2, g.N.Groups[2].Rows.Length - 1, 0)));
        g.Go(30);
        Click(2, 0);
        Assert.That((g.Asked.Count, g.C.IsClosed), Is.EqualTo((1, true)));
    }
}
