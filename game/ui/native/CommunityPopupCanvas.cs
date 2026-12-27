using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The one-line ticker, drawn from <see cref="NativeCommunityPopup"/>: the panel, the line in its lane and the light that runs over
/// both, from the player's own movie file. The line is drawn once and its layer moves; the light plays on layers that only move and
/// fade.
/// </summary>
public sealed partial class CommunityPopupCanvas : NativeWindowCanvas
{
    public const string Movie = "uicommunitypopup";
    const string Popup = "UICommunityPopup/m_popupText", Back = Popup + "/@1,0", Light = "UICommunityPopup/m_eff";
    const int FieldDepth = 4;
    /// <summary>The field of a line that runs starts at its place, not at the edge its box in the file has.</summary>
    const float Inset = 2;
    static readonly StringName NodeName = "CommunityPopup";
    static readonly Transform2D BackPlace = new(6.875f, 0, 0, 1.071f, 0, 0);
    static readonly Vector2 LightAt = new(2, 2);
    static readonly Rect2 Lane = new((float)NativeCommunityPopup.Lane.X, (float)NativeCommunityPopup.Lane.Y,
        (float)NativeCommunityPopup.Lane.W, (float)NativeCommunityPopup.Lane.H);

    readonly NativeCommunityPopup part;
    DrawLayer line;
    NoticeFilm film;
    PictureText field;
    Vector2 at;

    public CommunityPopupCanvas(NativeCommunityPopup part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    /// <summary>All the pictures of the ticker.</summary>
    public static void Ask(NativePictures pics)
    {
        pics.Get(Back, 0, BackPlace);
        pics.FieldAt(Popup, FieldDepth, 0);
        NoticeFilm.Ask(pics, Light);
    }

    protected override void Make()
    {
        DrawPicture(NewLayer(), pics.Get(Back, 0, BackPlace), Vector2.Zero);
        var lane = NewLayer();
        RenderingServer.CanvasItemSetCustomRect(lane.Id, true, Lane);
        RenderingServer.CanvasItemSetClip(lane.Id, true);
        line = NewLayer(lane);
        field = pics.FieldAt(Popup, FieldDepth, 0) ?? throw new InvalidOperationException($"{Movie} has no field in {Popup}");
        var light = NewLayer();
        RenderingServer.CanvasItemSetTransform(light.Id, new Transform2D(0, LightAt));
        film = new NoticeFilm(this, pics, light, Light);
    }

    protected override void Fill()
    {
        if (part.TakeAnew()) Write();
        var to = new Vector2(part.X + Inset, at.Y);
        if (to != at) RenderingServer.CanvasItemSetTransform(line.Id, new Transform2D(0, at = to));
        film.Show(part.Glow);
        part.Drawn();
    }

    void Write()
    {
        var style = StyleOf(field);
        part.Letters(style.Size);       // the line may be laid out again, and marks itself: it is drawn here
        part.TakeAnew();
        line.Clear();
        // larger letters stand in the middle of the panel too
        float more = (float)(Ms2.Avm2.Flash.TextMeasure.LineHeight(style.FontClass, style.Size, 0) - Ms2.Avm2.Flash.TextMeasure.LineHeight(style.FontClass, field.Style.Size, 0));
        at = new Vector2(part.X + Inset, NativeCommunityPopup.FieldY - more / 2);
        RenderingServer.CanvasItemSetTransform(line.Id, new Transform2D(0, at));
        var laid = LayOut(field, part.Text);
        DrawText(line, field, laid, new Rect2(field.Rect.Position, new Vector2(laid.Width + 8, field.Rect.Size.Y + more)));
    }
}
