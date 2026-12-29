using System.Collections.Generic;

namespace Ms2.Ui.Hud;

/// <summary>One colour of a palette as a field shows it.</summary>
/// <param name="Shown">0xRRGGBB on its swatch; <paramref name="Second"/> on the lower half of one that shows two.</param>
/// <param name="First">What it gives the item's first channel, <paramref name="Other"/> the second.</param>
public readonly record struct FieldColor(uint Shown, uint? Second, uint First, uint Other, uint Serial, uint Palette, bool Locked);

/// <summary>
/// A field to choose a colour in, whoever draws it: the palette's colours, and where the game has it an own colour mixed for one of the
/// item's two channels. The tones lie in a table, bright at its height; the bar beside it darkens them. The beauty shop has one, and so has the dye workshop.
/// </summary>
public sealed class ColorField
{
    /// <summary>The table's size and the bar's height, which are the steps a tone is counted in.</summary>
    public const double TableWidth = 320, TableHeight = 114;
    const int Turn = 360, Whole = 100, Most = 255;

    public IReadOnlyList<FieldColor> Colors { get; private set; } = [];
    /// <summary>The chosen colour, -1 while the item has one of its own.</summary>
    public int Chosen { get; private set; } = -1;
    /// <summary>What is said where nothing can be chosen, null where it can.</summary>
    public string Refusal { get; private set; }
    /// <summary>The game has the own colours, and the shown item takes them.</summary>
    public bool CanMix { get; private set; }
    /// <summary>The page of the own colours is open.</summary>
    public bool Mixing { get; private set; }
    /// <summary>The item has a second channel.</summary>
    public bool HasSecond { get; private set; } = true;
    /// <summary>The channel that is mixed.</summary>
    public int Channel { get; private set; }
    readonly uint[] own = new uint[2];
    public uint Own(int channel) => own[channel];

    /// <summary>Where the marks stand, in the table's steps from its corner; of the bar from its top.</summary>
    public double ToneX { get; private set; }
    public double ToneY { get; private set; }
    public double Dark { get; private set; }

    /// <summary>The words of the tone that was mixed last, shown beside the pointer while it is held.</summary>
    public string Tip { get; private set; } = "";

    /// <summary>The window takes presses.</summary>
    public Func<bool> Takes = static () => true;
    /// <summary>Another colour was chosen: its place among <see cref="Colors"/>.</summary>
    public Action<int> Picked = static _ => { };
    /// <summary>A channel was mixed: 0xAARRGGBB, the channel and the table's tone (none for one that was typed); gives the words of the tone.</summary>
    public Func<uint, int, (uint R, uint G, uint B)?, string> Mixed = static (_, _, _) => "";
    /// <summary>Something else is shown now.</summary>
    public Action Moved = static () => { };
    /// <summary>Only the marks, the channels and the numbers changed.</summary>
    public Action Slid = static () => { };

    // ---- filled by the window

    public void Refuse(string words)
    {
        (Refusal, Mixing) = (words, false);
        Moved();
    }

    public void SetColors(IReadOnlyList<FieldColor> colors) => Colors = colors;

    /// <summary>The colours of an item. One that has a colour of the palette shows the list, one with its own the mixing.</summary>
    public void Show(int chosen, uint first, uint second, bool canMix, bool hasSecond, bool mixing)
    {
        Refusal = null;
        (Chosen, CanMix, HasSecond, Mixing) = (chosen >= 0 && chosen < Colors.Count ? chosen : -1, canMix, hasSecond, mixing && canMix);
        if (!hasSecond) Channel = 0;
        (own[0], own[1]) = Chosen >= 0 ? (Colors[Chosen].First & 0xffffff, Colors[Chosen].Other & 0xffffff) : (first & 0xffffff, second & 0xffffff);
        PutMarks();
        Moved();
    }

    /// <summary>Only the choice changes (a list without a page of own colours).</summary>
    public void Choose(int index)
    {
        Refusal = null;
        Chosen = index >= 0 && index < Colors.Count ? index : -1;
        Moved();
    }

    // ---- what a press does

