using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The emotes drawn natively: the picture of <see cref="EmoteWindow"/>, for those done alone and those for two.</summary>
public sealed partial class EmoteCanvas : PlacedCanvas
{
    public const string Movie = "uidynamicaction", CoupleMovie = "uicoupleaction";
    const string Bar = "export_scroll", Input = "dynamicaction_button_input", Star = "BookMarkRadio", Line = "ugccubepalette_textinput_autocomplete", Favorites = "BookmarkButton", Order = "ListBtn",
        Lock = "export_slot_condition_lock";
    const double InputWide = 204.02;
    /// <summary>The depth of a tile's ground; its frame and its lights are over it.</summary>
    const int OverGround = 2;
    static readonly StringName NodeName = "EmoteCanvas";

    readonly EmoteWindowHost host;
    readonly EmoteWindow win;
    readonly EmoteView view;
    readonly string dialog, tile;

    public EmoteCanvas(EmoteWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(host.Window.View.Couple ? CoupleMovie : Movie, host, host.Window, assets, art, image, missing)
    {
        (this.host, win, view) = (host, host.Window, host.Window.View);
        (dialog, tile) = NamesOf(view.Couple);
        Name = NodeName;
    }

    static (string Dialog, string Tile) NamesOf(bool couple) => couple ? ("coupleaction_dialog_body", "coupleaction_renderer_action") : ("dynamicaction_dialog_body", "dynamicaction_renderer_action");

    static readonly Func<string, string, bool> bare = static (n, _) => n == null;
    static NativePicture GroundOf(NativePictures p, string tile) => p.Part(tile, "ground", bare, 0, Transform2D.Identity, to: OverGround - 1);

    public static void AskAlone(NativePictures p) => Ask(p, false);
    public static void AskTwo(NativePictures p) => Ask(p, true);
    static void Ask(NativePictures p, bool couple)
    {
        var (dialog, tile) = NamesOf(couple);
        bool tools = p.PlaceOf(dialog, "m_inputSearch") != null;
        var at = EmoteWindow.PlacesOf(couple, !tools);
        AskCommon(p, Bar, EmoteWindow.BarWide, at.BarHeight - 2 * EmoteWindow.Arrow);
        Frame(p, dialog);
        GroundOf(p, tile);
        foreach (string s in new[] { "up", "over", "down" }) p.Part(tile, "face", bare, p.State(tile, s).End, Transform2D.Identity, from: OverGround);
        p.Sweep(tile + "/m_new");
        if (!couple) { AskStretched(p, Input, EmoteWindow.KeyWidth / InputWide); p.Get(Lock); }
        if (!tools) return;
        Rests(p, Star); Rests(p, Favorites); Rests(p, Order); Rests(p, Magnifier); Rests(p, Cross);
        AskStretched(p, Line, EmoteWindow.SearchWidth / EntryWide);
    }

    protected override string BarOf(int list) => Bar;
    protected override string EntrySymbol => Line;
    protected override string EntryHint => "$s_ugc_cube_palette_dialog_search_item";

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, dialog), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), assets.Str("$s_dynamic_title"), At(78, 19));
    }

    const float Grown = 1.1f;
    const double IconIn = 4, IconSize = 60;

    protected override void Fill()
    {
        base.Fill();
        int on = win.LitEmote is var lit && lit < view.Emotes.Count ? lit : -1;
        int column = Math.Max(on, 0) % view.Columns;
        GrowIcon(0, on < 0 ? -1 : on / view.Columns, column, At(column * EmoteWindow.StepX + IconIn + IconSize / 2, IconIn + IconSize / 2), Grown);
    }

    protected override void DrawRow(int list, int row, RowView v)
    {
        for (int c = 0, i = row * view.Columns; c < view.Columns; c++, i++)
        {
            var at = At(c * EmoteWindow.StepX, 0);
            DrawPicture(v.Under, GroundOf(pics, tile), at);
            if (i >= view.Emotes.Count)
            {
                DrawPicture(v.Under, pics.Part(tile, "face", bare, pics.State(tile, "up").End, Transform2D.Identity, from: OverGround), at);
                if (view.HasTools && !view.HasKeys) DrawPicture(v.Under, pics.Get(Star, pics.State(Star, "disabled").End), at + At(EmoteWindow.StarIn, EmoteWindow.StarIn));
                if (view.HasKeys) DrawPicture(v.Under, pics.Get(Input, pics.State(Input, "up").End, Scaled(EmoteWindow.KeyWidth / InputWide, 1)), at + At(EmoteWindow.SlotIn, EmoteWindow.KeyY));
                continue;
            }
            var e = view.Emotes[i];
            RowIcon(v, new Rect2(at + At(IconIn, IconIn), At(IconSize, IconSize)), e.Icon);
            if (e.Locked) DrawPicture(v.Over, pics.Get(Lock), at + At(3.75, 4));
            if (!e.IsNew) continue;
            var light = pics.Sweep(tile + "/m_new");
            light.Draw(v.Over, at, false);
            light.Draw(v.Add, at, true);
        }
    }

    protected override Face? FaceOf(in Place p) => (EmoteSpot)p.Part switch
    {
        EmoteSpot.Close => new(Exit),
        EmoteSpot.Emote => new(tile) { Part = bare, From = OverGround, Off = At(-EmoteWindow.SlotIn, -EmoteWindow.SlotIn), State = win.LitEmote == p.Index && (EmoteSpot)win.Hover.Part != EmoteSpot.Emote ? "over" : null },
        EmoteSpot.Key => new(Input, win.On(p.Hit)?.Key) { Wide = InputWide, Selected = view.Waiting != 0 && win.On(p.Hit)?.Id == view.Waiting },
        EmoteSpot.Star => new(Star) { Selected = win.On(p.Hit) is { Favorite: true } },
        EmoteSpot.Magnifier => new(Magnifier),
        EmoteSpot.Cross => new(Cross),
        EmoteSpot.FavoriteOnly => new(Favorites) { Selected = view.FavoriteOnly },
        EmoteSpot.Order => new(Order) { Selected = view.Descending },
        _ => null,
    };

    protected override Node2D OwnContentOf(AsDisplayObject o)
    {
        if (!ReferenceEquals(o, host.DragSprite) || view.Find(host.DragEmote) is not { } e || image(e.Icon) is not { } icon) return null;
        return new Sprite2D { Texture = icon, Scale = new Vector2(60, 60) / icon.GetSize() };
    }
}
