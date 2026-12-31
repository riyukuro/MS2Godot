using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Pad;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the salon's window; the last ones are those of its colours, in the order of <see cref="ColorSpot"/>.</summary>
public enum BeautySpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track, Look, Cap, Save, Reset, Fee, Slider, Position, Choice, Take, ChoiceBar, Find, Fight,
    Basic, Own, Swatch, Table, Shade, Channel, Red, Green, Blue,
}

/// <summary>
/// The salon drawn by the engine, in the places of uibeautyshopdialog.gfx. The window is as large as the stage: its panel stands at the right,
/// the lesson and what can be changed at the look at the panel's left, and the character, which the hand turns and changes, shows between.
/// </summary>
public sealed class BeautyWindow : PlacedWindow
{
    /// <summary>The mouse rests on the cost: what it is made of shows.</summary>
    public bool TellsBill => !Pressed.Any && !View.Choosing && !ByPad && (BeautySpot)Hover.Part == BeautySpot.Fee;
    public double HandX => Mouse.X;
    public const double StageWidth = 1920, StageHeight = 1080;
    /// <summary>The panel, how far its left edge is from the stage's right one, and what is free above and below it together.</summary>
    public const double PanelWidth = 459.1, PanelFromRight = PanelWidth + 10, Around = 100;
    /// <summary>In the panel: the looks, the colours under them, and what is below both.</summary>
    public const double PartX = 12, PartY = 65, PartWidth = 434.95, Below = 101, FeeUp = 98.9, FeeHeight = 42.95, ButtonUp = 50.9, ButtonHeight = 42, SaveX = 10, SaveWidth = 186, ResetX = 342, ResetWidth = 106;
    /// <summary>In the part of the looks: the first one, and the head over the random hair's.</summary>
    public const double TileX = 5, TileY = 45, TilePitch = 80, TileSize = 78, BarX = 408, BarY = 43, BarHeight_ = 322, Head = 47, CapX = 14, CapWidth = 160, CapHeight = 26;
    public const int TilesInRow = 5, TileRows = 4;
    const double LooksHeight = 370, HairLooksHeight = 411, RandomHeight = 455, ColorsHeight = 254, LongColorsHeight = 246, SkinHeight = 148;
    /// <summary>The lesson, from the panel's corner, and what can be changed at the look: under it, or in its place.</summary>
    public const double GuideX = -353, GuideWidth = 347, GuideHeight = 500, FilmX = 13, FilmY = 53, FilmWidth = 320, FilmHeight = 200, CustomX = -354, CustomWidth = 348, CustomOther = 63, OptionX = 32, OptionY = 52, OptionPitch = 48, CustomTail = 16;
    /// <summary>The box with the old hair and the new one.</summary>
    public const double ChoiceWidth = 392, ChoiceHeight = 371, ChoiceRowX = 12, ChoiceRowY = 42, ChoicePitch = 101, ChoiceRowWidth = 368, ChoiceRowHeight = 98, TakeX = 142, TakeY = 320, ChoiceBarHeight = 38;
    /// <summary>The strip under the panel where an extended server's search and box stand: its gap to the panel, the rows' corners, the search and the box.</summary>
    public const double StripGap = 6, StripPad = 10, FindHeight = 30, FightHeight = 26, FightGap = 10, FightX = 14;
    const double LeastWidth = 1180, HeightMargin = 32;

    static readonly PressSounds sounds = PressSounds.Of(
        (BeautySpot.None, "nothing"), (BeautySpot.Body, "the panel"), (BeautySpot.Bar, "the salon stands where it is"), (BeautySpot.Fee, "the cost only says what it is made of"), (BeautySpot.ChoiceBar, "the box is dragged by it"),
        (BeautySpot.Table, "the mark is dragged over the tones"), (BeautySpot.Red, "a text field"), (BeautySpot.Green, "a text field"), (BeautySpot.Blue, "a text field"), (BeautySpot.Find, "a text field"));
    public static PressSounds PartSounds => sounds;

    public BeautyView View { get; }
    public readonly CustomRows Options;
    public readonly ColorPlaces Colors;
    public RowList Looks => Lists[0];
    RowList Palette => Lists[1];

    public BeautyWindow(BeautyView view) : base(2)
    {
        View = view;
        Options = new(() => View.Custom, OptionPitch, (int)BeautySpot.Slider, (int)BeautySpot.Position) { At = () => CustomAt is var (x, y) ? (x + OptionX, y + OptionY) : default };
        Colors = new(view.Colors, (int)BeautySpot.Basic, 1) { At = () => ColorsAt };
        view.Moved = () =>
        {
            Colors.HasOwn = !View.IsSkin;
            Colors.Panel = View.IsSkin ? ColorPanel.Skin : View.LongColors ? ColorPanel.Long : ColorPanel.Short;
            Colors.ShowNumbers();
            Relay(PlacedMarks.All);
        };
        view.Slid = () => { Colors.ShowNumbers(); Mark(PlacedMarks.Own | PlacedMarks.States); };
    }

