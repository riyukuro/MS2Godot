using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// The cube categories' housing grades, UGCCubeCategoryTable::LoadInteriors (@0x140886fc0,
/// commonfiles/ugccubecategorytable.cpp:285-311): Xml.m2d : table/ugcCubeDefaultCategory.xml, &lt;ms2&gt;&lt;list
/// categoryIndex requireHousingLevel ...&gt;, keyed by categoryIndex with CAtlMap::SetAt (a later row wins). GetInterior is
/// the lookup.
/// <para>Read are requireHousingLevel (u16, default 1, the Interior ctor :99), which the cube lock check uses, and
/// housingBonusCount / housingBonusPoint (XmlGetAttr unsigned, default 0): a row with both above 0 also goes to
/// m_bonusInteriors (GetBonusInteriors), the housing point dialog's list.</para>
/// </summary>
public sealed class CubeInteriorTable
{
    public const string File = "ugccubedefaultcategory.xml";

    readonly Dictionary<int, ushort> requireLevel = new();
    readonly Dictionary<int, (uint Count, uint Point)> bonus = new();
    readonly List<int> bonusOrder = new();

    public CubeInteriorTable(PackSet packs)
    {
        if (HousingTable.EntryOf(packs, File) is { } e) Load(PackXml.Parse(packs.Read("Xml", e)));
    }

    /// <summary>The table from the xml itself (tests).</summary>
    public CubeInteriorTable(XDocument doc) => Load(doc);

    public int Count => requireLevel.Count;

    /// <summary>GetInterior(category)->m_nRequireLevel, null when the category has no row.</summary>
    public ushort? RequireLevel(int category) => requireLevel.TryGetValue(category, out var l) ? l : null;

    /// <summary>m_bonusInteriors' keys in the order they were first set (CAtlMap::SetAt keeps a repeated key's place; walk
    /// them in the map's own order with the bin rule).</summary>
    public IReadOnlyList<int> BonusCategories => bonusOrder;

    /// <summary>GetBonusInteriors()[category]: m_nBonusCount (the cubes it needs) and m_nBonusPoint, null when not a bonus row.</summary>
    public (uint Count, uint Point)? Bonus(int category) => bonus.TryGetValue(category, out var b) ? b : null;

    void Load(XDocument doc)
    {
        if (doc?.Root is not { Name.LocalName: "ms2" } root) return;
        foreach (var e in root.Elements("list"))
        {
            // XmlGetAttr leaves the default when the attribute is missing; the key defaults to 0 (nCategory = 0)
            int category = (int)UInt(e, "categoryIndex", 0);
            ushort level = ushort.TryParse((string)e.Attribute("requireHousingLevel"), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out var v) ? v : (ushort)1;
            requireLevel[category] = level;
            uint count = UInt(e, "housingBonusCount", 0), point = UInt(e, "housingBonusPoint", 0);
            // the bonus map is only ever added to: a later non-bonus row of the same category leaves the earlier entry
            if (count > 0 && point > 0)
            {
                if (!bonus.ContainsKey(category)) bonusOrder.Add(category);
                bonus[category] = (count, point);
            }
        }
    }

    static uint UInt(XElement e, string a, uint keep) =>
        uint.TryParse((string)e.Attribute(a), NumberStyles.Integer, CultureInfo.InvariantCulture, out uint v) ? v : keep;
}
