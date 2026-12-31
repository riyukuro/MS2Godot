using Ms2.Ui.Items;
using Ms2.Ui.Pad;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

public enum InstrumentSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Tab, Fold, Lower, Upper, White, Black, Kind, Help, Slot, Play, Stop,
}

/// <summary>The instrument window for a mouse, in the places of the original's. What it shows and reports is <see cref="PlayInstrumentView"/>'s.</summary>
public sealed class PlayInstrumentWindow : PlacedWindow
{
    // ---- a key that is struck: a pad's press has no end of its own
    const double StruckTime = 0.25;
    double struck;
    public void Strike(int key)
    {
        int by = HeldKeys.Finger(HeldKeys.Fingers - 1);
        View.Held.Set(by, 0);       // the same key again before its end is a new note
        View.Held.Set(by, key);
        struck = StruckTime;
    }
    protected override bool Runs => struck > 0;
    protected override void Run(double dt) { if ((struck -= dt) <= 0) View.Held.Set(HeldKeys.Finger(HeldKeys.Fingers - 1), 0); }

    public const double W = 663, H = 398, FoldedH = 62;
    public const double PageX = 16, PageY = 99, TabX = 11, TabY = 64, TabStep = 110, TabWidth = 110, TabHeight = 41;
    public const double KeyY = 52, WhiteStep = 45, WhiteWidth = 42, WhiteHeight = 228, BlackWidth = 27, BlackHeight = 140, MarkX = 93, MarkY = 4, MarkStep = 56;
    static readonly double[] slotX = [198, 308, 418];
    public const double SlotY = 66, SlotInX = 20, SlotInY = 3, SlotSize = 60;
    public const double DetailX = 198, KindX = 14, KindWidth = 164, KindHeight = 27;
    static readonly double[] detailY = [143, 171, 199], kindY = [65, 97];

    static readonly PressSounds sounds = PressSounds.Of(
        (InstrumentSpot.None, "nothing"), (InstrumentSpot.Body, "the panel"), (InstrumentSpot.Bar, "the title bar"), (InstrumentSpot.Slot, "an item slot"),
        (InstrumentSpot.White, "a key, which is its note"), (InstrumentSpot.Black, "a key, which is its note"), (InstrumentSpot.Help, "a sign that only explains"),
        (InstrumentSpot.Lower, "silent in the original"), (InstrumentSpot.Upper, "silent in the original"));

    /// <summary>Only the keys changed.</summary>
    public const PlacedMarks KeyMarks = PlacedMarks.States;

    public PlayInstrumentView View { get; }

    public PlayInstrumentWindow(PlayInstrumentView view) : base(0)
    {
        View = view;
        view.CentredSize = (663.15, 407.95);        // the original's bounds, which begin over its title bar
        view.Moved = keys => { if (keys) Mark(PlacedMarks.States | PlacedMarks.Own); else Relay(PlacedMarks.All); };
    }

    public override double Width => W;
    public override double Height => View.Folded ? FoldedH : H;
    public override double BarHeight => View.Folded ? FoldedH : 52;
    public override PressSounds Sounds => sounds;

