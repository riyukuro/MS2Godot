using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using Ms2.Ui.Touch;
using Ms2Godot.Tests;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The instrument as the engine draws it for a mouse and as the page of a phone, over the real controller and manager (needs MS2_DATA).</summary>
[DataFixture]
public class PlayInstrumentWindowTests
{
    static readonly BoardLook[] Looks = { BoardLook.Desktop, BoardLook.Phone };
    static readonly PhoneScreen[] Screens = { PhonePartsTests.Phone, new(2400, 1080, 400, Left: 110), new(1280, 720, 267, Left: 60), new(1280, 720, 320) };

    sealed class Rig
    {
        public readonly List<PlayInstrumentRequest> Sent = new();
        public readonly InstrumentStock Stock;
        public readonly PlayInstrumentDialogController C;
        public readonly ProgressHand Hand;
        PlayInstrumentWindowHost pcHost;
        PhoneInstrumentHost pageHost;

        public Rig(BoardLook look, int scores = 5, PhoneScreen? on = null, double size = 1)
        {
            var model = ProgressData.Of.Model(50);
            Stock = new InstrumentStock(model.Tables, scores, p => Sent.Add((PlayInstrumentRequest)p));
            Assert.That(Stock.Scores, Has.Count.EqualTo(scores), "the data has scores");
            C = Stock.Window();
            Hand = new ProgressHand(C, model, look == BoardLook.Phone,
                () => { pageHost = null; return (pcHost = new PlayInstrumentWindowHost(C), pcHost.Window); },
                kit => { pcHost = null; var page = new PhoneInstrumentWindow(kit); C.Native = page.View; return (page, pageHost = new PhoneInstrumentHost(C, page)); }, on, size);
            Hand.Each = () => { if (!C.IsClosed) C.Update(); };
            Sent.Clear();
        }

        public PhoneInstrumentWindow Page => (PhoneInstrumentWindow)Hand.Page;
        public PlayInstrumentWindow Pc => (PlayInstrumentWindow)Hand.Pc;
        public PlayInstrumentView View => C.Native;
        public IFingerKeys Keys => (IFingerKeys)pcHost ?? pageHost;

        /// <summary>A place on the stage over a key.</summary>
        public (double X, double Y) Over(int key)
        {
            if (Page != null)
            {
                var b = Page.KeyBox(key);
                return (b.X + b.W / 2.0, b.Y + b.H * 0.8);
            }
            var (x, y) = PlayInstrumentWindow.KeyAt(key);
            return pcHost.Entity.LocalToGlobal(x + 13, y + (PlayInstrumentView.Black(key) ? 60 : 180));
        }
        public bool Finger(int finger, int key) { var (x, y) = Over(key); return Keys.FingerDown(finger, x, y); }
        public void Slide(int finger, int key) { var (x, y) = Over(key); Keys.FingerMove(finger, x, y); }

        /// <summary>The notes that sound after all that was sent.</summary>
        public int[] Sounding
        {
            get
            {
                var on = new List<int>();
                foreach (var p in Sent)
                    if (p.Mode == 1) { if ((p.Value & 0xf0) == 0x90) on.Add(p.Value >> 8 & 0xff); else on.Remove(p.Value >> 8 & 0xff); }
                return on.Order().ToArray();
            }
        }
        public int[] Notes(params int[] keys) => keys.Select(C.NoteOf).Order().ToArray();
        public int Plays => Sent.Count(p => p.Mode == 3);

        public void Tab(int tab) { if (Page != null) Hand.Tap("page " + tab); else Hand.Click(InstrumentSpot.Tab, tab); }
        public void Put(params int[] scores)
        {
            for (int i = 0; i < scores.Length; i++) C.OnCallback("onItemDragEnd", [i + 1, (InstrumentStock.First + scores[i]).ToString()]);
        }
        public void Press() { if (Page != null) Hand.Tap(View.Locked ? "stop" : "play"); else Hand.Click(View.Locked ? InstrumentSpot.Stop : InstrumentSpot.Play); }
        public void Fold(bool on) { if (Page != null) Hand.Tap(on ? "fold" : "unfold"); else Hand.Click(InstrumentSpot.Fold); }
    }

