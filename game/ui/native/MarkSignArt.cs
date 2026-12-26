using System;
using System.Runtime.CompilerServices;
using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>The marks over gathering nodes and over a home's animals and plants, with the box of a near one: the uimasteryobjectmark
/// movie.</summary>
public sealed class MarkSignArt : HeadSignArt
{
    public const string Movie = "uimasteryobjectmark";
    const string Mark = "UIMasteryObjectMark", Status = Mark + "/m_status", Kind = Status + "/icon";
    const string Tip = "UIMasteryObjectMark_Tooltip", Box = Tip + "/tooltip", Back = "bg", Title = "objectName", Words = "prop";
    /// <summary>The box is made for a field this wide, and grows for a wider text to both sides.</summary>
    const float Field = 118, Beside = 17, High = 54;
    static readonly ConditionalWeakTable<UiAssets, MarkSignArt> all = new();

    PictureText title, words;
    NativeSweep mark, tip;

    MarkSignArt(UiAssets assets) : base(assets, Movie, "marks of gathering nodes", Ask, NativeWindowArt.StartPart(assets, Movie, MarkSignArt.Ask)) { }

    public static MarkSignArt Of(UiAssets assets) => all.GetValue(assets, static a => new MarkSignArt(a));

    public static void Ask(NativePictures pics)
    {
        pics.Tracks(Mark);
        pics.Tracks(Tip);
        foreach (int frame in pics.Timeline(Status).Labels.Values)
        {
            BackOf(pics, frame);
            GlossOf(pics, frame);
        }
        foreach (int frame in pics.Timeline(Kind).Labels.Values) KindOf(pics, frame);
        LineOf(pics);
        BoxOf(pics, Field + Beside);
        TextOf(pics, Title);
        TextOf(pics, Words);
    }

    // the plate of the state lies under the picture of the kind, the shine over both
    static NativePicture BackOf(NativePictures pics, int frame) => pics.Part(Status, "back", static (_, _) => true, frame, Transform2D.Identity, to: 1);
    static NativePicture GlossOf(NativePictures pics, int frame) => pics.Part(Status, "gloss", static (_, _) => true, frame, Transform2D.Identity, from: 4);
    static NativePicture KindOf(NativePictures pics, int frame) => pics.Get(Kind, frame, pics.TransformOf(Status, "icon") ?? Transform2D.Identity);
    static NativePicture LineOf(NativePictures pics) => pics.Get(Tip + "/line", 0, Transform2D.Identity);
    static NativePicture BoxOf(NativePictures pics, float width) => pics.Fitted(Box, Back, 0, new Vector2(width, High));
    static PictureText TextOf(NativePictures pics, string field) =>
        pics.Part(Box, field, field == Title ? static (n, _) => n == Title : static (n, _) => n == Words, 0, Transform2D.Identity).Texts is { Count: > 0 } t ? t[0] : null;

    internal double Fps => mark.Fps;
    internal int Frames => mark.Frames;

    protected override string LayOut(NativePictures pics)
    {
        mark = pics.Tracks(Mark);
        tip = pics.Tracks(Tip);
        if (mark.Parts.Count != 1) return "the one part of the mark";
        if (tip.Parts.Count != 2 || tip.Frames != mark.Frames) return "the line and the box over the mark";
        if (pics.TransformOf(Status, "icon") == null) return "the place of the kind's picture";
        title = TextOf(pics, Title);
        words = TextOf(pics, Words);
        return title == null || words == null ? "the fields of the box" : null;
    }

    /// <summary>The frame of a label of the state or the kind; <paramref name="now"/> for one the movie does not have.</summary>
    internal int StatusFrame(string label, int now) => FrameOf(Status, label, now);
    internal int KindFrame(string label, int now) => FrameOf(Kind, label, now);
    int FrameOf(string symbol, string label, int now) => !string.IsNullOrEmpty(label) && Art.Pictures.Timeline(symbol).Labels.TryGetValue(label, out int f) ? f : now;

