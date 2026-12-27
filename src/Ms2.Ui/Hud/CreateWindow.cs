using System.Globalization;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The parts of the look page.</summary>
public enum CreateSpot { None, Body, Bar, Close, Up, Down, Thumb, Track, Category, Item, Color, Slider, Position, Male, Female, Random, Create, Back, Guide }

/// <summary>
/// The look page of the character creation drawn by the engine (the places of the movie uicharactercreatedialog). Its panel stands at the
/// right edge of the stage, what can be changed at the shown item beside the open category, the guide's button in the lower left corner;
/// the rest of the stage is the character's, which is turned and taken by its parts there.
/// A category opens at once; the movie unfolds it over fifteen frames.
/// </summary>
public sealed class CreateWindow : PlacedWindow
{
    /// <summary>The stage the page begins with.</summary>
    public const double StageWidth = 1920, StageHeight = 1080;
    /// <summary>The panel, and the height its places are made for: it stands in the middle of a lower stage.</summary>
    public const double PanelWidth = 470, PanelHeight = 1200, PanelGap = 1;
    public const double RowX = 29, RowY = 289, RowWidth = 424, RowHeight = 44, OpenHeight = 340;
    /// <summary>In the open category, from its row's corner.</summary>
    public const double TileX = 13, TileY = 49, TilePitch = 80, TileSize = 78, ColorPitchX = 40, ColorPitchY = 38, ColorWidth = 39, ColorHeight = 36, ColorGap = 7;
    public const int TilesInRow = 5, ColorsInRow = 10;
    public const double GenderY = 213, MaleX = 129, FemaleX = 242, GenderWidth = 113, GenderHeight = 66;
    public const double SmallY = 950, RandomX = 59, BackX = 378, SmallSize = 46, CreateX = 129, CreateY = 944, CreateWidth = 218, CreateHeight = 69;
    public const double CornerX = 20.6, CornerSize = 75, CornerBelow = 19.9;
    /// <summary>What can be changed at the shown item: its panel, from the open row's corner, and the places in it.</summary>
    public const double CustomX = -365, CustomY = -86, CustomWidth = 347, FilmX = 16, FilmY = 133, FilmWidth = 324, FilmHeight = 204, NameY = 360, OptionX = 40, OptionY = 400, OptionPitch = 48.5, OptionsTail = 14;
    /// <summary>The panel's ground without anything to change, and what each thing adds: its last line closes the options, and it fades out below.</summary>
    public const double CustomLeast = 536, SliderAdds = 46, PlacesAdd = 20;
    public const double PlaceX = 16, PlaceY = 24, PlaceUp = 0.45, PlacePitchX = 54, PlacePitchY = 60, PlaceWidth = 54, PlaceHeight = 57;
    public const int PlacesInRow = 5;
    /// <summary>A slider from its label's corner: the middle of the knob goes from one end of the track to the other.</summary>
    public const double TrackX = 17.8, TrackY = 27.7, TrackWidth = 246.4, ThumbX = 6.4, ThumbY = 22, ThumbWidth = 22, SliderRange = 247.4;
    const double LeastWidth = 1200, LeastHeight = 1010;

    static readonly PressSounds sounds = PressSounds.Of(
        (CreateSpot.None, "nothing"), (CreateSpot.Body, "the panel"), (CreateSpot.Bar, "the page has no title bar"), (CreateSpot.Close, "the way out is the back button"),
        (CreateSpot.Up, "there is no list"), (CreateSpot.Down, "there is no list"), (CreateSpot.Thumb, "there is no list"), (CreateSpot.Track, "there is no list"));
    public static PressSounds PartSounds => sounds;

    public CreateView View { get; }
    public CreateWindow(CreateView view) : base(0)
    {
        View = view;
        view.Moved = () => Relay(PlacedMarks.All);
        view.Slid = () => Mark(PlacedMarks.Own | PlacedMarks.States);
    }

    public override double Width => View.Stage.Width;
    public override double Height => View.Stage.Height;
    public override double BarHeight => 0;
    public override PressSounds Sounds => sounds;

