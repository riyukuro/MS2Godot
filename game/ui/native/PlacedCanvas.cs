using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The picture of a <see cref="PlacedWindow"/>. A window's own canvas says which picture lies on a place (<see cref="FaceOf"/>), what a row
/// of a list shows (<see cref="DrawRow"/>) and what is around them; the states of the buttons, the lists that scroll under their views and
/// their bars are drawn here from the same places the mouse and the pad use.
/// </summary>
/// <remarks>A scroll moves one canvas item and draws only the rows that come in. A button is drawn again when its own state changes.</remarks>
public abstract partial class PlacedCanvas : GuildCanvasBase
{
    protected const string Entry = "export_input_text_for_rbtn", DropDown = "export_dropdown_ani", ListGround = "export_scrollinglist_black", ListRow = "export_renderer_dropdown",
        Magnifier = "export_btn_search", Cross = "export_btn_cancel_s", Exit = "export_btn_exit", CheckBox = "export_checkbox_white", WoodBar = "export_scroll_wood", ButtonA = "export_btn_type_a";
    /// <summary>How wide those are by themselves.</summary>
    protected const double EntryWide = 90, DropDownWide = 90, ListRowWide = 171, CheckBoxWide = 120, ListGroundSize = 20;
    /// <summary>The room for the words on the lobby's yellow button of 218: its field goes from edge to edge.</summary>
    protected const double LobbyButtonRoom = 196;
    /// <summary>The most width of a button's line that keeps some of the button free at both sides (<see cref="Face.Most"/>); the symbol's field is as wide as the button.</summary>
    protected static double LineIn(in Place p, double edge = 4) => p.Width - 2 * Math.Max(edge, p.Width * 0.06);
    /// <summary>What the longest line leaves free at each side of the window's buttons of this kind, for a check.</summary>
    public IEnumerable<(double Free, double Wide)> FreeBeside(int part) => onWindow.Buttons.Where(b => b.Hit.Part == part && b.Line > 0).Select(b => ((b.Size.X - b.Line) / 2.0, (double)b.Size.X));

    /// <summary>The picture of a place: a symbol with states and the text in it.</summary>
    protected readonly record struct Face(string Symbol, string Label = null)
    {
        /// <summary>The symbol's own size when the place stretches it, 0 when it is drawn as it is.</summary>
        public double Wide { get; init; }
        public double High { get; init; }
        /// <summary>The letters are as much larger as the picture; else they stay as they are.</summary>
        public bool Letters { get; init; }
        public bool Selected { get; init; }
        /// <summary>The one state it is in whatever the mouse does; null: as the place is.</summary>
        public string State { get; init; }
        /// <summary>The text has markup.</summary>
        public bool Html { get; init; }
        /// <summary>The text stands halfway down its room.</summary>
        public bool Middle { get; init; }
        /// <summary>Those of the symbol's children that are drawn; null for all.</summary>
        public Func<string, string, bool> Part { get; init; }
        /// <summary>Between which depths they are.</summary>
        public int From { get; init; } = int.MinValue;
        public int To { get; init; } = int.MaxValue;
        /// <summary>The pieces from that depth on are faint while the button is off: the movie brightens them by a filter. 0 for none.</summary>
        public int Fades { get; init; }
        /// <summary>The colour the pieces from <see cref="Fades"/> on take then, more than 1 makes them lighter; null for faint ones. Without
        /// <see cref="Fades"/> all of the button takes it with its label, in any state.</summary>
        public Color? Faded { get; init; }
        /// <summary>The room of the text in the place instead of the symbol's own field.</summary>
        public Rect2? Room { get; init; }
        /// <summary>The text may take several lines and is made smaller until it fits; the field is stretched with the place, its letters are not.</summary>
        public bool Wraps { get; init; }
        /// <summary>The room for several lines, which the text takes when one line would have to be smaller there than <see cref="Least"/> of its size.</summary>
        public Rect2? Broken { get; init; }
        public float Least { get; init; }
        /// <summary>The one line stays where the file has it and grows both ways with the text size.</summary>
        public bool Grows { get; init; }
        /// <summary>The most width of the line, 0 for its field's.</summary>
        public double Most { get; init; }
        public Color? Color { get; init; }
        /// <summary>How much lower the text stands than the symbol has it.</summary>
        public float Lower { get; init; }
        /// <summary>How much larger its letters are than the symbol's.</summary>
        public float Grown { get; init; } = 1;
        /// <summary>How much further right the text stands, and so much less room it has.</summary>
        public float TextX { get; init; }
        /// <summary>Where the picture stands from the place's corner.</summary>
        public Vector2 Off { get; init; }
        /// <summary>It is the ground of a row: the row's icons lie over it, and all its other buttons.</summary>
        public bool Under { get; init; }
        /// <summary>It lies over everything of its row, its signs too.</summary>
        public bool Above { get; init; }
        /// <summary>The pieces from that depth on lie over the light of those below. 0: the light is over all.</summary>
        public int Over { get; init; }
        /// <summary>The picture on a corner button of the lobby (<see cref="CornerIcon"/>).</summary>
        public string Icon { get; init; }
        /// <summary>The sign of ours on a blank key (<see cref="StepSign"/>), null for none.</summary>
        public string Sign { get; init; }

        /// <summary>Its light comes and goes: the symbol's state has it as a clip of its own.</summary>
        public bool Pulses { get; init; }

        public bool Equals(Face o) => Symbol == o.Symbol && Label == o.Label && Wide == o.Wide && High == o.High && Letters == o.Letters && Selected == o.Selected && Room == o.Room && Color == o.Color && Lower == o.Lower && TextX == o.TextX && Grown == o.Grown && Under == o.Under && Above == o.Above && Broken == o.Broken && Least == o.Least && Off == o.Off && Part == o.Part && From == o.From && To == o.To && State == o.State && Middle == o.Middle && Fades == o.Fades && Faded == o.Faded && Over == o.Over && Wraps == o.Wraps && Grows == o.Grows && Most == o.Most && Html == o.Html && Icon == o.Icon && Sign == o.Sign && Pulses == o.Pulses;
        public override int GetHashCode() => Symbol?.GetHashCode() ?? 0;
    }

    protected sealed class Button
    {
        public Part Part;
        public DrawLayer Add, Top;
        public PlaceHit Hit;
        public Face Face;
        public Vector2 At, Size;
        public Color Tone = Colors.White;
        public bool Used, Fresh;
        /// <summary>The most width its line was given when it was drawn.</summary>
        public float Line;
        /// <summary>Its place among those that show, from the back to the front.</summary>
        public int Order = -1;
    }

