using System;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the names over the building guide are drawn from: the uibirdhead movie. It has no picture, only a line, a small one over
/// it and one below.</summary>
public sealed class BirdSignArt : HeadSignArt
{
    public const string Movie = "uibirdhead";
    const string Whole = "BirdHead_Popup", Main = "m_mainText", Top = "m_topText", Below = "m_bottomText";
    /// <summary>How far under their places in the layout the movie shows its two small fields (measured).</summary>
    const float TopLower = 3, BelowLower = 3.65f;
    static readonly ConditionalWeakTable<UiAssets, BirdSignArt> all = new();
    PictureText main, top, below;

    BirdSignArt(UiAssets assets) : base(assets, Movie, "names over the building guide", Ask, NativeWindowArt.StartPart(assets, Movie, BirdSignArt.Ask)) { }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static BirdSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new BirdSignArt(a));

    /// <summary>The pictures the names take, so that they are made beforehand.</summary>
    public static void Ask(NativePictures pics)
    {
        foreach (string line in new[] { Main, Top, Below }) Field(pics, line);
    }

    static PictureText Field(NativePictures pics, string clip) => pics.Part(Whole, clip, clip switch
    {
        Main => static (n, _) => n == Main, Top => static (n, _) => n == Top, _ => static (n, _) => n == Below,
    }, 0, Transform2D.Identity).Texts is { Count: > 0 } t ? t[0] : null;

    protected override string LayOut(NativePictures pics) =>
        (main = Field(pics, Main)) == null ? "the name" : (top = Field(pics, Top)) == null ? "the line over the name" : (below = Field(pics, Below)) == null ? "the line below the name" : null;

    /// <summary>Draws the lines, each around its middle and as wide as it is; <paramref name="under"/> null: none below.</summary>
    internal void Paint(DrawLayer layer, CanvasItem host, float zoom, string name, string over, string under, Color color)
    {
        layer.Clear();
        Art.Text.Follow(host);
        Art.Text.Zoom = zoom;
        Line(layer, main, name, color, 0);
        Line(layer, top, over, color, TopLower);
        Line(layer, below, under, below.Style.Color, BelowLower);
        Art.Text.Zoom = 1;
        TextPainter.End();
        Painted();
    }

    // one line: the movie's fields are cut below their first
    void Line(DrawLayer layer, PictureText t, string text, Color color, float lower)
    {
        if (string.IsNullOrEmpty(text)) return;
        int end = text.AsSpan().IndexOfAny('\r', '\n');
        if (end >= 0) text = text[..end];
        var style = t.Style.Unbroken();
        // around its middle; the client asks for a larger size than the small lines' fields have, which moves those fields down but
        // leaves their letters as large as they were
        float width = Math.Max(t.Rect.Size.X, Art.Text.WholeWidth(style, text) + 2 * TextPainter.Gutter);
        var field = new Rect2(t.Rect.Position.X + (t.Rect.Size.X - width) / 2, t.Rect.Position.Y + lower, width, t.Rect.Size.Y);
        Art.Text.Draw(layer.Id, style, text, field, new Vector2(field.Position.X, t.Start.Y), Vector2.One, color, layer.Pages);
    }
}