    public double PanelX => Width - PanelWidth - PanelGap;
    /// <summary>What the panel's places are moved by on a stage lower than they are made for.</summary>
    public double Down => Math.Round(Math.Min(0, (Height - PanelHeight) / 2));
    public double RowTop(int category) => Down + RowY + category * RowHeight + (View.Category >= 0 && category > View.Category ? OpenHeight : 0);
    /// <summary>The corner of the open category's row.</summary>
    public (double X, double Y) Opened => (PanelX + RowX, RowTop(Math.Max(0, View.Category)));

    /// <summary>The rows of items the open category has room for; the skin has none.</summary>
    public int ItemRows => View.Category == CreateView.Skin ? 0 : (View.Items.Count + TilesInRow - 1) / TilesInRow;
    public int ColorRows => (View.Colors.Count + ColorsInRow - 1) / ColorsInRow;
    public (double X, double Y) ItemAt(int i) => (Opened.X + TileX + i % TilesInRow * TilePitch, Opened.Y + TileY + i / TilesInRow * TilePitch);
    public double ColorTop => Opened.Y + TileY + (ItemRows > 0 ? ItemRows * TilePitch + ColorGap : 0);
    public (double X, double Y) ColorAt(int i) => (Opened.X + TileX + i % ColorsInRow * ColorPitchX, ColorTop + i / ColorsInRow * ColorPitchY);

    // ---- the shown item's own panel

    /// <summary>The places to choose are the first ones; one more that no press takes tells that the hand can put the part anywhere.</summary>
    int PlaceRows => View.Custom is { Positions.Count: > 0 and var n } ? n / PlacesInRow + 1 : 0;
    public double OptionsHeight => View.Sliders * OptionPitch + (PlaceRows > 0 ? PlaceY + PlaceRows * PlacePitchY : 0);
    public double CustomHeight => CustomLeast + View.Sliders * SliderAdds + (PlaceRows > 0 ? PlacesAdd + PlaceRows * PlacePitchY : 0);
    /// <summary>The panel beside the open category; higher where what can be pressed would reach below the stage.</summary>
    public (double X, double Y) CustomAt => (Opened.X + CustomX, Math.Min(Opened.Y + CustomY, Height - OptionY - OptionsHeight - OptionsTail));
    public (double X, double Y) SliderAt(int slider) => (CustomAt.X + OptionX, CustomAt.Y + OptionY + slider * OptionPitch);
    public (double X, double Y) PlacesAt => (CustomAt.X + OptionX, CustomAt.Y + OptionY + View.Sliders * OptionPitch);
    public (double X, double Y) PositionAt(int i) => (PlacesAt.X + PlaceX + i % PlacesInRow * PlacePitchX, PlacesAt.Y + PlaceY - PlaceUp + i / PlacesInRow * PlacePitchY);
    public (double X, double Y) GuideAt => (CornerX, Height - CornerBelow - CornerSize);

