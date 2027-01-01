using System.Collections.Concurrent;
using Ms2.Formats.Text;

namespace Ms2.Formats.Pack;

/// <summary>
/// The pictures and texts a server names (docs/server-data.md, "Names for other parts of the client"): the game's own or its data
/// pack's, whichever has the name. The names come from a server, so each is held to the rules of a pack first; one that is not
/// there is an ordinary answer, never an error.
/// </summary>
public sealed class ServerNames
{
    public const string Images = "Resource/Image";
    const string Head = "$server:", Fallback = "en";
    const int LongestKey = 64;

    static readonly PackCache<ServerNames> cache = new();

    /// <summary>The names of a pack set; it answers also when no pack lies over it.</summary>
    public static ServerNames For(PackSet packs) => cache.GetValue(packs, static p => new ServerNames(p));

    readonly PackSet packs;
    readonly ConcurrentDictionary<string, Dictionary<string, string>> texts = new(StringComparer.OrdinalIgnoreCase);

    ServerNames(PackSet packs) => this.packs = packs;

    /// <summary>The entry of <see cref="Images"/> that a picture's name stands for (<c>item/icon/20000001.png</c>), or null: not there.
    /// It is never looked for by its file name alone, which could find another picture.</summary>
    public string Picture(string name) =>
        ServerPackRules.PathFault(name) == null && ServerPackRules.KindOf(name) is ServerPackRules.Kind.Png or ServerPackRules.Kind.Dds && packs.Exists(Images, name) ? name : null;

    /// <summary>The text of a <c>$server:key$</c> word: in <paramref name="language"/>, else in English, else <paramref name="plain"/> (what
    /// came with the name), else empty. The word itself is never given back.</summary>
    /// <param name="language">the player's string folder (<c>en</c>, <c>kr</c>)</param>
    public string Text(string word, string language, string plain = null)
    {
        if (KeyOf(word) is { } key)
        {
            if (!string.IsNullOrEmpty(language) && Texts(language).TryGetValue(key, out var text)) return text;
            if (Texts(Fallback).TryGetValue(key, out text)) return text;
        }
        return plain ?? "";
    }

    /// <summary>The key of a <c>$server:key$</c> word, or null when it is none.</summary>
    public static string KeyOf(string word) =>
        word != null && word.Length > Head.Length + 1 && word.StartsWith(Head, StringComparison.Ordinal) && word[^1] == '$' && word[Head.Length..^1] is var key && IsKey(key) ? key : null;

    /// <summary>Small letters, digits, <c>_</c> and <c>.</c>, at most 64.</summary>
    public static bool IsKey(string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length > LongestKey) return false;
        foreach (char c in key) if (!(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '_' or '.')) return false;
        return true;
    }

    /// <summary>The table of a language in the <c>Xml</c> archive.</summary>
    public static string TextEntry(string language) => $"string/{language}/server/text.xml";

    Dictionary<string, string> Texts(string language) => texts.GetOrAdd(language, static (l, packs) => Read(packs, TextEntry(l)), packs);

    static Dictionary<string, string> Read(PackSet packs, string entry)
    {
        var made = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!packs.Exists("Xml", entry)) return made;
        try
        {
            foreach (var row in XmlRows.Elements(packs, "Xml", entry, "key", rootChildren: true))
                if (row["id"] is { } id && IsKey(id) && row["value"] is { } value) made.TryAdd(id, value);   // the first of a key stays
        }
        // a file that changed on the disk since the pack was checked: its texts are missing, as without the pack
        catch (Exception e) when (TableXml.Unreadable(e)) { packs.PackLog($"{entry}: {e.Message}"); }
        return made;
    }
}
