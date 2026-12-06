using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// The exported UGC map packages (ugcmappackageinfo.cpp): LoadExportedUGCMap (@0x1408b9cb0, :160-176) reads
/// Xml/ExportedUGCMap/{name}.xml, root &lt;ugcmap&gt;, its indoorSizeType and its &lt;cube&gt; rows (UGCMapPackageInfo::LoadFromXml,
/// @0x1408b98f0: only itemID is read here; the offset, rotation, wall and place flags stay unread). Loaded packages are kept by
/// name (GetUGCMapPackageData's cache).
/// </summary>
public sealed class UgcMapPackages
{
    /// <summary>A loaded package: m_strIndoorSizeType and each &lt;cube&gt; row's itemID (m_cubes, in the file's order).</summary>
    public sealed record Package(string IndoorSizeType, IReadOnlyList<int> CubeItemIds)
    {
        /// <summary>FUN_1408b9ab0 (@0x1408b9ab0): the rows of the item (each row counts one, its itemCount is not read).</summary>
        public int CountOf(int itemId)
        {
            int n = 0;
            foreach (int id in CubeItemIds) if (id == itemId) n++;
            return n;
        }
    }

    readonly PackSet packs;
    readonly Dictionary<string, Package> loaded = new(StringComparer.OrdinalIgnoreCase);

    public UgcMapPackages(PackSet packs) => this.packs = packs;

    public static string EntryOf(string name) => $"exportedugcmap/{name}.xml";

    /// <summary>GetUGCMapPackageData(name)->m_strIndoorSizeType: null when the package is missing or has no &lt;ugcmap&gt; root,
    /// else the attribute (empty when absent).</summary>
    public string IndoorSizeType(string name) => Get(name)?.IndoorSizeType;

    /// <summary>GetUGCMapPackageData(name): null when the package is missing or has no &lt;ugcmap&gt; root.</summary>
    public Package Get(string name)
    {
        if (string.IsNullOrEmpty(name) || packs == null) return null;
        lock (loaded)
        {
            if (loaded.TryGetValue(name, out var p)) return p;
            string entry = EntryOf(name);
            p = packs.Exists("Xml", entry) ? ParsePackage(packs.Read("Xml", entry)) : null;
            loaded[name] = p;
            return p;
        }
    }

    /// <summary>The root check and the attribute read of LoadExportedUGCMap.</summary>
    public static string Parse(byte[] xml) => ParsePackage(xml)?.IndoorSizeType;

    /// <summary>LoadExportedUGCMap (:170-183): the root check, indoorSizeType, then each &lt;cube&gt;'s itemID (0 when absent,
    /// the ctor's m_nItemId).</summary>
    public static Package ParsePackage(byte[] xml)
    {
        var doc = PackXml.Parse(xml);
        if (doc?.Root is not { Name.LocalName: "ugcmap" } root) return null;
        var ids = new List<int>();
        foreach (var cube in root.Elements("cube"))
            ids.Add(uint.TryParse((string)cube.Attribute("itemID"), out uint id) ? (int)id : 0);
        return new Package((string)root.Attribute("indoorSizeType") ?? "", ids);
    }
}