    protected override void Lay(PlaceList into)
    {
        bool off = View.Busy || View.Leaving;
        if (View.Category >= 0)
        {
            for (int i = 0; i < CreateView.Categories; i++) into.Add((int)CreateSpot.Category, i, PanelX + RowX, RowTop(i), RowWidth, RowHeight, i, off);
            if (ItemRows > 0)
                for (int i = 0; i < View.Items.Count; i++)
                {
                    var (x, y) = ItemAt(i);
                    into.Add((int)CreateSpot.Item, i, x, y, TileSize, TileSize, View.Items[i].Id, off);
                }
            for (int i = 0; i < View.Colors.Count; i++)
            {
                var (x, y) = ColorAt(i);
                into.Add((int)CreateSpot.Color, i, x, y, ColorWidth, ColorHeight, View.Colors[i], off);
            }
        }
        if (View.Custom is { } custom)
        {
            for (int i = 0; i < View.Sliders; i++)
            {
                var (x, y) = SliderAt(i);
                into.Add((int)CreateSpot.Slider, i, x + ThumbX - 4, y + ThumbY - 4, SliderRange + ThumbWidth + 8, 30, i, off);
            }
            for (int i = 0; i < custom.Positions.Count; i++)
            {
                var (x, y) = PositionAt(i);
                into.Add((int)CreateSpot.Position, i, x, y, PlaceWidth, PlaceHeight, i, off);
            }
        }
        double left = PanelX, down = Down;
        into.Add((int)CreateSpot.Male, 0, left + MaleX, down + GenderY, GenderWidth, GenderHeight, 0, off);
        into.Add((int)CreateSpot.Female, 0, left + FemaleX, down + GenderY, GenderWidth, GenderHeight, 0, off);
        into.Add((int)CreateSpot.Random, 0, left + RandomX, down + SmallY, SmallSize, SmallSize, 0, off);
        into.Add((int)CreateSpot.Create, 0, left + CreateX, down + CreateY, CreateWidth, CreateHeight, 0, off);
        into.Add((int)CreateSpot.Back, 0, left + BackX, down + SmallY, SmallSize, SmallSize, 0, off);
        var (guideX, guideY) = GuideAt;
        into.Add((int)CreateSpot.Guide, 0, guideX, guideY, CornerSize, CornerSize, 0, off);
    }

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((CreateSpot)hit.Part)
        {
            case CreateSpot.Category: View.Open(hit.Index); break;
            case CreateSpot.Item: View.Pick(hit.Index); break;
            case CreateSpot.Color: View.PickColor(hit.Index); break;
            case CreateSpot.Position: View.Place(hit.Index); break;
            case CreateSpot.Male: View.PickGender(0); break;
            case CreateSpot.Female: View.PickGender(1); break;
            case CreateSpot.Random: View.Random(); break;
            case CreateSpot.Create: View.Create(); break;
            case CreateSpot.Back: View.Leave(); break;
            case CreateSpot.Guide: View.Guide(); break;
        }
    }

    // ---- the sliders: the knob is held where it was taken, a press beside it brings it there

    double heldAt;
    protected override void Taken(PlaceHit part, double x, double y)
    {
        if ((CreateSpot)part.Part != CreateSpot.Slider) return;
        double knob = SliderAt(part.Index).X + ThumbX + SliderRange * View.ShareOf(part.Index);
        bool on = x >= knob && x < knob + ThumbWidth;
        heldAt = on ? knob : x - ThumbWidth / 2;
        if (!on) Slide(part.Index);
    }

    protected override void Dragged(PlaceHit part, double byX, double byY)
    {
        if ((CreateSpot)part.Part != CreateSpot.Slider || byX == 0) return;
        heldAt += byX;
        Slide(part.Index);
    }

    void Slide(int slider) => View.Slide(slider, (heldAt - SliderAt(slider).X - ThumbX) / SliderRange);

    /// <summary>The steps of a slider for the pad's directions.</summary>
    const int PadSteps = 20;
    public void StepSlider(int slider, int by) => View.Slide(slider, (Math.Round(View.ShareOf(slider) * PadSteps) + by) / PadSteps);

    public override string PadWord(PlaceHit hit) => (CreateSpot)hit.Part == CreateSpot.Slider ? null : base.PadWord(hit);
    public override (int Part, int Index) PadFirst => View.Chosen >= 0 && ItemRows > 0 ? ((int)CreateSpot.Item, View.Chosen) : ((int)CreateSpot.Category, Math.Max(0, View.Category));
    public override bool HasTabs => true;
    public override bool StepTab(int by) => View.Step(by);

    /// <summary>The scale of the page on a stage: its own size, larger on a tall stage as the character list is, smaller where its parts do not fit.</summary>
    public static double Scale(double stageWidth, double stageHeight) =>
        Math.Min(Math.Max(1, CharacterListController.StageScale(stageHeight)), Math.Min(stageWidth / LeastWidth, stageHeight / LeastHeight));
}

public sealed class CreateWindowHost : PlacedWindowHost
{
    public readonly CreateWindow Window;
    AsSprite custom, guide;
    public CreateWindowHost(string movie, CreateView view, Action released) : this(movie, new CreateWindow(view), released) { }
    CreateWindowHost(string movie, CreateWindow window, Action released) : base(movie, window)
    {
        Window = window;
        Join(window.View, released);
        window.CloseAsked = window.View.Leave;
        window.View.Moved += Fit;
    }

    protected override (double Open, double Close)? FadeOnly => (0.4, 0.25);

    // the character between the panels is turned and dragged with the mouse: only these take it
    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes => (CreateWindow.PanelWidth, Window.Height, 1, 0);
    protected override (double X, double Y, double BarX, double BarY) Places => (Window.PanelX, 0, 0, 0);

    protected override void Built(AsMovieClip e)
    {
        base.Built(e);
        custom = Box(e, "m_custom", 1, 1);
        guide = Box(e, "m_btns", 1, 1);
        Fit();
    }

