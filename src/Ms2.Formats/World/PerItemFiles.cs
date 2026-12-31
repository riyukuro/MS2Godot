using System.Globalization;
using Ms2.Formats.Pack;

namespace Ms2.Formats.World;

/// <summary>
/// The data that keeps one file per item (GMS2: item/&lt;a&gt;/&lt;bb&gt;/&lt;id&gt;.xml, whose &lt;ms2&gt; root holds the item's
/// &lt;environment&gt; children) where the KMS data has itemdata/ tables and table/housing.xml. STILL-OPEN: the GMS2 client's own
/// path rule (its exe is packed, so unread); a file is the item of the id in its name.
/// </summary>
public static class PerItemFiles
{
    static readonly PackCache<IReadOnlyDictionary<long, string>> shared = new();

    /// <summary><see cref="Index(PackSet)"/> as all tables of the session ask it: made once per pack set, a number and a place in the
    /// archive's names per file. The entry's name is made for the one who asks.</summary>
    public static IReadOnlyDictionary<long, string> Of(PackSet packs) => shared.GetValue(packs, static packs =>
        PerFileTable.Placed(packs, Places(packs.List("Xml"))));

    /// <summary>id -> entry for every item/.../&lt;id&gt;.xml, empty when the names hold itemdata/ files.</summary>
    public static Dictionary<int, string> Index(IEnumerable<string> names)
    {
        var all = names as IReadOnlyList<string> ?? names.ToArray();
        return Places(all).ToDictionary(p => (int)p.Key, p => all[p.Value]);
    }

    static Dictionary<long, int> Places(IEnumerable<string> names)
    {
        var index = new Dictionary<long, int>();
        if (names.Any(n => n.StartsWith("itemdata/", StringComparison.Ordinal))) return index;
        int place = -1;
        foreach (var n in names)
        {
            place++;
            if (!n.StartsWith("item/", StringComparison.Ordinal) || !n.EndsWith(".xml", StringComparison.Ordinal)) continue;
            int slash = n.LastIndexOf('/');
            if (int.TryParse(n.AsSpan(slash + 1, n.Length - slash - 5), NumberStyles.None, CultureInfo.InvariantCulture, out int i)) index.TryAdd(i, place);
        }
        return index;
    }

    /// <summary><see cref="Index(IEnumerable{string})"/> of the pack set's Xml names.</summary>
    public static Dictionary<int, string> Index(PackSet packs) => Index(packs.List("Xml"));
}
