using System.Globalization;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The build mode's list of pieces drawn by the engine (<see cref="CubePaletteWindow"/>) from the pictures of the game's own movie.</summary>
public sealed partial class CubePaletteCanvas : PlacedCanvas
{
    public const string Movie = "uiugccubepalettedialog";
    const string Dialog = "ugccubepalette_dialog", Tile = "uiugccubepalettedialog_renderer", Shown = "ugccubepalette_preview_item_construction", Search = "ugccubepalette_textinput_autocomplete",
        TypeRow = "export_renderer_category", Bar = "export_scroll", Check = "export_checkboxt_black", Pay = "export_icon_payment", Tag = "export_market_mini_saletag", Light = "export_bg_goods_eff",
        Strike = "ugccubepalette_strike", Old = "ugccubepalette_strike_text", OldText = "m_textField", Ground = "m_bg", Lock = "m_lock", PayPlace = "m_payType", TagPlace = "m_saleTag", Icon = "m_icon";
    /// <summary>The scroll bars' key, which has no sign of its own: undo and redo stand on it.</summary>
    const string BlankKey = "export_scroll_btn_thumb";
    /// <summary>The own widths of a type's row and of a check with its words.</summary>
    const double TypeWide = 137, CheckWide = 120;
    const float IconSize = 70, MostStrike = 96;
    static readonly StringName NodeName = "CubePaletteCanvas";
    static readonly Func<string, string, bool> ground = static (n, _) => n is Ground, bare = static (n, c) => n is null or Ground, glow = static (_, c) => c == Light;

    readonly CubePaletteWindow win;
    readonly CubePaletteView view;

    public CubePaletteCanvas(CubePaletteWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        win = host.Window;
        view = win.View;
        Name = NodeName;
    }

    public CubePaletteWindow Window => win;

    static NativePicture TileOf(NativePictures p, bool chosen) => p.Part(Tile, "ground", ground, p.State(Tile, chosen ? "selected_up" : "up").End, Transform2D.Identity);
    static NativePicture GlowOf(NativePictures p, bool chosen) => p.Part(Tile, "glow", glow, p.State(Tile, chosen ? "selected_over" : "over").End, Transform2D.Identity);
    static NativePicture LockOf(NativePictures p, string symbol) => p.Part(symbol, "lock", static (n, _) => n == Lock, 0, Transform2D.Identity);
    static NativePicture ShownGround(NativePictures p) => p.Part(Shown, "ground", bare, 0, Transform2D.Identity);
    static NativePicture PayOf(NativePictures p, string icon) => p.Get(Pay, p.FrameOf(Pay, icon));

    public static void Ask(NativePictures p)
    {
        Frame(p, Dialog);
        AskBar(p, Bar, CubePaletteWindow.BarWide, CubePaletteWindow.ListHigh - 2 * CubePaletteWindow.Arrow, CubePaletteWindow.TypeBarHigh - 2 * CubePaletteWindow.Arrow);
        AskStretched(p, TypeRow, CubePaletteWindow.TypeWidth / TypeWide);
        AskStretched(p, DropDown, CubePaletteWindow.DropWidth / DropDownWide);
        AskStretched(p, ListRow, (CubePaletteWindow.DropWidth - 2) / ListRowWide);
        p.Get(ListGround);
        AskStretched(p, Check, CubePaletteWindow.CheckWidth / CheckWide);
        AskStretched(p, Search, CubePaletteWindow.SearchWidth / EntryWide);
        Rests(p, Magnifier); Rests(p, Cross); Rests(p, BlankKey);
        foreach (bool chosen in new[] { false, true }) { TileOf(p, chosen); GlowOf(p, chosen); }
        LockOf(p, Tile); LockOf(p, Shown); ShownGround(p); p.Get(Tag); AskStrikes(p, Strike, MostStrike);
        foreach (string s in new[] { "m_itemName", "m_stackCount", "m_salePrice" }) Only(p, Shown, s);
        Only(p, Old, OldText);
        foreach (int kind in new[] { 1, 3, 4, 5, 6, 7, 9, 10 }) PayOf(p, CubePaletteContext.IconName(kind, 0));
    }

    protected override string BarOf(int list) => Bar;
    protected override bool InBox(int list) => list == 1;
    protected override bool HasLight => false;
    protected override string EntrySymbol => Search;
    protected override bool EntryLights => false;
    protected override string EntryHint => "$s_ugc_cube_palette_dialog_search_item";

