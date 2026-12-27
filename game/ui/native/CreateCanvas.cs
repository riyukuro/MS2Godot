using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The look page of the character creation drawn natively: the panel with the categories, the open one's items and colours, and
/// what can be changed at the shown item with its film, at the places of <see cref="CreateWindow"/>.</summary>
public sealed partial class CreateCanvas : PlacedCanvas
{
    public const string Movie = "uicharactercreatedialog";
    const string Page = "UICharacterCreateDialog_fla.bg_customizing_2", Title = "UICharacterCreateDialog_fla.txt_title_CH_28", Row = "charcreate_btn_category", RowSwatch = Row + "/m_color", Content = "charcreate_comp_content",
        Custom = "bg_custom_opt_mo", Tile = "export_renderer_edititem", TileGround = Tile + "/m_bg", Swatch = "charcreate_renderer_color", PlaceTile = "charcreate_btn_custompos",
        MaleButton = "charcreate_btn_male", FemaleButton = "charcreate_btn_female", RandomButton = "charcreate_btn_random", BackButton = "charcreate_btn_prev", CreateButton = "export_btn_lobby_main",
        CornerButton = "export_icon_btn_lobby", GuideSign = "charcreate_icon_guide", Label = "export_custom_label_slidertxt", Gauge = "export_slider_gauge", Track = "track", Fill = "m_statusBar", Knob = "export_btn_spread";
    /// <summary>The faint light that runs along the panel, over all that stands on it.</summary>
    const string PanelLight = Page + "/m_eff";
    static readonly StringName NodeName = "CreateCanvas";

    static readonly Func<string, string, bool> panel = static (n, _) => n == "m_bg", server = static (n, _) => n == "m_serverName", still = static (_, c) => c != "export_effect_particle1",
        rowFace = static (n, _) => n is not ("m_item" or "m_color"), rowItem = static (n, _) => n == "m_item", any = static (_, _) => true,
        line = static (n, _) => n == "m_line", colorGround = static (n, _) => n == "m_colorBG", colorSign = static (n, _) => n != "m_colorBG", gear = static (n, _) => n == "m_editable", customName = static (n, _) => n == "m_name",
        customSigns = static (n, _) => n is not ("m_bg" or "m_name");
    /// <summary>The depths of the open category's sheet and of the line at its top; of a tile's chosen ground and of its light.</summary>
    const int SheetDepth = 16, TopDepth = 24, ChosenDepth = 3, LightDepth = 11, SwatchFace = 2;
    static readonly Vector2 titleAt = new(42, 96), lineAt = new(0, -5), cornerOff = new(-3, -2), signAt = new(24, 12), createOff = new(-1, 0), trackAt = new(16, 22), placeIcon = new(3, 3), swatchAt = new(353, 10);
    static readonly Vector2 trackSize = new((float)CreateWindow.TrackWidth, 8.6f);
    static readonly Color faint = new(1, 1, 1, 0.75f);
    /// <summary>How far the sheet reaches up over the open row.</summary>
    const double SheetOver = 7.6;
    /// <summary>The word on the free place against its text field, measured on the movie: 13 for 14.</summary>
    const float FreeSize = 13f / 14;
    const float ServerSize = 40, FilmRim = 2, PlaceIconWidth = 48, PlaceIconHeight = 48;

    readonly CreateWindow win;
    readonly WindowFilm film;
    readonly List<DrawLayer> places = [];
    DrawLayer ground, custom, gauges, light, placeRoot;
    bool lit;

    public CreateCanvas(CreateWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        Name = NodeName;
        win = host.Window;
        film = new WindowFilm(this, assets.Packs);
    }

    protected override void Make()
    {
        ground = NewLayer(); custom = NewLayer(); gauges = NewLayer();
        base.Make();
        light = NewLayer(true);
        placeRoot = NewLayer();     // the places' pictures lie on their buttons
    }

