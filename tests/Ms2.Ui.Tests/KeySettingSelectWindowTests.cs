using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.World;
using Ms2.Tests;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The control presets drawn by the engine, beside the movie's window on both data sets.</summary>
[DataFixture]
public class KeySettingSelectWindowTests
{
    sealed class Bench
    {
        public readonly UiModel Model;
        public readonly KeySettingSelectController C = new();
        public readonly KeySettingSelectWindowHost Host;
        public readonly List<bool> Modes = new();
        public int Sent;

        public Bench(bool locked = false)
        {
            var packs = TestData.Packs(DataSets.Dir());
            Model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true, Keys = new KeyTable(packs, "en") { Locked = locked } };
            Model.Keys.KeysSentToServer += _ => Sent++;
            C.ModeSelected += Modes.Add;
            Host = new KeySettingSelectWindowHost(C);
            (Host.Player.StageW, Host.Player.StageH) = (1920, 1080);
            Assert.That(new UiHost(Host.Player, C, Model).Load(), Is.True);
            Settle();
        }

        public KeySettingSelectWindow W => Host.Window;
        public void Settle() { for (int i = 0; i < 10; i++) Host.Advance(0.05); W.TakeDirty(); }
        public void Press(int i) { var (x, y) = Middle(i); W.MouseDown(x, y); W.MouseUp(x, y); }
        public string States => W.StateOf(0) + " " + W.StateOf(1) + " " + (W.Lit(0) ? 1 : 0) + (W.Lit(1) ? 1 : 0);
    }

    static (double X, double Y) Middle(int i) => (KeySettingSelectWindow.ButtonBox(i).X + 100, KeySettingSelectWindow.ButtonBox(i).Y + 40);

    /// <summary>The movie's places are the measure for ours except that our window stands in the middle, and which picture each has under the mouse.</summary>
    [Test, GameData]
    public void ThePlacesAndPicturesAreTheMovies()
    {
        var c = new KeySettingSelectController();
        var (rt, p) = TestData.Movies(TestData.Packs(DataSets.Dir())).Open(c.Movie, r => r.Budget = 20_000_000);
        (p.StageW, p.StageH) = (1920, 1080);
        double now = 0;
        p.Clock = () => now;
        void Run() { for (int i = 0; i < 40; i++) { now += 1000.0 / 60; p.Tick(); } }
        var h = new UiHost(p, c, new Bench().Model);
        Assert.That(h.Load(), Is.True, string.Join("; ", rt.Errors));
        Run();
        double N(object o, string name) => Rt.ToNumber(h.Get(o, name));
        var ours = new Bench();
        var e = h.Entity;
        Assert.That((N(ours.Host.Entity, "x"), N(ours.Host.Entity, "y")), Is.EqualTo(((1920 - KeySettingSelectWindow.Width) / 2, (1080 - KeySettingSelectWindow.Height) / 2)), "the middle of the stage");
        for (int i = 0; i < 2; i++)
        {
            var column = KeySettingSelectWindow.ColumnBox(i);
            object bg = h.Child("m_bg" + (i + 1)), button = h.Child("m_button" + (i + 1));
            Assert.That((N(bg, "x"), N(bg, "y")), Is.EqualTo((column.X, column.Y)));
            Assert.That((N(button, "x"), N(button, "y")), Is.EqualTo((KeySettingSelectWindow.ButtonBox(i).X, KeySettingSelectWindow.ButtonBox(i).Y)));
        }
        string Label(string child, string under) => Rt.ToString(h.Get(h.Child(child), "currentLabel")) == under ? "1" : "0";
        // off a button through its column: the movie leaves a column lit when the mouse jumps from the button right out of it
        foreach (var (x, y) in new[] { (60.0, 200.0), Middle(0), (60.0, 200.0), (700.0, 300.0), Middle(1), (700.0, 300.0), (442.0, 300.0), (60.0, 20.0) })
        {
            p.MouseMove(N(e, "x") + x, N(e, "y") + y);
            Run();
            ours.W.MouseMove(x, y);
            string theirs = Rt.ToString(h.Get(h.Child("m_button1"), "currentLabel")) + " " + Rt.ToString(h.Get(h.Child("m_button2"), "currentLabel"))
                + " " + Label("m_bg1", "over") + Label("m_bg2", "over");
            Assert.That(ours.States, Is.EqualTo(theirs), $"the mouse at {x} {y}");
        }
    }

    [Test, GameData]
    public void AChoiceSendsTheKeysOnceAndCloses([Values(0, 1)] int preset)
    {
        var b = new Bench();
        b.Press(preset);
        b.Press(preset);       // while it goes away
        b.Press(1 - preset);
        Assert.That((b.Sent, b.Modes.Count, b.Modes[0]), Is.EqualTo((1, 1, preset == 1)));
        b.Settle();
        Assert.That(b.C.IsClosed, Is.True);
    }

    /// <summary>The global client's window stays behind the question for a game pad. The option "Original windows" may draw it anew there,
    /// with the same controller: the choice is made.</summary>
    [Test, GameData]
    public void AWindowDrawnAnewBehindThePadQuestionTakesNoSecondChoice()
    {
        var b = new Bench();
        b.Model.Features.Add(Feature.GamePad);
        Func<int, MessageBoxData, bool> answer = null;
        int boxes = 0;
        (b.C.AskGamepad, b.C.SearchPad, b.C.ShowBox) = (true, () => PadKinds.None, (_, _, a) => (boxes, answer) = (boxes + 1, a));
        b.Press(1);
        Assert.That((b.Sent, boxes, b.C.IsClosed), Is.EqualTo((1, 1, false)));
        var again = new KeySettingSelectWindowHost(b.C);
        (again.Player.StageW, again.Player.StageH) = (1920, 1080);
        Assert.That(new UiHost(again.Player, b.C, b.Model).Load(), Is.True);
        for (int i = 0; i < 10; i++) again.Advance(0.05);
        var (x, y) = Middle(0);
        again.Window.MouseDown(x, y);
        again.Window.MouseUp(x, y);
        for (int i = 0; i < 10; i++) again.Advance(0.05);
        Assert.That((b.Sent, b.Modes.Count, boxes, b.C.IsClosed), Is.EqualTo((1, 1, 1, false)));
        answer(0, null);
        for (int i = 0; i < 10; i++) again.Advance(0.05);
        Assert.That(b.C.IsClosed, Is.True);
    }

    [Test, GameData]
    public void OnlyAWholePressOnAButtonChooses()
    {
        var b = new Bench();
        var (x, y) = Middle(0);
        b.W.MouseDown(60, 200);
        b.W.MouseUp(60, 200);
        b.W.MouseDown(x, y);
        Assert.That(b.States, Is.EqualTo("down up 10"));
        b.W.MouseMove(x, y - 200);
        Assert.That(b.States, Is.EqualTo("down up 10"), "a held button stays down beside it");
        b.W.MouseUp(x, y - 200);
        b.W.MouseDown(60, 200);
        b.W.MouseUp(x, y);
        b.W.MouseDown(x, y);
        b.W.MouseUp(Middle(1).X, y);
        Assert.That((b.Sent, b.States), Is.EqualTo((0, "up over 01")));
    }

    [Test, GameData]
    public void LockedKeysChooseNothing()
    {
        var b = new Bench(locked: true);
        b.Press(0);
        Assert.That((b.Sent, b.States), Is.EqualTo((0, "disabled disabled 10")));
        Assert.That(PadWalk.Places(b.Host), Is.Empty);
        b.Settle();
        Assert.That(b.C.IsClosed, Is.False);
    }

    [Test, GameData]
    public void ThePadChoosesAPreset()
    {
        var b = new Bench();
        var f = PadWalk.On(b.Host);
        Assert.That(((KeySettingSelectPart)f.At.Kind, f.At.Index), Is.EqualTo((KeySettingSelectPart.Button, 0)));
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(f.StandOn((int)KeySettingSelectPart.Button, 1), Is.True);
        PadWalk.Rest(f);
        f.Act(PadAct.Confirm);
        Assert.That(b.Modes, Is.EqualTo(new[] { true }));
        Assert.That(b.Sent, Is.EqualTo(1));
    }

    [Test, GameData]
    public void TheTitleBarMovesTheWindow()
    {
        var b = new Bench();
        double X() => b.Host.Entity.x;
        double x = X(), y = b.Host.Entity.y;
        b.Host.Player.MouseMove(x + 200, y + 20);
        b.Host.Player.MouseButton(true);
        b.Host.Player.MouseMove(x + 150, y + 20);
        b.Host.Player.MouseButton(false);
        b.Settle();
        Assert.That(X(), Is.EqualTo(x - 50));
    }

    [Test, GameData]
    public void AtRestNothingIsDrawnAndNoMemoryIsUsed()
    {
        var b = new Bench();
        void Frames() { for (int i = 0; i < 200; i++) b.Host.Advance(0.016); }
        Frames();
        Assert.That(b.W.Dirty, Is.False);
        Assert.That(Alloc.Least(Frames), Is.Zero);
        b.W.MouseMove(60, 200);
        b.W.TakeDirty();
        b.W.MouseMove(70, 210);
        Assert.That(b.W.Dirty, Is.False, "the mouse still in the same column");
    }

    [Test, GameData]
    public void WithoutTheWindowTheControllerIsAsAfterAnUnload()
    {
        var b = new Bench();
        b.Host.Release();
        Assert.That(b.C.Native, Is.Null);
    }

    /// <summary>The bar moves the window, and nothing else does; it is let go once, also when the mouse is taken away.</summary>
    [Test, GameData]
    public void OnlyTheBarMovesTheWindow()
    {
        var b = new Bench();
        int drags = 0, drops = 0;
        b.W.WindowDrag += () => drags++;
        b.W.WindowDrop += () => drops++;
        var (x, y) = Middle(0);
        b.W.MouseDown(x, y);
        b.W.MouseGone();
        Assert.That((drags, drops), Is.EqualTo((0, 0)), "a button");
        b.W.MouseDown(60, 20);
        Assert.That((drags, drops), Is.EqualTo((1, 0)));
        b.W.MouseUp(60, 20);
        Assert.That((drags, drops), Is.EqualTo((1, 1)));
        b.W.MouseUp(60, 20);
        Assert.That((drags, drops), Is.EqualTo((1, 1)), "once");
        b.W.MouseDown(60, 20);
        b.W.MouseGone();
        Assert.That((drags, drops), Is.EqualTo((2, 2)));
    }

    /// <summary>The keys were locked between the press and the release: nothing is chosen or sent.</summary>
    [Test, GameData]
    public void KeysLockedUnderAHeldButtonAreNotChanged()
    {
        var b = new Bench();
        var (x, y) = Middle(1);
        b.W.MouseDown(x, y);
        b.W.Model.Enabled = false;
        b.W.MouseUp(x, y);
        Assert.That((b.Modes.Count, b.Sent), Is.EqualTo((0, 0)));
        b.W.MouseDown(x, y);
        Assert.That(b.W.Pressed.Part, Is.Not.EqualTo(KeySettingSelectPart.Button), "a locked button is not held");
    }
}
