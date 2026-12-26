using System;
using System.Runtime.CompilerServices;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>What the box over a piece of furniture that holds an item is drawn from: the uibootypopup movie. The box grows with its texts,
/// and its point stays at the box's lower edge.</summary>
public sealed class BootySignArt : HeadSignArt
{
    public const string Movie = "uibootypopup";
    const string Whole = "BootyPopup", Box = "BootyEntity", Back = "m_bg", Point = "m_bgPoint", Title = "m_title", Words = "m_desc";
    /// <summary>The least size of the box; the room beside the wider text; under the description's field; the field's own room under its
    /// text; from the box's lower edge up to the point.</summary>
    const float Width = 257, Height = 91, Beside = 14, Under = 12, TextRoom = 47, PointUp = 25;
    /// <summary>What an autosized field has beside its text.</summary>
    const float FieldBeside = 10;
    static readonly ConditionalWeakTable<UiAssets, BootySignArt> all = new();
    PictureText title, words;
    Vector2 point;
    NativeSweep whole;

    BootySignArt(UiAssets assets) : base(assets, Movie, "items in furniture", Ask, NativeWindowArt.StartPart(assets, Movie, BootySignArt.Ask)) { }

    public static BootySignArt Of(UiAssets assets) => all.GetValue(assets, static a => new BootySignArt(a));

    /// <summary>The pictures the box takes, so that they are made beforehand.</summary>
    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Whole);
        BackOf(pics, new Vector2(Width, Height));
        PointOf(pics);
        TextOf(pics, Title);
        TextOf(pics, Words);
    }

    static NativePicture BackOf(NativePictures pics, Vector2 size) => pics.Fitted(Box, Back, 0, size);
    static NativePicture PointOf(NativePictures pics) => pics.Part(Box, Point, static (n, _) => n == Point, 0, Transform2D.Identity);
    static PictureText TextOf(NativePictures pics, string field) =>
        pics.Part(Box, field, field == Title ? static (n, _) => n == Title : static (n, _) => n == Words, 0, Transform2D.Identity).Texts is { Count: > 0 } t ? t[0] : null;

    internal double Fps => whole.Fps;

    protected override string LayOut(NativePictures pics)
    {
        whole = pics.Tracks(Whole);
        if (whole.Parts.Count != 1) return "the one part that comes and goes";
        var steps = Ms2.Ui.Hud.PopupSteps.Booty();
        if (whole.Frames != steps.Last + 1) return "the frames of the box";
        if (pics.PlaceOf(Box, Point) is not { } at) return "the point's place";
        point = at;
        title = TextOf(pics, Title);
        words = TextOf(pics, Words);
        return title == null || words == null ? "the fields of the box" : null;
    }

    internal readonly record struct Parts(LayerTrack Track, DrawLayer Back, DrawLayer Point, DrawLayer Words);

    internal Parts Build(LayerTree tree)
    {
        var track = tree.Track(tree.Root, whole.Parts[0]);
        var parts = new Parts(track, tree.Add(track.Layer), tree.Add(track.Layer), tree.Add(track.Layer));
        Draw(parts.Point, PointOf(Art.Pictures));
        return parts;
    }

    static void Draw(DrawLayer layer, NativePicture picture)
    {
        for (int i = 0; i < picture.Quads.Count;) i = picture.DrawRun(layer.Id, i);
    }

    /// <summary>Draws the texts and makes the box as large as they need. They are plain, as the movie's fields read them.</summary>
    internal void Paint(Parts parts, CanvasItem host, float zoom, string name, string description)
    {
        parts.Back.Clear();
        parts.Words.Clear();
        Art.Text.Follow(host);
        Art.Text.Zoom = zoom;
        var (nameWidth, _) = Field(parts.Words, title, name);
        var (wordsWidth, wordsHeight) = Field(parts.Words, words, description);
        Art.Text.Zoom = 1;
        TextPainter.End();
        var size = new Vector2(Math.Max(Width, Math.Max(nameWidth, wordsWidth) + Beside), Math.Max(Height, wordsHeight + TextRoom + Under));
        Draw(parts.Back, BackOf(Art.Pictures, size));
        RenderingServer.CanvasItemSetTransform(parts.Point.Id, new Transform2D(0, new Vector2((size.X - Width) / 2, size.Y - PointUp - point.Y)));
        Painted();
    }

    // the characters that would be markup, as text
    static string Plain(string text) => text.AsSpan().IndexOfAny('&', '<', '>') < 0 ? text : text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    // the width of the field and the height of its text
    (float Width, float Height) Field(DrawLayer layer, PictureText t, string text)
    {
        var style = t == title ? t.Style : t.Style.OfLines();
        if (t == title && text?.IndexOf('\n') is >= 0 and var end) text = text[..end];      // a field of one line
        var block = string.IsNullOrEmpty(text) ? null : Art.Text.Rich(style, Plain(text), t.Rect.Size.X, static _ => default);
        if (block == null || block.Text.Length == 0) return (FieldBeside, 0);
        double widest = 0;
        foreach (var line in text.AsSpan().EnumerateLines()) widest = Math.Max(widest, Ms2.Avm2.Flash.TextMeasure.Width(style.FontClass, style.Size, line.ToString()));
        float width = (float)widest + FieldBeside;       // the script's textWidth, not the drawn one
        var field = new Rect2(t.Rect.Position, width, Math.Max(t.Rect.Size.Y, block.Height + TextRoom));
        if (block is { Lines.Length: 1, Formatted: false }) Art.Text.Draw(layer.Id, style, block.Text, field, t.Start, Vector2.One, style.Color, layer.Pages);
        else Art.Text.Draw(layer.Id, style, block, field, t.Start, style.Color, layer.Pages);
        return (width, block.Height);
    }
}
