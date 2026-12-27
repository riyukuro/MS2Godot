using Ms2.Ui.Phone;

namespace Ms2.Ui.Shop;

/// <summary>A price of the client on a phone's page: its number with the coin the client gave it.</summary>
static class PhonePrice
{
    /// <summary>Puts it into a part, ending at <paramref name="right"/>; returns where it begins.</summary>
    public static int Put(PhoneKit kit, PhonePart into, string html, int size, uint color, int right, int middle, double room, bool struck = false)
    {
        var lines = PhoneMarkup.Paragraphs(html, color);
        return lines.Count == 0 ? right : Put(kit, into, lines[0], size, color, right, middle, room, struck);
    }

    public static int Put(PhoneKit kit, PhonePart into, IReadOnlyList<PhoneRun> line, int size, uint color, int right, int middle, double room, bool struck = false)
    {
        if (line.Count == 0) return right;
        var runs = line.Select(r => struck || color != PhoneKit.White ? r with { Color = color } : r).ToArray();
        double Wide() => runs.Sum(r => r.Icon != null ? kit.SignWidth(r.Icon, size) + PhoneKit.SignGap(size) : kit.Advance(r.Text, size));
        while (size > kit.M.Least && Wide() > room) size--;
        int pitch = PhoneKit.LinePitch(size), from = right - (int)Math.Ceiling(Wide());
        var drawn = kit.Line("price", runs, size, from, middle - pitch / 2, pitch);
        into.Icons.AddRange(drawn.Icons);
        into.Texts.AddRange(drawn.Texts);
        if (struck) into.Icons.Add(new PhoneIcon(PhoneIcon.Fill, new PhoneRect(from + kit.M.S(2), middle - kit.M.S(2), Math.Max(1, right - from - kit.M.S(9)), Math.Max(2, kit.M.S(3))), color));
        return from;
    }

    /// <summary>The coin of a price and its number alone, for a button.</summary>
    public static (string Coin, string Text) Of(string html, PhoneKit kit)
    {
        string coin = null, text = "";
        if (PhoneMarkup.Paragraphs(html, PhoneKit.White) is { Count: > 0 } lines)
            foreach (var run in lines[0]) if (run.Icon != null) coin ??= run.Icon; else text += run.Text;
        return (coin != null && kit.Font.Shape(coin) > 0 ? coin : null, text.Trim());
    }
}
