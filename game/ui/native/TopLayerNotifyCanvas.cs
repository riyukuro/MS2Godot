using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The announcement over all windows, drawn from <see cref="NativeTopLayerNotify"/>: the clip of the player's own movie file
/// (<see cref="NoticeFilm"/>). A text of more rows than the movie's field has goes on below it; the movie cuts those rows off. While
/// the text stands nothing is drawn again.
/// </summary>
public sealed partial class TopLayerNotifyCanvas : NativeWindowCanvas
{
    public const string Movie = "uitoplayernotify";
    const string Symbol = "UITopLayerNotify", Field = "textMovie/textField";
    static readonly StringName NodeName = "TopLayerNotify";

    readonly NativeTopLayerNotify part;
    NoticeFilm film;
    NoticeFilm.Words words;
    Action<NoticeFilm.Words, Color?> write;
    NoticeRoom? fittedTo;
    NoticeText fitted;

    public TopLayerNotifyCanvas(NativeTopLayerNotify part, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        this.part = part;
        Name = NodeName;
    }

    /// <summary>All the pictures of the announcement.</summary>
    public static void Ask(NativePictures pics) => NoticeFilm.Ask(pics, Symbol);

    protected override void Make()
    {
        film = new NoticeFilm(this, pics, NewLayer(), Symbol);
        words = film.Text(Field) ?? throw new InvalidOperationException($"{Movie} has no {Field}");
        write = (w, _) => Write(w);
    }

    protected override void Fill()
    {
        bool anew = part.TakeAnew() || part.Text != words.Text || part.PhoneRoom != fittedTo;
        if (part.Frame >= 0)
        {
            film.Show(part.Frame);
            words.Say(part.Text);
        }
        if (anew)
        {
            words.Renew();
            Fit();
        }
        film.Write(write);
        part.Drawn();
    }

    /// <summary>The text's field on a phone, and the height its rows take in either form.</summary>
    void Fit()
    {
        fittedTo = part.PhoneRoom;
        var (r, style, html) = (words.Field.Rect, StyleOf(words.Field), Plain(words.Text));
        if (fittedTo is not { } room)
        {
            part.High = BlockOf(words.Field, html).Height;
            return;
        }
        double line = Ms2.Avm2.Flash.TextMeasure.LineHeight(style.FontClass, style.Size, style.Leading ?? 0);
        fitted = NoticeFit.Announcement(room, new(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y), line, words.Text.Length == 0,
            at => BlockOf(words.Field with { Rect = new(Vector2.Zero, new((float)(at.Box.W / at.Size), 0)), Style = words.Field.Style.Wrapped() }, html).Count);
        part.High = fitted.High;
    }

    /// <summary>On a phone the text as a whole grows with the text size option.</summary>
    protected override PaintStyle StyleOf(PictureText t) => part.PhoneRoom != null ? t.Style : base.StyleOf(t);

    protected override bool GrowsByWrapping(PictureText t) => t.Style.Wrap;

    /// <summary>The field that is drawn: a phone's, or the client's with the height of all rows.</summary>
    PictureText Drawn(NoticeFilm.Words w)
    {
        if (fittedTo == null) return Taller(w.Field, Math.Max(0, (float)part.High + 4 - w.Field.Rect.Size.Y));
        var b = fitted.Box;
        return w.Field with { Rect = new((float)b.X, (float)b.Y, (float)b.W, (float)b.H), Scale = new((float)fitted.Size, (float)fitted.Size), Style = w.Field.Style.Wrapped() };
    }

    void Write(NoticeFilm.Words w) => DrawRich(w.Layer, Drawn(w), Plain(w.Text), Vector2.Zero, shrinks: fittedTo != null);

    /// <summary>For the checks: the text's rows and the box around its letters in the canvas's units, and the size of the letters.</summary>
    internal (int Rows, Rect2 Box, float Letters) Now()
    {
        var field = Drawn(words);
        var block = BlockOf(field with { Rect = new(Vector2.Zero, field.Rect.Size / field.Scale), Scale = Vector2.One }, Plain(words.Text));
        var size = new Vector2(block.Width, block.Height) * field.Scale;
        var at = field.Rect.Position + new Vector2((field.Rect.Size.X - size.X) / 2, 2 * field.Scale.Y);
        var place = film.PlaceOf(words) is { } p ? p.Xf : Transform2D.Identity;
        return (block.Count, place * new Rect2(at, size), StyleOf(field).Size * field.Scale.Y);
    }
}