    void Fit()
    {
        Resize();
        if (custom == null) return;
        var (x, y) = Window.CustomAt;
        custom.visible = Window.View.Custom != null;
        Put(custom, x, y, CreateWindow.CustomWidth, Window.CustomHeight);
        var at = Window.GuideAt;
        Put(guide, at.X, at.Y, CreateWindow.CornerSize, CreateWindow.CornerSize);
    }

    internal static void Put(AsSprite box, double x, double y, double width, double height) => (box.x, box.y, box.width, box.height) = (x, y, width, height);

    protected override bool PadAdjusts(in PadPart place) => (CreateSpot)place.Kind == CreateSpot.Slider;
    protected override bool PadAdjust(in PadPart place, int by)
    {
        if (!PadAdjusts(place)) return false;
        Window.StepSlider(place.Index, by);
        return true;     // at its end too: the focus does not leave a slider sideways
    }
}

/// <summary>
/// The look page on a phone: at the right the categories in a column, the open one's items and colours beside them, the ways on below;
/// at the left what can be changed at the shown item. The character stands between them.
/// </summary>
public sealed class PhoneCreateWindow : PhoneWindow
{
    public const int LayoutWidth = 2560;
    const string Sheet = "uicharactercreatedialog#", MaleIcon = Sheet + "charcreate_btn_male:top", FemaleIcon = Sheet + "charcreate_btn_female:top", RandomIcon = Sheet + "charcreate_btn_random:key", GuideIcon = Sheet + "charcreate_icon_guide:alpha",
        BackIcon = "component_v1#export_lobbyicon_exit:alpha";
    public static readonly string[] Pictures = [MaleIcon, FemaleIcon, RandomIcon, GuideIcon, BackIcon];
    /// <summary>The looks in a row where the screen has room for them; a small one shows as many as a finger can press.</summary>
    const int TilesInRow = 5;
    const uint SkinGround = 0xf3c9a5, TileGround = 0x4a4d52;

    public static (PhoneWindowHost Host, PhoneWindow Page) For(string movie, CreateView view, Action released, PhoneKit kit)
    {
        var page = new PhoneCreateWindow(kit, view);
        return (new PhoneCreateHost(movie, page, released), page);
    }

    public readonly CreateView View;
    /// <summary>Gives the text of a "$key" in the player's language.</summary>
    public Func<string, string> Translate = static k => k;
    string T(string key) => Translate(key);

    readonly PhoneArea panel, looks, side, options, corner;
    readonly PhoneRect content;
    PhoneRect film;

    public PhoneCreateWindow(PhoneKit kit, CreateView view) : base(kit, dims: false)
    {
        View = view;
        int edge = M.S(28), g = M.Gap, top = M.SafeTop + edge, bottom = M.SafeBottom - edge;
        int width = Math.Min(M.S(1340), M.SafeRight - M.Screen.Width / 2), left = M.SafeRight - width;
        panel = AddArea("panel", 0, 0);
        panel.Look = PhoneLook.Window;
        panel.Box = new PhoneRect(left, 0, M.Screen.Width - left, M.Screen.Height);
        int tabs = M.S(330), under = top + M.Button + g, foot = bottom - M.Foot;
        content = new PhoneRect(left + edge + tabs + g, under, M.SafeRight - edge - (left + edge + tabs + g), foot - g - under);
        looks = AddArea("looks", 0, 0, list: true);
        looks.Look = PhoneLook.None;
        looks.Box = content;
        corner = AddArea("back", 0, 0);
        corner.Look = PhoneLook.None;
        corner.Box = new PhoneRect(M.SafeLeft + edge, top, M.S(330), M.Button);
        int room = Math.Min(M.S(820), M.Screen.Width * 34 / 100 - M.SafeLeft - edge);
        side = AddArea("change", 0, 0);
        side.Look = PhoneLook.Window;
        side.Box = new PhoneRect(M.SafeLeft + edge, under, room, bottom - under);
        options = AddArea("options", 0, 0, list: true);
        options.Look = PhoneLook.None;
        options.Box = side.Box;
        view.CentredSize = (M.Screen.Width, M.Screen.Height);
        view.CoversStage = true;
        view.Back = StepBack;
        view.Moved = MarkAll;
        view.Slid = () => Mark(options);
    }

