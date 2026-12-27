using Godot;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The line the letters of a window's text stand on. The game's fonts lack letters most languages need (German umlauts, French, Spanish
/// and Portuguese accents, all of Japanese and Chinese): the system's font gives them. The engine puts a line with one of them lower,
/// for that font's higher ascent, and a word with such a letter stood under its neighbours; and the game's fonts have the feet of
/// their letters a little under or over the line itself, where the system's has them on it. Here the font of the text alone says where
/// the line is, and a letter of another font is moved onto the feet of its own ones. A painter finds
/// it once for a font and size and keeps it. Main thread only.
/// </summary>
readonly struct LetterLine
{
    /// <summary>The baseline under the top of the engine's line, and the half pixel that is rounded away in it.</summary>
    public readonly float Baseline, Half;
    readonly Rid own;

    /// <summary>For the checks that lay a movie's picture over ours: letters of another font lower their line as they do in the
    /// movies, so that every pixel of the two can be compared. Set before a text is shaped; never on in the game.</summary>
    internal static bool AsTheMovies;

    /// <summary>How far a line shaped by the engine stands under this one, whole pixels and the half that is rounded away in it.</summary>
    internal (float Lower, float Half) Lowered(TextServer ts, Rid shaped, float fontHeight)
    {
        var (asc, desc) = TextNode.LineHeights(ts, shaped);
        float room = (float)Math.Max(0, fontHeight - asc - desc) / 2;
        return ((float)asc + MathF.Floor(room) - Baseline, room - MathF.Floor(room));
    }

    LetterLine(Rid own, float baseline, float half) => (this.own, Baseline, Half) = (own, baseline, half);

    public static LetterLine Of(Font font, int size)
    {
        using var rids = (Godot.Collections.Array)font.GetRids();
        if (rids.Count == 0) return new(default, font.GetAscent(size), 0);
        var (own, ts) = (rids[0].AsRid(), TextServerManager.GetPrimaryInterface());
        float asc = (float)ts.FontGetAscent(own, size), room = Math.Max(0, (float)(font.GetHeight(size) - asc - ts.FontGetDescent(own, size)) / 2);
        return new(own, asc + MathF.Floor(room), room - MathF.Floor(room));
    }

    /// <summary>How much lower a glyph of <paramref name="font"/> is drawn, in whole pixels of <paramref name="size"/>.</summary>
    public float Shift(Rid font, long glyph, float size) => font == own || glyph == 0 || AsTheMovies ? 0 : MathF.Round((Foot(own) - Foot(font)) * size);

    const int Measured = 1000;
    static readonly Dictionary<Rid, float> feet = new();

    /// <summary>How far under the line a font's flat letters end, as a part of its size; 0 for a font without them.</summary>
    static float Foot(Rid font)
    {
        if (feet.TryGetValue(font, out float foot)) return foot;
        var ts = TextServerManager.GetPrimaryInterface();
        if (ts.FontHasChar(font, 'H'))
        {
            using var d = ts.FontGetGlyphContours(font, Measured, ts.FontGetGlyphIndex(font, Measured, 'H', 0));
            if (d.TryGetValue("points", out var p) && p.AsVector3Array() is { Length: > 0 } points)
            {
                foot = float.MinValue;
                foreach (var v in points) foot = Math.Max(foot, v.Y / Measured);
            }
        }
        return feet[font] = foot;
    }
}