    internal LayerTrack Build(LayerTree tree) => tree.Track(tree.Root, mark.Parts[0]);

    internal readonly record struct Tooltip(LayerTrack Line, LayerTrack Box, DrawLayer Back, DrawLayer Words);

    internal Tooltip BuildBox(LayerTree tree)
    {
        LayerTrack line = null, box = null;
        foreach (var part in tip.Parts)
            if (part.Name == "tooltip") box = tree.Track(tree.Root, part);
            else line = tree.Track(tree.Root, part);
        Draw(line.Layer, LineOf(Art.Pictures));
        return new Tooltip(line, box, tree.Add(box.Layer), tree.Add(box.Layer));
    }

    internal void Paint(LayerTrack track, int status, int kind)
    {
        var (pics, layer) = (Art.Pictures, track.Layer);
        layer.Clear();
        Draw(layer, BackOf(pics, status));
        Draw(layer, KindOf(pics, kind));
        Draw(layer, GlossOf(pics, status));
        Painted();
    }

    static void Draw(DrawLayer layer, NativePicture picture)
    {
        for (int i = 0; i < picture.Quads.Count;) i = picture.DrawRun(layer.Id, i);
    }

    /// <summary>The box with its texts, the name plain at the left, the chance with markup at the right of its own field.</summary>
    internal void Paint(Tooltip parts, CanvasItem host, float zoom, string name, string chance)
    {
        parts.Back.Clear();
        parts.Words.Clear();
        // before the texts are laid out: their letters are made for the size they are drawn at
        Art.Text.Follow(host);
        Art.Text.Zoom = zoom;
        var nameBlock = Block(title, Plain(name));
        var wordsBlock = Block(words, chance ?? "");
        float first = Math.Max(Field, Wide(title, nameBlock)), second = Math.Max(Field, Wide(words, wordsBlock)), width = Math.Max(first, second);
        float left = (int)((Field - width) / 2);
        Draw(parts.Back, BoxOf(Art.Pictures, width + Beside));
        RenderingServer.CanvasItemSetTransform(parts.Back.Id, new Transform2D(0, new Vector2(left, 0)));
        RenderingServer.CanvasItemSetTransform(parts.Words.Id, new Transform2D(0, new Vector2(left, 0)));
        Line(parts.Words, title, First(title, nameBlock, Plain(name)), first);
        Line(parts.Words, words, First(words, wordsBlock, chance), second);
        Art.Text.Zoom = 1;
        TextPainter.End();
        Painted();
    }

    RichText Block(PictureText t, string html) => html.Length == 0 ? null : Art.Text.Rich(t.Style, html, t.Rect.Size.X, static _ => default);

    // the fields are one line high and cut the rest off
    RichText First(PictureText t, RichText block, string html)
    {
        if (block == null || block.Lines.Length < 2) return block;
        int end = html.IndexOf('\n'), tag = html.IndexOf("<br", StringComparison.OrdinalIgnoreCase);
        if (tag >= 0 && (end < 0 || tag < end)) end = tag;
        return end < 0 ? block : Block(t, html[..end]);
    }

    // the width the script gives a field for its text
    static float Wide(PictureText t, RichText block)
    {
        double widest = 0;
        if (block != null)
            foreach (var line in block.Text.AsSpan().EnumerateLines()) widest = Math.Max(widest, Ms2.Avm2.Flash.TextMeasure.Width(t.Style.FontClass, t.Style.Size, line.ToString()));
        return widest == 0 ? 0 : (int)(widest + 4);
    }

    void Line(DrawLayer layer, PictureText t, RichText block, float width)
    {
        if (block == null || block.Text.Length == 0) return;
        var field = new Rect2(t.Rect.Position, width, t.Rect.Size.Y);
        if (block is { Lines.Length: 1, Formatted: false }) Art.Text.Draw(layer.Id, t.Style, block.Text, field, t.Start, Vector2.One, t.Style.Color, layer.Pages);
        else Art.Text.Draw(layer.Id, t.Style, block, field, t.Start, t.Style.Color, layer.Pages);
    }
}
