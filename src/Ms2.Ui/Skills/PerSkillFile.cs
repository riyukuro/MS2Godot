using System.Globalization;
namespace Ms2.Ui.Skills;

/// <summary>The recorded GMS2 client's per-skill data files.</summary>
public static class PerSkillFile
{
    /// <summary>The skill id of a per-skill file name (skill/&lt;nn&gt;/&lt;id&gt;.xml); null for another entry.</summary>
    public static string Id(string entry) => Ms2.Formats.World.SkillTable.PerSkillId(entry);

    /// <summary>A per-skill file's text as the skilldata files hold a skill: its root &lt;ms2&gt; (basic, level...) becomes
    /// &lt;skill id="..."&gt; inside a &lt;ms2&gt; of its own; a skilldata file is returned as it is.</summary>
    public static string Wrap(string entry, string xml)
    {
        string id = Id(entry);
        if (id == null) return xml;
        xml = Ms2.Formats.World.SkillTable.ToSkillRows(xml);
        if (!RootStart(xml, out int open, out int close) || xml[close - 1] == '/') return Unwrapped(xml);
        int end = xml.LastIndexOf("</ms2", StringComparison.Ordinal);
        if (end < close) return Unwrapped(xml);
        // the row takes its id from the file name; a root id attribute of its own would repeat the attribute
        string attrs = RootId.Replace(xml.Substring(open + 4, close - open - 4), "");
        return "<ms2><skill id=\"" + long.Parse(id, CultureInfo.InvariantCulture) + "\"" + attrs + ">"
            + xml.Substring(close + 1, end - close - 1) + "</skill></ms2>";
    }

    /// <summary>
    /// The document of <see cref="Wrap"/>'s text with one parse: the file read from <paramref name="open"/>, mapped in place
    /// (<see cref="Ms2.Formats.World.SkillTable.ToSkillRows(System.Xml.Linq.XDocument)"/>) and its root moved under a new
    /// &lt;ms2&gt; as &lt;skill id="..."&gt;, instead of parsed, written back as text, wrapped and parsed again. A file whose
    /// streamed read or parse fails, or whose root is not a plain &lt;ms2&gt;, takes the text route (<paramref name="text"/>,
    /// the whole entry) as before. A skilldata file (no per-skill id) is parsed as it is.
    /// </summary>
    public static System.Xml.Linq.XDocument Document(string entry, Func<TextReader> open, Func<string> text)
    {
        System.Xml.Linq.XDocument d;
        try { using var r = open(); d = System.Xml.Linq.XDocument.Load(r); }
        catch (Exception) { return System.Xml.Linq.XDocument.Parse(Wrap(entry, text())); }
        string id = Id(entry);
        if (id == null) return d;
        var root = d.Root;
        if (root.Name != "ms2") return System.Xml.Linq.XDocument.Parse(Wrap(entry, text()));
        Ms2.Formats.World.SkillTable.ToSkillRows(d);
        if (root.IsEmpty) { Unwrapped(""); return d; }
        // the row takes its id from the file name, first; a root id attribute of its own is dropped
        var attrs = root.Attributes().Where(a => a.Name != "id").ToList();
        root.RemoveAttributes();
        root.Add(new System.Xml.Linq.XAttribute("id", long.Parse(id, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)));
        root.Add(attrs);
        root.Name = "skill";
        root.Remove();
        return new System.Xml.Linq.XDocument(new System.Xml.Linq.XElement("ms2", root));
    }

    static readonly System.Text.RegularExpressions.Regex RootId = new(@"\sid\s*=\s*(""[^""]*""|'[^']*')");
    static int unwrapped;
    /// <summary>How many per-skill files Wrap could not wrap (they are left out of the tables); a test reads it.</summary>
    public static int UnwrappedCount => unwrapped;
    static string Unwrapped(string xml) { System.Threading.Interlocked.Increment(ref unwrapped); return xml; }

    /// <summary>The root start tag: skips the byte order mark, whitespace, comments, processing instructions and a doctype before it; the name must be exactly ms2.</summary>
    static bool RootStart(string x, out int open, out int close)
    {
        open = close = -1;
        int i = 0;
        while (i < x.Length)
        {
            while (i < x.Length && (char.IsWhiteSpace(x[i]) || x[i] == '\uFEFF')) i++;
            if (string.CompareOrdinal(x, i, "<!--", 0, 4) == 0) { int e = x.IndexOf("-->", i + 4, StringComparison.Ordinal); if (e < 0) return false; i = e + 3; }
            else if (string.CompareOrdinal(x, i, "<?", 0, 2) == 0) { int e = x.IndexOf("?>", i + 2, StringComparison.Ordinal); if (e < 0) return false; i = e + 2; }
            else if (string.CompareOrdinal(x, i, "<!", 0, 2) == 0) { int e = x.IndexOf('>', i + 2); if (e < 0) return false; i = e + 1; }
            else break;
        }
        if (string.CompareOrdinal(x, i, "<ms2", 0, 4) != 0 || i + 4 >= x.Length || !(char.IsWhiteSpace(x[i + 4]) || x[i + 4] is '>' or '/')) return false;
        char q = '\0';
        for (int j = i + 4; j < x.Length; j++)
        {
            char c = x[j];
            if (q != '\0') { if (c == q) q = '\0'; }
            else if (c is '"' or '\'') q = c;
            else if (c == '>') { open = i; close = j; return true; }
        }
        return false;
    }
}
