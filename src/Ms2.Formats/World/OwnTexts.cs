using System.Xml;

namespace Ms2.Formats.World;

/// <summary>
/// The texts of our own features (keys starting $s_ms2godot_) and our English for Flash keys the GMS2 data asks for and has no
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

    static readonly Dictionary<string, Lazy<IReadOnlyDictionary<string, string>>> byFolder =
        Languages.ToDictionary(l => l.Folder, l => new Lazy<IReadOnlyDictionary<string, string>>(() => Load(l.File)), StringComparer.Ordinal);

    /// <summary>The English of every key: the source of all translations, and the last text a key falls back to.</summary>
    public static IReadOnlyDictionary<string, string> English => byFolder["en"].Value;

    /// <summary>The texts of the language of a string folder; null when there is no file for it.</summary>
    public static IReadOnlyDictionary<string, string> Of(string folder) =>
        folder != null && byFolder.TryGetValue(folder, out var rows) ? rows.Value : null;

    static IReadOnlyDictionary<string, string> Load(string file)
    {
        using var stream = typeof(OwnTexts).Assembly.GetManifestResourceStream(ResourcePrefix + file + ".resx");
        return stream == null ? null : Read(stream);
    }

    /// <summary>The rows of one file: the value of every data element. One without a text is left out, so that the next text in the
    /// order of <see cref="GameStrings.FillFlashTable"/> shows; the notes to translators are passed over.</summary>
    public static Dictionary<string, string> Read(Stream stream)
    {
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        using var xml = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true });
        string key = null;
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element) continue;
            if (xml.Depth == 1) key = xml.Name == "data" ? xml.GetAttribute("name") : null;
            else if (key != null && xml.Depth == 2 && xml.Name == "value" && !xml.IsEmptyElement && xml.Read() && xml.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
                rows[key] = xml.Value;
        }
        return rows;
    }
}
