using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;

namespace Ms2.Formats.World;

/// <summary>
/// CFieldBannerData and its table (<c>Table/banner.xml</c> through <see cref="TablePath"/>;
/// unit_1401b6d10_fieldbannerdata.cpp:105-243, <c>LoadTable @0x1401b7260</c>, <c>Load @0x1401b6f20</c>,
/// <c>ParsePrice @0x1401b7150</c>, <c>GetBanner @0x1401b7610</c>, <c>GetBannersOfField @0x1401b76c0</c>).
/// Each &lt;banner&gt; row carries its id, field id, ad mode (0 image upload 0x4e56, 1 timed ad banner 0x4e70, 2 web link),
/// image size, default path, web URL, admin/manage/visible flags, and 24 hourly prices.
/// </summary>
public sealed class FieldBannerTable
{
    public const string File = "banner.xml";
    public const int HoursPerDay = 24;

    /// <summary>One CFieldBannerData row (unit_1401b6d10_fieldbannerdata.cpp:105-151).</summary>
    public sealed record Entry(
        int Id,
        int Field,
        int Ad,
        int Size,
        string Default,
        string WebOpenUrl,
        bool Admin,
        bool IsManage,
        bool IsVisible,
        long[] Hourly)
    {
        /// <summary>CFieldBannerData::GetHourly (@0x1401b6ed0, :126): hourly price, or 0 outside 0..23.</summary>
        public long GetHourly(int hour) => (uint)hour < (uint)Hourly.Length ? Hourly[hour] : 0;
    }

    public static readonly FieldBannerTable Empty = new();

    readonly Dictionary<int, Entry> byId = new();
    readonly Dictionary<int, List<Entry>> byField = new();

    FieldBannerTable() { }

    public FieldBannerTable(PackSet packs)
    {
        if (packs == null) return;
        string entry = TablePath.Resolve(packs, File);
        if (entry == null) return;
        var doc = XDocument.Load(new MemoryStream(packs.Read("Xml", entry)));
        Load(doc, e => Ms2.Ui.FeatureElements.IsAvailable(packs, e));
    }

    /// <summary>Loads directly from an XML document (tests).</summary>
    public FieldBannerTable(XDocument doc, Func<XElement, bool> available = null) => Load(doc, available);

    void Load(XDocument doc, Func<XElement, bool> available)
    {
        var root = doc?.Root;
        if (root == null || root.Name.LocalName != "ms2") return;
        foreach (var node in root.Elements("banner"))
        {
            if (available != null && !available(node)) continue;
            if (!TryParseEntry(node, out var row)) break;   // LoadTable (:192): stops on malformed price
            byId[row.Id] = row;
            if (!byField.TryGetValue(row.Field, out var list))
                byField[row.Field] = list = new List<Entry>();
            list.Add(row);
        }
    }

    static bool TryParseEntry(XElement node, out Entry entry)
    {
        entry = null;
        string priceText = (string)node.Attribute("price") ?? "";
        var parts = priceText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != HoursPerDay) return false;
        var hourly = new long[HoursPerDay];
        for (int i = 0; i < HoursPerDay; i++)
            hourly[i] = int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;
        entry = new Entry(
            Id: Int(node, "id", 0),
            Field: Int(node, "field", 0),
            Ad: Int(node, "ad", 0),
            Size: Int(node, "size", 0x80),
            Default: (string)node.Attribute("default") ?? "",
            WebOpenUrl: (string)node.Attribute("webOpenURL") ?? "",
            Admin: Bool(node, "admin", false),
            IsManage: Bool(node, "isManage", false),
            IsVisible: Bool(node, "isVisible", true),
            Hourly: hourly);
        return true;
    }

    static int Int(XElement e, string name, int fallback) =>
        int.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

    static bool Bool(XElement e, string name, bool fallback)
    {
        string s = (string)e.Attribute(name);
        if (string.IsNullOrEmpty(s)) return fallback;
        if (s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)) return true;
        if (s == "0" || string.Equals(s, "false", StringComparison.OrdinalIgnoreCase)) return false;
        return fallback;
    }

    /// <summary>Total loaded banners.</summary>
    public int Count => byId.Count;

    /// <summary>All loaded banners.</summary>
    public IReadOnlyCollection<Entry> All => byId.Values;

    /// <summary>CFieldBannerData::GetBanner (@0x1401b7610, :213): null when absent.</summary>
    public Entry GetBanner(int id) => byId.TryGetValue(id, out var e) ? e : null;

    /// <summary>CFieldBannerData::GetBannersOfField (@0x1401b76c0, :226): empty when the field has none.</summary>
    public IReadOnlyList<Entry> GetBannersOfField(int fieldId) =>
        byField.TryGetValue(fieldId, out var list) ? list : Array.Empty<Entry>();
}
