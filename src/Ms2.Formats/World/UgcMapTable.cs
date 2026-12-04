using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// The UGC maps' groups as far as the build checks read them: LoadUGCMap (ugcmapdata_2.cpp:225-300) reads
/// "./Data/Xml/UGCMap/%08d.xml" (Xml.m2d : ugcmap/&lt;map&gt;.xml), &lt;ugcmap&gt;&lt;group no=...&gt;, and GetUGCMap caches each map
/// once (s_cache). Kept are each group's heightLimit (XmlGetAttr int, :244) and adminOnly (XmlQuery's bool, :272); a map
/// with no file or no &lt;ugcmap&gt; root is null there, which this table answers as no map.
/// </summary>
public sealed class UgcMapTable
{
    readonly PackSet packs;
    readonly Dictionary<int, Dictionary<int, Group>> maps = new();

    public UgcMapTable(PackSet packs) => this.packs = packs;

    /// <summary>The tables from the xml itself (tests): map id to its &lt;ugcmap&gt; document.</summary>
    public UgcMapTable(IReadOnlyDictionary<int, XDocument> docs)
    {
        foreach (var (id, doc) in docs) maps[id] = Groups(doc);
    }

    /// <summary>The entry of a map's file: the client's "%08d" of the map id.</summary>
    public static string EntryOf(int mapId) => $"ugcmap/{mapId:D8}.xml";

    /// <summary>
    /// FUN_1408a06a0 (@0x1408a06a0, ugcmapdata_1.cpp:150-156): false without the map (GetUGCMap null) or without the
    /// group, else the group's adminOnly.
    /// </summary>
    public bool IsAdminOnly(int mapId, int group) => Map(mapId) is { } g && g.TryGetValue(group, out var row) && row.AdminOnly;

    /// <summary>
    /// The outdoor half of CubeMapInformationService::FUN_1410d23f0 (@0x1410d23f0, cubemapinformationservice_3.cpp:2101-2114)
    /// with f218 = GetUGCMap(field id) (FUN_1410b76d0, :428): the group's heightLimit; 0 without the map or the group.
    /// </summary>
    public int HeightLimitOf(int mapId, int group) => Map(mapId) is { } g && g.TryGetValue(group, out var row) ? row.HeightLimit : 0;

    Dictionary<int, Group> Map(int mapId)
    {
        lock (maps)
        {
            if (!maps.TryGetValue(mapId, out var groups))
            {
                string entry = EntryOf(mapId);
                groups = packs != null && mapId >= 0 && packs.Exists("Xml", entry) ? Groups(PackXml.Parse(packs.Read("Xml", entry))) : null;
                maps[mapId] = groups;
            }
            return groups;
        }
    }

    /// <summary>Whether the map has a UGC map file (GetUGCMap non-null).</summary>
    public bool HasMap(int mapId) => Map(mapId) != null;

    /// <summary>The map's adminOnly when every group has the same one (or it has no group: false); null when they differ.</summary>
    public bool? AdminOnlyOfEveryGroup(int mapId)
    {
        if (Map(mapId) is not { } g) return false;
        bool any = false, all = true;
        foreach (var v in g.Values) { any |= v.AdminOnly; all &= v.AdminOnly; }
        return g.Count == 0 || !any ? false : all ? true : null;
    }

    /// <summary>
    /// FUN_1408a0d30 (the group lookup by map) then group.privilegeInteract (CHomePrivilege::FUN_14050d890, homeprivilege.cpp:97-105):
    /// whether the group lists the interact object row. False without the map or the group.
    /// </summary>
    public bool HasInteractPrivilege(int mapId, int group, int interactId) =>
        Map(mapId) is { } g && g.TryGetValue(group, out var row) && Array.IndexOf(row.PrivilegeInteract, interactId) >= 0;

    readonly record struct Group(bool AdminOnly, int HeightLimit, int[] PrivilegeInteract);

    /// <summary>LoadUGCMap's &lt;group&gt; loop: no (XmlGetAttr int, default 0) to its row; a repeated no keeps the last
    /// (groups[no] is assigned again). Null without the &lt;ugcmap&gt; root (:232-235).</summary>
    static Dictionary<int, Group> Groups(XDocument doc)
    {
        if (doc?.Root is not { Name.LocalName: "ugcmap" } root) return null;
        var groups = new Dictionary<int, Group>();
        foreach (var e in root.Elements("group"))
            groups[Int(e, "no")] = new Group(Bool((string)e.Attribute("adminOnly")), Int(e, "heightLimit"), Ints((string)e.Attribute("privilegeInteract")));
        return groups;
    }

    /// <summary>LoadUGCMap's XmlSplit of a comma list into ints (:271-273): empty or unread entries are skipped.</summary>
    static int[] Ints(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Array.Empty<int>();
        var list = new List<int>();
        foreach (var t in text.Split(','))
            if (int.TryParse(t.Trim(), out int n)) list.Add(n);
        return list.ToArray();
    }

    /// <summary>XmlGetAttr's int: 0 when absent or unread.</summary>
    static int Int(XElement e, string name) => int.TryParse((string)e.Attribute(name), out int n) ? n : 0;

    /// <summary>XmlQuery's bool (tinyxmlhelper.cpp:211-214), false when absent or unread.</summary>
    static bool Bool(string s) => s?.ToLowerInvariant() is "true" or "yes" or "1";
}