    protected override bool Framed => false;
    protected override PhoneRect Covers => panel.Box;
    protected override void AskClose() => View.Leave();
    public void Closed() => Rest();
    public override (PhoneArea Area, PhoneRect Box, string Movie)? Film => (side, film, View.Custom?.Movie ?? "");
    /// <summary>What takes the taps beside the panel, empty while it is not there.</summary>
    internal PhoneRect Side => View.Custom != null ? side.Box : default;
    internal PhoneRect Corner => corner.Box;

    string Off => View.Busy || View.Leaving ? "" : null;

    protected override void BeforeSettle()
    {
        base.BeforeSettle();
        side.Hidden = options.Hidden = View.Custom == null;
        if (View.Custom == null) { film = default; return; }
        int g = M.Gap, pad = 2 * g, wide = side.Box.W - 2 * pad, high = Math.Min((int)(wide * CreateWindow.FilmHeight / CreateWindow.FilmWidth), side.Box.H * 36 / 100);
        int across = (int)(high * CreateWindow.FilmWidth / CreateWindow.FilmHeight);
        film = new PhoneRect(side.Box.X + (side.Box.W - across) / 2, side.Box.Y + pad, across, high);
        int from = film.Bottom + g + M.Text(56) + g;
        options.Box = new PhoneRect(side.Box.X + pad, from, wide, side.Box.Bottom - pad - from);
    }

    protected override void Build(PhoneArea area)
    {
        if (area == panel) BuildPanel();
        else if (area == looks) BuildLooks();
        else if (area == corner) corner.Parts.Add(Kit.Button("back", corner.Box, T("$s_charcreate_select_char"), View.Leave, why: Off, size: M.S(44), icon: BackIcon, iconHeight: M.S(56)));
        else if (area == side) BuildSide();
        else if (area == options) BuildOptions();
    }

    void BuildPanel()
    {
        int g = M.Gap, edge = M.S(28), top = M.SafeTop + edge, bottom = M.SafeBottom - edge, left = panel.Box.X + edge, right = M.SafeRight - edge, h = M.Button, middle = top + h / 2;
        int tabs = content.X - g - left, gender = M.S(176);
        panel.Parts.Add(new PhonePart { Name = "paper", Kind = PhoneKind.Panel, Look = PhoneLook.Panel, Box = panel.Box });
        panel.Parts.Add(Kit.Button("guide", new PhoneRect(left, top, tabs, h), T("$s_charcreate_btn_guide"), View.Guide, why: Off, size: M.S(44), icon: GuideIcon, iconHeight: M.S(64), row: "head"));
        Gender("female", right - gender, 1, FemaleIcon);
        Gender("male", right - 2 * gender - g, 0, MaleIcon);
        int x = content.X + g, room = right - 2 * gender - 3 * g - x;
        if (View.Server.Length > 0) panel.Parts.Add(Kit.Text("server", CharacterListView.PlainName(View.Server), M.Text(48), PhoneKit.White, x, middle, width: room));
        void Gender(string name, int at, int which, string icon) => panel.Parts.Add(Mark(Kit.Button(name, new PhoneRect(at, top, gender, h), null, () => View.PickGender(which), View.Gender == which ? PhoneLook.Yellow : PhoneLook.Grey, why: Off, icon: icon, iconHeight: M.S(88), row: "head"), View.Gender == which));

        int from = content.Y, pitch = (bottom - from + g) / CreateView.Categories;
        for (int i = 0; i < CreateView.Categories; i++)
        {
            int category = i;
            bool on = View.Category == i;
            var box = new PhoneRect(left, from + i * pitch, tabs, pitch - g);
            var tab = new PhonePart { Name = "category " + Number(i), Kind = PhoneKind.Field, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Clicks = true, Tap = () => View.Open(category), Chosen = on, Why = Off, Row = "categories" };
            int chip = M.S(44), word = g + M.S(12), inside = tabs - 2 * g - word - chip;
            Kit.Put(tab, T(CreateView.Names[i]), M.S(46), on ? PhoneKit.Gold : PhoneKit.White, box.X + word, box.Y + box.H / 2, inside);
            if (View.Line(i).Color is { } color)
            {
                var at = new PhoneRect(box.Right - g - chip, box.Y + (box.H - chip) / 2, chip, chip);
                tab.Icons.Add(new PhoneIcon(PhoneIcon.Fill, at, 0xffffff));
                tab.Icons.Add(new PhoneIcon(PhoneIcon.Fill, Inner(at, M.S(4)), color));
            }
            panel.Parts.Add(tab);
        }

        int foot = bottom - M.Foot, random = Math.Min(M.S(400), content.W * 45 / 100);
        panel.Parts.Add(Kit.Button("random", new PhoneRect(content.X, foot, random, M.Foot), T("$s_charcreate_random_select"), View.Random, why: Off, size: M.S(44), icon: RandomIcon, iconHeight: M.S(64), row: "foot"));
        panel.Parts.Add(Kit.Button("create", new PhoneRect(content.X + random + g, foot, right - content.X - random - g, M.Foot), T("$s_charcreate_create"), View.Create, PhoneLook.Yellow, why: Off, size: M.S(56), row: "foot"));
    }

