using System;
using System.Collections.Generic;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The turning digits of a clock, drawn from <see cref="ClockDigits"/>: both letters of a digit are drawn once and the turn moves the
/// line between them, with the shade and the bright line that go over it. The room timer, the trigger timer and the clock of the guild
/// battle have the same digits in movies of their own.
/// </summary>
internal sealed class FlipDigits
{
    const string NewName = "num2", Letter = "textField";
    /// <summary>The line over which the new letter shows and under which the old one, by the frame of the turn (the movie's masks).</summary>
    static readonly float[] Lines = { Low, 2, 2.6f, 4.35f, 7.25f, 11.35f, 16.6f, 23, 23, 23.6f, 25.35f, 28.25f, 32.35f, 37.6f, Low };
    const float Left = -3, Wide = 35, High = 42, Low = 44;
    static readonly string[] Ciphers = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

    sealed class Turn
    {
        public DrawLayer New, Old;
        public PictureText Text;
        public Transform2D Place;
        public LayerTrack[] Parts;
        public int Frame = -1;
    }

    readonly NativeWindowCanvas canvas;
    readonly Turn[] turns;

    /// <param name="clock">the symbol that holds the digits t1, t2, … and <paramref name="digit"/> the symbol of one digit</param>
    /// <param name="at">where the clock stands</param>
    public FlipDigits(NativeWindowCanvas canvas, NativePictures pics, string clock, string digit, Transform2D at, int count, DrawLayer under)
    {
        this.canvas = canvas;
        turns = new Turn[count];
        for (int i = 0; i < count; i++)
        {
            var place = DigitAt(pics, clock, at, i);
            turns[i] = new()
            {
                New = ClipIn(under), Old = ClipIn(under), Place = place, Text = LetterOf(pics, digit, place, i).Texts[0],
                Parts = MovingIn(canvas, pics, under, digit, place, false),
            };
        }
    }

    public static void Ask(NativePictures p, string clock, string digit, Transform2D at, int count)
    {
        for (int i = 0; i < count; i++) LetterOf(p, digit, DigitAt(p, clock, at, i), i);
        p.Tracks(digit);
    }

    static Transform2D DigitAt(NativePictures p, string clock, Transform2D at, int i) => at * (p.TransformOf(clock, "t" + (i + 1)) ?? Transform2D.Identity);
    static NativePicture LetterOf(NativePictures p, string digit, Transform2D at, int i) =>
        p.Part(digit, "letter" + i, static (name, _) => name is NewName or Letter, 0, at);

    DrawLayer ClipIn(DrawLayer under)
    {
        var clip = canvas.NewLayer(under);
        RenderingServer.CanvasItemSetClip(clip.Id, true);
        return clip;
    }

    /// <summary>The pictures that a clip at <paramref name="place"/> moves over its frames.</summary>
    public static LayerTrack[] MovingIn(NativeWindowCanvas canvas, NativePictures pics, DrawLayer under, string symbol, Transform2D place, bool light)
    {
        var at = canvas.NewLayer(under);
        RenderingServer.CanvasItemSetTransform(at.Id, place);
        var found = new List<LayerTrack>();
        foreach (var p in pics.Tracks(symbol).Parts)
        {
            if (p.Name != null || p.Pictures == null) continue;
            var l = canvas.NewLayer(at, additive: light);
            NativeWindowCanvas.DrawPicture(l, p.Pictures[0], Vector2.Zero);
            found.Add(new LayerTrack(l, p));
        }
        return found.ToArray();
    }

    /// <summary>Draws the letters anew: only when one has changed.</summary>
    public void Letters(ClockDigits c)
    {
        for (int i = 0; i < turns.Length; i++)
        {
            var t = turns[i];
            t.New.Clear();
            t.Old.Clear();
            canvas.DrawText(t.New, t.Text, One(c[i].New), Vector2.Zero);
            if (c[i].Frame > 0) canvas.DrawText(t.Old, t.Text, One(c[i].Old), Vector2.Zero);
        }
    }

    static string One(char c) => c is >= '0' and <= '9' ? Ciphers[c - '0'] : "";

    /// <summary>Puts what turns where its frame has it; nothing is drawn anew.</summary>
    public void Pose(ClockDigits c)
    {
        for (int i = 0; i < turns.Length; i++) Pose(turns[i], c[i].Frame);
    }

    static void Pose(Turn t, int now)
    {
        if (t.Frame == now) return;
        t.Frame = now;
        float line = Lines[Math.Min(now, Lines.Length - 1)];
        RenderingServer.CanvasItemSetCustomRect(t.New.Id, true, t.Place * new Rect2(Left, line - High, Wide, High));
        RenderingServer.CanvasItemSetCustomRect(t.Old.Id, true, t.Place * new Rect2(Left, line, Wide, Low - line));
        RenderingServer.CanvasItemSetVisible(t.Old.Id, line < Low);
        foreach (var p in t.Parts) p.Show(now);
    }
}
