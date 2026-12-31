using System;
using System.Collections.Generic;
using System.Globalization;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// A <see cref="ColorField"/> in a list of a phone's page: the palette as cells a finger can press, or the mixing. A finger hides the
/// tone under it on a table, so there the tones are cells too, with sliders for how light the colour is and for its red, green and blue.
/// </summary>
public static class PhoneColorField
{
    const int Hues = 12, Strengths = 4, Lights = 1;
    const uint LockedInk = 0xffffff;

    /// <param name="why">Why nothing of it can be pressed, null where it can.</param>
    /// <param name="hasOwn">The page has the choice between the palette and the own colours.</param>
    /// <returns>Where the next thing under it stands.</returns>
    public static int Build(PhoneKit kit, List<PhonePart> into, ColorField f, int y, int width, bool hasOwn, string basicWord, string ownWord, string why)
    {
        var m = kit.M;
        int g = m.Gap;
        if (hasOwn && f.CanMix)
        {
            kit.TabRow(into, "color pages", new PhoneRect(0, y, width, m.Button), [new("basic", basicWord, () => f.Open(false), why), new("own", ownWord, () => f.Open(true), why)], f.Mixing ? 1 : 0, m.S(42));
            y += m.Button + g;
        }
        return f.Mixing ? Mixing(kit, into, f, y, width, why) : Palette(kit, into, f, y, width, why);
    }

    static string Id(int n) => n.ToString(CultureInfo.InvariantCulture);

    static PhonePart Cell(PhoneKit kit, string name, PhoneRect box, uint color, bool on, Action tap, string why, string row)
    {
        var p = new PhonePart { Name = name, Kind = PhoneKind.Field, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Clicks = true, Tap = tap, Chosen = on, Why = why, Row = row };
        p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, box.Less(kit.M.S(on ? 16 : 6)), color));
        return p;
    }

    static int Palette(PhoneKit kit, List<PhonePart> into, ColorField f, int y, int width, string why)
    {
        var m = kit.M;
        int g = m.Gap, columns = Math.Max(4, (width + g) / (m.Tap + g)), cell = (width - (columns - 1) * g) / columns, high = Math.Max(m.Tap, cell * 3 / 4);
        for (int i = 0; i < f.Colors.Count; i++)
        {
            int index = i;
            var c = f.Colors[i];
            bool on = i == f.Chosen;
            var box = new PhoneRect(i % columns * (cell + g), y + i / columns * (high + g), cell, high);
            var p = Cell(kit, "color " + Id(i), box, c.Shown, on, () => f.Pick(index), why, "colors");
            if (c.Second is { } lower && box.Less(m.S(on ? 16 : 6)) is var inner) p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, new PhoneRect(inner.X, inner.Y + inner.H / 2, inner.W, inner.H - inner.H / 2), lower));
            if (c.Locked && Math.Min(high, m.S(64)) is var sign) p.Icons.Add(new PhoneIcon("lock", new PhoneRect(box.Right - sign, box.Bottom - sign, sign, sign).Less(m.S(8)), LockedInk));
            into.Add(p);
        }
        return y + (f.Colors.Count + columns - 1) / columns * (high + g);
    }

    static int Mixing(PhoneKit kit, List<PhonePart> into, ColorField f, int y, int width, string why)
    {
        var m = kit.M;
        int g = m.Gap, size = m.Text(42), rim = m.S(4);
        // the channels, wide enough to tell their colours apart
        int channels = f.HasSecond ? 2 : 1, half = (width - g) / 2;
        for (int i = 0; i < channels; i++)
        {
            int channel = i;
            into.Add(Cell(kit, "channel " + Id(i), new PhoneRect(i * (half + g), y, channels == 1 ? width : half, m.Tap), f.Own(i), i == f.Channel, () => f.OpenChannel(channel), why, "channels"));
        }
        y += m.Tap + g;
        int across = Hues, down = Strengths;
        while (across > 4 && width / across < m.Tap) across--;
        int cell = width / across;
        for (int s = 0; s < down; s++)
            for (int h = 0; h < across; h++)
            {
                double x = h * ColorField.TableWidth / across, at = s * ColorField.TableHeight / down;
                var (r, gr, b) = ColorField.ToneAt(x, at);
                var box = new PhoneRect(h * cell, y + s * m.Tap, cell, m.Tap);
                var p = new PhonePart { Name = $"tone {Id(s)} {Id(h)}", Kind = PhoneKind.Field, Look = PhoneLook.None, Box = box, Clicks = true, Tap = () => f.Tone(x, at), Why = why, Row = "tones " + Id(s) };
                p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, box.Less(rim), r << 16 | gr << 8 | b));
                into.Add(p);
            }
        y += down * m.Tap + g;
        int mark = m.S(64), number = (int)Math.Ceiling(kit.Width("255", size)) + g;
        Row("light", null, 1 - f.Dark / ColorField.TableHeight, share => f.Darken((1 - share) * (ColorField.TableHeight - Lights)), ColorField.ToneAt(f.ToneX, f.ToneY) is var (tr, tg, tb) ? tr << 16 | tg << 8 | tb : 0);
        for (int i = 0; i < 3; i++)
        {
            int part = i;
            Row(i switch { 0 => "red", 1 => "green", _ => "blue" }, Id((int)f.Number(i)), f.Number(i) / 255.0, share => f.Type(part, (uint)Math.Round(share * 255)), i switch { 0 => 0xe04040u, 1 => 0x40c040u, _ => 0x4060f0u });
        }
        return y;

        void Row(string name, string value, double share, Action<double> slide, uint color)
        {
            var sign = new PhonePart { Name = "sign " + name, Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = new PhoneRect(0, y + (m.Button - mark) / 2, mark, mark) };
            sign.Icons.Add(new PhoneIcon(PhoneIcon.Fill, sign.Box, color));
            into.Add(sign);
            kit.Slider(into, name, new PhoneRect(mark + g, y, width - mark - 2 * g - number, m.Button), share, why == null ? slide : null);
            if (value != null) into.Add(kit.Text("number " + name, value, size, PhoneKit.White, width, y + m.Button / 2, PhoneAlign.Right, number));
            y += m.Button + g / 2;
        }
    }
}
