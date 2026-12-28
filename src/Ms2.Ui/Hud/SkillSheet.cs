using Ms2.Formats.Options;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>A skill on a details panel: the lines of its tooltip.</summary>
static class SkillSheet
{
    /// <summary>What the skill is and does at the level the tooltip tells about.</summary>
    public static void Fill(PhoneSheet sheet, string name, IReadOnlyDictionary<string, object> tip)
    {
        (sheet.Name, sheet.Under) = (name, Plain(Of(tip, "statDescription"), "level"));
        Effect(sheet, tip, null);
        Demands(sheet, tip, "requireDescription", true);
        Demands(sheet, tip, "extraDescription", false);
        Element(sheet, tip);
    }

    public static void Element(PhoneSheet sheet, IReadOnlyDictionary<string, object> now)
    {
        if (Of(now, "skillElement") is { } element && Plain(element, "text") is { Length: > 0 } what) sheet.Lines.Add(new PhoneLine(PhoneLineKind.Small, what, PhoneKit.Quiet));
    }

    /// <summary>What a level does and costs; beside <paramref name="before"/> only what is not the same there.</summary>
    public static void Effect(PhoneSheet sheet, IReadOnlyDictionary<string, object> tip, IReadOnlyDictionary<string, object> before)
    {
        string text = Plain(tip, "skillDescription"), old = Plain(before, "skillDescription");
        if (before == null || text != old)
            foreach (var line in text.Split('\n'))
                if (line.Trim() is { Length: > 0 } words) sheet.Lines.Add(new PhoneLine(PhoneLineKind.Main, words, PhoneKit.OnCell));
        var (stat, was) = (Of(tip, "statDescription"), Of(before, "statDescription"));
        foreach (string cost in Costs)
        {
            string value = Plain(stat, cost);
            if (value.Length == 0 || before != null && value == Plain(was, cost)) continue;
            // the name, then the number: "Spirit 15"
            int at = cost == "cooltime" ? -1 : value.LastIndexOf(' ');
            sheet.Lines.Add(at > 0 ? new PhoneLine(PhoneLineKind.Main, value[..at], PhoneKit.Quiet, value[(at + 1)..]) : new PhoneLine(PhoneLineKind.Main, value, PhoneKit.Quiet));
        }
    }

    static readonly string[] Costs = { "statSP", "statEP", "cooltime" };

    public static void Demands(PhoneSheet sheet, IReadOnlyDictionary<string, object> tip, string name, bool parted)
    {
        if (!tip.TryGetValue(name, out var rows) || rows is not IEnumerable<object> list) return;
        bool first = true;
        foreach (var row in list)
        {
            if (row is not IReadOnlyDictionary<string, object> r || Plain(r, "text") is not { Length: > 0 } text) continue;
            sheet.Lines.Add(new PhoneLine(PhoneLineKind.Small, text, r.GetValueOrDefault("color") as string == Unmet ? PhoneKit.Bad : first && parted ? PhoneKit.Gold : PhoneKit.Quiet)
                { Parted = first });
            first = false;
        }
    }

    /// <summary>The colour of a requirement that is not met.</summary>
    public const string Unmet = "ff4040";

    public static IReadOnlyDictionary<string, object> Of(IReadOnlyDictionary<string, object> d, string name) =>
        d != null && d.TryGetValue(name, out var v) ? v as IReadOnlyDictionary<string, object> : null;
    public static string Plain(IReadOnlyDictionary<string, object> d, string name) =>
        d != null && d.TryGetValue(name, out var v) && v is string s ? OptionSearch.PlainText(s) ?? "" : "";
}
