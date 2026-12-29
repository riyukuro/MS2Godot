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
        while (size > kit.M.Least && kit.Wide(runs, size) > room) size--;
        int pitch = PhoneKit.LinePitch(size), from = right - (int)Math.Ceiling(kit.Wide(runs, size));
        var drawn = kit.Line("price", runs, size, from, middle - pitch / 2, pitch);
        into.Icons.AddRange(drawn.Icons);
        into.Texts.AddRange(drawn.Texts);
        if (struck) kit.Strike(into, from, right, middle, color);
        return from;
    }

    public static int SumSize(PhoneKit kit) => kit.M.S(42);
    public static int SumPitch(PhoneKit kit) => Math.Max(PhoneKit.LinePitch(SumSize(kit)), kit.M.S(60));

    /// <summary>The sums of a bill: each amount in one line with what it is an amount of. Returns where what is under them begins.</summary>
    public static int Sums(PhoneKit kit, List<PhonePart> into, string name, string names, string amounts, int from, int width)
    {
        var (what, much) = (PhoneMarkup.Paragraphs(names, PhoneKit.OnCell), PhoneMarkup.Paragraphs(amounts, PhoneKit.White));
        int lines = Math.Max(what.Count, much.Count), g = kit.M.Gap, right = width - g, pitch = SumPitch(kit);
        for (int i = 0; i < lines; i++)
        {
            if (i >= much.Count && (i >= what.Count || what[i].All(static r => r.Icon == null && r.Text.Trim().Length == 0))) continue;
            var p = new PhonePart { Name = name + " " + i.ToString(System.Globalization.CultureInfo.InvariantCulture), Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = new PhoneRect(0, from, width, pitch) };
            // the client's own dotted line between amounts
            if (i < much.Count && much[i].Any(IsLine) || i < what.Count && what[i].Any(IsLine))
            {
                p.Icons.Add(new PhoneIcon(PhoneIcon.Fill, new PhoneRect(g, from + g / 2, right - g, Math.Max(2, kit.M.S(3))), PhoneKit.Quiet));
                p.Box = new PhoneRect(0, from, width, g + 2);
                into.Add(p);
                from += p.Box.H;
                continue;
            }
            int middle = from + pitch / 2, begins = i < much.Count ? Put(kit, p, much[i], kit.M.S(46), PhoneKit.White, right, middle, width * 0.5) : right;
            if (i < what.Count) kit.Put(p, string.Concat(what[i].Select(static r => r.Text)), SumSize(kit), PhoneKit.OnCell, g, middle, begins - 2 * g);
            into.Add(p);
            from += pitch;
        }
        return from;

        static bool IsLine(PhoneRun r) => r.Icon != null && r.Icon.Contains("dotline", StringComparison.Ordinal);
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
