using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;

namespace Ms2.Formats.World;

/// <summary>
/// The extend half of CMasteryInteriorTable (masteryinteriortable.cpp): ugcHousingExtendArea.xml (LoadArea @0x1406626f0,
/// :185-224) and ugcHousingExtendHeight.xml (LoadHeight @0x140662430, :160-184), &lt;ms2&gt;&lt;v&gt; rows kept by area (or height) in
/// key order (CRBMap). An area row's "value" is "width,length" (the trophy's grade), 0,0 unless it splits in two.
/// </summary>
public sealed class HousingExtendTable
{
    public sealed record AreaRow(int Area, long Price, int Width, int Length);
    public sealed record HeightRow(int Height, long Price);

    readonly SortedDictionary<int, AreaRow> areas = new();
    readonly SortedDictionary<int, HeightRow> heights = new();

    public HousingExtendTable(PackSet packs) : this(Doc(packs, "table/ugchousingextendarea.xml"), Doc(packs, "table/ugchousingextendheight.xml")) { }

    /// <summary>The tables from already parsed documents (tests).</summary>
    public HousingExtendTable(XDocument area, XDocument height)
    {
        foreach (var v in Rows(area))
        {
            var sizes = ((string)v.Attribute("value") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
            int w = 0, l = 0;
            if (sizes.Length == 2) { w = (int)UInt(sizes[0]); l = (int)UInt(sizes[1]); }
            int a = Int(v, "area");
            areas[a] = new AreaRow(a, Long(v, "price"), w, l);
        }
        foreach (var v in Rows(height))
        {
            int h = Int(v, "height");
            heights[h] = new HeightRow(h, Long(v, "price"));
        }
    }

    public int AreaCount => areas.Count;
    public int HeightCount => heights.Count;

    /// <summary>GetPreviousArea (@0x140663820): the last row with a key below the area, or null.</summary>
    public AreaRow PreviousArea(int area) => Previous(areas, area);
    /// <summary>GetNextArea (@0x140663970): the first row with a key above the area, or null.</summary>
    public AreaRow NextArea(int area) => Next(areas, area);
    /// <summary>GetPreviousHeight (@0x140663b30).</summary>
    public HeightRow PreviousHeight(int height) => Previous(heights, height);
    /// <summary>GetNextHeight (@0x140663c80).</summary>
    public HeightRow NextHeight(int height) => Next(heights, height);

    static T Previous<T>(SortedDictionary<int, T> map, int key) where T : class
    {
        T best = null;
        foreach (var (k, v) in map)
        {
            if (k >= key) break;
            best = v;
        }
        return best;
    }

    static T Next<T>(SortedDictionary<int, T> map, int key) where T : class
    {
        foreach (var (k, v) in map)
            if (k > key) return v;
        return null;
    }

    static XDocument Doc(PackSet packs, string entry) =>
        packs != null && packs.Exists("Xml", entry) ? PackXml.Parse(packs.Read("Xml", entry)) : null;

    static IEnumerable<XElement> Rows(XDocument doc) =>
        doc?.Root is { Name.LocalName: "ms2" } root ? root.Elements("v") : Enumerable.Empty<XElement>();

    static int Int(XElement e, string name) => int.TryParse((string)e.Attribute(name), out int n) ? n : 0;
    static long Long(XElement e, string name) => long.TryParse((string)e.Attribute(name), out long n) ? n : 0;
    static uint UInt(string s) => uint.TryParse(s.Trim(), out uint n) ? n : 0;
}
