using System;
using Godot;
using Ms2.Ui;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The mouse pointer (<see cref="CursorFace"/>), drawn from the pictures of the cursor movie: each type at its place from the point of
/// the mouse, which is this node's origin, and the hint beside the talk and interact types. A pointer at rest is drawn once; the talking
/// hand's loop is played by the renderer.
/// </summary>
public sealed partial class PointerCanvas : Node2D
{
    public const string Movie = "CommonMouseCursor";
    const string Clip = "CommonMouseCursor_MouseCursor", TalkClip = "m_talk", Ground = "bg";
    /// <summary>What the hint's field is wider than its text, and its ground than the field; the ground's height is its picture's.</summary>
    const float FieldOver = 5, GroundOver = 20;

    // the talking hand presses and lets go: seven frames each, whose last picture stays from the second on. The number is the frame that
    // gives the picture when every clip inside loops
    static readonly (int From, int To, int Nested)[] Talking = { (0, 1, 1), (1, 7, 2), (7, 8, 7), (8, 14, 8) };

    /// <summary>The type whose picture is the one of the type before it, which the movie turns when it runs (measured at six times its size).</summary>
    const int ResizeRight = 7;
    static readonly Transform2D turned = new(new Vector2(0, -1), new Vector2(1, 0), new Vector2(0.4f, 0.3f));

    static readonly Func<string, string, bool> figure = static (name, _) => name is not (Ground or "textField"), words = static (name, _) => name == "textField";

    readonly NativeWindowArt art;
    readonly UiAssets assets;
    readonly DrawLayer below, light, above, hintLayer;
    static CanvasItemMaterial glow;
    bool freed;

    public PointerCanvas(NativeWindowArt art, UiAssets assets)
    {
        (this.art, this.assets) = (art, assets);
        Name = "Pointer";
        var ci = GetCanvasItem();
        below = new DrawLayer(ci, 0);
        light = new DrawLayer(ci, 1, glow ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add });
        above = new DrawLayer(ci, 2);
        hintLayer = new DrawLayer(ci, 3);
        art.Opened();
    }

    static NativePicture Rest(NativePictures pics, int type) => pics.Get(Clip, pics.FrameOf(Clip, CursorFace.Labels[type]), type == ResizeRight ? turned : Transform2D.Identity);

    static NativePicture Pressed(NativePictures pics, int type, CursorFace.Acts act, int frame)
    {
        string child = "m_" + CursorFace.Labels[type], clip = Clip + "/" + child;
        var at = pics.TransformAt(Clip, child, pics.FrameOf(Clip, CursorFace.Labels[type])) ?? Transform2D.Identity;
        return pics.Get(clip, pics.FrameOf(clip, act == CursorFace.Acts.Down ? "down" : "up"), at, frame);
    }

    static NativePicture Talks(NativePictures pics, int nested) => pics.Part(Clip + "/" + TalkClip, "figure", figure, 0, Transform2D.Identity, nested: nested);
    static NativePicture Words(NativePictures pics) => pics.Part(Clip + "/" + TalkClip, "words", words, 0, Transform2D.Identity);

    public static void Ask(NativePictures pics)
    {
        for (int type = 0; type < CursorFace.Labels.Length; type++)
        {
            if (SystemCursorShapes.KeepsMovie(type)) continue;
            Rest(pics, type);
            foreach (var act in new[] { CursorFace.Acts.Down, CursorFace.Acts.Up })
                for (int frame = 0; frame < CursorFace.Frames(type, act); frame++) Pressed(pics, type, act, frame);
        }
        foreach (var (_, _, nested) in Talking) Talks(pics, nested);
        Words(pics);
        if (pics.TransformOf(Clip + "/" + TalkClip, Ground) == null) pics.Fail("the hint's ground");
    }

    /// <summary>Draws the pointer. Without <paramref name="figure"/> only its hint; <paramref name="still"/> is the frame its loop stands at,
    /// below 0 when it plays.</summary>
    public void Paint(int type, CursorFace.Acts act, int frame, string hint, bool figure = true, int still = -1)
    {
        for (int i = 0; i < 4; i++) LayerAt(i).Clear();
        if (figure)
        {
            if (SystemCursorShapes.KeepsMovie(type)) PaintTalk(still);
            else Put(act == CursorFace.Acts.Rest ? Rest(art.Pictures, type) : Pressed(art.Pictures, type, act, frame));
        }
        if (Said(hint) is { Length: > 0 } said) PaintHint(said);
        TextPainter.End();
        art.Drawn();
    }

    DrawLayer LayerAt(int i) => i switch { 0 => below, 1 => light, 2 => above, _ => hintLayer };

    // the pad's ring adds its light between the two pictures of the pad
    void Put(NativePicture picture)
    {
        bool lit = false;
        picture.PlayInOrder(add => { lit |= add; return (add ? light : lit ? above : below).Id; }, Vector2.Zero, art.Pictures.Rate, 0);
    }

    void PaintTalk(int still)
    {
        double fps = art.Pictures.Rate, start = FrameRateClock.RenderTime;
        int frames = Talking[^1].To;
        foreach (var (from, to, nested) in Talking)
        {
            if (still >= 0 && (still % frames < from || still % frames >= to)) continue;
            if (still < 0) RenderingServer.CanvasItemAddAnimationSlice(below.Id, frames / fps, from / fps, to / fps, start);
            Talks(art.Pictures, nested).Draw(below.Id, Vector2.Zero);
        }
        if (still < 0) RenderingServer.CanvasItemAddAnimationSlice(below.Id, 1, 0, 1);
    }

    /// <summary>What a hint says: the talk pointer's is a key of the game's strings, which the movie's own translator would read.</summary>
    string Said(string hint) => hint?.StartsWith('$') == true ? assets.Str(hint) : hint;

    void PaintHint(string hint)
    {
        var pics = art.Pictures;
        if (Words(pics).Texts is not { Count: > 0 } fields || pics.TransformOf(Clip + "/" + TalkClip, Ground) is not { } ground) return;
        art.Text.Follow(this);
        var field = fields[0];
        float grown = Settings.TextSize / 100f;
        var style = grown == 1 ? field.Style : field.Style.OfSize(field.Style.Size * grown);
        float width = MathF.Floor((art.Text.Width(style, hint) + FieldOver) * 20) / 20;
        string clip = Clip + "/" + TalkClip + "/" + Ground;
        float high = pics.BoundsOf(clip)?.Size.Y ?? 0;
        pics.Stretch(clip, width + GroundOver, high).Draw(hintLayer.Id, ground.Origin);
        // a larger text stays in the middle of the line the movie has
        float lower = assets.LineRatios(style.FontClass).Height * (style.Size - field.Style.Size) / 2;
        var room = new Rect2(field.Rect.Position - new Vector2(0, lower), new Vector2(width, field.Rect.Size.Y + 2 * lower));
        art.Text.Draw(hintLayer.Id, style, hint, room, field.Start, field.Scale, style.Color, hintLayer.Pages);
    }

    public override void _Notification(int what)
    {
        if (what != NotificationPredelete || freed) return;
        freed = true;
        for (int i = 3; i >= 0; i--) LayerAt(i)?.Free();
        art?.Closed();
    }
}
