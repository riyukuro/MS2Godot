using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The caption of the action key, drawn from <see cref="NativeActionTooltip"/> with the player's own movie file: the panel, the key's
/// button or a picture in its place, and the caption. It is drawn once for a text; then only its layers move and fade as it comes and
/// goes.
/// </summary>
public sealed partial class ActionTooltipCanvas : NativeWindowCanvas
{
    public const string Movie = "uiactiontooltip";
    const string Body = "actiontooltip_entity_body", Instance = "m_instance", Inside = Body + "/" + Instance;
    const string Panel = Inside + "/panel", Button = Inside + "/keyButton", Watch = Inside + "/watch", Lock = Inside + "/lock";
    const float ButtonH = 28;
    const int KeyDepth = 5, NameDepth = 6;
    static readonly StringName NodeName = "ActionTooltip";
    static readonly NoticeFilm.Rules Rules = new() { Holes = [Instance] };

    readonly NativeActionTooltip part;
    NoticeFilm film;
    DrawLayer under, words;
    PictureText key, name;

    public ActionTooltipCanvas(NativeActionTooltip part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    /// <summary>All the pictures of the caption.</summary>
    public static void Ask(NativePictures pics)
    {
        NoticeFilm.Ask(pics, Body, Rules);
        pics.Stretch(Panel, (float)NativeActionTooltip.LeastPanel, (float)NativeActionTooltip.PanelH);
        pics.Stretch(Button, (float)NativeActionTooltip.OneLetterButton, ButtonH);
        pics.Get(Watch, 0);
        pics.Get(Lock, 0);
        pics.FieldAt(Inside, KeyDepth, 0);
        pics.FieldAt(Inside, NameDepth, 0);
    }

    protected override void Make()
    {
        var root = NewLayer();
        film = new NoticeFilm(this, pics, root, Body, Rules);
        var inside = film.Hole(Instance);
        (under, words) = (NewLayer(inside), NewLayer(inside));
        key = pics.FieldAt(Inside, KeyDepth, 0) ?? throw new InvalidOperationException($"{Movie} has no key text");
        name = pics.FieldAt(Inside, NameDepth, 0) ?? throw new InvalidOperationException($"{Movie} has no caption");
    }

    protected override void Fill()
    {
        if (part.TakeAnew()) Write();
        film.Show(part.Frame);
        part.Drawn();
    }

    void Write()
    {
        part.Letters(StyleOf(key).Size, StyleOf(name).Size);
        var keyLaid = part.HasKey ? LayOut(key, part.KeyText) : null;
        var nameLaid = LayOut(name, part.Text);
        part.Holds(keyLaid?.Width ?? 0, nameLaid.Width);
        part.TakeAnew();
        under.Clear();
        words.Clear();
        DrawPicture(under, pics.Stretch(Panel, (float)part.PanelW, (float)NativeActionTooltip.PanelH), Place("panel"));
        if (keyLaid != null)
        {
            if (part.HasButton) DrawPicture(under, pics.Stretch(Button, (float)part.ButtonW, ButtonH), Place("keyButton"));
            Line(key, keyLaid, part.KeyBox);
        }
        else if (part.Kind == NativeActionTooltip.Watch) DrawPicture(under, pics.Get(Watch, 0), Place("watch"));
        else if (part.Kind == NativeActionTooltip.Lock) DrawPicture(under, pics.Get(Lock, 0), Place("lock"));
        Line(name, nameLaid, part.NameBox);
    }

    Vector2 Place(string child) => pics.PlaceOf(Inside, child) ?? default;

    /// <summary>A line in its box; larger letters stand in the middle of the panel too.</summary>
    void Line(PictureText t, RichText laid, RectD box)
    {
        var style = StyleOf(t);
        float more = (float)(TextMeasure.LineHeight(style.FontClass, style.Size, 0) - TextMeasure.LineHeight(style.FontClass, t.Style.Size, 0));
        DrawText(words, t, laid, new Rect2((float)box.X, (float)box.Y - more / 2, (float)box.W, (float)box.H + more));
    }
}
