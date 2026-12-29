using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The instrument: its keys with the mouse and with several fingers at once, no note that goes on, and the scores.</summary>
sealed class InstrumentCase : TableCase
{
    public override IEnumerable<int> Labelled => [(int)InstrumentSpot.Play, (int)InstrumentSpot.Stop];
    public override string MovieField => "instrumentMovie";
    public override string ControllerField => "instrumentDialog";
    public override Type Page => typeof(PhoneInstrumentWindow);
    PlayInstrumentDialogController C => (PlayInstrumentDialogController)D.Controller;
    InstrumentStock stock;

    public override void Prepare()
    {
        stock = new InstrumentStock(Model.Tables, 12, D.Sent.Add);
        D.Check(stock.Scores.Count >= 5, "the data has scores: " + stock.Scores.Count);
    }

    public override void Open() => D.Call("ShowInstrument", stock.Window());

    void Put(int slot, int score) => C.OnCallback("onItemDragEnd", [slot + 1, (InstrumentStock.First + score).ToString()]);
    void Tab(int tab)
    {
        // the movie's own tab bar turns its page
        if (D.Window == null && D.Page == null) { var h = D.Movie.Host; h.Set(h.Child("m_tab"), "selectedIndex", tab); h.Invoke(h.Entity, "onSelectTab", [(double)tab]); }
        else C.OnCallback("onSelectTab", [tab]);
    }

    /// <summary>The notes that sound after all that was sent.</summary>
    List<int> Sounding()
    {
        var on = new List<int>();
        foreach (var p in D.Sent)
        {
            var w = new Maple2.PacketLib.Tools.ByteWriter();
            ((Ms2.Net.Wire.IOutPacket)p).Write(w);
            var b = w.ToArray();
            if (b.Length != 5) continue;        // the start of the play has the instrument's number
            int note = b[2];
            if ((b[1] & 0xf0) == 0x90) on.Add(note); else on.Remove(note);
        }
        return on;
    }
    void Sounds(string what, params int[] keys)
    {
        var want = keys.Select(C.NoteOf).Order().ToArray();
        var now = Sounding().Order().ToArray();
        D.Check(now.SequenceEqual(want), $"{what}: sounds {string.Join(' ', now)}, not {string.Join(' ', want)}");
    }

    public override async Task Pictures()
    {
        await D.Look("keys");
        Tab(1);
        await D.Seconds(0.8);
        await D.Look("empty");
        Put(0, 0); Put(1, 1);
        await D.Seconds(0.8);
        await D.Look("two");
        Tab(0);
        await D.Seconds(0.8);
        await D.Look("keys-again");
    }

    /// <summary>Holds a key and lets the button go beside the window.</summary>
    async Task Off()
    {
        await D.Over(Convert.ToInt32(InstrumentSpot.White), 6);
        D.Button(true);
        await D.Frames(2);
        await D.Move(D.At(-60, 200));
        D.Button(false);
        await D.Frames(2);
    }

    static void Finger(int finger, Vector2 at, bool down) => Input.ParseInputEvent(new InputEventScreenTouch { Index = finger, Position = at, Pressed = down });
    static void Slide(int finger, Vector2 at) => Input.ParseInputEvent(new InputEventScreenDrag { Index = finger, Position = at });

    /// <summary>Several fingers, one that slides, and what ends all notes.</summary>
    async Task Chords(Func<int, Vector2> key, Func<Task> fold)
    {
        D.Sent.Clear();
        Finger(0, key(1), true); Finger(1, key(5), true); Finger(2, key(8), true);
        await D.Seconds(0.3);
        Sounds("three fingers", 1, 5, 8);
        await D.Look("chord", measure: false, aside: false);
        Slide(1, key(4));
        await D.Frames(3);
        Sounds("one of them slides", 1, 4, 8);
        Finger(0, key(1), false);
        await D.Frames(3);
        Sounds("one lets go", 4, 8);
        C.OnCallback("onOctave", [1]);
        Finger(1, key(4), false); Finger(2, key(8), false);
        await D.Frames(3);
        Sounds("the others let go in another octave");
        C.OnCallback("onOctave", [-1]);

        Finger(0, key(10), true); Finger(1, key(12), true);
        await D.Frames(3);
        D.Hud.Notification((int)Node.NotificationApplicationFocusOut);
        await D.Frames(3);
        Sounds("the lost focus ends them");
        Slide(0, key(13));
        await D.Frames(3);
        Sounds("a finger from before the lost focus plays no more");
        Finger(0, key(13), false); Finger(1, key(12), false);
        D.Hud.Notification((int)Node.NotificationApplicationFocusIn);
        await D.Frames(3);

        Finger(0, key(10), true);
        await D.Frames(3);
        await fold();
        Sounds("folding ends them");
        Finger(0, key(10), false);
        await D.Seconds(0.3);
        await D.Look("folded", measure: false);
    }

