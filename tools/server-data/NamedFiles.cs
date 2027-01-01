using System.Text;
using System.Xml;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace ServerData;

/// <summary>Finds the files that rows and maps name and that neither the game nor the pack has: a name written wrong. The client draws nothing for one, and says nothing.</summary>
/// <param name="laid">The game's data with the pack over it.</param>
sealed class NamedFiles(PackSet laid)
{
    readonly string[] archives = PackIndex.Archives(laid.DataDir).Where(ServerPackRules.ArchiveAllowed).ToArray();
    readonly Dictionary<string, bool> known = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The missing files that a change writes into a table.</summary>
    public IEnumerable<string> Missing(RowChange c) => c.What switch
    {
        RowChange.Change.Add => Missing(c.Row),
        RowChange.Change.Set => c.To.Where(t => t.Value != null).Select(t => Missing(c.Path.Steps[^1].Element, Encoding.UTF8.GetString(t.Name), Encoding.UTF8.GetString(t.Value))).Where(m => m != null),
        _ => [],
    };

    /// <summary>The missing files of a row or of a table.</summary>
    public IEnumerable<string> Missing(byte[] xml)
    {
        using var x = ServerPackRules.Reader(xml);
        while (x.Read())
        {
            if (x.NodeType != XmlNodeType.Element || !x.HasAttributes) continue;
            string element = x.LocalName;
            while (x.MoveToNextAttribute())
                if (Missing(element, x.LocalName, x.Value) is { } name) yield return name;
        }
    }

    /// <summary>The file that the value names when it is missing; null when it is there, and for a value that names none.</summary>
    public string Missing(string element, string attribute, string value)
    {
        value = value.Trim().Replace('\\', '/');
        if (attribute == "name" && element == "xblock") return value.Length == 0 || Known(value + ".xblock") ? null : $"map {value}.xblock";
        if (value.Contains(',') || !value.Contains('/') && value.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return null;      // every item has an "icon0.png"
        return Path.GetExtension(value).ToLowerInvariant() is ".png" or ".dds" or ".nif" or ".kf" or ".kfm" && !Known(value) ? value : null;
    }

    /// <summary>The map parts that a map names and that are missing.</summary>
    public IEnumerable<string> MissingParts(byte[] xblock) =>
        XBlock.Parse(xblock).Entities.Select(e => e.ModelName).Where(m => !string.IsNullOrEmpty(m) && !Known(m + ".flat")).Distinct();

    bool Known(string name)
    {
        if (known.TryGetValue(name, out bool there)) return there;
        int resource = name.IndexOf("Resource/", StringComparison.OrdinalIgnoreCase);
        string place = resource < 0 ? null : name[resource..];
        string archive = place == null ? null : archives.FirstOrDefault(a => place.StartsWith(a + "/", StringComparison.OrdinalIgnoreCase));
        return known[name] = archive != null ? laid.Exists(archive, place[(archive.Length + 1)..])
            : archives.Any(a => laid.FindByFileName(a, name[(name.LastIndexOf('/') + 1)..]) != null);
    }
}
