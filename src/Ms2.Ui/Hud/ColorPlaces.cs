using System;
using System.Globalization;

namespace Ms2.Ui.Hud;

/// <summary>The parts of a colour field, counted from the window's first one for it.</summary>
public enum ColorSpot { Basic, Own, Swatch, Table, Bar, Channel, Red, Green, Blue, Count }

/// <summary>Where a panel of colours has its list: from the panel's corner to the first colour, how many rows it shows, its bar (no height: none), and the height of the panel where it is not the picture's own.</summary>
public readonly record struct ColorPanel(double ListX, double ListY, double ListWidth, double ListHeight, double CellX, double CellY, int Rows, double BarX = 0, double BarY = 0, double BarHeight = 0, double Height = 0)
{
    /// <summary>The panels of the Korean client and of the global one, whose palettes have more colours; the one of the skin.</summary>
    public static readonly ColorPanel Short = new(11, 86, 412, 126, 7, 7, 3), Long = new(2, 86, 406, 158, 4, 4, 4, 408, 88, 155, 246), Skin = new(11, 50, 412, 88, 7, 7, 2, Height: 150);
}

/// <summary>
/// Where the parts of a <see cref="ColorField"/> stand in a window (export_custom_color_detail, export_custom_color, export_custom_palette
/// of component_v1), and what the mouse, the pad and the keys do on them. The window gives its parts a run of <see cref="ColorSpot.Count"/>
/// and one of its lists, and asks here for each of them.
/// </summary>
public sealed class ColorPlaces(ColorField field, int first, int list)
{
    public const int InRow = 10;
    public const double PitchX = 40, PitchY = 38, CellWidth = 38, CellHeight = 36;
    public const double BasicX = 17, OwnX = 224, RadioY = 54, RadioWidth = 116, RadioHeight = 27;
    /// <summary>The page of the own colours, from the panel's corner, and what is in it from its own.</summary>
    public const double PaletteX = 11, PaletteY = 86, TableX = 60, TableY = 6, BarX = 386, BarWidth = 20, ChannelX = 7, ChannelY = 7, NumberY = 126, NumberHeight = 28;
    /// <summary>The list's bar, and the length of its arrows.</summary>
    public const double BarWide = 24, Arrow = 25;
    static readonly double[] numbers = [200, 280, 360];
    static readonly double[] wide = [50, 50, 48];
    public static double NumberX(int number) => numbers[number];
    /// <summary>The line in the ground of a number.</summary>
    const double LineX = 5, LineY = 4.3, LineHeight = 21.4;

    public readonly ColorField Field = field;
    /// <summary>The panel's corner.</summary>
    public Func<(double X, double Y)> At = static () => default;
    public ColorPanel Panel = ColorPanel.Short;
    /// <summary>The page has the choice between the palette and the own colours.</summary>
    public bool HasOwn = true;

    public int Part(ColorSpot spot) => first + (int)spot;
    /// <summary>The spot of a part of the window, null for one of another thing.</summary>
    public ColorSpot? SpotOf(int part) => part >= first && part < first + (int)ColorSpot.Count ? (ColorSpot)(part - first) : null;
    public int List => list;

    public int Rows => (Field.Colors.Count + InRow - 1) / InRow;
    public (double X, double Y) PaletteAt => At() is var (x, y) ? (x + PaletteX, y + PaletteY) : default;

    public void Lay(PlaceList into, RowList rows, bool off)
    {
        var (x, y) = At();
        bool listed = Field.Refusal == null && !Field.Mixing;
        if (!listed) rows.Hide();
        else
        {
            rows.Place(x + Panel.ListX + Panel.CellX, y + Panel.ListY + Panel.CellY, InRow * PitchX, Panel.Rows * PitchY - (PitchY - CellHeight));
            if (Panel.BarHeight > 0) rows.Bar.Place(x + Panel.BarX, y + Panel.BarY, BarWide, Arrow, Panel.BarHeight - 2 * Arrow);
            rows.SetRows(Rows, PitchY);
        }
        if (Field.Refusal != null) return;
        if (HasOwn)
        {
            into.Add(Part(ColorSpot.Basic), 0, x + BasicX, y + RadioY, RadioWidth, RadioHeight, 0, off);
            if (Field.CanMix) into.Add(Part(ColorSpot.Own), 0, x + OwnX, y + RadioY, RadioWidth, RadioHeight, 0, off);
        }
        if (Field.Mixing)
        {
            var (left, top) = PaletteAt;
            into.Add(Part(ColorSpot.Table), 0, left + TableX, top + TableY, ColorField.TableWidth, ColorField.TableHeight, 0, off);
            into.Add(Part(ColorSpot.Bar), 0, left + BarX, top + TableY, BarWidth, ColorField.TableHeight, 0, off);
            for (int i = 0; i < (Field.HasSecond ? 2 : 1); i++) into.Add(Part(ColorSpot.Channel), i, left + ChannelX, top + ChannelY + i * PitchY, CellWidth, CellHeight, 0, off);
            for (int i = 0; i < 3; i++) into.Add(Part(ColorSpot.Red) + i, 0, left + numbers[i], top + NumberY, wide[i], NumberHeight, 0, off);
            return;
        }
        into.Begin(list);
        for (int row = 0; row < Rows; row++)
        {
            into.In(row);
            for (int i = row * InRow; i < Math.Min(Field.Colors.Count, (row + 1) * InRow); i++)
                into.Add(Part(ColorSpot.Swatch), i, rows.X + i % InRow * PitchX, rows.YOf(row), CellWidth, CellHeight, Field.Colors[i].Palette << 32 | (long)Field.Colors[i].Serial, off);
        }
        into.Begin();
    }

