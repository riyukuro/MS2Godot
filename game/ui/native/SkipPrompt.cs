using System;
using Godot;
using Ms2.Avm2.Flash;

namespace Ms2Godot.Ui.Native;

/// <summary>The prompt that leaves a cut scene, the same clip in both of its panes: a key on its plate and the words beside it, both as
/// wide as what stands in them. In the pane of a film both have a room of their own, which only longer ones exceed.</summary>
sealed class SkipPrompt
{
    public const float High = 45;
    const float KeyRoom = 20, WordsGap = 7, WordsRim = 2, FieldRim = 5, RoomyKey = 60, RoomyGap = 5, RoomyWords = 196;
    const string Exit = "m_exit", KeyCap = Exit + "/keyCap", KeyText = Exit + "/keyCapText", KeyWords = Exit + "/keyDesc";
    static readonly NoticeFilm.Rules Rules = new() { Holes = [KeyCap], Moved = [KeyWords] };

    readonly NativeWindowCanvas canvas;
    readonly DrawLayer layer;
    readonly string symbol;
    readonly bool roomy;
    readonly NoticeFilm film;
    DrawLayer plate;
    string shownKey, shownLabel;

    public SkipPrompt(NativeWindowCanvas canvas, DrawLayer layer, string symbol, bool roomy = false)
    {
        (this.canvas, this.layer, this.symbol, this.roomy) = (canvas, layer, symbol, roomy);
        film = new NoticeFilm(canvas, canvas.pics, layer, symbol, Rules);
    }

    internal static void Ask(NativePictures pics, string symbol)
    {
        NoticeFilm.Ask(pics, symbol, Rules);
        pics.Get(symbol + "/" + Exit);
    }

    /// <summary>How wide it is, at its own size.</summary>
    public float Wide { get; private set; }
    /// <summary>The height of its smallest letters, at its own size.</summary>
    public float Letters { get; private set; }

    /// <summary>Shows a frame of the clip with these words; whether they are others than before, so that it wants a new place.
    /// Without the key (for a finger) its plate is a button with the words on it.</summary>
    public bool Show(int frame, string key, string label, bool keyShown, bool anew)
    {
        film.Show(frame);
        if (!keyShown) (key, label) = (label, "");
        if (!anew && key == shownKey && label == shownLabel) return false;
        (shownKey, shownLabel) = (key, label);
        if (film.Text(KeyText) is not { } cap || film.Text(KeyWords) is not { } says) return false;
        float keyWide = Width(cap.Field, key) + KeyRoom, wordsWide = Width(says.Field, label) + WordsRim;
        if (roomy) (keyWide, wordsWide) = (Math.Max(keyWide, RoomyKey), Math.Max(wordsWide, RoomyWords));
        float wordsAt = keyWide + (roomy ? RoomyGap : WordsGap);
        Wide = label == "" ? keyWide : wordsAt + wordsWide;
        if (plate == null)
        {
            // the layout has it stretched to the size it has with one key, and the clip says so again when it comes to light
            plate = canvas.NewLayer(film.Hole(KeyCap));
            NativeWindowCanvas.Put(plate, (canvas.pics.TransformOf(symbol + "/" + Exit, KeyCap[(Exit.Length + 1)..]) ?? Transform2D.Identity).AffineInverse());
        }
        plate.Clear();
        NativeWindowCanvas.DrawPicture(plate, canvas.pics.Stretch(symbol + "/" + KeyCap, keyWide, High), Vector2.Zero);
        cap.Say(key);
        says.Say(label);
        film.Renew();
        film.Write((w, _) =>
        {
            float room = roomy ? w == cap ? w.Field.Rect.Size.X + keyWide - RoomyKey : wordsWide : w == cap ? keyWide : wordsWide - WordsRim + 2 * FieldRim;
            canvas.DrawRich(w.Layer, w.Field with { Rect = new Rect2(w.Field.Rect.Position, room, w.Field.Rect.Size.Y) }, NativeWindowCanvas.Plain(w.Text), Vector2.Zero, middle: roomy, shrinks: true);
        });
        // in the pane of a film it is the field that begins here, and its text a gutter further
        float edge = roomy ? -TextPainter.Gutter : 0;
        NativeWindowCanvas.Put(film.Hole(KeyWords), new Transform2D(0, new Vector2(wordsAt - edge - HomeOf(KeyWords), 0)));
        float keyHigh = cap.Field.Style.Size * cap.Field.Scale.Y;
        Letters = keyShown ? Math.Min(keyHigh, says.Field.Style.Size * says.Field.Scale.Y) : keyHigh;
        return true;
    }

    float Width(PictureText t, string s) => string.IsNullOrEmpty(s) ? 0 : (float)Math.Max(canvas.FieldWidth(t, s), canvas.TextWidth(t, s));
    float HomeOf(string child) => canvas.pics.TransformOf(symbol + "/" + Exit, child[(Exit.Length + 1)..])?.Origin.X ?? 0;

    /// <summary>Puts it with its lower right corner there, so large, on a phone clear of the screen's cut-outs. Tells what it takes on the
    /// screen, and what a finger meets of it: more than the letters' height, and as much where the window's edge cuts it.</summary>
    public (Rect2 Plate, RectD Press) Stand(double right, double bottom, double windowBottom, RectD? phone, double size)
    {
        if (phone is { } safe) (right, bottom) = (Math.Min(right, safe.X + safe.W), Math.Min(bottom, safe.Y + safe.H));
        else size = 1;
        double wide = Wide * size, high = High * size;
        var at = new Vector2((float)(right - wide), (float)(bottom - high));
        NativeWindowCanvas.Put(layer, new Transform2D(new Vector2((float)size, 0), new Vector2(0, (float)size), at));
        double more = phone == null ? 0 : high, cut = more == 0 ? 0 : Math.Max(0, at.Y + high + more - windowBottom);
        return (new Rect2(at, (float)wide, (float)high), new RectD(at.X - more, at.Y - more - cut, wide + 2 * more, high + 2 * more));
    }
}