    static NativePicture Panel(NativePictures p) => p.Part(Page, "panel", panel, 0, Transform2D.Identity);
    static NativePicture ServerText(NativePictures p) => p.Part(Page, "server", server, 0, Transform2D.Identity);
    static NativePicture TitleText(NativePictures p) => p.Part(Title, "still", still, p.State(Title, "popup").End, Transform2D.Identity);
    static NativePicture Sheet(NativePictures p) => p.Part(Content, "sheet", any, p.State(Content, "_open_down").End, Transform2D.Identity, from: SheetDepth, to: SheetDepth);
    static NativePicture Top(NativePictures p) => p.Part(Content, "top", any, p.State(Content, "_open_down").End, Transform2D.Identity, from: TopDepth, to: TopDepth);
    static NativePicture Between(NativePictures p) => p.Part(Content, "line", line, p.State(Content, "_open_down").End, Transform2D.Identity);
    static NativePicture RowItem(NativePictures p, bool open) => p.Part(Row, "item", rowItem, open ? p.State(Row, "selected_up").End : 0, Transform2D.Identity);
    static NativePicture RowColor(NativePictures p) => p.Part(RowSwatch, "ground", colorGround, 0, Transform2D.Identity);
    static NativePicture RowColorSign(NativePictures p) => p.Part(RowSwatch, "sign", colorSign, 0, Transform2D.Identity);
    static NativePicture ColorGround(NativePictures p) => p.Part(Swatch, "ground", colorGround, 0, Transform2D.Identity);
    static NativePicture Gear(NativePictures p) => p.Part(Tile, "gear", gear, 0, Transform2D.Identity);
    static NativePicture ChosenGround(NativePictures p) => p.Part(Tile, "chosen", any, p.State(Tile, "selected_up").End, Transform2D.Identity, from: ChosenDepth, to: ChosenDepth);
    /// <summary>The cells of the last rows that hold nothing.</summary>
    static NativePicture NoItem(NativePictures p) => p.Get(TileGround, p.State(TileGround, "disabled").First);
    static NativePicture NoColor(NativePictures p) => p.Get(Swatch, p.State(Swatch, "disabled").End);
    static NativePicture GroundOf(NativePictures p, bool skin) => p.Get(TileGround, p.State(TileGround, skin ? "skin" : "normal").First);
    static NativePicture CustomSigns(NativePictures p) => p.Part(Custom, "signs", customSigns, 0, Transform2D.Identity);
    static NativePicture CustomName(NativePictures p) => p.Part(Custom, "name", customName, 0, Transform2D.Identity);
    static NativePicture NoPlace(NativePictures p) => p.Get(PlaceTile, p.State(PlaceTile, "disabled").End);

    public static void Ask(NativePictures p)
    {
        Panel(p); ServerText(p); TitleText(p); Sheet(p); Top(p); Between(p); RowItem(p, false); RowItem(p, true); RowColor(p); RowColorSign(p); ColorGround(p); NoItem(p); NoColor(p); Gear(p); ChosenGround(p);
        GroundOf(p, false); GroundOf(p, true); CustomSigns(p); CustomName(p); NoPlace(p);
        p.Fitted(Custom, "m_bg", 0, new Vector2((float)CreateWindow.CustomWidth, (float)CreateWindow.CustomLeast));
        p.Fitted(Gauge, Track, 0, trackSize);
        p.Get(GuideSign); p.Get(Label); p.Sweep(PanelLight);
        Rests(p, Row, f => p.Part(Row, "face", rowFace, f, Transform2D.Identity));
        Rests(p, Tile, f => p.Part(Tile, "face", any, f, Transform2D.Identity, from: LightDepth, to: LightDepth));
        Rests(p, Swatch, f => p.Part(Swatch, "face", any, f, Transform2D.Identity, from: SwatchFace));
        foreach (string s in new[] { PlaceTile, MaleButton, FemaleButton, RandomButton, BackButton, CreateButton, CornerButton, Knob }) Rests(p, s);
    }

    /// <summary>The film's player, null before it plays (checks).</summary>
    internal VideoPlayerNode Film => film.Player;

    /// <summary>The point of the screen in the middle of a part, for scripted clicks; null for one that is not there.</summary>
    internal Vector2? PointOf(CreateSpot part, int index = 0)
    {
        for (int i = 0; i < win.Places.Count; i++)
            if (win.Places[i] is var p && p.Part == (int)part && p.Index == index) return GetGlobalTransformWithCanvas() * At(p.X + p.Width / 2, p.Y + p.Height / 2);
        return null;
    }

    protected override bool HasLight => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var view = win.View;
        ground.Clear(); custom.Clear();
        float left = At(win.PanelX, 0).X, down = At(0, win.Down).Y;
        var corner = new Vector2(left, down);
        // the panel is as high as the highest stage it was made for; a higher one stretches it
        var stretched = new Transform2D(0, new Vector2(1, (float)Math.Max(1, win.Height / CreateWindow.PanelHeight)), 0, corner);
        RenderingServer.CanvasItemSetTransform(light.Id, stretched);
        if (!lit) pics.Sweep(PanelLight).Draw(light);
        lit = true;
        RenderingServer.CanvasItemAddSetTransform(ground.Id, stretched);
        DrawPicture(ground, Panel(pics), Vector2.Zero);
        RenderingServer.CanvasItemAddSetTransform(ground.Id, Transform2D.Identity);

