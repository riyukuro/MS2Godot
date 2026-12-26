using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The notice tab at the left edge, drawn from <see cref="NativeNoticeDialog"/>: the panel, its title, the web button and the handle
/// from the player's own movie file, and the page the browser draws. Nothing of the slide is drawn again: the layers move.
/// </summary>
public sealed partial class NoticeDialogCanvas : NativeWindowCanvas
{
    public const string Movie = "uinoticedialog";
    const string Window = "UINoticeDialog_fla.popup_webbanner_2", Back = Window + "/@1,0", HandleButton = "UINotice_OpenButton", WebButton = "UINotice_MaviewButton";
    const int TitleDepth = 9;
    static readonly StringName NodeName = "NoticeDialog";
    static readonly Transform2D BackPlace = new(1, 0, 0, 2.346f, 0, 0);

    readonly NativeNoticeDialog part;
    DrawLayer back, beside, page, front, words;
    Part handle, web;
    PictureText title;
    float titleX;
    NoticePage sprite;

    public NoticeDialogCanvas(NativeNoticeDialog part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    /// <summary>All the pictures of the tab.</summary>
    public static void Ask(NativePictures pics)
    {
        pics.Get(Back, 0, BackPlace);
        pics.FieldAt(Window, TitleDepth, 0);
        Rests(pics, HandleButton);
        Rests(pics, WebButton);
    }

    protected override void Make()
    {
        back = NewLayer();
        beside = NewLayer();
        DrawPicture(back, pics.Get(Back, 0, BackPlace), Vector2.Zero);
        DrawPicture(beside, pics.Get(Back, 0, BackPlace), Vector2.Zero);
        page = NewLayer();
        front = NewLayer();
        handle = NewPart(HandleButton, 0, DrawButton, NewLayer(front));
        words = NewLayer(front);
        web = NewPart(WebButton, 1, DrawButton, NewLayer(front));
        title = pics.FieldAt(Window, TitleDepth, 0) ?? throw new InvalidOperationException($"{Movie} has no title in {Window}");
        titleX = pics.PlaceOf(Window, "textField")?.X ?? 0;
    }

    static void Reveal(DrawLayer l, bool on) => RenderingServer.CanvasItemSetVisible(l.Id, on);

    static Vector2 At(Ms2.Avm2.Flash.RectD r) => new((float)r.X, (float)r.Y);

    void DrawButton(Part p) => DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame), Vector2.Zero);

    protected override void Fill()
    {
        var at = new Transform2D(0, new Vector2(part.X, 0));
        Put(back, at);
        Put(front, at);
        bool out_ = !part.Away;
        Reveal(back, out_);
        // on a phone the open panel stands beside the screen's cutout: it goes on to the edge of the glass, turned round
        bool wide = out_ && part.Room > 0;
        if (wide) Put(beside, new Transform2D(new Vector2(-1, 0), new Vector2(0, 1), new Vector2(part.X, 0)));
        Reveal(beside, wide);
        Reveal(words, out_);
        Reveal(web.Layer, out_);
        Put(handle.Layer, new Transform2D(0, At(part.HandleArea)));
        string state = StateOf(NativeNoticeDialog.HandleHit);
        ShowNew(handle, !part.Open ? state : state switch { "down" => "selected_down", "over" => "selected_over", _ => "selected_up" });
        ShowNew(web, StateOf(NativeNoticeDialog.WebHit));
        if (part.TakeAnew()) Write();
        if (sprite != null)
        {
            sprite.Visible = out_ && sprite.Texture != null;
            sprite.Position = At(part.PageArea) + new Vector2(part.X, 0);
        }
        part.Drawn();
    }

    string StateOf(object hit) => ReferenceEquals(part.Held, hit) ? "down" : ReferenceEquals(part.Hovered, hit) ? "over" : "up";

    void ShowNew(Part p, string state) { if (p.State != state) Show(p, state); }

    void Write()
    {
        words.Clear();
        DrawRich(words, title, assets.Str("$s_notice_dialog_title"), new Vector2(titleX, part.TitleY));
        Put(web.Layer, new Transform2D(0, At(part.Web)));
        var picture = part.Page is { } address ? image(address) : null;
        if (picture != null && sprite == null) AddChild(sprite = new NoticePage(page.Id));
        if (sprite == null) return;
        sprite.Texture = picture;
        if (picture == null) return;
        var area = part.PageArea;
        sprite.Scale = new Vector2((float)(area.W / picture.GetWidth()), (float)(area.H / picture.GetHeight()));
    }
}

/// <summary>The browser's page: a node of its own, for the browser finds where the mouse is on the page by it. It is drawn in the layer
/// over the panel's frame, which stays where it is: the node has the whole way of the slide.</summary>
internal partial class NoticePage : Sprite2D
{
    readonly Rid layer;

    public NoticePage() { }

    internal NoticePage(Rid layer) { this.layer = layer; Centered = false; }

    public override void _Notification(int what)
    {
        if (what == NotificationEnterCanvas && layer.IsValid) RenderingServer.CanvasItemSetParent(GetCanvasItem(), layer);
    }
}