    public override double Width => View.Stage.Width;
    public override double Height => View.Stage.Height;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    /// <summary>The scale of the window on a stage: smaller where it would not fit.</summary>
    public static double Scale(double panelHeight, double stageWidth, double stageHeight) => Math.Min(1, Math.Min(stageWidth / LeastWidth, stageHeight / (panelHeight + Around + HeightMargin)));

    // ---- where its panels are

    /// <summary>The height of the part of the looks, with what is free under it.</summary>
    static double LooksOf(BeautyView v) => !v.HasLooks ? 0 : v.Special ? RandomHeight : v.Kind == BeautyShopDialogController.KindHair ? HairLooksHeight : LooksHeight;
    static double ColorsOf(BeautyView v) => !v.HasColors ? 0 : v.IsSkin ? SkinHeight : v.LongColors ? LongColorsHeight : ColorsHeight;
    /// <summary>How high the panel is with the page a view shows.</summary>
    public static double HeightOf(BeautyView v) => PartY + LooksOf(v) + ColorsOf(v) + Below;
    public double LooksPart => LooksOf(View);
    public double PanelHeight => HeightOf(View);
    public (double X, double Y) PanelAt => (Width - PanelFromRight, (Height - PanelHeight - Around) / 2 is var y && View.Whole ? Math.Round(y) : y);
    public (double X, double Y) LooksAt => PanelAt is var (x, y) ? (x + PartX, y + PartY) : default;
    public (double X, double Y) ColorsAt => PanelAt is var (x, y) ? (x + PartX, y + PartY + LooksPart) : default;
    /// <summary>The strip under the panel with the search of the looks and the box of the fighting face; only where the view offers them.</summary>
    public bool HasStrip => View.Page != 0 && View.CanFight;
    /// <summary>The search line is there and does not lie under the box of the choice.</summary>
    public bool CanType => HasStrip && View.CanFind && !View.Choosing;
    public double StripHeight => StripPad + (View.CanFind ? FindHeight + FightGap : 0) + FightHeight + StripPad - 2;
    public (double X, double Y) StripAt => PanelAt is var (x, y) ? (x, y + PanelHeight + StripGap) : default;
    public (double X, double Y, double Width, double Height) FindBox => StripAt is var (x, y) ? (x + PartX, y + StripPad, PartWidth, FindHeight) : default;
    public (double X, double Y, double Width, double Height) FightBox => StripAt is var (x, y)
        ? (x + FightX, y + StripPad + (View.CanFind ? FindHeight + FightGap : 0), PartWidth - 2 * (FightX - PartX), FightHeight) : default;
    double LooksHead => View.Special ? Head : 0;
    /// <summary>The corner of a look in the list's row, from the row's.</summary>
    public (double X, double Y) TileAt(int i) => (Looks.X + i % TilesInRow * TilePitch, Looks.YOf(i / TilesInRow));
    public bool HasCap => View.HasLooks && View.Kind == BeautyShopDialogController.KindHair;
    public (double X, double Y) CapAt => LooksAt is var (x, y) ? (x + CapX, y + LooksHead + (View.Special ? 373 : 374)) : default;
    public bool HasGuide => View.Film.Length > 0;
    public (double X, double Y) GuideAt => PanelAt is var (x, y) ? (x + GuideX, y) : default;
    public double CustomHeight => OptionY + Options.Height + CustomTail;
    public (double X, double Y) CustomAt => PanelAt is var (x, y) ? (x + CustomX, y + (HasGuide ? GuideHeight : CustomOther)) : default;

    (double X, double Y) moved;      // how far the box of the choice was dragged
    /// <summary>The box of the choice: at the panel's left, so that the hair it is about shows beside it.</summary>
    public (double X, double Y) ChoiceAt => (Math.Clamp(Width / 2 + moved.X, 0, Math.Max(0, Width - ChoiceWidth)), Math.Clamp(Math.Round((Height - ChoiceHeight) / 2) + moved.Y, 0, Math.Max(0, Height - ChoiceHeight)));