    // ---- the window and the piece that was chosen

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        var at = At(CubePaletteWindow.PreviewX, CubePaletteWindow.PreviewY);
        DrawPicture(back, ShownGround(pics), at);
        if (view.Preview is not { } shown) return;
        var piece = shown.Cube;
        GroundIcon(new Rect2(at + PlaceIn(Shown, Icon, 40, 37), new Vector2(IconSize, IconSize)), piece.IconPath);
        if (piece.IsLocked) DrawPicture(front, LockOf(pics, Shown), at);
        DrawWrapped(back, Field(Shown, "m_itemName"), piece.Name, at, whole: true);
        if (shown.Counts) One(back, Shown, "m_stackCount", Digits(shown.Placed) + " / " + Digits(shown.Have), at + At(CountMargin / 2, 0));
        if (!piece.Buyable) return;
        DrawPicture(back, PayOf(pics, piece.PaymentIcon), at + PlaceIn(Shown, PayPlace, 122, 8));
        long price = piece.SalePrice, before = piece.OriginPrice;
        var now = Field(Shown, "m_salePrice");
        double room = now.Rect.Size.X - 4;
        if (price < before)
        {
            var old = Field(Old, OldText);
            var corner = at + PlaceIn(Shown, "m_strikeText", 9, 8);
            string was = NumberText.Group(Digits(before)), costs = NumberText.Group(Digits(price));
            // both stand on one line, each in its half when the two would meet
            double wide = WidthOf(old, was), half = (now.Rect.End.X - old.Rect.Position.X) / 2 - 8;
            if (wide + WidthOf(now, costs) > 2 * half) { wide = Math.Min(wide, half); room = Math.Min(room, half); }
            One(back, old, was, corner, wide);
            DrawPicture(back, StrikeOf(pics, Strike, wide - 4), corner + At(2, 0) + PlaceIn(Old, "m_strike", 0, 10));
        }
        One(back, now, NumberText.Group(Digits(price)), at, room);
    }

    /// <summary>The left margin of the count's text, which the middle of the line leaves out.</summary>
    const double CountMargin = 4;
    static string Digits(long n) => n.ToString(CultureInfo.InvariantCulture);
    Vector2 PlaceIn(string symbol, string child, double x, double y) => pics.PlaceOf(symbol, child) ?? At(x, y);

    protected override Face? FaceOf(in Place p)
    {
        int i = p.Index;
        switch ((CubePaletteSpot)p.Part)
        {
            case CubePaletteSpot.Type: return new(TypeRow, view.Types[i].Label) { Wide = TypeWide, Lower = 5.5f, Selected = view.IsType(i) };
            case CubePaletteSpot.Main or CubePaletteSpot.Sub or CubePaletteSpot.Order:
                var spot = (CubePaletteSpot)p.Part;
                var choices = win.ChoicesOf(spot);
                int at = win.ChosenOf(spot);
                return new(DropDown, (uint)at < (uint)choices.Count ? choices[at].Label : "") { Wide = DropDownWide, Selected = win.Dropped == spot };
            case CubePaletteSpot.Choice: return Choice(p, win.ChoicesOf(win.Dropped)[i].Label, i == win.ChosenOf(win.Dropped));
            case CubePaletteSpot.Usable: return CheckFace("$s_ugc_cube_palette_dialog_useable", view.UsableOnly, CubePaletteWindow.UndoX - CubePaletteWindow.UsableX);
            case CubePaletteSpot.Owned: return CheckFace("$s_ugc_cube_palette_dialog_ownership", view.CanAskOwned && view.OwnedOnly, CubePaletteWindow.SearchX - CubePaletteWindow.OwnedX);
            case CubePaletteSpot.Undo: return new(BlankKey) { Sign = StepSign.Undo };
            case CubePaletteSpot.Redo: return new(BlankKey) { Sign = StepSign.Redo };
            case CubePaletteSpot.Magnifier: return new(Magnifier);
            case CubePaletteSpot.Destroy: return new(Cross);
            default: return null;
        }
    }

    /// <summary>A check whose words may run on up to what follows it, <paramref name="next"/> from its left edge. Words of another size,
    /// smaller for that room or larger by the text option, keep the middle of the movie's line beside their box; its field is higher than
    /// the line.</summary>
    Face CheckFace(string label, bool on, double next)
    {
        var words = Named(pics.Get(Check), TextField);
        var room = words.Rect with { Size = new Vector2((float)next - 6 - words.Rect.Position.X, words.Rect.Size.Y) };
        bool middle = LargeText || TextWidth(words, Words(label)) > room.Size.X - 4;
        if (middle)
        {
            float line = assets.LineRatios(words.Style.FontClass).Height * words.Style.Size * words.Scale.Y;
            room.Position -= new Vector2(0, (TextPainter.TextRect(room, words.Scale).Size.Y - line) / 2);
        }
        return new(Check, label) { Wide = CheckWide, Selected = on, Room = room, Middle = middle };
    }

    protected override void DrawBox(DrawLayer back, DrawLayer front)
    {
        var (x, y, high) = win.DropBox;
        DrawChoices(back, x, y, CubePaletteWindow.DropWidth, high);
    }

    // ---- the pieces, a row of ten at a time

    protected override void DrawRow(int list, int row, RowView v)
    {
        if (list != 0) return;
        var pieces = view.Pieces;
        int from = row * CubePaletteWindow.Columns;
        for (int n = 0; n < CubePaletteWindow.Columns; n++)
        {
            int i = from + n;
            var at = At(n * CubePaletteWindow.Cell, 0);
            DrawPicture(v.Under, TileOf(pics, i == view.Row && i < pieces.Count), at);
            if (i < pieces.Count) RowIcon(v, new Rect2(at + PlaceIn(Tile, Icon, 12, 12), new Vector2(IconSize, IconSize)), pieces[i].IconPath);
        }
        if (from >= pieces.Count) return;
        var signs = RowLayer(v);
        for (int i = from; i < Math.Min(pieces.Count, from + CubePaletteWindow.Columns); i++)
        {
            var piece = pieces[i];
            var at = At((i - from) * CubePaletteWindow.Cell, 0);
            if (piece.Buyable) DrawPicture(signs, PayOf(pics, piece.PaymentIcon), at + PlaceIn(Tile, PayPlace, 66, 8));
            if (piece.IsLocked) DrawPicture(signs, LockOf(pics, Tile), at);
            if (win.Under == i && GlowOf(pics, i == view.Row) is var lit)
            {
                DrawPicture(signs, lit, at);
                if (lit.HasAdd) DrawPicture(v.Add, lit, at, true);
            }
            if (view.SaleOf(piece) is not { } sale) continue;
            var tag = pics.Get(Tag);
            var corner = at + PlaceIn(Tile, TagPlace, 1, 1);
            DrawPicture(v.Over, tag, corner);
            foreach (var t in tag.Texts) One(v.Over, t, sale, corner);
        }
    }
}