    static PhonePart Mark(PhonePart p, bool chosen) { p.Chosen = chosen; return p; }
    static PhoneRect Inner(PhoneRect r, int by) => new(r.X + by, r.Y + by, r.W - 2 * by, r.H - 2 * by);
    static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

    void BuildLooks()
    {
        var l = looks.List;
        int g = M.Gap, y = 0;
        Begin(l, content);
        int width = l.View.W;
        var chosen = View.Chosen >= 0 ? View.Items[View.Chosen] : null;
        if (View.Category != CreateView.Skin)
        {
            int size = M.Text(42), line = PhoneKit.LinePitch(size);
            string name = chosen?.Name ?? View.Line(Math.Max(0, View.Category)).Name;
            if (!string.IsNullOrEmpty(name)) l.Parts.Add(Kit.Text("item name", name, size, PhoneKit.White, 0, line / 2, width: width));
            y = line + g;
            int columns = Math.Clamp((width + g) / (M.Tap + g), 1, TilesInRow), tile = (width - (columns - 1) * g) / columns;
            for (int i = 0; i < View.Items.Count; i++)
            {
                int index = i;
                var item = View.Items[i];
                bool on = i == View.Chosen;
                var box = new PhoneRect(i % columns * (tile + g), y + i / columns * (tile + g), tile, tile);
                var p = new PhonePart { Name = "item " + Number(i), Kind = PhoneKind.Field, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Clicks = true, Tap = () => View.Pick(index), Chosen = on, Why = Off, Row = "items" };
                var inner = Inner(box, M.S(on ? 10 : 6));
                p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, inner, item.SkinGround ? SkinGround : TileGround));
                if (!string.IsNullOrEmpty(item.Icon)) p.Icons.Add(new PhoneIcon(item.Icon, inner) { WhenRead = true });
                if (item.Editable)
                {
                    int gear = M.S(48);
                    p.Icons.Add(new PhoneIcon("gear", new PhoneRect(inner.Right - gear, inner.Bottom - gear, gear, gear), PhoneKit.White));
                }
                l.Parts.Add(p);
            }
            y += (View.Items.Count + columns - 1) / columns * (tile + g) + g;
        }
        if (View.Colors.Count > 0)
        {
            int columns = Math.Max(4, (width + g) / (M.Tap + g)), cell = (width - (columns - 1) * g) / columns, high = Math.Max(M.Tap, cell * 3 / 4);
            for (int i = 0; i < View.Colors.Count; i++)
            {
                int index = i;
                bool on = i == View.ChosenColor;
                var box = new PhoneRect(i % columns * (cell + g), y + i / columns * (high + g), cell, high);
                var p = new PhonePart { Name = "color " + Number(i), Kind = PhoneKind.Field, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Clicks = true, Tap = () => View.PickColor(index), Chosen = on, Why = Off, Row = "colors" };
                p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, Inner(box, M.S(on ? 16 : 6)), View.Colors[i]));
                l.Parts.Add(p);
            }
            y += (View.Colors.Count + columns - 1) / columns * (high + g);
        }
        End(l, content, y - g, M.Tap + g);
    }

    void Begin(PhoneList l, PhoneRect box)
    {
        l.Clear();
        l.Rim = M.Rim;
        l.View = new PhoneRect(box.X, box.Y, box.W - M.S(20), box.H);
    }

    void End(PhoneList l, PhoneRect box, int content, int row)
    {
        l.Row = row;
        l.Content = Math.Max(0, content);
        l.Bar = content > l.View.H ? new PhoneRect(box.Right - M.S(6), box.Y, M.S(6), box.H) : default;
        l.Sized();
    }

    void BuildSide()
    {
        if (View.Custom is not { } c) return;
        side.Parts.Add(new PhonePart { Name = "paper", Kind = PhoneKind.Panel, Look = PhoneLook.Panel, Box = side.Box });
        var ground = new PhonePart { Name = "film", Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = film };
        ground.Icons.Add(new PhoneIcon(PhoneIcon.Fill, film, 0xffffff));
        side.Parts.Add(ground);
        int size = M.Text(48), high = M.Text(56);
        side.Parts.Add(Kit.Text("change name", c.Name, size, PhoneKit.White, options.Box.X, film.Bottom + M.Gap + high / 2, width: options.Box.W));
    }

    void BuildOptions()
    {
        var l = options.List;
        Begin(l, options.Box);
        int g = M.Gap, y = 0, width = l.View.W, size = M.Text(42), line = PhoneKit.LinePitch(size);
        if (View.Custom is not { } c) { End(l, options.Box, 0, line); return; }
        for (int i = 0; i < View.Sliders; i++)
        {
            int slider = i;
            string name = Number(i);
            l.Parts.Add(Kit.Text("label " + name, T(View.LabelOf(i)), size, PhoneKit.White, 0, y + line / 2, width: width));
            Kit.Slider(l.Parts, name, new PhoneRect(0, y + line, width, M.Button), View.ShareOf(i), Off == null ? share => View.Slide(slider, share) : null);
            y += line + M.Button + g;
        }
        if (c.Positions.Count > 0)
        {
            l.Parts.Add(Kit.Text("label places", T("$s_charcreate_position"), size, PhoneKit.White, 0, y + line / 2, width: width));
            y += line + g / 2;
            int columns = Math.Max(3, (width + g) / (M.Tap + M.S(20) + g)), cell = (width - (columns - 1) * g) / columns;
            for (int i = 0; i < c.Positions.Count; i++)
            {
                int index = i;
                bool on = i == c.Picked;
                var box = new PhoneRect(i % columns * (cell + g), y + i / columns * (cell + g), cell, cell);
                var p = new PhonePart { Name = "place " + Number(i), Kind = PhoneKind.Field, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Clicks = true, Tap = () => View.Place(index), Chosen = on, Why = Off, Row = "places" };
                if (!string.IsNullOrEmpty(c.Positions[i])) p.Icons.Add(new PhoneIcon(c.Positions[i], Inner(box, M.S(14))) { WhenRead = true });
                l.Parts.Add(p);
            }
            y += (c.Positions.Count + columns - 1) / columns * (cell + g);
        }
        End(l, options.Box, y - g, line);
    }
}