    protected override void Lay(PlaceList into)
    {
        if (Field is { Focused: false } shown && shown.Text != View.Find) shown.SetText(View.Find);     // a page begins with nothing searched
        if (View.Page == 0) { Looks.Hide(); Palette.Hide(); return; }
        var (left, top) = PanelAt;
        double end = top + PanelHeight;
        if (View.HasLooks)
        {
            var (x, y) = LooksAt;
            y += LooksHead;
            Looks.Place(x + TileX, y + TileY, TilesInRow * TilePitch, TileRows * TilePitch);
            Looks.Bar.Place(x + BarX, y + BarY, ColorPlaces.BarWide, ColorPlaces.Arrow, BarHeight_ - 2 * ColorPlaces.Arrow);
            Looks.SetRows(Math.Max(TileRows, (View.Looks.Count + TilesInRow - 1) / TilesInRow), TilePitch);
            into.Begin(0);
            for (int i = 0; i < View.Looks.Count; i++)
            {
                into.In(i / TilesInRow);
                var (tileX, tileY) = TileAt(i);
                into.Add((int)BeautySpot.Look, i, tileX, tileY, TileSize, TileSize, View.Looks[i].Id);
            }
            into.Begin();
            if (HasCap && CapAt is var (capX, capY)) into.Add((int)BeautySpot.Cap, 0, capX, capY, CapWidth, CapHeight, 0, !View.CanCap);
        }
        else Looks.Hide();
        into.Begin();
        if (View.HasColors) Colors.Lay(into, Palette, false); else Palette.Hide();
        Colors.PlaceLines();
        into.Begin();
        into.Add((int)BeautySpot.Fee, 0, left + PartX, end - FeeUp, PartWidth, FeeHeight, 0, pad: false);
        into.Add((int)BeautySpot.Save, 0, left + SaveX, end - ButtonUp, SaveWidth, ButtonHeight, 0, !View.CanSave, FingerHit.Risky);
        into.Add((int)BeautySpot.Reset, 0, left + ResetX, end - ButtonUp, ResetWidth, ButtonHeight, 0, !View.CanReset);
        into.Begin();
        into.Add((int)BeautySpot.Close, 0, left + 419, top + 16, 26, 27);
        if (HasStrip)
        {
            into.Begin();
            if (View.CanFind)
            {
                var (fx, fy, fw, fh) = FindBox;
                into.Add((int)BeautySpot.Find, 0, fx, fy, fw, fh);
                Field?.Place(fx + FieldInset, fy + FieldTop, fw - 2 * FieldInset, fh - 2 * FieldTop);
            }
            var (bx, by, bw, bh) = FightBox;
            into.Add((int)BeautySpot.Fight, 0, bx, by, bw, bh);
        }
        if (View.Custom != null)
        {
            into.Begin();
            Options.Lay(into, false);
        }
        if (!View.Choosing) return;
        var (boxX, boxY) = ChoiceAt;
        into.Above(alone: true);
        into.Add((int)BeautySpot.ChoiceBar, 0, boxX, boxY, ChoiceWidth, ChoiceBarHeight, 0, finger: FingerHit.None, pad: false);
        for (int i = 0; i < 2; i++) into.Add((int)BeautySpot.Choice, i, boxX + ChoiceRowX, boxY + ChoiceRowY + i * ChoicePitch, ChoiceRowWidth, ChoiceRowHeight);
        into.Add((int)BeautySpot.Take, 0, boxX + TakeX, boxY + TakeY, ResetWidth, ButtonHeight, 0, false, FingerHit.Risky);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((BeautySpot)hit.Part)
        {
            case BeautySpot.Look: View.Pick(hit.Index); break;
            case BeautySpot.Cap: View.ToggleCap(); break;
            case BeautySpot.Fight: View.ToggleFight(); break;
            case BeautySpot.Find: if (Field != null) { Field.Focus(true); Field.AskKeyboard(); } break;
            case BeautySpot.Save: View.Save(); break;
            case BeautySpot.Reset: View.Reset(); break;
            case BeautySpot.Position: View.Custom?.Place(hit.Index); break;
            case BeautySpot.Choice: View.LookAt(hit.Index == 1); break;
            case BeautySpot.Take: moved = default; View.TakeChoice(); break;
            default: Colors.Click(hit, ByPad); break;
        }
    }

    protected override void Taken(PlaceHit part, double x, double y) { if (!Options.Taken(part, x)) Colors.Held(part.Part, x, y); }
    protected override void Dragged(PlaceHit part, double byX, double byY)
    {
        if ((BeautySpot)part.Part == BeautySpot.ChoiceBar) { moved = (moved.X + byX, moved.Y + byY); Relay(PlacedMarks.All); }
        else if (!Options.Dragged(part, byX)) Colors.Held(part.Part, Mouse.X, Mouse.Y);
    }

    protected override bool Runs => View.Rests;
    protected override void Run(double dt) => View.Run(dt);

    // ---- the numbers of the mixed colour

