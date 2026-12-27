using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>What the chat balloons over the heads (<see cref="BalloonSign"/>) are drawn from: the pictures of their movie, one class for each
/// balloon gem's skin.</summary>
public sealed class BalloonSignArt : HeadSignArt
{
    public const string Movie = "uipopupimageballoon";
    const string Whole = "imageballoon_Ani", Plain = "imageballoon_balloon";
    const string Back = "m_background", Words = "m_textField", Image = "m_icon";
    /// <summary>What the movie's text field is higher than its text.</summary>
    const float TextRoom = 5;

    static readonly ConditionalWeakTable<UiAssets, BalloonSignArt> all = new();

    /// <summary>Where a skin has its parts.</summary>
    sealed class Skin
    {
        public string Symbol;
        public PictureText Text;
        public Transform2D Back;
        public float BackHeight;
        public Vector2 Image;
        public int TextDepth, ImageDepth;
    }

    readonly Dictionary<string, Skin> skins = new();
    NativeSweep whole;

    /// <summary>A picture in the text: an emoticon that was said in the chat.</summary>
    readonly Func<HtmlImage, TextNode.ImageBox> box;

    BalloonSignArt(UiAssets assets) : base(assets, Movie, "chat balloons", Ask, NativeWindowArt.StartPart(assets, Movie, BalloonSignArt.Ask))
    {
        box = im => TextNode.BoxOf(Assets, Movie, Movie, im);
    }

    /// <summary>The art of these UI packs, begun on a worker with the first call.</summary>
    public static BalloonSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new BalloonSignArt(a));

    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Whole);
        foreach (string skin in (ReadOnlySpan<string>)[Plain, Plain + "_dead"])
            if (Read(pics, skin) is { } s) { Under(pics, s); Between(pics, s); Over(pics, s); }
    }

    internal double Fps => whole.Fps;

    protected override string LayOut(NativePictures pics)
    {
        whole = pics.Tracks(Whole);
        var steps = PopupSteps.Balloon();
        if (whole.Parts.Count != 1 || whole.Frames != steps.Last + 1 || pics.FrameOf(Whole, "open") != steps.First
            || pics.FrameOf(Whole, "close") != steps.Going) return "the frames of the balloon";
        return SkinOf("") == null ? "the plain balloon" : null;
    }

    /// <summary>The item everything of a balloon stands in, which comes and goes as the movie's.</summary>
    internal LayerTrack Build(LayerTree tree) => tree.Track(tree.Root, whole.Parts[0]);

    /// <summary>Whether the movie has the skin.</summary>
    internal bool Has(string skin) => SkinOf(skin) != null;

    Skin SkinOf(string skin)
    {
        if (!skins.TryGetValue(skin, out var s)) skins[skin] = s = Read(Art.Pictures, skin.Length > 0 ? Plain + "_" + skin : Plain);
        return s;
    }

    static Skin Read(NativePictures pics, string symbol)
    {
        if (!pics.Has(symbol)) return null;
        if (pics.TransformOf(symbol, Back) is not { } back || pics.BoundsOf(symbol + "/" + Back) is not { } box || pics.PlaceOf(symbol, Image) is not { } image
            || pics.DepthOf(symbol, Words) is not { } textDepth || pics.DepthOf(symbol, Image) is not { } imageDepth
            || pics.Part(symbol, "text", static (name, _) => name == Words, 0, Transform2D.Identity).Texts is not { Count: > 0 } texts) return null;
        return new Skin
        {
            Symbol = symbol, Text = texts[0], Back = back, BackHeight = box.Size.Y, Image = image, TextDepth = textDepth, ImageDepth = imageDepth,
        };
    }

    static readonly Func<string, string, bool> still = static (name, _) => name is not (Back or Words or Image);

    static NativePicture Under(NativePictures pics, Skin s) =>
        pics.Part(s.Symbol, "under", still, 0, Transform2D.Identity, to: Math.Min(s.TextDepth, s.ImageDepth), nested: NativePictures.Plays);
    static NativePicture Between(NativePictures pics, Skin s) =>
        pics.Part(s.Symbol, "between", still, 0, Transform2D.Identity, from: s.TextDepth, to: s.ImageDepth, nested: NativePictures.Plays);
    static NativePicture Over(NativePictures pics, Skin s) =>
        pics.Part(s.Symbol, "over", still, 0, Transform2D.Identity, from: Math.Max(s.TextDepth, s.ImageDepth), nested: NativePictures.Plays);

    /// <summary>Draws a balloon; one of a skin the movie lacks shows nothing. Its text may have markup, as the movie's field reads it.</summary>
    internal void Paint(PopupInk ink, CanvasItem host, float zoom, string text, string skin, Texture2D image)
    {
        if (SkinOf(skin) is not { } s) return;
        var pics = Art.Pictures;
        Art.Text.Follow(host);
        Art.Text.Zoom = zoom;
        var block = text.Length == 0 ? null : Art.Text.Rich(s.Text.Style, text, s.Text.Rect.Size.X, box);
        // the field takes its text's height, and the background grows by what the field does
        float height = (block?.Height ?? 0) + TextRoom, back = s.BackHeight + Math.Max(0, height - s.Text.Rect.Size.Y);
        ink.Put(pics.Playing(s.Symbol + "/" + Back, s.Back * new Transform2D(0, new Vector2(1, back / s.BackHeight), 0, Vector2.Zero)));
        ink.Put(Under(pics, s));
        var field = new Rect2(s.Text.Rect.Position, s.Text.Rect.Size.X, height);
        if (block is { Lines.Length: 1, Formatted: false })
            Art.Text.Draw(ink.Layer.Id, s.Text.Style, block.Text, field, s.Text.Start, Vector2.One, s.Text.Style.Color, ink.Layer.Pages);
        else if (block != null)
            Art.Text.Draw(ink.Layer.Id, s.Text.Style, block, field, s.Text.Start, s.Text.Style.Color, ink.Layer.Pages);
        ink.Put(Between(pics, s));
        if (image != null) ink.Put(image, new Rect2(s.Image, ImageSize));
        ink.Put(Over(pics, s));
        Art.Text.Zoom = 1;
        TextPainter.End();
        Painted();
    }

    internal static readonly Vector2 ImageSize = new(50, 50);
}