sealed class PhoneCreateHost : PhoneWindowHost
{
    readonly PhoneCreateWindow page;
    readonly Action released;
    AsSprite side, corner;
    (double X, double Y, double Scale) place = (0, 0, 1);

    public PhoneCreateHost(string movie, PhoneCreateWindow page, Action released) : base(movie, page, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.page, this.released) = (page, released);
        page.View.Opening = Build;
        page.View.Report = (name, args) => Send(name, args);
        page.View.Moved += Fit;
        page.Translate = Localize;
    }
    protected override (double Open, double Close)? FadeOnly => (0.4, 0.25);
    protected override void Built(AsMovieClip e)
    {
        side = Box(e, "m_custom", 1, 1);
        corner = Box(e, "m_btns", 1, 1);
        Fit();
        page.MarkAll();
    }

    protected override void Placed(double x, double y, double scale) { place = (x, y, scale); Fit(); }

    // the character between the panels belongs to the hand
    void Fit()
    {
        if (side == null) return;
        side.visible = !page.Side.Empty;
        Put(side, page.Side);
        Put(corner, page.Corner);
        void Put(AsSprite box, PhoneRect r) => CreateWindowHost.Put(box, (r.X - place.X) / place.Scale, (r.Y - place.Y) / place.Scale, Math.Max(1, r.W) / place.Scale, Math.Max(1, r.H) / place.Scale);
    }

    public override void Release()
    {
        released();
        page.Closed();
    }
}
