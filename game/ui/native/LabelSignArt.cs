using System;
using System.Runtime.CompilerServices;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>What the texts over places are drawn from (the countdown of a portal, the name of a placed cube): the uicubeugchead movie.
/// It has no picture, only a large line with a small one over it, each in the middle of its field.</summary>
public sealed class LabelSignArt : HeadSignArt
{
    public const string Movie = "uicubeugchead";
    const string Whole = "cube_ugc_head", Name = "m_name", Guild = "m_guild";
    static readonly ConditionalWeakTable<UiAssets, LabelSignArt> all = new();
    PictureText name, guild;

    LabelSignArt(UiAssets assets) : base(assets, Movie, "texts over places", Ask, NativeWindowArt.StartPart(assets, Movie, LabelSignArt.Ask)) { }

    public static LabelSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new LabelSignArt(a));

    /// <summary>The pictures the texts take, so that they are made beforehand.</summary>
    public static void Ask(NativePictures pics)
    {
        Field(pics, Name);
        Field(pics, Guild);
    }

    // each has a second field with a sample text that the movie takes away
    static PictureText Field(NativePictures pics, string clip) =>
        pics.Part(Whole, clip, clip == Name ? static (n, _) => n == Name : static (n, _) => n == Guild, 0, Transform2D.Identity).Texts is { Count: > 0 } t ? t[0] : null;

    protected override string LayOut(NativePictures pics) =>
        (name = Field(pics, Name)) == null ? "the field of the name" : (guild = Field(pics, Guild)) == null ? "the field over the name" : null;

    /// <summary>Draws both texts. They may have markup, and break where they say so.</summary>
    internal void Paint(DrawLayer layer, CanvasItem host, float zoom, string text, string over, Color color)
    {
        layer.Clear();
        Art.Text.Follow(host);
        Art.Text.Zoom = zoom;
        Art.Text.OneColor = true;
        Lines(layer, name, text, color, true);
        Lines(layer, guild, over, color, false);
        Art.Text.OneColor = false;
        Art.Text.Zoom = 1;
        TextPainter.End();
        Painted();
    }

    // halfway: the lines stand in the middle of the field's height
    void Lines(DrawLayer layer, PictureText t, string text, Color color, bool halfway)
    {
        if (string.IsNullOrEmpty(text)) return;
        var style = t.Style.OfLines();
        var block = Art.Text.Rich(style, text, t.Rect.Size.X, static _ => default);
        if (block.Text.Length == 0) return;
        float room = t.Rect.Size.Y / t.Scale.Y - 2 * TextPainter.Gutter;
        block = block.Within(room);
        float lower = halfway ? Math.Max(0, (room - block.Height) / 2) : 0;
        bool plain = block is { Lines.Length: 1, Formatted: false };
        float words = plain ? Art.Text.WholeWidth(style, block.Text, t.Scale.Y) : block.Width;
        // a text wider than its field goes over it on both sides
        float width = Math.Max(t.Rect.Size.X, words + 2 * TextPainter.Gutter * t.Scale.X), left = (t.Rect.Size.X - width) / 2;
        var field = new Rect2(t.Rect.Position.X + left, t.Rect.Position.Y + lower * t.Scale.Y, width, t.Rect.Size.Y);
        if (plain) Art.Text.Draw(layer.Id, style, block.Text, field, t.Start + new Vector2(left / t.Scale.X, 0), t.Scale, color, layer.Pages);
        else Art.Text.Draw(layer.Id, style, block, field, new Vector2(field.Position.X + TextPainter.Gutter * t.Scale.X, t.Start.Y), color, layer.Pages, twips: t.Scale.X);
    }
}