    internal void TakeLines(Func<string, NativeTextField> make) => Colors.TakeLines(make, Follow);
    protected override int FieldPart => (int)BeautySpot.Find;
    protected override NativeTextField FieldOf(int part) => part == FieldPart ? Field : Colors.LineOf(part);
    protected override double FieldStart(int part) => part == FieldPart ? FindBox.X + FieldInset + 2 : Colors.LineStart(part);
    protected override NativeTextField Typing => Field is { Focused: true } f ? f : Colors.Typing;
    /// <summary>What is written in the search cuts the list, which begins at its top again.</summary>
    protected override void Typed() { Looks.Bar.MoveTo(0); View.SetFind(Field?.Text); }
    public const double FieldInset = 8, FieldTop = 4;

    // ---- the pad

    public bool Steps(int part) => (BeautySpot)part == BeautySpot.Slider || Colors.Steps(part);
    public void Step(PlaceHit part, int by) { if ((BeautySpot)part.Part == BeautySpot.Slider) Options.Step(part.Index, by); else Colors.Step(part.Part, by); }
    public override string PadWord(PlaceHit hit) => (BeautySpot)hit.Part is BeautySpot.Slider or BeautySpot.Shade ? null : base.PadWord(hit);
    public override (int Part, int Index) PadFirst => View.Choosing ? ((int)BeautySpot.Choice, View.TakesNew ? 1 : 0)
        : View.HasLooks ? ((int)BeautySpot.Look, Math.Max(0, View.Chosen)) : View.Colors.Mixing ? ((int)BeautySpot.Table, 0) : ((int)BeautySpot.Swatch, Math.Max(0, View.Colors.Chosen));
}

/// <summary>The stage side of <see cref="BeautyWindow"/>.</summary>
public sealed class BeautyWindowHost : PlacedWindowHost
{
    public readonly BeautyWindow Window;
    readonly BeautyShopDialogController controller;
    AsSprite guide, custom, strip, choice;

    public BeautyWindowHost(BeautyShopDialogController controller) : this(controller, new BeautyWindow(new BeautyView())) { }

    BeautyWindowHost(BeautyShopDialogController controller, BeautyWindow window) : base(controller.Movie, window)
    {
        (Window, this.controller) = (window, controller);
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        window.CloseAsked = window.View.Close;
        window.View.Moved += Fit;
        controller.Native = window.View;
    }

    // the character between the panels is turned and changed with the mouse: only the panels take it
    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (BeautyWindow.PanelWidth, Window.PanelHeight, 1, 0);
    protected override (double X, double Y, double BarX, double BarY) Places => (Window.PanelAt.X, Window.PanelAt.Y, 0, 0);

    protected override void Built(AsMovieClip e)
    {
        base.Built(e);
        guide = Box(e, "m_movieGuideDialog", 1, 1);
        custom = Box(e, "m_custom", 1, 1);
        strip = Box(e, "m_extras", 1, 1);
        choice = Box(e, "m_styleSelectDialog", 1, 1);
        Window.TakeLines(name => new NativeTextField(Player, e, name, 3, "0-9"));
        Window.TakeField(new NativeTextField(Player, e, "m_find", BeautyView.FindChars));
        Fit();
    }

    void Fit()
    {
        Resize();
        if (guide == null) return;
        if (!Window.CanType) Window.Field.Focus(false);
        guide.visible = Window.HasGuide;
        CreateWindowHost.Put(guide, Window.GuideAt.X, Window.GuideAt.Y, BeautyWindow.GuideWidth, BeautyWindow.GuideHeight);
        custom.visible = Window.View.Custom != null;
        CreateWindowHost.Put(custom, Window.CustomAt.X, Window.CustomAt.Y, BeautyWindow.CustomWidth, Window.CustomHeight);
        strip.visible = Window.HasStrip;
        CreateWindowHost.Put(strip, Window.StripAt.X, Window.StripAt.Y, BeautyWindow.PanelWidth, Window.StripHeight);
        // nothing behind the choice takes a press until it is made
        choice.visible = Window.View.Choosing;
        CreateWindowHost.Put(choice, 0, 0, Window.Width, Window.Height);
    }

    protected override void ShowTooltip(in Place at)
    {
        object tip = (BeautySpot)at.Part switch { BeautySpot.Look => Window.View.LookTip(Window.View.Looks[at.Index].Index), BeautySpot.Swatch => Window.View.ColorTip(at.Index), _ => null };
        if (tip != null) Tooltip(tip, at.X, at.Y, at.Width, at.Height);
    }

    protected override bool PadAdjusts(in PadPart place) => Window.Steps(place.Kind);
    protected override bool PadAdjust(in PadPart place, int by)
    {
        if (!PadAdjusts(place)) return false;
        Window.Step(new(place.Kind, place.Index), by);
        return true;     // at its end too: the focus does not leave a slider sideways
    }
}