    /// <summary>The page of the keys stands a little narrower than it was drawn.</summary>
    public const double KeysBy = 0.9968;
    public static (double X, double Y) KeyAt(int key) => (PageX + KeysBy * (PlayInstrumentView.WhitesBefore(key) * WhiteStep + (PlayInstrumentView.Black(key) ? -12 : 3)), PageY + KeyY);
    public static (double X, double Y) SlotAt(int slot) => (PageX + slotX[slot], PageY + SlotY);
    public static (double X, double Y) DetailAt(int slot) => (PageX + DetailX, PageY + detailY[slot]);
    public static (double X, double Y) MarkAt(int mark) => (PageX + KeysBy * (MarkX + (mark - 1) * MarkStep), PageY + MarkY);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        if (!View.Folded)
        {
            for (int i = 0; i < 2; i++) into.Add((int)InstrumentSpot.Tab, i, TabX + i * TabStep, TabY, TabWidth, TabHeight, 0, View.Locked);
            if (View.Tab == PlayInstrumentView.Keyboard) LayKeys(into); else LayScores(into);
        }
        into.Add((int)InstrumentSpot.Fold, 0, 594, 17, 26, 27, View.Folded ? 1 : 0);
        into.Add((int)InstrumentSpot.Close, 0, 623, 17, 26, 27);
    }

    static void LayKeys(PlaceList into)
    {
        into.Begin();
        into.Add((int)InstrumentSpot.Lower, 0, PageX, PageY + 1, 91, 52);
        into.Add((int)InstrumentSpot.Upper, 0, PageX + KeysBy * 542, PageY + 1, 91, 52);
        into.Begin();
        for (int pass = 0; pass < 2; pass++)
            for (int key = 1; key <= PlayInstrumentView.Keys; key++)
            {
                bool black = PlayInstrumentView.Black(key);
                if (black != (pass == 1)) continue;
                var (x, y) = KeyAt(key);
                into.Add((int)(black ? InstrumentSpot.Black : InstrumentSpot.White), key, x, y, black ? BlackWidth : WhiteWidth, black ? BlackHeight : WhiteHeight);
            }
    }

    void LayScores(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < 2; i++) into.Add((int)InstrumentSpot.Kind, i, PageX + KindX, PageY + kindY[i], KindWidth, KindHeight, 0, View.Locked);
        into.Begin();
        for (int i = 0; i < View.Count; i++)
        {
            var (x, y) = SlotAt(i);
            into.Add((int)InstrumentSpot.Slot, i, x + SlotInX, y + SlotInY, SlotSize, SlotSize, View.Score(i)?.Uid ?? 0);
        }
        into.Add((int)(View.Locked ? InstrumentSpot.Stop : InstrumentSpot.Play), 0, PageX + 199, PageY + 229, 186, 42);
        into.Add((int)InstrumentSpot.Help, 0, PageX + 590, PageY + 18, 22, 22, pad: false);
    }

    public static int KeyOf(PlaceHit hit) => (InstrumentSpot)hit.Part is InstrumentSpot.White or InstrumentSpot.Black ? hit.Index : 0;

    protected override void Taken(PlaceHit part, double x, double y) { if (KeyOf(part) is > 0 and var key) View.Held.Set(HeldKeys.Mouse, key); }
    // ours: the original's key that was left with the button down sounds on for ever
    protected override void Freed(PlaceHit part) => View.Held.Set(HeldKeys.Mouse, 0);

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((InstrumentSpot)hit.Part)
        {
            case InstrumentSpot.Tab: View.PickTab(hit.Index); break;
            case InstrumentSpot.Fold: View.Fold(!View.Folded); break;
            case InstrumentSpot.Lower: View.StepOctave(-1); break;
            case InstrumentSpot.Upper: View.StepOctave(1); break;
            case InstrumentSpot.Kind: View.PickKind(hit.Index); break;
            case InstrumentSpot.Play: View.Play(); break;
            case InstrumentSpot.Stop: View.Stop(); break;
        }
    }

    public override bool HasRightClick(PlaceHit hit) => (InstrumentSpot)hit.Part == InstrumentSpot.Slot && View.Score(hit.Index) != null && !View.Locked;
    protected override void RightClick(PlaceHit hit, double x, double y) { if (HasRightClick(hit)) View.TakeOut(hit.Index); }

    // ---- the pad

    public override (int Part, int Index) PadFirst => View.Folded ? ((int)InstrumentSpot.Fold, 0)
        : View.Tab == PlayInstrumentView.Keyboard ? ((int)InstrumentSpot.White, 1) : ((int)(View.Locked ? InstrumentSpot.Stop : InstrumentSpot.Play), 0);
    // compared by reference
    static readonly object[] pages = [0, 1, 2];
    public override object PadPage => pages[View.Folded ? 2 : View.Tab];
    public override bool HasTabs => !View.Folded;
    public override bool StepTab(int by) { View.PickTab(1 - View.Tab); return true; }
    public override string PadWord(PlaceHit hit) => (InstrumentSpot)hit.Part == InstrumentSpot.Slot ? HasRightClick(hit) ? "$s_ms2godot_pad_take" : null : "ok";
}

/// <summary>The instrument window drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="PlayInstrumentDialogController"/> as the movie's callbacks do.</summary>
public sealed class PlayInstrumentWindowHost : PlacedWindowHost, IFingerKeys
{
    public readonly PlayInstrumentWindow Window;
    readonly PlayInstrumentDialogController controller;

    public PlayInstrumentWindowHost(PlayInstrumentDialogController c) : this(c, new PlayInstrumentWindow(new PlayInstrumentView())) { }