    /// <summary>Buttons that move together: those of the window, of the box over it, or of a row.</summary>
    protected sealed class Group { public DrawLayer Root; public readonly List<Button> Buttons = new(); internal int Used; }

    /// <summary>Item slots that move together, those of the window or of a row.</summary>
    internal sealed class SlotGroup { public DrawLayer Root; public readonly List<int> Slots = new(); public int Used; }

    /// <summary>A row of a list that shows, from the back to the front: what is under its icons and buttons, and what is over them.</summary>
    protected sealed class RowView
    {
        internal int Row = -1;
        internal DrawLayer Root, IconRoot;
        internal readonly List<DrawLayer> Icons = new();
        internal int IconsUsed;
        internal Group Buttons, Grounds, Tops;
        internal DrawLayer Signs;
        internal readonly SlotGroup Slots = new();
        internal DrawLayer Light;
        internal bool Lit, Faded;
        public DrawLayer Under, Add, Over;
        internal readonly List<DrawLayer> Turned = new();
        internal int TurnedUsed;
        /// <summary>Where the row's top is on the screen, for the rows its underlines take.</summary>
        public float Top { get; internal set; }
    }

    sealed class ListView
    {
        public RowList List;
        public DrawLayer Cut, Moved, Track;
        public Rect2 View;
        public readonly List<RowView> Rows = new();
        public int Version = -1;
        public Part Up, Down, Thumb;
        public string Bar;
        public double BarHeight = -1, ThumbY, ThumbHeight;
    }

    readonly PlacedWindow win;
    public PlacedWindow Drawn => win;
    ListView[] lists;
    Group onWindow, onBox;
    DrawLayer back, sweep, front, over, entry, boxBack, boxFront, iconRoot;
    /// <summary>What stands on the window's buttons and stays there in all their states (<see cref="DrawGround"/>).</summary>
    protected DrawLayer Over => over;
    /// <summary>What the slots of <see cref="GroundSlot"/> stand in.</summary>
    protected DrawLayer SlotLayer => onGround.Root;
    /// <summary>What the window's own buttons lie in.</summary>
    protected DrawLayer ButtonLayer => onWindow.Root;
    /// <summary>What is behind everything: a layer in it lies over its pictures and under all else.</summary>
    protected DrawLayer Back => back;
    readonly List<DrawLayer> icons = new();
    int iconsUsed;
    readonly SlotGroup onGround = new();
    Part line;
    NativeFieldView field;