    public void Pick(int index)
    {
        if (Refusal != null || index == Chosen || index < 0 || index >= Colors.Count || !Takes()) return;
        Chosen = index;
        (own[0], own[1]) = (Colors[index].First & 0xffffff, Colors[index].Other & 0xffffff);
        PutMarks();
        Moved();
        Picked(index);
    }

    public void Open(bool mixing)
    {
        if (Refusal != null || mixing == Mixing || mixing && !CanMix) return;
        Mixing = mixing;
        Moved();
    }

    public void OpenChannel(int channel)
    {
        if (!Mixing || channel == Channel || channel is < 0 or > 1 || channel == 1 && !HasSecond) return;
        Channel = channel;
        PutMarks();
        Slid();
    }

    /// <summary>The tone at a point of the table; one beside it changes nothing.</summary>
    public void Tone(double x, double y)
    {
        if (!Mixing || !Takes() || x < 0 || y < 0 || x >= TableWidth || y >= TableHeight || x == ToneX && y == ToneY) return;
        (ToneX, ToneY) = (x, y);
        Mix();
    }

    /// <summary>How dark it is, at a point of the bar.</summary>
    public void Darken(double y)
    {
        if (!Mixing || !Takes() || y < 0 || y >= TableHeight || y == Dark) return;
        Dark = y;
        Mix();
    }

    void Mix()
    {
        var tone = ToneAt(ToneX, ToneY);
        double light = 1 - Dark / TableHeight;
        uint value = Pack((uint)(tone.R * light), (uint)(tone.G * light), (uint)(tone.B * light));
        (own[Channel], Chosen) = (value, -1);
        Tip = Mixed(0xff000000 | value, Channel, tone) ?? "";
        Slid();
    }

    /// <summary>A number was typed for red, green or blue (0 to 2).</summary>
    public void Type(int part, uint number)
    {
        if (!Mixing || !Takes()) return;
        int shift = 16 - 8 * part;
        uint value = own[Channel] & ~(0xffu << shift) | Math.Min(number, Most) << shift;
        if (value == own[Channel]) { Slid(); return; }
        (own[Channel], Chosen) = (value, -1);
        PutMarks();
        Mixed(0xff000000 | value, Channel, null);
        Slid();
    }

    public uint Number(int part) => own[Channel] >> (16 - 8 * part) & 0xff;

    static uint Pack(uint r, uint g, uint b) => r << 16 | g << 8 | b;

    // ---- tones

    /// <summary>The table's tone at a point: whole degrees around, whole hundredths from grey to full, at full light.</summary>
    public static (uint R, uint G, uint B) ToneAt(double x, double y) => Tone((int)Math.Floor(x / TableWidth * Turn), (int)Math.Floor((1 - y / TableHeight) * Whole));

    static (uint R, uint G, uint B) Tone(int degree, int hundredths)
    {
        double full = hundredths / (double)Whole, part = degree % Turn / 60.0;
        int side = (int)part;
        double f = part - side;
        uint p = Of(1 - full), q = Of(1 - full * f), t = Of(1 - full * (1 - f));
        return side switch { 0 => (Most, t, p), 1 => (q, Most, p), 2 => (p, Most, t), 3 => (p, q, Most), 4 => (t, p, Most), _ => (Most, p, q) };
        static uint Of(double share) => (uint)(share * Most);
    }

    /// <summary>The marks stand at the open channel's colour.</summary>
    void PutMarks()
    {
        uint c = own[Channel];
        double r = (c >> 16 & 0xff) / (double)Most, g = (c >> 8 & 0xff) / (double)Most, b = (c & 0xff) / (double)Most;
        double high = Math.Max(r, Math.Max(g, b)), span = high - Math.Min(r, Math.Min(g, b));
        double around = span == 0 ? 0 : high == r ? (g - b) / span + (g < b ? 6 : 0) : high == g ? (b - r) / span + 2 : (r - g) / span + 4;
        ToneX = Math.Floor(around * 60) / Turn * TableWidth;
        ToneY = (1 - Math.Floor(high == 0 ? 0 : span / high * Whole) / Whole) * TableHeight;
        Dark = (1 - Math.Floor(high * Whole) / Whole) * TableHeight;
    }
}
