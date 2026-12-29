using System.Globalization;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>
/// The instrument laid out for fingers, in the lower part of the screen, so that the player and the others are seen over it: the two octaves
/// over its whole width, or the scores with the ones of the bag beside them. Folded it is a strip that says what plays. What it shows and
/// what its parts do are the desktop window's (<see cref="PlayInstrumentView"/>).
/// </summary>
public sealed class PhoneInstrumentWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2300;
    const int High = 800, StripWidth = 1500;
    const double KeyMm = 7, BlackShare = 0.64, BlackHigh = 0.6;
    const string OctaveKey = "$s_ms2godot_instrument_octave", EmptyBagKey = "$s_ms2godot_instrument_no_scores";
    const string Keys = "uiplayinstrumentdialog#playInstrument_btn_mkey_";
    static string KeyPicture(bool black, bool down) => Keys + (black ? "b" : "w") + (down ? "@down:all" : "@up:all");
    public static readonly string[] Pictures = [KeyPicture(false, false), KeyPicture(false, true), KeyPicture(true, false), KeyPicture(true, true)];

    public PlayInstrumentView View { get; } = new() { HasBag = true };
    public override WindowView Shown => View;
    public PhoneArea Keyboard { get; }
    public PhoneArea Play { get; }
    public PhoneArea Scores { get; }
    public PhoneArea Bag { get; }
    /// <summary>What is there of the folded window.</summary>
    public PhoneArea Strip { get; }

    /// <summary>The top of the window: higher on a small screen, where three scores one over the other would be too low for a finger.</summary>
    static int TopOf(PhoneMetrics m)
    {
        int slots = PlayInstrumentView.Slots, scores = slots * m.Tap + (slots + 1) * m.Gap, frame = m.S(15) + 4 * m.Gap + m.Button + 2 * m.S(4);
        return m.Screen.Height - Math.Max(m.S(High), m.Screen.Height - m.SafeBottom + scores + frame);
    }

    public PhoneInstrumentWindow(PhoneKit kit) : base(kit, TopOf(kit.M))
    {
        Take(View);
        CloseEdges = default;
        int g = M.Gap, play = M.S(700), scores = (Inside.W - play - 2 * g) / 2;
        Keyboard = AddArea("keyboard", Inside.X, Inside.W);
        Play = AddArea("play", Inside.X, play);
        Scores = AddArea("scores", Play.Box.Right + g, scores);
        Bag = AddArea("bag", Scores.Box.Right + g, Inside.Right - Scores.Box.Right - g, true);
        Strip = AddArea("strip", 0, 0);
        int wide = Math.Min(M.S(StripWidth), Inside.W), high = M.Button + 2 * g;
        Strip.Box = new PhoneRect(Inside.X + (Inside.W - wide) / 2, M.SafeBottom - high - g, wide, high);
        int button = M.Button;
        OwnEdges = new PhoneRect(Inside.X + (int)(Inside.W * 0.27), 0, Inside.Right - button - g - Inside.X - (int)(Inside.W * 0.27), button);
        View.Moved = Moved;
        View.FoldChanged = () => { Reveal(); MarkAll(); TouchedChanged?.Invoke(); };
        Reveal();
    }

    public override void Start()
    {
        SetTitle(PhoneMarkup.Text(T(PlayInstrumentView.TitleKey)), null);
        MarkAll();
    }

    protected override bool Framed => !View.Folded;
    protected override PhoneRect Covers => View.Folded ? Strip.Box : Window;
    protected override PhoneRect NoteBeside => View.Folded ? Strip.Box : base.NoteBeside;

    void Reveal()
    {
        bool open = !View.Folded, keys = View.Tab == PlayInstrumentView.Keyboard;
        Bar.Hidden = !open;
        Strip.Hidden = open;
        Keyboard.Hidden = !open || !keys;
        Play.Hidden = Scores.Hidden = Bag.Hidden = !open || keys;
    }

    void Moved(bool keysOnly)
    {
        if (keysOnly) { Mark(Keyboard); Mark(Bar); return; }
        Reveal();
        string title = PhoneMarkup.Text(T(PlayInstrumentView.TitleKey)), name = View.Instrument.Trim();
        SetTitle(name.Length > 0 ? title + " \u00b7 " + name : title, null);
        foreach (var a in new[] { Keyboard, Play, Scores, Bag, Strip }) Mark(a);
        Wake();
    }

    protected override void Build(PhoneArea area)
    {
        if (area == Keyboard) BuildKeys();
        else if (area == Play) BuildPlay();
        else if (area == Scores) BuildScores();
        else if (area == Bag) BuildBag();
        else if (area == Strip) BuildStrip();
    }

    // ---- the title bar: the pages, the octaves, and the button that folds the window

    protected override void BuildOwn(PhoneRect box)
    {
        int g = M.Gap, fold = M.Button, tabs = View.Tab == PlayInstrumentView.Keyboard ? box.W * 38 / 100 : box.W - fold - g;
        string why = View.Locked ? "" : null;
        PhoneKit.Cell Page(int tab) => new("page " + Id(tab), PhoneMarkup.Text(T(PlayInstrumentView.TabLabel(tab))), () => View.PickTab(tab), why);
        Kit.TabRow(Bar.Parts, "title bar", new PhoneRect(box.X, box.Y, tabs, box.H), [Page(PlayInstrumentView.Keyboard), Page(PlayInstrumentView.ScorePage)], View.Tab, M.S(42));
        Bar.Parts.Add(Kit.Button("fold", new PhoneRect(box.Right - fold, box.Y, fold, box.H), null, () => View.Fold(true), icon: "down", iconHeight: M.S(56), row: "title bar"));
        if (View.Tab != PlayInstrumentView.Keyboard) return;
        int left = box.X + tabs + g, right = box.Right - fold - g, step = M.Button;
        var marks = new PhoneRect(left + step + g, box.Y, right - left - 2 * (step + g), box.H);
        Bar.Parts.Add(Quick(Kit.Button("octave down", new PhoneRect(left, box.Y, step, box.H), "\u2212", () => View.StepOctave(-1), size: M.S(64), row: "title bar")));
        Bar.Parts.Add(new PhonePart { Name = "octaves", Kind = PhoneKind.Field, Look = PhoneLook.Field, Box = marks });
        var room = marks.Less(g / 2);
        Bar.Parts.Add(Kit.Text("octave", PhoneMarkup.Text(T(OctaveKey)), M.S(36), Soft, room.X + room.W / 2, room.Y + room.H / 4, PhoneAlign.Middle, room.W));
        for (int i = 1; i <= PlayInstrumentView.Marks; i++)
        {
            int x = room.X + room.W * (i - 1) / PlayInstrumentView.Marks, end = room.X + room.W * i / PlayInstrumentView.Marks - M.CellGap;
            var mark = new PhonePart { Name = "mark " + Id(i), Kind = PhoneKind.Panel, Look = View.Lit(i) ? PhoneLook.Yellow : PhoneLook.Cell, Box = new PhoneRect(x, room.Y + room.H / 2, end - x, room.H - room.H / 2) };
            Kit.Put(mark, Id(i), M.S(38), PhoneKit.InkOn(mark.Look), (x + end) / 2, mark.Box.Y + mark.Box.H / 2, end - x, align: PhoneAlign.Middle);
            Bar.Parts.Add(mark);
        }
        Bar.Parts.Add(Quick(Kit.Button("octave up", new PhoneRect(right - step, box.Y, step, box.H), "+", () => View.StepOctave(1), size: M.S(64), row: "title bar")));
    }

    // ---- the keyboard

    PhoneRect KeyRoom => Keyboard.Box.Less(M.Gap);
    int KeyLeft(int white) => KeyRoom.X + (int)Math.Round(KeyRoom.W * (double)white / PlayInstrumentView.Whites);

    /// <summary>Where a key is drawn.</summary>
    public PhoneRect KeyBox(int key)
    {
        var room = KeyRoom;
        int before = PlayInstrumentView.WhitesBefore(key), x = KeyLeft(before);
        if (!PlayInstrumentView.Black(key)) return new PhoneRect(x, room.Y, KeyLeft(before + 1) - x - M.CellGap, room.H);
        int wide = (int)Math.Round(room.W * BlackShare / PlayInstrumentView.Whites);
        return new PhoneRect(x - (wide + M.CellGap) / 2, room.Y, wide, (int)Math.Round(room.H * BlackHigh));
    }

    /// <summary>The key at a place of the screen, 0 for none. A black key takes a finger a little beside it too: it is narrower than one.</summary>
    public int KeyAt(double x, double y)
    {
        if (Keyboard.Hidden || !Popup.Hidden || !KeyRoom.Has(x, y)) return 0;
        int best = 0;
        double near = double.MaxValue;
        for (int key = 1; key <= PlayInstrumentView.Keys; key++)
        {
            if (!PlayInstrumentView.Black(key)) continue;
            var b = KeyBox(key);
            double off = Math.Abs(x - (b.X + b.W / 2.0));
            if (y < b.Bottom && off <= Math.Max(b.W, Math.Min(M.Tap, KeyRoom.W / (double)PlayInstrumentView.Whites)) / 2.0 && off < near) (best, near) = (key, off);
        }
        if (best != 0) return best;
        for (int key = 1; key <= PlayInstrumentView.Keys; key++)
            if (!PlayInstrumentView.Black(key) && x < KeyLeft(PlayInstrumentView.WhitesBefore(key) + 1)) return key;
        return PlayInstrumentView.Keys;
    }

    void BuildKeys()
    {
        for (int pass = 0; pass < 2; pass++)
            for (int key = 1; key <= PlayInstrumentView.Keys; key++)
            {
                bool black = PlayInstrumentView.Black(key), down = View.Down(key);
                if (black != (pass == 1)) continue;
                var box = KeyBox(key);
                var p = new PhonePart { Name = "key " + Id(key), Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = box };
                p.Icons.Add(new PhoneIcon(KeyPicture(black, down), box));
                // the name of the note says which octave it is
                if (key % 12 == 1) Kit.Put(p, "C" + Id(View.Octave + key / 12), M.S(42), 0x404040, box.X + box.W / 2, box.Bottom - M.S(down ? 44 : 56), box.W, align: PhoneAlign.Middle);
                Keyboard.Parts.Add(p);
            }
    }

    // ---- the scores

    void BuildPlay()
    {
        var room = ContentOf(Play);
        int g = M.Gap, half = (room.W - g) / 2, y = room.Y;
        // two of one width, or each by its word when one is too long for that
        double Needs(int kind) => Kit.Width(PhoneMarkup.Text(T(PlayInstrumentView.KindLabel(kind))), M.S(40)) + M.S(56) + 3 * M.TextMargin;
        double solo = Needs(0), group = Needs(1);
        int left = Math.Max(solo, group) <= half ? half : (int)((room.W - g) * solo / (solo + group));
        for (int i = 0; i < 2; i++)
        {
            int kind = i;
            Play.Parts.Add(Tick("kind " + Id(i), i == 0 ? new PhoneRect(room.X, y, left, M.Button) : new PhoneRect(room.X + left + g, y, room.W - left - g, M.Button), PlayInstrumentView.KindLabel(i), View.Kind == i, () => View.PickKind(kind), PhoneOptionWindow.DotOn, PhoneOptionWindow.DotOff, why: View.Locked ? "" : null));
        }
        y += M.Button + g;
        int line = Math.Max(1, (room.Bottom - y) / 2);
        string time = View.TimeText;
        Play.Parts.Add(Kit.Text("grade", PhoneMarkup.Text(View.Grade), M.S(40), PhoneKit.Gold, room.X + g, y + line / 2, width: half - g));
        // while a score plays its time stands there
        Play.Parts.Add(Kit.Text("time", time.Length > 0 ? time : View.MasteryText, M.S(40), PhoneKit.White, room.Right - g, y + line / 2, PhoneAlign.Right, half - g));
        int gauge = Math.Min(M.S(54), line);
        Gauge(Play.Parts, "mastery", new PhoneRect(room.X, y + line + (line - gauge) / 2, room.W, gauge), View.Mastery, "");
        Play.Parts.Add(View.Locked ? Kit.Button("stop", FootOf(Play), PhoneMarkup.Text(View.StopLabel), View.Stop, size: M.Big)
            : Kit.Button("play", FootOf(Play), PhoneMarkup.Text(View.PlayLabel), View.Play, PhoneLook.Yellow, size: M.Big));
    }

    void BuildScores()
    {
        var room = Scores.Box.Less(M.Gap);
        int g = M.Gap, high = (room.H - (PlayInstrumentView.Slots - 1) * g) / PlayInstrumentView.Slots, slot = high;
        for (int i = 0; i < View.Count; i++)
        {
            int n = i;
            var s = View.Score(i);
            var box = new PhoneRect(room.X, room.Y + i * (high + g), room.W, high);
            var p = Card("slot " + Id(i), box, s == null ? null : () => View.TakeOut(n), View.Playing == i ? PhoneLook.CardOn : PhoneLook.Card);
            p.Key = s == null ? "" : s.Uid.ToString(CultureInfo.InvariantCulture);
            p.Chosen = View.Playing == i;
            if (s != null) p.Hold = () => ShowItem(s.Slot, Scores);
            int x = box.X + slot + g, wide = box.Right - g - x;
            if (s == null) Kit.Put(p, PhoneMarkup.Text(T(PlayInstrumentView.EmptyKey)), M.S(38), Soft, x, box.Y + high / 2, wide);
            else ScoreLines(p, s, x, box, wide);
            Scores.Parts.Add(p);
            var at = Kit.SlotAt("score " + Id(i), 0, new PhoneRect(box.X, box.Y, slot, slot), p.Tap);
            at.Shows = s?.Slot;
            Scores.Parts.Add(at);
        }
    }

    void ScoreLines(PhonePart p, InstrumentScore s, int x, PhoneRect box, int wide)
    {
        // the end of a title often tells it from the next one, so it takes two lines before it is cut
        string time = PhoneMarkup.Text(s.Time);
        int small = M.S(34), ends = (int)Math.Ceiling(Kit.Width(time, small)), room = wide - ends - 2 * M.Gap;
        var (lines, size) = Kit.Fit(PhoneMarkup.Text(s.Title), M.S(38), room, box.H);
        int pitch = PhoneKit.LinePitch(size), first = box.Y + box.H / 2 - (lines.Length - 1) * pitch / 2;
        for (int i = 0; i < lines.Length; i++) Kit.Put(p, lines[i], size, PhoneKit.White, x, first + i * pitch, room);
        Kit.Put(p, time, small, Soft, x + wide, box.Y + box.H / 2, ends, align: PhoneAlign.Right);
    }

    bool InUse(long uid)
    {
        for (int i = 0; i < PlayInstrumentView.Slots; i++) if (View.Score(i)?.Uid == uid) return true;
        return false;
    }

    void BuildBag()
    {
        var room = Bag.Box.Less(M.Gap);
        var l = Bag.List;
        int g = M.Gap;
        if (View.Bag.Count == 0)
        {
            l.Clear();
            Kit.Said(Bag.Parts, "no scores", PhoneMarkup.Text(T(EmptyBagKey)), M.S(40), Soft, room, room.W - 4 * g);
            return;
        }
        int high = Rows(l, room, Math.Max(M.S(140), M.Tap + g), View.Bag.Count), slot = high - g;
        for (int i = 0; i < View.Bag.Count; i++)
        {
            var s = View.Bag[i];
            var box = new PhoneRect(0, i * l.Row, room.W, high);
            bool used = InUse(s.Uid);
            Action tap = View.Locked ? null : () => View.Choose(s.Uid);
            var p = Card("bag " + Id(i), box, tap, used ? PhoneLook.CardOn : PhoneLook.Card);
            (p.Key, p.Chosen, p.Hold) = (s.Uid.ToString(CultureInfo.InvariantCulture), used, () => ShowItem(s.Slot, Bag));
            ScoreLines(p, s, slot + 2 * g, box, room.W - slot - 3 * g);
            l.Parts.Add(p);
            var at = Kit.SlotAt("item " + Id(i), 0, new PhoneRect(g / 2, box.Y + g / 2, slot, slot), tap);
            at.Shows = s.Slot;
            l.Parts.Add(at);
        }
        Barred(Bag);
    }

    // ---- folded

    void BuildStrip()
    {
        var room = Strip.Box.Less(M.Gap);
        int g = M.Gap, b = M.Button, end = room.Right;
        Strip.Parts.Add(new PhonePart { Name = "ground", Kind = PhoneKind.Panel, Look = PhoneLook.Window, Box = Strip.Box });
        Strip.Parts.Add(Kit.Button("close strip", new PhoneRect(end -= b, room.Y, b, b), null, AskClose, icon: "close", iconHeight: M.S(56)));
        Strip.Parts.Add(Kit.Button("unfold", new PhoneRect(end -= b + g, room.Y, b, b), null, () => View.Fold(false), icon: "up", iconHeight: M.S(56)));
        if (View.Locked) Strip.Parts.Add(Kit.Button("stop strip", new PhoneRect(end -= 2 * b + g, room.Y, 2 * b, b), PhoneMarkup.Text(View.StopLabel), View.Stop, size: M.S(42)));
        string says = View.FoldText.Length > 0 ? View.FoldText : Title;
        Strip.Parts.Add(Kit.Text("says", PhoneMarkup.Text(says), M.S(42), PhoneKit.White, room.X + g, room.Y + b / 2, width: end - room.X - 2 * g));
    }
}

/// <summary>The phone's instrument on the stage of the dialogs, on the controller of the desktop window. Its keys take every finger, and a mouse as one more.</summary>
public sealed class PhoneInstrumentHost(PlayInstrumentDialogController controller, PhoneInstrumentWindow page)
    : PhoneProgressHost(controller, page, () => { page.View.Held.LetGo(); if (controller.Native == page.View) controller.Native = null; }), IFingerKeys
{
    public bool TakesMouse => true;

    int KeyUnder(double x, double y)
    {
        var (px, py) = OnPage(x, y);
        return page.KeyAt(px, py);
    }
    public bool FingerDown(int finger, double x, double y)
    {
        if (Entity == null || KeyUnder(x, y) is not (> 0 and var key)) return false;
        page.View.Held.Set(HeldKeys.Finger(finger), key);
        return true;
    }
    public void FingerMove(int finger, double x, double y) { if (Entity != null) page.View.Held.Set(HeldKeys.Finger(finger), KeyUnder(x, y)); }
    public void FingerUp(int finger) => page.View.Held.Set(HeldKeys.Finger(finger), 0);
}