    PlayInstrumentWindowHost(PlayInstrumentDialogController c, PlayInstrumentWindow window) : base(c.Movie, window)
    {
        (controller, Window) = (c, window);
        Join(window.View, () => { window.View.Held.LetGo(); if (c.Native == window.View) c.Native = null; });
        window.View.FoldChanged = Resize;
        c.Native = window.View;
    }

    protected override bool Fits => true;

    // ---- the scores

    protected override bool TakesDrops => true;
    protected override void Dropped(string binding)
    {
        if (Window.View.Tab != PlayInstrumentView.ScorePage || Window.View.Folded) return;
        var (x, y) = At();
        var on = Window.HitTest(x, y);
        Window.View.PutIn((InstrumentSpot)on.Part == InstrumentSpot.Slot ? on.Index : Window.View.Free, binding);
    }

    /// <summary>The black keys are a row over the white ones: of a white key only what is below them counts.</summary>
    protected override void PadPlaces(PadParts into)
    {
        var all = Window.Places;
        int area = -1;
        for (int i = 0; i < all.Count; i++)
        {
            var p = all[i];
            if (!p.Pad || p.Off) continue;
            bool white = (InstrumentSpot)p.Part == InstrumentSpot.White, black = (InstrumentSpot)p.Part == InstrumentSpot.Black;
            int row = black ? int.MaxValue : p.Area;
            if (row != area) { area = row; into.Begin(); }
            double y = white ? p.Y + PlayInstrumentWindow.BlackHeight : p.Y;
            into.Add(p.Part, p.Index, p.X, y, p.Width, p.Bottom - y);
        }
    }

    protected override void PadPress(in PadPart place, PadMenu menu)
    {
        switch ((InstrumentSpot)place.Kind)
        {
            case InstrumentSpot.Slot: Window.View.TakeOut(place.Index); break;
            // a pad's press has no end: the key is struck
            case InstrumentSpot.White or InstrumentSpot.Black: Window.Strike(place.Index); break;
            default: base.PadPress(place, menu); break;
        }
    }

    protected override void ShowTooltip(in Place at)
    {
        if ((InstrumentSpot)at.Part == InstrumentSpot.Slot)
        {
            if (at.Thing != 0 && controller.GetTooltip([at.Thing.ToString(System.Globalization.CultureInfo.InvariantCulture)]) is { Count: > 0 } tip)
                Tooltip(Host.ToAs(tip), at.X, at.Y, at.Width, at.Height);
        }
        else if (!at.Off && HintOf((InstrumentSpot)at.Part, at.Index, Window.View.Folded) is { } hint)
            TextTooltip(Localize(hint), at.X, at.Y, at.Width, at.Height, (InstrumentSpot)at.Part == InstrumentSpot.Fold && !Window.View.Folded ? 6 : 5, onDelay: (InstrumentSpot)at.Part == InstrumentSpot.Fold && !Window.View.Folded ? 100 : 300);
    }

    static string HintOf(InstrumentSpot part, int index, bool folded) => part switch
    {
        InstrumentSpot.Tab => index == PlayInstrumentView.Keyboard ? "$s_playinstrument_main_play_direct_tab_tooltip" : "$s_playinstrument_main_play_score_tab_tooltip",
        InstrumentSpot.Fold => folded ? "$s_instrument_unfold_tooltip" : "$s_instrument_fold_tooltip",
        InstrumentSpot.Kind => index == PlayInstrumentView.Solo ? "$s_playinstrument_score_play_solo_tooltip" : "$s_playinstrument_score_play_ensemble_tooltip",
        InstrumentSpot.Help => "$s_playinstrument_score_mastery_tooltip",
        _ => null,
    };

    // ---- several fingers on the keys

    public bool TakesMouse => false;
    int KeyUnder(double x, double y)
    {
        var (lx, ly) = Entity.GlobalToLocal(x, y);
        return PlayInstrumentWindow.KeyOf(Window.HitTest(lx, ly));
    }
    public bool FingerDown(int finger, double x, double y)
    {
        if (Entity == null || KeyUnder(x, y) is not (> 0 and var key)) return false;
        Window.View.Held.Set(HeldKeys.Finger(finger), key);
        Window.View.Held.Set(HeldKeys.Mouse, 0);        // the engine's mouse of this finger was here before it
        return true;
    }
    public void FingerMove(int finger, double x, double y) { if (Entity != null) Window.View.Held.Set(HeldKeys.Finger(finger), KeyUnder(x, y)); }
    public void FingerUp(int finger) => Window.View.Held.Set(HeldKeys.Finger(finger), 0);
}
