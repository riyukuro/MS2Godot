using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

internal enum DamagePieceKind { Glyph, Suffix, Icon }

/// <summary>One picture of a number: <see cref="Source"/> names it to the <see cref="IDamageGlyphs"/> it came from.</summary>
internal struct DamagePiece
{
    public DamagePieceKind Kind;
    public int Source;
    public Vector2 At;
    /// <summary>The box of the picture itself, from its own origin and before <see cref="Scale"/>.</summary>
    public Rect2 Bounds;
    public float Scale;

    public readonly Vector2 End => At + Bounds.End * Scale;
}

/// <summary>What a number is put together from. Each call takes the picture for this number.</summary>
internal interface IDamageGlyphs
{
    /// <summary>The picture of a glyph class, -1 when no loaded movie has it.</summary>
    int Glyph(string cls, out Rect2 bounds);
    int Suffix(int letter, int style, out Vector2 size);
    /// <summary>The picture of an item with its own place, false when the movie has none.</summary>
    bool Icon(string path, out Vector2 at, out Rect2 bounds, out float scale);
}

/// <summary>
/// DamageMovie.init: numberText for a number, else the one image glyph (Miss, Block); centred on its bounds. numberText
/// starts at getStartPosX / getStartPosY (the Item icon's width - 10 and (height - 24) x 0.5), puts preGradeText's Exp
/// glyph first (the digits from its right edge - 2), each glyph advancing by its right edge plus the movie's spacing,
/// then gradeText (Meso: its glyph at x - numberLetterSpacing - 2, moved to child 0; Item: the icon added); a leading
/// "+" (child 0) is moved to the text's length - 1. The pcBang glyphs are never made (FUN_141914490 returns 0).
/// The pieces stand in the order they are drawn in.
/// </summary>
internal sealed class DamageNumberLayout
{
    DamagePiece[] pieces = new DamagePiece[16];

    public int Count { get; private set; }
    public float Height { get; private set; }
    /// <summary>Where the number's own origin stands, so that its box is centred.</summary>
    public Vector2 Origin { get; private set; }

    public ref readonly DamagePiece this[int i] => ref pieces[i];

    /// <summary>False when an exp number's Exp glyph is in no loaded movie (the init throws).</summary>
    public bool Lay(DamageLook look, ReadOnlySpan<char> value, bool isNumber, string grade, string iconPath, IDamageGlyphs from)
    {
        Count = 0;
        float x = 0, y = 0, h = 0;
        DamagePiece icon = default;
        bool hasIcon = false;
        if (grade == DamageTextNames.Item && from.Icon(iconPath, out var iconAt, out var iconBox, out float iconScale))
        {
            hasIcon = true;
            icon = new DamagePiece { Kind = DamagePieceKind.Icon, At = iconAt, Bounds = iconBox, Scale = iconScale };
            x = iconBox.Size.X * iconScale - 10;
            y = (iconBox.Size.Y * iconScale - 24) * 0.5f;
        }
        if (!isNumber)
        {
            int key = value.SequenceEqual(DamageTextNames.Miss.AsSpan()) ? DamageLook.MissKey : DamageLook.BlockKey;
            if (Glyph(from, look.Glyph(key), Vector2.Zero, out var word)) h = word.End.Y;
        }
        else
        {
            if (grade == DamageTextNames.Exp)
            {
                // preGradeText reads the Exp glyph's x and width without a test: initImageText's ExpExp (commondamagefont);
                // were it missing, the DamageMovie's init would throw and damageText would add nothing
                if (!Glyph(from, look.Glyph(DamageLook.ExpKey), new Vector2(x, 0), out var exp)) return false;
                x += exp.Size.X - 2;
                h = Math.Max(h, exp.End.Y);
            }
            int style = -1;
            bool lastWasGlyph = false;
            foreach (char ch in value)
            {
                if (ch == ',')
                {
                    // Grouped format: crisp triad gap using the look's own digit sprites (works on every gem font)
                    x += 12f;
                    lastWasGlyph = false;
                    continue;
                }
                int key = DamageLook.GlyphIndex(ch);
                if (key >= 0)
                {
                    if (!Glyph(from, look.Glyph(key), new Vector2(x, y), out var digit)) continue;
                    x += digit.End.X + (key < 10 ? look.NumberSpacing : look.SignSpacing);
                    h = Math.Max(h, y + digit.End.Y);
                    lastWasGlyph = true;
                    continue;
                }
                int letter = SuffixLetter(ch);
                if (letter < 0) continue;
                if (style < 0) style = SuffixStyle(look);
                bool dot = letter == 0;
                int source = from.Suffix(letter, style, out var size);
                // Undo the negative shadow-overlap spacing left by the preceding SWF digit sprite
                if (lastWasGlyph && look.NumberSpacing < 0) x -= look.NumberSpacing * (dot ? 0.45f : 0.65f);
                float line = h > 0 ? h : size.Y;
                float top = y + Math.Max(0f, line - size.Y) * (dot ? 0.15f : 0.28f);
                Append(new DamagePiece { Kind = DamagePieceKind.Suffix, Source = source, At = new Vector2(x, top), Bounds = new Rect2(Vector2.Zero, size), Scale = 1 });
                x += dot ? MathF.Max(4f, size.X - 4f) : size.X;
                h = Math.Max(h, top + size.Y);
                lastWasGlyph = false;
            }
            if (grade == DamageTextNames.Meso && Glyph(from, look.Glyph(DamageLook.MesoKey), new Vector2(x - look.NumberSpacing - 2, 0), out var meso))
            {
                Move(Count - 1, 0);
                h = Math.Max(h, meso.End.Y);
            }
            if (hasIcon) { Append(icon); h = Math.Max(h, icon.End.Y); }
            if (value.Length > 0 && value[0] == '+' && Count > 0) Move(0, Math.Min(value.Length - 1, Count - 1));
        }
        float w = hasIcon ? Math.Max(0, icon.End.X) : 0;
        for (int i = 0; i < Count; i++) w = Math.Max(w, pieces[i].End.X);
        Height = h;
        Origin = new Vector2(-w / 2, -h / 2);
        return true;
    }

