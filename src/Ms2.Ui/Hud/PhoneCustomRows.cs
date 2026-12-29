using System;
using System.Collections.Generic;
using System.Globalization;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The sliders and the places of <see cref="CreateCustom"/> under each other in a list of a phone's page.</summary>
public static class PhoneCustomRows
{
    /// <param name="why">Why nothing of it can be pressed, null where it can.</param>
    /// <returns>Where the next thing under them stands.</returns>
    public static int Build(PhoneKit kit, List<PhonePart> into, CreateCustom c, int y, int width, Func<string, string> words, string why)
    {
        var m = kit.M;
        int g = m.Gap, size = m.Text(42), line = PhoneKit.LinePitch(size);
        for (int i = 0; i < c.Sliders; i++)
        {
            int slider = i;
            string name = i.ToString(CultureInfo.InvariantCulture);
            into.Add(kit.Text("label " + name, words(c.LabelOf(i)), size, PhoneKit.White, 0, y + line / 2, width: width));
            kit.Slider(into, name, new PhoneRect(0, y + line, width, m.Button), c.ShareOf(i), why == null ? share => c.Slide(slider, share) : null);
            y += line + m.Button + g;
        }
        if (c.Positions.Count == 0) return y;
        into.Add(kit.Text("label places", words(c.PositionWord), size, PhoneKit.White, 0, y + line / 2, width: width));
        y += line + g / 2;
        int columns = Math.Max(3, (width + g) / (m.Tap + m.S(20) + g)), cell = (width - (columns - 1) * g) / columns;
        for (int i = 0; i < c.Positions.Count; i++)
        {
            int index = i;
            bool on = i == c.Picked;
            var box = new PhoneRect(i % columns * (cell + g), y + i / columns * (cell + g), cell, cell);
            var p = new PhonePart { Name = "place " + i.ToString(CultureInfo.InvariantCulture), Kind = PhoneKind.Field, Look = on ? PhoneLook.CardOn : PhoneLook.Card, Box = box, Clicks = true, Tap = () => c.Place(index), Chosen = on, Why = why, Row = "places" };
            if (!string.IsNullOrEmpty(c.Positions[i])) p.Icons.Add(new PhoneIcon(c.Positions[i], box.Less(m.S(14))) { WhenRead = true });
            into.Add(p);
        }
        return y + (c.Positions.Count + columns - 1) / columns * (cell + g);
    }
}