    /// <summary>A press; whether the part is one of these.</summary>
    /// <param name="byPad">There is no point on the table: each press takes the tone a step further from grey, and round again.</param>
    public bool Click(PlaceHit hit, bool byPad)
    {
        switch (SpotOf(hit.Part))
        {
            case null: return false;
            case ColorSpot.Basic: Field.Open(false); break;
            case ColorSpot.Own: Field.Open(true); break;
            case ColorSpot.Swatch: Field.Pick(hit.Index); break;
            case ColorSpot.Channel: EndTyping(); Field.OpenChannel(hit.Index); break;
            case ColorSpot.Table: if (byPad) { double y = Field.ToneY - PadTone; Field.Tone(Field.ToneX, y < 0 ? ColorField.TableHeight - PadTone : y); } break;
            case ColorSpot.Red or ColorSpot.Green or ColorSpot.Blue when Lines[(int)SpotOf(hit.Part) - (int)ColorSpot.Red] is { } line: line.Focus(true); line.AskKeyboard(); break;
        }
        return true;
    }

    const double PadHue = ColorField.TableWidth / 24, PadTone = ColorField.TableHeight / 6, PadDark = ColorField.TableHeight / 12;
    public bool Steps(int part) => SpotOf(part) is ColorSpot.Table or ColorSpot.Bar;
    /// <summary>The pad's directions on the table go round the tones; on the bar right is lighter.</summary>
    public void Step(int part, int by)
    {
        if (SpotOf(part) == ColorSpot.Table) Field.Tone(((Field.ToneX + by * PadHue) % ColorField.TableWidth + ColorField.TableWidth) % ColorField.TableWidth, Math.Min(Field.ToneY, ColorField.TableHeight - PadTone));
        else if (SpotOf(part) == ColorSpot.Bar) Field.Darken(Math.Clamp(Field.Dark - by * PadDark, 0, ColorField.TableHeight - 1));
    }

    /// <summary>The mouse is held on the table or the bar at a point of the window; beside them the nearest tone counts.</summary>
    public bool Held(int part, double x, double y)
    {
        var (left, top) = PaletteAt;
        switch (SpotOf(part))
        {
            case ColorSpot.Table: Field.Tone(Math.Clamp(x - left - TableX, 0, ColorField.TableWidth - 1), Math.Clamp(y - top - TableY, 0, ColorField.TableHeight - 1)); return true;
            case ColorSpot.Bar: Field.Darken(Math.Clamp(y - top - TableY, 0, ColorField.TableHeight - 1)); return true;
            default: return false;
        }
    }

    // ---- the three numbers

    /// <summary>The lines of the numbers, once the host made them.</summary>
    public readonly NativeTextField[] Lines = new NativeTextField[3];
    public void TakeLines(Func<string, NativeTextField> make, Action<NativeTextField> follow)
    {
        for (int i = 0; i < Lines.Length; i++)
        {
            int number = i;
            var line = Lines[i] = make(i switch { 0 => "m_text_r", 1 => "m_text_g", _ => "m_text_b" });
            follow(line);
            line.FocusChanged += on => { if (on) line.SelectAll(); else Typed(number); };
        }
        PlaceLines();
    }

    public NativeTextField LineOf(int part) => SpotOf(part) is >= ColorSpot.Red and <= ColorSpot.Blue and var s ? Lines[(int)s - (int)ColorSpot.Red] : null;
    public double LineStart(int part) => PaletteAt.X + numbers[part - first - (int)ColorSpot.Red] + LineX + 2;
    public NativeTextField Typing => Array.Find(Lines, static l => l is { Focused: true });
    void EndTyping() => Typing?.Focus(false);

    // a number counts when the line is left, as in the game
    void Typed(int number)
    {
        if (!Field.Mixing) return;
        uint.TryParse(Lines[number].Text, NumberStyles.None, CultureInfo.InvariantCulture, out uint value);
        Field.Type(number, value);
        ShowNumbers();
    }

    /// <summary>The lines show the open channel's numbers, except the one that is written in.</summary>
    public void ShowNumbers()
    {
        if (!Field.Mixing) EndTyping();
        for (int i = 0; i < Lines.Length; i++)
            if (Lines[i] is { Focused: false } line && Field.Number(i).ToString(CultureInfo.InvariantCulture) is var s && line.Text != s) line.SetText(s);
    }

    public void PlaceLines()
    {
        var (x, y) = PaletteAt;
        for (int i = 0; i < Lines.Length; i++) Lines[i]?.Place(x + numbers[i] + LineX, y + NumberY + LineY, wide[i] - 2 * LineX, LineHeight);
    }
}
