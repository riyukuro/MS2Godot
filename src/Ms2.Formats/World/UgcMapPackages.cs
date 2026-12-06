using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// The exported UGC map packages (ugcmappackageinfo.cpp): LoadExportedUGCMap (@0x1408b9cb0, :160-176) reads
/// Xml/ExportedUGCMap/{name}.xml, root &lt;ugcmap&gt; and its indoorSizeType. Only the indoor size is read here; the cube rows
/// stay unread. Loaded packages are kept by name (GetUGCMapPackageData's cache).
/// </summary>
public sealed class UgcMapPackages
{
    readonly PackSet packs;
    readonly Dictionary<string, string> sizes = new(StringComparer.OrdinalIgnoreCase);

    public UgcMapPackages(PackSet packs) => this.packs = packs;

    public static string EntryOf(string name) => $"exportedugcmap/{name}.xml";

    /// <summary>GetUGCMapPackageData(name)->m_strIndoorSizeType: null when the package is missing or has no &lt;ugcmap&gt; root,
    /// else the attribute (empty when absent).</summary>
    public string IndoorSizeType(string name)
    {
        if (string.IsNullOrEmpty(name) || packs == null) return null;
        lock (sizes)
        {
            if (sizes.TryGetValue(name, out var s)) return s;
            string entry = EntryOf(name);
            s = packs.Exists("Xml", entry) ? Parse(packs.Read("Xml", entry)) : null;
            sizes[name] = s;
            return s;
        }
    }

    /// <summary>The root check and the attribute read of LoadExportedUGCMap.</summary>
    public static string Parse(byte[] xml)
    {
        var doc = PackXml.Parse(xml);
        return doc?.Root is { Name.LocalName: "ugcmap" } root ? (string)root.Attribute("indoorSizeType") ?? "" : null;
    }
}