    bool Glyph(IDamageGlyphs from, string cls, Vector2 at, out Rect2 bounds)
    {
        bounds = default;
        if (cls == null) return false;
        int source = from.Glyph(cls, out bounds);
        if (source < 0) return false;
        Append(new DamagePiece { Kind = DamagePieceKind.Glyph, Source = source, At = at, Bounds = bounds, Scale = 1 });
        return true;
    }

    void Append(in DamagePiece piece)
    {
        if (Count == pieces.Length) Array.Resize(ref pieces, Count * 2);
        pieces[Count++] = piece;
    }

    void Move(int from, int to)
    {
        var piece = pieces[from];
        if (from < to) Array.Copy(pieces, from + 1, pieces, from, to - from);
        else Array.Copy(pieces, to, pieces, to + 1, from - to);
        pieces[to] = piece;
    }

    // ---------- the letters of a shortened number: ours, in the theme's font

    public const int Letters = 5, Styles = 5;
    static readonly string[] letters = [".", "K", "M", "B", "T"];

    public static string SuffixText(int letter) => letters[letter];
    static int SuffixLetter(char c) => c switch { '.' => 0, 'K' => 1, 'M' => 2, 'B' => 3, 'T' => 4, _ => -1 };

    static int SuffixStyle(DamageLook look) => look.Glyphs switch
    {
        "Monster" or "Nor" => 0,
        "MonsterCri" or "Cri" => 1,
        "User" or "UserCri" => 2,
        "Recover" or "RecoverCri" => 3,
        _ => 4,
    };

    public static Color SuffixColor(int style) => style switch
    {
        0 => new Color(1.00f, 0.80f, 0.24f),   // MonsterNormal warm gold
        1 => new Color(1.00f, 0.90f, 0.30f),   // MonsterCritical bright gold-yellow
        2 => new Color(1.00f, 0.42f, 0.42f),   // User incoming red-coral
        3 => new Color(0.45f, 1.00f, 0.52f),   // Recover green
        _ => Colors.White,
    };

    /// <summary>The size of the letters' font and of their black edge, in the pixels they are made for.</summary>
    public static (int Font, int Edge) SuffixSizes(int letter, int style, float scale)
    {
        bool crit = style == 1;
        float px = crit ? 38f : letter == 0 ? 32f : 30f;
        return (Math.Max(12, (int)MathF.Round(px * scale)), Math.Max(3, (int)MathF.Round((crit ? 7f : 5f) * scale)));
    }
}