        var title = TitleText(pics);
        DrawPicture(ground, title, corner + titleAt);
        if (title.Texts.Count > 0) DrawTextWithin(ground, title.Texts[0], assets.Str("$s_charcreate_customize"), corner + titleAt, title.Texts[0].Rect.Size.X - 4);
        var name = Named(ServerText(pics), "m_serverName");
        if (view.ServerIcon.Length > 0) GroundIcon(new Rect2(left + (float)CreateWindow.RowX + 3, down + name.Rect.GetCenter().Y - ServerSize / 2 - 2, ServerSize, ServerSize), view.ServerIcon);
        DrawRich(ground, name with { Rect = new Rect2(name.Rect.Position, (float)(CreateWindow.RowX + CreateWindow.RowWidth) - name.Rect.Position.X, name.Rect.Size.Y) }, view.Server, corner + new Vector2(0, 3), shrinks: true);
        var (guideX, guideY) = win.GuideAt;
        pics.Get(GuideSign).Draw(Over.Id, At(guideX, guideY) + cornerOff + signAt, faint);

        if (view.Category >= 0) { DrawRows(); DrawOpened(back, front); }
        DrawCustom();
    }

    void DrawRows()
    {
        var view = win.View;
        for (int i = 0; i < CreateView.Categories; i++)
        {
            var worn = view.Line(i);
            var at = At(win.PanelX + CreateWindow.RowX, win.RowTop(i));
            if (!string.IsNullOrEmpty(worn.Name))
            {
                var t = Named(RowItem(pics, i == view.Category), "m_item");
                DrawTextWithin(Over, t, worn.Name, at, t.Rect.Size.X - 4);
            }
            if (worn.Color is not { } color) continue;
            RowColor(pics).Draw(Over.Id, at + swatchAt, Rgb(color));
            DrawPicture(Over, RowColorSign(pics), at + swatchAt);
        }
    }

    static Color Rgb(uint c) => new((c >> 16 & 0xff) / 255f, (c >> 8 & 0xff) / 255f, (c & 0xff) / 255f);

    void DrawOpened(DrawLayer back, DrawLayer front)
    {
        var view = win.View;
        var (x, y) = win.Opened;
        DrawPicture(back, Sheet(pics), At(x, y));
        // the sheet lies over the open row's lower edge too; the line at its top is there where a row is above the open one
        Sheet(pics).Draw(Over.Cut(Box(x, y + CreateWindow.RowHeight - SheetOver, CreateWindow.RowWidth, SheetOver + CreateWindow.TileY - CreateWindow.RowHeight)), At(x, y));
        if (view.Category > 0) DrawPicture(Over, Top(pics), At(x, y));
        if (win.ItemRows > 0)
        {
            int chosen = view.Chosen;
            for (int i = 0; i < view.Items.Count; i++)
            {
                var item = view.Items[i];
                var (tileX, tileY) = win.ItemAt(i);
                var at = At(tileX, tileY);
                DrawPicture(back, i == chosen ? ChosenGround(pics) : GroundOf(pics, item.SkinGround), at);
                if (!string.IsNullOrEmpty(item.Icon)) GroundIcon(Box(tileX, tileY, CreateWindow.TileSize, CreateWindow.TileSize), item.Icon);
                if (item.Editable) DrawPicture(front, Gear(pics), at);
            }
            for (int i = view.Items.Count; i % CreateWindow.TilesInRow != 0; i++) DrawPicture(back, NoItem(pics), At(win.ItemAt(i).X, win.ItemAt(i).Y));
            if (view.Colors.Count > 0)
            {
                var between = Between(pics);
                DrawPicture(back, between, new Vector2(At(x, y).X, At(0, win.ColorTop).Y - between.Bounds.Position.Y) + lineAt);
            }
        }
        for (int i = 0; i < view.Colors.Count; i++)
        {
            var (colorX, colorY) = win.ColorAt(i);
            ColorGround(pics).Draw(back.Id, At(colorX, colorY), Rgb(view.Colors[i]));
        }
        for (int i = view.Colors.Count; i % CreateWindow.ColorsInRow != 0; i++) DrawPicture(back, NoColor(pics), At(win.ColorAt(i).X, win.ColorAt(i).Y));
    }

    // ---- what can be changed at the shown item

    void DrawCustom()
    {
        var c = win.View.Custom;
        var (x, y) = win.CustomAt;
        film.Show(custom, Box(x + CreateWindow.FilmX + FilmRim, y + CreateWindow.FilmY + FilmRim, CreateWindow.FilmWidth - 2 * FilmRim, CreateWindow.FilmHeight - 2 * FilmRim), c?.Movie ?? "");
        int shown = c?.Positions.Count ?? 0;
        while (places.Count < shown) places.Add(NewLayer(inside: placeRoot));
        for (int i = 0; i < places.Count; i++)
        {
            var (placeX, placeY) = i < shown ? win.PositionAt(i) : default;
            DrawIcon(places[i], i < shown ? Box(placeX + placeIcon.X, placeY + placeIcon.Y, PlaceIconWidth, PlaceIconHeight) : default, i < shown ? c.Positions[i] : null);
        }
        if (c == null) return;
        var at = At(x, y);
        DrawPicture(custom, pics.Fitted(Custom, "m_bg", 0, At(CreateWindow.CustomWidth, win.CustomHeight)), at);
        DrawPicture(custom, CustomSigns(pics), at);
        var name = Named(CustomName(pics), "m_name");
        DrawTextWithin(custom, name, c.Name, at, name.Rect.Size.X - 4);
        var label = Named(pics.Get(Label), "textField");
        for (int i = 0; i < win.View.Sliders; i++)
        {
            var (labelX, labelY) = win.SliderAt(i);
            DrawText(custom, label, assets.Str(win.View.LabelOf(i)), At(labelX, labelY));
        }
        if (shown == 0) return;
        DrawText(custom, label, assets.Str("$s_charcreate_position"), At(win.PlacesAt.X, win.PlacesAt.Y));
        var (freeX, freeY) = win.PositionAt(shown);
        var free = NoPlace(pics);
        DrawPicture(custom, free, At(freeX, freeY));
        var word = Named(free, "textField").Inside;
        DrawRich(custom, word with { Scale = word.Scale * FreeSize }, assets.Str("$s_common_custom_btn_custom"), At(freeX, freeY), middle: true, shrinks: true);
    }

    /// <summary>The filled part of every slider's track.</summary>
    protected override void FillOwn(PlacedMarks own)
    {
        gauges.Clear();
        for (int i = 0; i < win.View.Sliders; i++)
        {
            var (x, y) = win.SliderAt(i);
            var at = At(x, y) + trackAt;
            DrawPicture(gauges, pics.Fitted(Gauge, Track, 0, trackSize), at + At(1.8, 5.7));
            DrawPicture(gauges, pics.Fitted(Gauge, Fill, 0, At(6.8 + CreateWindow.SliderRange * win.View.ShareOf(i), 6)), at + At(3, 7));
        }
    }

    protected override Face? FaceOf(in Place p)
    {
        var view = win.View;
        switch ((CreateSpot)p.Part)
        {
            case CreateSpot.Category: return new(Row, CreateView.Names[p.Index]) { Part = rowFace, Selected = p.Index == view.Category };
            case CreateSpot.Item: return new(Tile) { From = LightDepth, To = LightDepth, Part = any, Selected = p.Index == view.Chosen };
            case CreateSpot.Color: return new(Swatch) { Part = any, From = SwatchFace, Selected = p.Index == view.ChosenColor };
            case CreateSpot.Position: return new(PlaceTile) { Selected = p.Index == view.Custom?.Picked };
            case CreateSpot.Slider:
                // the place reaches past the track, so that the knob is easy to take at both ends
                var (x, y) = win.SliderAt(p.Index);
                return new(Knob) { Off = At(x + CreateWindow.ThumbX + CreateWindow.SliderRange * view.ShareOf(p.Index) - p.X, y + CreateWindow.ThumbY - p.Y) };
            case CreateSpot.Male: return new(MaleButton) { Selected = view.Gender == 0 };
            case CreateSpot.Female: return new(FemaleButton) { Selected = view.Gender == 1 };
            case CreateSpot.Random: return new(RandomButton, "$s_charcreate_random_select");
            case CreateSpot.Back: return new(BackButton, "$s_charcreate_select_char");
            case CreateSpot.Create: return new(CreateButton, "$s_charcreate_create") { Off = createOff, Most = LobbyButtonRoom };
            case CreateSpot.Guide: return new(CornerButton, "$s_charcreate_btn_guide") { Off = cornerOff, Middle = true };
            default: return null;
        }
    }
}