    async Task Plays(Func<Task> play, Func<Task> stop)
    {
        D.Sent.Clear();
        await play();
        D.Once<PlayInstrumentRequest>("two presses ask once");
        D.Check(C.Mode == 2, "it waits for the server");
        stock.Plays(C, 95);
        stock.Now += 12000;
        await D.Seconds(0.5);
        await D.Look("plays");
        await stop();
        stock.Ends(C);
        await D.Seconds(0.3);
        D.Check(C.Mode == 1, "it is over");
        D.Sent.Clear();
    }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (PlayInstrumentWindow)window;
        Vector2 Key(int key) { var (x, y) = PlayInstrumentWindow.KeyAt(key); return D.At(x + 13, y + (PlayInstrumentView.Black(key) ? 60 : 180)); }
        D.Sent.Clear();
        await D.Click(InstrumentSpot.White, 3);
        D.Check(D.Sent.Count >= 2, "a click plays a note");
        Sounds("and ends it");
        await Off();
        Sounds("a key that the mouse left with its button down");
        await Chords(Key, () => D.Click(InstrumentSpot.Fold));
        await D.Click(InstrumentSpot.Fold);
        await D.Click(InstrumentSpot.Upper);
        D.Check(C.Octave == 5, "the octave goes up");
        await D.Click(InstrumentSpot.Lower);
        await D.Click(InstrumentSpot.Tab, 1);
        D.Check(w.View.Tab == PlayInstrumentView.ScorePage, "the second page");
        Put(0, 0); Put(1, 1); Put(2, 2);
        await D.Seconds(0.3);
        await D.Look("three");
        await D.Click(InstrumentSpot.Slot, 2, button: MouseButton.Right);
        D.Check(w.View.Score(2) == null, "the right button takes a score out");
        await D.Click(InstrumentSpot.Kind, 1);
        D.Check(w.View.Count == 1, "an ensemble has one score");
        await D.Look("ensemble");
        await D.Click(InstrumentSpot.Kind, 0);
        await Plays(() => D.Click(InstrumentSpot.Play, 0, 2), () => D.Click(InstrumentSpot.Stop));
        await D.Click(InstrumentSpot.Tab, 0);
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneInstrumentWindow)page;
        Vector2 Key(int key) { var b = w.KeyBox(key); return new(b.X + b.W / 2, b.Y + b.H * 0.8f); }
        await Chords(Key, () => D.Tap(w.Bar, "fold"));
        await D.Tap(w.Strip, "unfold");
        await D.Tap(w.Bar, "octave up");
        D.Check(C.Octave == 5, "the octave goes up");
        await D.Tap(w.Bar, "octave down");
        await D.Tap(w.Bar, "page 1");
        await D.Seconds(0.3);
        await D.Look("no-score");
        await D.Tap(w.Bag, "bag 1");
        await D.Tap(w.Bag, "bag 2");
        D.Check(w.View.Score(0) != null && w.View.Score(1) != null, "a tap in the bag puts a score in");
        await D.Look("scores");
        await D.Tap(w.Scores, "slot 1");
        D.Check(w.View.Score(1) == null, "a tap takes it out");
        await Plays(() => D.Tap(w.Play, "play", 2), () => D.Tap(w.Play, "stop"));
        await D.Tap(w.Bar, "page 0");
    }
}
