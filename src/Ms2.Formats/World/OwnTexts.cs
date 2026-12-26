using System.Xml;

namespace Ms2.Formats.World;

/// <summary>
/// The texts of our own features (keys starting $s_ms2godot_) and our words for keys of the game that a data set asks for and has no
/// row for. They stand in the folder translations/ of the repository, one .resx file per language (docs/translations.md), and
/// are built into this assembly. A file is read once, when its language is first asked for. The client reads no such list (ours).
/// </summary>
public static class OwnTexts
{
    /// <summary>The languages the game has a string folder for, by the name of their file. A file of any other language is left alone.</summary>
    public static readonly IReadOnlyList<(string File, string Folder)> Languages = new[]
    {
        ("en", "en"), ("ko", "kr"), ("ja", "jp"), ("zh_Hans", "cn"), ("fr", "fr"), ("de", "de"), ("pt_BR", "pt"), ("es", "es"),
    };

    /// <summary>What the name of a file inside the assembly starts with; the file's own name follows.</summary>
    public const string ResourcePrefix = "translations/";

    static readonly Dictionary<string, Lazy<Texts>> byFolder =
        Languages.ToDictionary(l => l.Folder, l => new Lazy<Texts>(() => Load(l.File)), StringComparer.OrdinalIgnoreCase);

    sealed record Texts(IReadOnlyDictionary<string, string> Flash, IReadOnlyDictionary<string, string> Common);

    /// <summary>The English of every key: the source of all translations, and the last text a key falls back to.</summary>
    public static IReadOnlyDictionary<string, string> English => byFolder["en"].Value.Flash;

    /// <summary>The texts of the language of a string folder; null for a folder the game does not have.</summary>
    public static IReadOnlyDictionary<string, string> Of(string folder) => Read(folder)?.Flash;

    /// <summary>Our English for common strings of the game (stringcommon.xml): the keys without the $ of the Flash table.</summary>
    public static IReadOnlyDictionary<string, string> EnglishCommon => byFolder["en"].Value.Common;

    /// <summary>The same in the language of a string folder; null for English (<see cref="GameStrings.OwnCommonText"/> has it) and
    /// for a folder the game does not have.</summary>
    public static IReadOnlyDictionary<string, string> CommonOf(string folder) => string.Equals(folder, "en", StringComparison.OrdinalIgnoreCase) ? null : Read(folder)?.Common;

    static Texts Read(string folder) => folder != null && byFolder.TryGetValue(folder, out var texts) ? texts.Value : null;

    /// <summary>One file. Nothing in it stops the game: a file that is not there or does not read is told in the log, and what it lacks
    /// shows in English, as does a text that asks for other values or has other markup than the English one.</summary>
    static Texts Load(string file)
    {
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        using (var stream = typeof(OwnTexts).Assembly.GetManifestResourceStream(ResourcePrefix + file + ".resx"))
            ReadOrWarn(stream, file, rows, GameStrings.Warning);
        return file == "en" ? Split(rows, null) : Split(rows, byFolder["en"].Value);
    }

    /// <summary>The rows of a file into <paramref name="rows"/>. Where it cannot be read on, those before that place stay, and
    /// <paramref name="warn"/> gets one line with the name of the file.</summary>
    internal static void ReadOrWarn(Stream stream, string file, Dictionary<string, string> rows, Action<string> warn)
    {
        try
        {
            if (stream == null) warn?.Invoke($"{ResourcePrefix}{file}.resx: not there, English shows");
            else Read(stream, rows);
        }
        catch (XmlException e) { warn?.Invoke($"{ResourcePrefix}{file}.resx: read up to {(rows.Count == 0 ? "its start" : rows.Keys.Last())}, {e.Message}"); }
    }

    static Texts Split(Dictionary<string, string> rows, Texts english)
    {
        Dictionary<string, string> flash = new(rows.Count, StringComparer.Ordinal), common = new(StringComparer.Ordinal);
        foreach (var (key, text) in rows)
        {
            bool ofFlash = key.StartsWith('$');
            if (english != null && (!(ofFlash ? english.Flash : english.Common).TryGetValue(key, out string source) || !Fits(source, text))) continue;
            (ofFlash ? flash : common)[key] = text;
        }
        return new(flash, common);
    }

    /// <summary>Whether a text can stand for the English one: the same places for values ({0}), in any order, and the same markup.</summary>
    public static bool Fits(string english, string text) => Parts(english, true) == Parts(text, true);

    /// <summary>Whether a text asks for the values the English one has, so that filling them in cannot fail.</summary>
    public static bool AsksForTheSame(string english, string text) => Parts(english, false) == Parts(text, false);

    static string Parts(string text, bool markup)
    {
        if (text.AsSpan().IndexOfAny('{', '}', '<') < 0) return "";
        var parts = new List<string>();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '}') parts.Add("}");
            if (c != '{' && (c != '<' || !markup)) continue;
            int end = i + 1;
            char close = c == '{' ? '}' : '>';
            while (end < text.Length && text[end] != close && text[end] != c) end++;
            if (end < text.Length && text[end] == close) end++;
            parts.Add(text[i..end].ToLowerInvariant());
            i = end - 1;
        }
        parts.Sort(StringComparer.Ordinal);
        return string.Join('\n', parts);
    }

    /// <summary>How the files are read: no DOCTYPE, nothing from outside the file.</summary>
    internal static readonly XmlReaderSettings Xml = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true };

    /// <summary>The rows of one file: the value of every data element. One without a text is left out, so that the next text in the
    /// order of <see cref="GameStrings.FillFlashTable"/> shows, as is one with elements inside its text; the notes to translators are
    /// passed over. Throws <see cref="XmlException"/> where the file is no XML or has a DOCTYPE.</summary>
    public static Dictionary<string, string> Read(Stream stream)
    {
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        Read(stream, rows);
        return rows;
    }

    static void Read(Stream stream, Dictionary<string, string> rows)
    {
        using var xml = XmlReader.Create(stream, Xml);
        string key = null;
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element) continue;
            if (xml.Depth == 1) key = xml.Name == "data" ? xml.GetAttribute("name") : null;
            else if (key != null && xml.Depth == 2 && xml.Name == "value" && !xml.IsEmptyElement && Text(xml) is { } text && !string.IsNullOrWhiteSpace(text)) rows[key] = text;
        }
    }

    /// <summary>The text up to the end of the element the reader is on; null with another element inside.</summary>
    static string Text(XmlReader xml)
    {
        string text = "";
        bool whole = true;
        for (int depth = xml.Depth; xml.Read() && xml.Depth > depth;)
            if (xml.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace) text = text.Length == 0 ? xml.Value : text + xml.Value;
            else if (xml.NodeType == XmlNodeType.Element) whole = false;
        return whole ? text : null;
    }
}