    [GameData]
    [Test]
    public void EachFingerHoldsItsKey([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        Assert.That(r.Finger(0, 1) && r.Finger(1, 5) && r.Finger(2, 8), Is.True);
        Assert.That(r.Sounding, Is.EqualTo(r.Notes(1, 5, 8)));
        Assert.That(r.View.Down(1) && r.View.Down(5) && r.View.Down(8), Is.True, "the held keys are drawn down");
        r.Slide(1, 4);
        Assert.That(r.Sounding, Is.EqualTo(r.Notes(1, 4, 8)), "a finger that slides plays the next key");
        r.Finger(3, 8);
        r.Keys.FingerUp(2);
        Assert.That(r.Sounding, Is.EqualTo(r.Notes(1, 4, 8)), "the other finger of the same key holds it");
        r.Keys.FingerUp(0); r.Keys.FingerUp(1); r.Keys.FingerUp(3);
        Assert.That((r.Sounding.Length, r.View.Held.Any), Is.EqualTo((0, false)));
    }

    /// <summary>Whatever ends the playing ends every note; a finger that is still down does not begin one again.</summary>
    [GameData]
    [Test]
    public void NoNoteGoesOn([ValueSource(nameof(Looks))] BoardLook look, [Values("focus", "fold", "page", "close", "switch")] string how)
    {
        var r = new Rig(look);
        r.Finger(0, 3); r.Finger(1, 10);
        r.C.OnCallback("onOctave", [1]);        // a note ends as the one it began
        Assert.That(r.Sounding, Has.Length.EqualTo(2));
        var keys = r.Keys;
        switch (how)
        {
            case "focus": r.C.ReleaseNotes(); break;
            case "fold": r.Fold(true); break;
            case "page": r.Tab(1); break;
            case "close": r.C.Close(); r.Hand.Run(1); break;
            case "switch": r.Hand.Switch(look != BoardLook.Phone); break;
        }
        Assert.That(r.Sounding, Is.Empty);
        if (how is "close" or "switch") return;
        keys.FingerUp(0); keys.FingerUp(1);
        Assert.That(r.Sounding, Is.Empty);
    }

    [GameData]
    [Test]
    public void TheMouseHoldsOneKey()
    {
        var r = new Rig(BoardLook.Desktop);
        var (x, y) = PlayInstrumentWindow.KeyAt(6);
        r.Pc.MouseDown(x + 20, y + 180);
        Assert.That(r.Sounding, Is.EqualTo(r.Notes(6)));
        r.Pc.MouseUp(-50, -50, false);
        Assert.That(r.Sounding, Is.Empty, "the button went up beside the window");
        r.Hand.Click(InstrumentSpot.Black, 2);
        Assert.That((r.Sounding.Length, r.Sent.Count(p => p.Mode == 0)), Is.EqualTo((0, 1)), "a click is a short note, and the play began once");
    }

    [GameData]
    [Test]
    public void ABlackKeyLiesOverTheWhiteOnes([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        for (int key = 1; key <= PlayInstrumentView.Keys; key++)
        {
            Assert.That(r.Finger(0, key), Is.True);
            Assert.That(r.Sounding, Is.EqualTo(r.Notes(key)), "key " + key);
            r.Keys.FingerUp(0);
        }
        Assert.That(Enumerable.Range(1, PlayInstrumentView.Keys).Count(PlayInstrumentView.Black), Is.EqualTo(10));
    }

    [GameData]
    [Test]
    public void APlayAsksOnceAndCanBeStopped([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        r.Tab(1);
        r.Press();
        Assert.That(r.Plays, Is.Zero, "no score lies in it");
        r.Put(0, 1);
        r.Press();
        r.View.Play(); r.View.Play();
        Assert.That((r.Plays, r.C.Mode, r.View.Locked), Is.EqualTo((1, 2, true)));
        r.View.TakeOut(0); r.View.PickKind(1); r.View.PickTab(0);
        Assert.That((r.View.Score(0) != null, r.View.Kind, r.View.Tab), Is.EqualTo((true, 0, 1)), "nothing changes under a play that is asked for");
        r.Stock.Plays(r.C, 90);
        r.Stock.Now += 1000;
        r.Hand.Run(0.2);
        Assert.That((r.View.Playing, r.View.TimeText.Length > 0), Is.EqualTo((0, true)));
        r.Hand.Run(1);      // a second tap at once does not stop what the first one began
        r.Press();
        r.Stock.Ends(r.C);
        Assert.That((r.C.Mode, r.View.Locked, r.View.Playing, r.Plays), Is.EqualTo((1, false, -1, 1)));
    }

    [GameData]
    [Test]
    public void TheNextScorePlaysOnUntilTheLastEnds([ValueSource(nameof(Looks))] BoardLook look)
    {
        var rig = new Rig(look);
        rig.Tab(1);
        rig.Put(1, 2);
        rig.Press();
        Assert.That(rig.C.Mode, Is.EqualTo(2), "asked");
        rig.Stock.Plays(rig.C, 95);
        rig.Stock.Ends(rig.C);
        Assert.That((rig.C.Mode, rig.C.Current), Is.EqualTo((2, 1)), "the next one is asked for");
        rig.Stock.Plays(rig.C, 95);
        Assert.That(rig.C.Mode, Is.EqualTo(3), "it plays");
        rig.Stock.Ends(rig.C);
        Assert.That((rig.C.Mode, rig.C.Current, rig.View.Locked), Is.EqualTo((1, 0, false)), "none is left");
    }

    [GameData]
    [Test]
    public void ItClosesWhileItWaits([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        r.Tab(1);
        r.Put(0);
        r.Press();
        for (int i = 0; i < 3 && !r.C.IsClosed; i++) { r.C.EscapeKey(); r.Hand.Run(1); }
        Assert.That((r.C.IsClosed, r.Plays), Is.EqualTo((true, 1)));
    }

    /// <summary>The switch of the options and of the screen: the page, the scores, the octave and what plays stay.</summary>
    [GameData]
    [Test]
    public void TheOtherFormKeepsWhatPlays([ValueSource(nameof(Looks))] BoardLook look)
    {
        var r = new Rig(look);
        r.C.OnCallback("onOctave", [1]);
        r.Tab(1);
        r.Put(0, 2);
        r.Press();
        r.Stock.Plays(r.C, 90);
        r.Hand.Switch(look != BoardLook.Phone);
        r.Hand.Run(0.2);
        Assert.That((r.View.Tab, r.View.Octave, r.View.Score(0)?.Uid, r.View.Score(1)?.Uid), Is.EqualTo((1, 5, (long?)InstrumentStock.First, (long?)InstrumentStock.First + 2)));
        Assert.That((r.C.Mode, r.View.Playing, r.Plays), Is.EqualTo((3, 0, 1)));
        r.View.Stop();
        r.Stock.Ends(r.C);
        Assert.That((r.View.Locked, r.Plays), Is.EqualTo((false, 1)));
    }

    [GameData]
    [Test]
    public void ATapInTheBagPutsAScoreInAndTakesItOut()
    {
        var r = new Rig(BoardLook.Phone);
        r.Tab(1);
        r.Sent.Clear();
        r.Hand.Tap("bag 3");
        r.Hand.Run(0.5);
        Assert.That(r.View.Score(0)?.Uid, Is.EqualTo(InstrumentStock.First + 3));
        r.Hand.Tap("bag 1");
        r.Hand.Run(0.5);
        Assert.That(r.View.Score(1)?.Uid, Is.EqualTo(InstrumentStock.First + 1), "the next free slot");
        r.Hand.Tap("bag 3");
        Assert.That(r.View.Score(0), Is.Null, "a second tap takes it out");
        Assert.That(r.Sent, Is.Empty);
    }

    [GameData]
    [Test]
    public void TheRightButtonTakesAScoreOut()
    {
        var r = new Rig(BoardLook.Desktop);
        r.Tab(1);
        r.Put(0, 1);
        var p = r.Pc.PlaceOf(new((int)InstrumentSpot.Slot, 1)).Value;
        r.Pc.RightDown(p.X + 20, p.Y + 20);
        r.Pc.RightUp(p.X + 20, p.Y + 20);
        Assert.That((r.View.Score(0) != null, r.View.Score(1)), Is.EqualTo((true, (InstrumentScore)null)));
    }

    [GameData]
    [Test]
    public void ThePhonePageFits([ValueSource(nameof(Screens))] PhoneScreen on, [Values(1, 1.5, 2)] double size)
    {
        var r = new Rig(BoardLook.Phone, 5, on, size);
        r.Hand.PartsFit("the keys");
        for (int key = 1; key < PlayInstrumentView.Keys; key++) Assert.That(r.Page.Keyboard.Box.Has(r.Page.KeyBox(key)), Is.True, "key " + key);
        r.Tab(1);
        r.Hand.PartsFit("no score");
        r.Put(0, 1, 2);
        r.Hand.PartsFit("three");
        r.Press();
        r.Stock.Plays(r.C, 90);
        r.Hand.Run(0.2);
        r.Hand.PartsFit("plays");
        r.Hand.Tap("fold");
        r.Hand.PartsFit("folded");
        Assert.That(r.Page.Strip.Box.H, Is.LessThan(r.Page.M.Screen.Height / 3), "the folded page leaves the field in view");
    }

    [GameData]
    [Test]
    public void APadReachesEverythingAndStrikesTheKeys()
    {
        var r = new Rig(BoardLook.Desktop);
        var f = r.Hand.PadReachesAll();
        Assert.That(f.StandOn((int)InstrumentSpot.White, 5), Is.True);
        f.Act(PadAct.Confirm);
        Assert.That(r.Sounding, Is.EqualTo(r.Notes(5)));
        r.Hand.Run(0.5);
        Assert.That(r.Sounding, Is.Empty, "a struck key ends by itself");
        int Begun() => r.Sent.Count(p => p.Mode == 1 && (p.Value & 0xf0) == 0x90);
        int before = Begun();
        f.Act(PadAct.Confirm);
        r.Hand.Run(0.1);
        f.Act(PadAct.Confirm);
        Assert.That(Begun() - before, Is.EqualTo(2), "struck again before it ended: a second note");
        r.Hand.Run(0.5);
        Assert.That(r.Sounding, Is.Empty);
        r.Tab(1);
        r.Put(0, 1, 2);
        r.Hand.PadReachesAll();
    }

    [GameData]
    [Test]
    public void ItRestsForNothing([ValueSource(nameof(Looks))] BoardLook look, [Values(0, 1)] int tab)
    {
        var r = new Rig(look);
        if (tab == 1) { r.Tab(1); r.Put(0, 1); }
        r.Hand.RestsForNothing();
    }

    [GameData]
    [Test]
    public void ASmallStageShowsTheWholeWindow()
    {
        var r = new Rig(BoardLook.Desktop);
        r.Hand.StaysWhole(0, () => r.View.Fit, InstrumentSpot.Close);
    }
}