    protected PlacedCanvas(string movie, NativeWindowHost host, PlacedWindow window, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(movie, host, window, assets, art, image, missing)
    {
        win = window;
        win.FinishTyping = f => As3View.FinishComposition(f);
    }

    protected static Rect2 Box(double x, double y, double w, double h) => new((float)x, (float)y, (float)w, (float)h);

    // ---- what a window's canvas says

    /// <summary>What is behind everything (<paramref name="back"/>) and what lies over the lists' rows but under no button (<paramref name="front"/>).</summary>
    protected abstract void DrawGround(DrawLayer back, DrawLayer front);
    /// <summary>The picture of a place, null when what is around it shows it.</summary>
    protected abstract Face? FaceOf(in Place p);
    protected virtual void DrawRow(int list, int row, RowView view) { }
    /// <summary>The box that lies over the window: behind and in front of its buttons.</summary>
    protected virtual void DrawBox(DrawLayer back, DrawLayer front) { }
    /// <summary>The symbol of a list's bar, whose children are the arrows, the thumb and the track; null for one the window draws itself.</summary>
    protected virtual string BarOf(int list) => WoodBar;
    /// <summary>The icons of a list's rows stand on the rows' buttons, which are the grounds of them.</summary>
    protected virtual bool IconsOnButtons(int list) => false;
    /// <summary>The bar of a list that has nothing to scroll shows all the same.</summary>
    protected virtual bool BarStays(int list) => true;
    /// <summary>Such a bar has its groove, not only its two arrows.</summary>
    protected virtual bool TrackStays(int list) => true;
    /// <summary>How far beyond the list its rows still show: a frame that stands out over the first row's edge.</summary>
    protected virtual double RimOf(int list) => 0;
    /// <summary>The list is in the box that lies over the window, over what <see cref="DrawBox"/> puts behind.</summary>
    protected virtual bool InBox(int list) => false;
    /// <summary>The words an empty text field shows.</summary>
    protected virtual string EntryHint => null;
    protected virtual Color HintColor => new(0xaaaaaaff);
    protected virtual string EntrySymbol => Entry;
    /// <summary>The field to type in lights under the mouse too, not only while it is written in.</summary>
    protected virtual bool EntryLights => true;
    protected virtual float LightY => TitleLightY;
    /// <summary>A light goes over the title bar. A window without one asks for its pictures with <see cref="AskPlain"/>.</summary>
    protected virtual bool HasLight => true;
    /// <summary>The layer the lists with their bars, or the window's own buttons, are drawn in, for a window whose parts come in one
    /// after the other; null for the window itself. It is made before <see cref="Make"/> of this class runs.</summary>
    protected virtual DrawLayer ListsIn => null;
    /// <inheritdoc cref="ListsIn"/>
    protected virtual DrawLayer ButtonsIn => null;
    /// <summary>The layer the items of <see cref="GroundSlot"/> stand in, null for the window itself.</summary>
    protected virtual DrawLayer SlotsIn => null;
    /// <summary>The slots with a light under the mouse: <see cref="OnWindow"/> for those of the window, or a list of one row; null for none.</summary>
    protected virtual int? LitSlots => null;
    protected const int OnWindow = -1;
    /// <summary>What a slot's item shows, for a window that knows its slots by their names.</summary>
    protected virtual bool Members(string binding, List<(string Name, object Value)> into) => false;

    // ---- the pictures

    /// <summary>What a dialog's symbol shows by itself: its pieces without a name, and the ground some give one.</summary>
    protected static NativePicture Frame(NativePictures p, string dialog) => p.Part(dialog, "frame", static (n, _) => n is null or "m_bg", 0, Transform2D.Identity);

    /// <summary>The coins the game's own texts name.</summary>
    protected const string MesoCoin = "export_common_icon_meso", MeratCoin = "export_common_icon_merat";
    /// <summary>The coins of a price's text (<see cref="NativePictures.InText"/>).</summary>
    protected static void AskCoins(NativePictures p) { foreach (string coin in Ms2.Ui.Shop.MeratMarketRows.PriceCoins) p.InText(coin); }

    /// <summary>What every such window shows. The heights are those of its bars.</summary>
    protected static void AskCommon(NativePictures p, string bar, double width, params double[] heights)
    {
        AskTitleLight(p);
        AskPlain(p, bar, width, heights);
    }
    /// <summary>The same without the light: for a window whose title bar has none.</summary>
    protected static void AskPlain(NativePictures p, string bar, double width, params double[] heights)
    {
        p.Get("export_label_title");
        Rests(p, Exit);
        if (bar != null) AskBar(p, bar, width, heights);
    }
    /// <summary>A bar of <see cref="BarOf"/> at the heights a window has it.</summary>
    protected static void AskBar(NativePictures p, string bar, double width, params double[] heights)
    {
        Rests(p, bar + "/upArrow"); Rests(p, bar + "/downArrow"); Rests(p, bar + "/thumb"); p.Get(bar + "/track", OffOf(p, bar));
        foreach (double h in heights) p.Fitted(bar, "track", 0, At(width, h));
    }
    /// <summary>The frame of a bar's groove when there is nothing to scroll.</summary>
    static int OffOf(NativePictures p, string bar) => p.State(bar + "/track", "disabled").End;
    /// <summary>The states of a symbol at the size a place gives it, and at its own for its text.</summary>
    protected static void AskStretched(NativePictures p, string symbol, double by, double byHeight = 1, Func<string, string, bool> part = null)
    {
        var size = Scaled(by, byHeight);
        if (part != null) { Rests(p, symbol, f => { p.Part(symbol, "face", part, f, size); p.Part(symbol, "face", part, f, Transform2D.Identity); }); return; }
        Rests(p, symbol, f => { p.Get(symbol, f, size); p.Get(symbol, f); });
    }

    static readonly Func<string, string, bool> anyOf = static (_, _) => true;
    /// <summary>A frame of a child that has no class of its own, where the symbol has the child in its frame <paramref name="outer"/>.</summary>
    protected static NativePicture ChildAt(NativePictures p, string symbol, string child, int frame, int outer = 0) => p.Part(symbol, child, anyOf, frame, Transform2D.Identity, within: child, outer: outer);

    /// <summary>The links of a laid out text, as far as its field shows them.</summary>
    protected static void AddLinks(List<LinkBox> into, RichText block, PictureText t, Vector2 at)
    {
        var corner = at + t.Rect.Position + new Vector2(TextPainter.Gutter, TextPainter.Gutter);
        foreach (var link in block.Links)
        {
            var line = block.Lines[link.Line];
            if (line.Top < t.Rect.Size.Y) into.Add(new(link.Url, corner.X + link.From, corner.Y + line.Top, link.To - link.From, line.Height));
        }
    }

    /// <summary>A text that may be a "$key".</summary>
    protected string Words(string s) => s is ['$', ..] ? assets.Str(s) : s;

    // ---- layers, from the back to the front

    protected override void Make()
    {
        pics.PlaysAs(SlotOver, "over");
        back = NewLayer(); sweep = NewLayer(true);
        lists = new ListView[win.Lists.Count];
        for (int i = 0; i < lists.Length; i++)
        {
            if (!InBox(i)) MakeList(i);
        }
        iconRoot = NewLayer();
        onGround.Root = NewLayer(inside: SlotsIn);
        if (LitSlots == OnWindow) MakeGlow();
        front = NewLayer();
        if (win.Field != null)
        {
            line = NewPart(EntrySymbol, 0, DrawEntry);
            entry = NewLayer();
            field = NewField(entry, win.Field);
        }
        // a button may stand on the line that is written in
        onWindow = new Group { Root = NewLayer(inside: ButtonsIn) };
        over = NewLayer(inside: ButtonsIn);
        for (int i = 0; i < lists.Length; i++) if (!InBox(i)) MakeBar(i);
        boxBack = NewLayer();
        for (int i = 0; i < lists.Length; i++) if (InBox(i)) { MakeList(i); MakeBar(i); }
        onBox = new Group { Root = NewLayer() };
        boxFront = NewLayer();
    }

    void MakeList(int i)
    {
        var v = lists[i] = new ListView { List = win.Lists[i], Cut = NewLayer(inside: ListsIn) };
        v.Moved = NewLayer(inside: v.Cut);
    }

    void MakeBar(int i)
    {
        var v = lists[i];
        if ((v.Bar = BarOf(i)) == null) return;
        v.Track = NewLayer(inside: ListsIn);
        v.Up = NewPart(v.Bar + "/upArrow", i, p => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), At(v.List.Bar.X, v.List.Bar.Y)), NewLayer(inside: ListsIn));
        v.Down = NewPart(v.Bar + "/downArrow", i, p => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), At(v.List.Bar.X, v.List.Bar.Y + v.List.Bar.Arrow + v.List.Bar.Track)), NewLayer(inside: ListsIn));
        v.Thumb = NewPart(v.Bar + "/thumb", i, p => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame, Scaled(1, v.List.Bar.ThumbHeight / pics.Get(p.Symbol).Bounds.Size.Y)), At(v.List.Bar.X, v.List.Bar.ThumbY)), NewLayer(inside: ListsIn));
    }

    protected override void Fill()
    {
        var m = win.TakeMarks();
        if ((m & PlacedMarks.Content) != 0)
        {
            back.Clear(); sweep.Clear(); front.Clear(); over.Clear(); boxBack.Clear(); boxFront.Clear();
            if (HasLight) DrawTitleLight(back, sweep, LightY);
            onGround.Used = iconsUsed = 0;
            DrawGround(back, front);
            RestEmpty(onGround);
            for (int i = iconsUsed; i < icons.Count; i++) DrawIcon(icons[i], default, null);
            if (win.Places.Over != int.MaxValue) DrawBox(boxBack, boxFront);
        }
        bool content = (m & PlacedMarks.Content) != 0;
        if ((m & (PlacedMarks.Content | PlacedMarks.Scrolled)) != 0) for (int i = 0; i < lists.Length; i++) FillList(i, m);
        if ((m & (PlacedMarks.Content | PlacedMarks.Scrolled | PlacedMarks.States)) != 0) FillButtons(content);
        if ((m & (PlacedMarks.States | PlacedMarks.Content | PlacedMarks.Scrolled)) != 0) foreach (var v in lists) FillBar(v, content);
        if (field != null && (m & (PlacedMarks.Search | PlacedMarks.States | PlacedMarks.Content)) != 0) FillEntry();
        if ((m & ~(PlacedMarks.States | PlacedMarks.Content | PlacedMarks.Scrolled | PlacedMarks.Search)) is not PlacedMarks.None and var own) FillOwn(own);
        FillMore(m);
        LightSlot();
    }
    /// <summary>What a window draws with parts of its own, after all else.</summary>
    protected virtual void FillMore(PlacedMarks m) { }
    protected virtual void FillOwn(PlacedMarks own) { }

    protected override bool Moves => win.Field is { Focused: true } || cooling > 0 || base.Moves;
    protected override void Move(double delta)
    {
        base.Move(delta);
        field?.Frame(delta);
        if (cooling > 0) RunClocks(delta);
    }

    // ---- the lists

    void FillList(int index, PlacedMarks m)
    {
        var v = lists[index];
        var l = v.List;
        double rim = RimOf(index);
        var view = Box(l.X - rim, l.Y - rim, l.Width + 2 * rim, l.Height + 2 * rim);
        if (v.View != view)
        {
            v.View = view;
            RenderingServer.CanvasItemSetCustomRect(v.Cut.Id, true, view);
            RenderingServer.CanvasItemSetClip(v.Cut.Id, true);
        }
        RenderingServer.CanvasItemSetTransform(v.Moved.Id, new Transform2D(0, l.Sideways ? At(l.X - l.Bar.First, l.Y) : At(l.X, l.Y - l.Bar.First)));
        int marked = l.TakeMarked();
        if (v.Version != l.Version)
        {
            v.Version = l.Version;
            foreach (var r in v.Rows) r.Row = -1;
        }
        else if (marked >= 0) foreach (var r in v.Rows) if (r.Row == marked) r.Row = -1;
        int first = l.First, end = l.End;
        var screen = GetGlobalTransformWithCanvas();
        foreach (var r in v.Rows) if (r.Row < first || r.Row >= end) r.Row = -1;
        for (int row = first; row < end; row++)
        {
            if (Shown(v, row) != null) continue;
            var r = Free(v);
            r.Row = row;
            RenderingServer.CanvasItemSetTransform(r.Root.Id, new Transform2D(0, l.Sideways ? At(l.Top(row), 0) : At(0, l.Top(row))));
            RenderingServer.CanvasItemSetVisible(r.Root.Id, true);
            r.Top = (screen * (l.Sideways ? At(0, l.Y) : At(0, l.Y - l.Bar.First + l.Top(row)))).Y;
            r.Under.Clear(); r.Add.Clear(); r.Over.Clear(); r.Signs?.Clear();
            for (int i = 0; i < r.TurnedUsed; i++) r.Turned[i].Clear();
            r.TurnedUsed = 0;
            if (r.Faded) RowFade(r, 1);
            r.IconsUsed = r.Slots.Used = 0;
            if (r.Lit) { r.Lit = false; r.Light.Clear(); }
            DrawRow(index, row, r);
            RestEmpty(r.Slots);
            for (int i = r.IconsUsed; i < r.Icons.Count; i++) DrawIcon(r.Icons[i], default, null);
            foreach (var b in r.Buttons.Buttons) b.Fresh = true;
            if (r.Grounds != null) foreach (var b in r.Grounds.Buttons) b.Fresh = true;
            if (r.Tops != null) foreach (var b in r.Tops.Buttons) b.Fresh = true;
        }
        foreach (var r in v.Rows) if (r.Row < 0) RenderingServer.CanvasItemSetVisible(r.Root.Id, false);
    }

    DrawLayer grown;
    /// <summary>One icon of the rows is larger than the others, the one under the mouse. Row -1: none.</summary>
    protected void GrowIcon(int list, int row, int icon, Vector2 middle, float by)
    {
        var l = row >= 0 && Shown(lists[list], row) is { } r && icon < r.IconsUsed ? r.Icons[icon] : null;
        if (l == grown) return;
        if (grown != null) RenderingServer.CanvasItemSetTransform(grown.Id, Transform2D.Identity);
        if (l != null) RenderingServer.CanvasItemSetTransform(l.Id, new Transform2D(new Vector2(by, 0), new Vector2(0, by), middle * (1 - by)));
        grown = l;
    }

    static RowView Shown(ListView v, int row)
    {
        foreach (var r in v.Rows) if (r.Row == row) return r;
        return null;
    }

    RowView Free(ListView v)
    {
        foreach (var free in v.Rows) if (free.Row < 0) return free;
        var root = NewLayer(inside: v.Moved);
        var r = new RowView { Root = root, Under = NewLayer(inside: root) };
        bool above = IconsOnButtons(Array.IndexOf(lists, v));
        if (!above) r.IconRoot = NewLayer(inside: root);
        r.Slots.Root = NewLayer(inside: root);
        if (LitSlots is >= 0 and var lit && v == lists[lit]) MakeGlow(root);
        r.Buttons = new Group { Root = NewLayer(inside: root) };
        if (above) r.IconRoot = NewLayer(inside: root);
        r.Add = NewLayer(true, root);
        r.Over = NewLayer(inside: root);
        v.Rows.Add(r);
        return r;
    }

    /// <summary>An icon in a row, between what is under and over its buttons.</summary>
    /// <param name="cut">A picture wider than its box loses its sides.</param>
    /// <param name="gray">Without its colours.</param>
    protected void RowIcon(RowView r, Rect2 box, string path, Color? tone = null, float? cut = null, bool gray = false)
    {
        if (r.IconsUsed == r.Icons.Count) r.Icons.Add(NewLayer(inside: r.IconRoot));
        RenderingServer.CanvasItemSetSelfModulate(r.Icons[r.IconsUsed].Id, tone ?? Colors.White);
        SetGray(r.Icons[r.IconsUsed], gray);
        DrawIcon(r.Icons[r.IconsUsed++], box, path, cut);
    }

    /// <summary>A layer over the icons the row has so far and under its buttons.</summary>
    protected DrawLayer RowLayer(RowView r)
    {
        RowIcon(r, default, null);
        return r.Icons[r.IconsUsed - 1];
    }

    /// <summary>All of a row shows as a shade of itself.</summary>
    protected static void RowFade(RowView r, float share)
    {
        r.Faded = share < 1;
        RenderingServer.CanvasItemSetModulate(r.Root.Id, new Color(1, 1, 1, share));
    }

    /// <summary>An icon on the window itself (<see cref="DrawGround"/>), under what is drawn in front.</summary>
    protected void GroundIcon(Rect2 box, string path, Color? tone = null)
    {
        if (iconsUsed == icons.Count) icons.Add(NewLayer(inside: iconRoot));
        RenderingServer.CanvasItemSetSelfModulate(icons[iconsUsed].Id, tone ?? Colors.White);
        DrawIcon(icons[iconsUsed++], box, path);
    }

    /// <summary>A light that goes on in a row, over its item. The renderer plays it.</summary>
    protected void RowSweep(RowView r, string symbol, Vector2 at, double by)
    {
        r.Light ??= NewLayer(true, r.Root);
        r.Lit = true;
        RenderingServer.CanvasItemSetTransform(r.Light.Id, new Transform2D(new Vector2((float)by, 0), new Vector2(0, (float)by), at));
        pics.Sweep(symbol).Draw(r.Light);
    }

    // ---- item slots

    sealed class SlotView { public string Name; public DrawLayer Ground, Layer, Clock; public readonly BagSlotLook Look = new(); public bool Shown, Dragged; public float Remain; public PlaceHit Hit; public Vector2 At; }
    readonly List<SlotView> slots = new();
    readonly List<(string Name, object Value)> members = new();
    const double SlotSize = 60;

    Group TopsOf(RowView r) => r.Tops ??= new Group { Root = NewLayer(inside: r.Root) };
    /// <summary>What lies over the faces that lie over everything else of the row (<see cref="Face.Above"/>).</summary>
    protected DrawLayer SignsOf(RowView r) { TopsOf(r); return r.Signs ??= NewLayer(inside: r.Root); }

    /// <summary>Letters that run along a ribbon, over all else of a row: in a layer of their own that stands turned.</summary>
    protected void DrawTurned(RowView r, PictureText t, string s, Vector2 at)
    {
        if (t.Turned is not { } turned) { DrawRich(r.Over, t, s, at, shrinks: true); return; }
        if (r.TurnedUsed == r.Turned.Count) r.Turned.Add(NewLayer(inside: r.Root));
        var l = r.Turned[r.TurnedUsed++];
        RenderingServer.CanvasItemSetTransform(l.Id, turned.Place.Translated(at));
        DrawRich(l, t with { Rect = turned.Box, Scale = Vector2.One }, s, Vector2.Zero, shrinks: true);
    }

    /// <summary>The line through the price before a reduction: four units longer than the drawn price, from where that begins.</summary>
    /// <param name="down">How far under the top of the price's field.</param>
    /// <param name="right">The price stands at the right end of its field: the line ends where it ends.</param>
    /// <param name="most">The line is no longer than this.</param>
    /// <param name="past">How far past the field's right end a line at the right ends.</param>
    protected void DrawStrike(DrawLayer l, PictureText old, string price, Vector2 at, float down = 11, bool right = false, float most = float.MaxValue, float past = -1)
    {
        float wide = Math.Min(most, DrawnWidth(old, price) + 4);
        RenderingServer.CanvasItemAddRect(l.Id, new Rect2(at + new Vector2(right ? old.Rect.End.X + past - wide : old.Rect.Position.X + 2, old.Rect.Position.Y + down), wide, 2), StrikeColor);
    }
    static readonly Color StrikeColor = Color.Color8(112, 112, 112);

    /// <summary>The line through a price of before, <paramref name="wide"/> long: it comes in steps, so that a list of prices does not make a picture for each length.</summary>
    protected static NativePicture StrikeOf(NativePictures p, string symbol, double wide) => p.Get(symbol, 0, Scaled(StrikeWidth(wide) / StrikeWide, 1));
    protected static double StrikeWidth(double wide) => Math.Ceiling(wide / StrikeStep) * StrikeStep;
    protected static void AskStrikes(NativePictures p, string symbol, double most)
    {
        for (double w = StrikeStep; w <= most; w += StrikeStep) StrikeOf(p, symbol, w);
    }
    const double StrikeStep = 8, StrikeWide = 49;

    /// <summary>What an item slot can show, for a window that has some.</summary>
    protected static void AskSlots(NativePictures p)
    {
        Only(p, "export_slot", "m_defaultSlotBg");
        foreach (string s in BagSlotLook.Symbols) p.Get(s, 0);
        p.Get(Clock, 1);
        AskSlotLight(p, SlotSize);
    }
    /// <summary>The light of the slots that are so large.</summary>
    protected static void AskSlotLight(NativePictures p, double size)
    {
        for (int f = p.Timeline(SlotOver).Frames - 1; f >= 0; f--)
            if (size == SlotSize) p.Get(SlotOver, f); else p.Get(SlotOver, f, Scaled(size / SlotSize, size / SlotSize));
    }
    /// <summary>What an item's place shows itself: the light while the mouse is on it.</summary>
    protected Face? SlotFace(in Place p) => StateOf(p.Hit) is "over" or "down" ? new(SlotOver) { Wide = SlotSize, High = SlotSize, State = "over" } : null;

    /// <summary>An item in a row, over the row's icons and under its buttons.</summary>
    /// <param name="ownSigns">The signs on the item do not grow with its slot.</param>
    protected void RowSlot(RowView r, Vector2 at, double size, WindowView view, ItemInfoSlot item, bool bare = false, bool ownSigns = false) =>
        PutSlot(r.Slots, at, size, Holds(view, item), bare ? null : EmptySlot, of: item, ownSigns: ownSigns);
    /// <summary>An item on the window itself (<see cref="DrawGround"/>).</summary>
    /// <param name="bare">Nothing is under the item.</param>
    /// <param name="ground">What is under the item, null for the ground of the slots.</param>
    /// <param name="hit">The slot's place, for the light under the mouse.</param>
    protected void GroundSlot(Vector2 at, double size, WindowView view, ItemInfoSlot item, NativePicture ground = null, bool bare = false, PlaceHit hit = default) => PutSlot(onGround, at, size, Holds(view, item), bare ? null : ground ?? EmptySlot, hit, of: item);
    /// <summary>An item by its slot's name, in a row or (null) on the window itself. Without a name nothing is on it.</summary>
    /// <param name="hit">The slot's place, for the light under the mouse.</param>
    /// <param name="ground">The empty slot is drawn below it.</param>
    protected void NamedSlot(RowView r, Vector2 at, string binding, PlaceHit hit, bool ground = true)
    {
        members.Clear();
        PutSlot(r?.Slots ?? onGround, at, SlotSize, binding != null && Members(binding, members), ground ? EmptySlot : null, hit);
    }

    /// <summary>The slot's item is on its way with the mouse: the slot shows it as the bag does.</summary>
    protected virtual bool IsDragged(ItemInfoSlot item) => false;
    /// <summary>What the slot of that name shows, null when none is drawn.</summary>
    protected BagSlotLook LookIn(string slot) => slots.Find(s => s.Shown && s.Name == slot)?.Look;

    bool Holds(WindowView view, ItemInfoSlot item) => item != null && view.Members(item, members);
    NativePicture EmptySlot => Only(pics, "export_slot", "m_defaultSlotBg");

    // the item is in members; ground: what is under it, null for nothing; of: the item's own slot, for one the mouse can take
    void PutSlot(SlotGroup g, Vector2 at, double size, bool item, NativePicture ground, PlaceHit hit = default, ItemInfoSlot of = null, bool ownSigns = false)
    {
        if (g.Used == g.Slots.Count)
        {
            g.Slots.Add(slots.Count);
            var under = NewLayer(inside: g.Root);
            slots.Add(new SlotView { Ground = under, Layer = NewLayer(inside: under) });
        }
        int i = g.Slots[g.Used++];
        var s = slots[i];
        float by = (float)(size / SlotSize);
        RenderingServer.CanvasItemSetTransform(s.Ground.Id, new Transform2D(new Vector2(by, 0), new Vector2(0, by), at));
        (s.Shown, s.Hit, s.At) = (true, hit, at);
        (s.Name, s.Dragged) = (of?.Name, of != null && IsDragged(of));
        s.Ground.Clear();
        if (ground != null) DrawPicture(s.Ground, ground, Vector2.Zero);
        s.Look.Read(item ? members : null);
        s.Look.Size = ownSigns ? size : SlotSize;
        DrawSlot(i);
        s.Remain = s.Look.Total > 0 ? s.Look.Remain : 0;
        ShowClock(s);
    }

    void RestEmpty(SlotGroup g)
    {
        for (int i = g.Used; i < g.Slots.Count; i++)
        {
            var s = slots[g.Slots[i]];
            if (!s.Shown) continue;
            s.Shown = false;
            s.Ground.Clear();
            s.Look.Clear();
            DrawSlot(g.Slots[i]);
            s.Remain = 0;
            ShowClock(s);
        }
    }

    // ---- the cooldowns over the slots

    int cooling;
    void ShowClock(SlotView s)
    {
        s.Clock?.Clear();
        cooling = 0;
        foreach (var one in slots) if (one.Remain > 0) cooling++;
        if (s.Remain <= 0) return;
        s.Clock ??= NewLayer(inside: s.Ground);
        DrawClock(s.Clock, Vector2.Zero, s.Look, s.Remain, s.Look.Total);
    }

    /// <summary>The clocks go on; one is drawn again when it has another picture or text.</summary>
    void RunClocks(double delta)
    {
        foreach (var s in slots)
        {
            if (s.Remain <= 0) continue;
            float before = s.Remain, total = s.Look.Total;
            s.Remain = Math.Max(0, before - (float)delta);
            if (s.Remain <= 0 || BagWindow.CooldownStep(s.Remain, total) != BagWindow.CooldownStep(before, total) || BagWindow.TextStep(s.Remain) != BagWindow.TextStep(before)) ShowClock(s);
        }
    }

    protected override void DrawSlot(int shown)
    {
        var s = slots[shown];
        DrawSlotLook(s.Layer, shown, s.Look, s.Dragged);
        SetDark(s.Layer, s.Look.Dark);
    }
    protected override BagSlotLook ShownLook(int shown) => shown < slots.Count ? slots[shown].Look : null;

    void LightSlot()
    {
        if (LitSlots == null) return;
        int lit = -1;
        if (win.Hover.Part >= WindowPart.First) for (int i = 0; i < slots.Count && lit < 0; i++) if (slots[i].Shown && slots[i].Hit == win.Hover) lit = i;
        GlowOn(lit, lit < 0 ? Vector2.Zero : slots[lit].At);
    }

    void FillBar(ListView v, bool content)
    {
        if (v.Bar == null) return;
        var bar = v.List.Bar;
        bool shows = bar.Track > 0 && !v.List.Hidden && (bar.Last > 0 || BarStays(v.Up.Index));
        // with nothing to scroll the groove shows its switched off frame, which some bars leave empty
        double height = !shows ? 0 : bar.Last > 0 ? bar.Track : -bar.Track;
        if (content || v.BarHeight != height)
        {
            v.BarHeight = height;
            v.Track.Clear();
            if (shows && bar.Last > 0) DrawPicture(v.Track, pics.Fitted(v.Bar, "track", 0, At(bar.Width, bar.Track)), At(bar.X, bar.Y + bar.Arrow));
            else if (shows && TrackStays(v.Up.Index))
            {
                string track = v.Bar + "/track";
                var size = pics.Get(track).Bounds.Size;
                DrawPicture(v.Track, pics.Get(track, OffOf(pics, v.Bar), Scaled(bar.Width / size.X, bar.Track / size.Y)), At(bar.X, bar.Y + bar.Arrow));
            }
        }
        if (!shows) { Hide(v.Up); Hide(v.Down); Hide(v.Thumb); return; }
        ShowBar(v.Up, WindowPart.Up); ShowBar(v.Down, WindowPart.Down);
        if (bar.Last <= 0) Hide(v.Thumb);
        else if (BarState(WindowPart.Thumb, v.Up.Index) is var held && (content || v.Thumb.State != held || v.ThumbY != bar.ThumbY || v.ThumbHeight != bar.ThumbHeight))
        {
            (v.ThumbY, v.ThumbHeight) = (bar.ThumbY, bar.ThumbHeight);
            Show(v.Thumb, held);
        }
        void ShowBar(Part p, int part) { if (BarState(part, p.Index) is var state && (content || p.State != state)) Show(p, state); }
    }

    /// <summary>A thumb that is held looks so wherever the mouse is.</summary>
    protected string BarState(int part, int list) => new PlaceHit(part, list) is var h && part == WindowPart.Thumb && win.Pressed == h ? "down" : StateOf(h);

    /// <summary>How a place looks now.</summary>
    protected string StateOf(PlaceHit hit) => !win.Enabled(hit) ? "disabled" : win.Hover != hit ? "up" : win.Pressed == hit ? "down" : "over";

    // ---- the buttons

    static readonly string[] states = ["up", "over", "down", "disabled"], selected = ["selected_up", "selected_over", "selected_down", "selected_disabled"];
    protected static string Selected(string state) => selected[Array.IndexOf(states, state)];
    /// <summary>The same with the look of the chosen one of its kind.</summary>
    protected string LookOf(PlaceHit hit) => StateOf(hit) is var state && state != "disabled" && win.Chosen(hit) ? Selected(state) : state;
    /// <summary>A part in its state, drawn again also in the same state when what it shows changed.</summary>
    protected void ShowAgain(Part p, string state, bool again) { if (again || p.State != state) Show(p, state); }

    void FillButtons(bool content)
    {
        Begin(onWindow); Begin(onBox);
        foreach (var v in lists) foreach (var r in v.Rows) if (r.Row >= 0) { Begin(r.Buttons); Begin(r.Grounds); Begin(r.Tops); }
        var places = win.Places;
        for (int i = 0; i < places.Count; i++)
        {
            var p = places[i];
            if (FaceOf(p) is not { } face) continue;
            Group g;
            Vector2 at;
            if (p.List < 0) (g, at) = (i >= places.Over ? onBox : onWindow, At(p.X, p.Y));
            else
            {
                if (Shown(lists[p.List], p.Row) is not { } r) continue;
                var l = win.Lists[p.List];
                (g, at) = (face.Under ? r.Grounds ??= new Group { Root = NewLayer(inside: r.Under) } : face.Above ? TopsOf(r) : r.Buttons, At(p.X - l.XOf(p.Row), p.Y - l.YOf(p.Row)));
            }
            var b = Take(g, p.Hit);
            // a button made for another page keeps its layer, so the order of the places is told anew
            if (b.Order != g.Used)
            {
                b.Order = g.Used;
                RenderingServer.CanvasItemSetDrawIndex(b.Part.Layer.Id, 2 * b.Order);
                RenderingServer.CanvasItemSetDrawIndex(b.Add.Id, 2 * b.Order + 1);
            }
            g.Used++;
            var size = At(p.Width, p.Height);
            bool same = !content && !b.Fresh && b.Face == face && b.At.IsEqualApprox(at) && b.Size.IsEqualApprox(size);
            string state = face.State ?? (face.Selected ? Selected(StateOf(p.Hit)) : LookOf(p.Hit));
            if (same && b.Part.State == state) continue;
            (b.Fresh, b.At, b.Size) = (false, at, size);
            if (b.Face.Symbol != face.Symbol) (b.Part.Symbol, b.Part.State) = (face.Symbol, null);
            b.Face = face;
            b.Part.Enters = face.Symbol == SlotOver;
            Show(b.Part, state);
        }
        End(onWindow); End(onBox);
        foreach (var v in lists) foreach (var r in v.Rows) if (r.Row >= 0) { End(r.Buttons); End(r.Grounds); End(r.Tops); }
        static void Begin(Group g) { if (g == null) return; g.Used = 0; foreach (var b in g.Buttons) b.Used = false; }
        static void End(Group g) { if (g != null) foreach (var b in g.Buttons) if (!b.Used && b.Hit.Any) { Hide(b.Part); b.Add?.Clear(); b.Top?.Clear(); b.Hit = default; } }
    }

    Button Take(Group g, PlaceHit hit)
    {
        Button free = null;
        foreach (var b in g.Buttons)
        {
            if (b.Used) continue;
            if (b.Hit == hit) { b.Used = true; return b; }
            if (!b.Hit.Any) free ??= b;
        }
        if (free == null)
        {
            g.Buttons.Add(free = new Button());
            var made = free;
            free.Part = NewPart(null, 0, _ => DrawButton(made), NewLayer(inside: g.Root));
            free.Add = NewLayer(true, g.Root);
        }
        (free.Used, free.Fresh, free.Hit, free.Part.State) = (true, true, hit, null);
        return free;
    }

    static readonly Color faint = new(1, 1, 1, 0.375f);
    static readonly Func<string, string, bool> anything = static (_, _) => true;
    static NativePicture Below(NativePictures p, string symbol, int frame, int depth, double by = 1, double byHeight = 1) => p.Part(symbol, "below", anything, frame, Scaled(by, byHeight), to: depth - 1);
    static NativePicture Above(NativePictures p, string symbol, int frame, int depth, double by = 1, double byHeight = 1) => p.Part(symbol, "above", anything, frame, Scaled(by, byHeight), from: depth);
    /// <summary>Asks for a button with a check that is faint while it is off.</summary>
    protected static void AskCheck(NativePictures p, string symbol, double by = 1, double byHeight = 1)
    {
        if (by == 1 && byHeight == 1) Rests(p, symbol); else AskStretched(p, symbol, by, byHeight);
        int off = p.State(symbol, "disabled").End;
        Below(p, symbol, off, CheckMark, by, byHeight); Above(p, symbol, off, CheckMark, by, byHeight);
    }

    /// <summary>Asks for a button whose upper pieces lie over its light.</summary>
    protected static void AskOver(NativePictures p, string symbol, int depth) => Rests(p, symbol, end => { Below(p, symbol, end, depth); Above(p, symbol, end, depth); });

    void DrawButton(Button b)
    {
        var (part, face) = (b.Part, b.Face);
        var at = b.At + face.Off;
        double by = face.Wide > 0 ? b.Size.X / face.Wide : 1, byHeight = face.High > 0 ? b.Size.Y / face.High : 1;
        bool own = by == 1 && byHeight == 1;
        if (((face.Fades == 0 ? face.Faded : null) ?? Colors.White) is var tone && tone != b.Tone) RenderingServer.CanvasItemSetModulate(part.Layer.Id, b.Tone = tone);
        var pic = face.Part != null ? pics.Part(part.Symbol, "face", face.Part, part.Frame, own ? Transform2D.Identity : Scaled(by, byHeight), from: face.From, to: face.To) : own ? pics.Get(part.Symbol, part.Frame) : pics.Get(part.Symbol, part.Frame, Scaled(by, byHeight));
        b.Add.Clear(); b.Top?.Clear();
        if (face.Pulses) { DrawPulse(part.Layer, b.Add, part.Symbol, own ? Transform2D.Identity : Scaled(by, byHeight), at, part.Frame); return; }
        if (face.Over > 0)
        {
            var below = Below(pics, part.Symbol, part.Frame, face.Over);
            DrawPicture(part.Layer, below, at);
            if (below.HasAdd) DrawPicture(b.Add, below, at, true);
            DrawPicture(b.Top ??= NewLayer(inside: b.Add), Above(pics, part.Symbol, part.Frame, face.Over), at);
            return;
        }
        if (face.Fades > 0 && part.State == "disabled")
        {
            DrawPicture(part.Layer, Below(pics, part.Symbol, part.Frame, face.Fades, by, byHeight), at);
            Above(pics, part.Symbol, part.Frame, face.Fades, by, byHeight).Draw(part.Layer.Id, at, face.Faded ?? faint);
            return;
        }
        DrawPicture(part.Layer, pic, at);
        if (pic.HasAdd) DrawPicture(b.Add, pic, at, true);
        if (face.Sign != null) StepSign.Draw(part.Layer, face.Sign, new Rect2(at, b.Size), part.State);
        if (string.IsNullOrEmpty(face.Label)) return;
        var t = Named(own || face.Letters ? pic : face.Part != null ? pics.Part(part.Symbol, "face", face.Part, part.Frame, Transform2D.Identity, from: face.From, to: face.To) : pics.Get(part.Symbol, part.Frame), TextField);
        if (face.Wraps)
        {
            if (face.Room is { } whole) t = t with { Rect = whole };
            var stretch = new Vector2((float)by, (float)byHeight);
            Lines(part.Layer, t with { Rect = t.Rect with { Size = t.Rect.Size * stretch } }, Words(face.Label), at + t.Rect.Position * (stretch - Vector2.One), face.Middle);
            return;
        }
        if (face.Broken is { } lines && TextWidth(t, Words(face.Label)) * face.Least > lines.Size.X - 4)
        {
            // no word is broken: the longest one has to fit too
            float word = Words(face.Label).Split(' ').Max(w => TextWidth(t, w)), across = lines.Size.X - 6;
            if (word > across) t = t with { Style = t.Style.OfSize(t.Style.Size * across / word) };
            Lines(part.Layer, t with { Rect = lines }, Words(face.Label), at, true);
            return;
        }
        if (face.Grows) { One(part.Layer, t, Words(face.Label), at, face.Most, face.Color); return; }
        if (face.Room is { } room) t = t with { Rect = room };
        else if (!own && !face.Letters) t = t with { Rect = new Rect2(t.Rect.Position, t.Rect.Size + new Vector2(b.Size.X - (float)(face.Wide > 0 ? face.Wide : b.Size.X), 0)) };
        if (face.Grown != 1) t = t with { Style = t.Style.Sized(t.Style.Grown * face.Grown) };
        if (face.TextX != 0) t = t with { Rect = new Rect2(t.Rect.Position + new Vector2(face.TextX, 0), t.Rect.Size - new Vector2(face.TextX, 0)) };
        string s = Words(face.Label);
        float wide = t.Rect.Size.X - 4;
        if (face.Html) { DrawLaid(part.Layer, t, LayOut(t, s), at, shrink: true); return; }
        if (face.Most > 0) wide = Math.Min(wide, (float)face.Most);
        b.Line = wide;
        bool middle = face.Middle || LargeText || TextWidth(t, s) > wide && !StaysAtTop(t);
        if (face.Lower != 0)
        {
            // a smaller or larger line keeps the middle of the one that stands so much lower
            float free = middle ? TextPainter.TextRect(t.Rect, t.Scale).Size.Y - assets.LineRatios(t.Style.FontClass).Height * t.Style.Size * t.Scale.Y : 0;
            t = t with { Rect = new Rect2(t.Rect.Position + new Vector2(0, face.Lower - free / 2), t.Rect.Size) };
        }
        DrawTextWithin(part.Layer, t, s, at, wide, face.Color, middle: middle);
        if (face.Icon != null) CornerIcon(part.Layer, face.Icon, part.State, at, by);
    }

    static readonly Vector2 cornerIconAt = new(24, 12);
    static readonly Color cornerIconTone = new(1, 1, 1, 0.75f);
    /// <summary>The picture in the empty field of export_icon_btn_lobby: faint at rest, whole under the mouse, a pixel lower while it is held.</summary>
    void CornerIcon(DrawLayer l, string icon, string state, Vector2 at, double by) =>
        (by == 1 ? pics.Get(icon) : pics.Get(icon, 0, Scaled(by, by))).Draw(l.Id, at + (cornerIconAt + new Vector2(0, state == "down" ? 1 : 0)) * (float)by, state == "up" ? cornerIconTone : Colors.White);

    // ---- the text field

    Place EntryPlace => win.FieldPlace ?? default;

    void FillEntry()
    {
        bool shows = win.FieldPlace != null;
        RenderingServer.CanvasItemSetVisible(entry.Id, shows);
        if (!shows) { Hide(line); return; }
        var p = EntryPlace;
        Show(line, win.Field.Focused || (EntryLights && win.Hover == p.Hit) ? "over" : "default");
        var style = StyleOf(Named(pics.Get(EntrySymbol), TextField));
        var f = win.Field.Field;
        field.Place(style.AsInput(), Box(f.x, f.y, f.width, f.height), assets.LineRatios(style.FontClass).Height * style.Size);
        if (EntryHint is { } hint) field.Hint(SearchHintIn(style, assets.Str(hint), (float)f.width - 4), HintColor);
        field.Frame(0);
    }

    void DrawEntry(Part p)
    {
        var place = EntryPlace;
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame, Scaled(place.Width / EntryWide, 1)), At(place.X, place.Y));
    }

    // ---- the box of a drop-down list

    /// <summary>The ground of a list of choices; its rows are places.</summary>
    protected void DrawChoices(DrawLayer l, double x, double y, double width, double height) => DrawPicture(l, pics.Get(ListGround, 0, Scaled(width / ListGroundSize, height / ListGroundSize)), At(x, y));
    /// <summary>A row of such a list: its text keeps the distance from the edge it has in the open list of the movie, which is wider than
    /// that of the symbol.</summary>
    protected static Face Choice(in Place p, string label, bool selected = false) =>
        new(ListRow, label) { Wide = ListRowWide, Selected = selected, Html = label?.Contains('<') == true, Room = Box(ChoiceIn, 3, p.Width - ChoiceIn, 20) };
    const double ChoiceIn = 4.65;
}
