using System.Globalization;
using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2.Ui;

/// <summary>One &lt;recommend&gt; row of table/smartrecommendshop.xml (CRecommendItem, smartrecommendshoptable.cpp:155).</summary>
public sealed record SmartRecommendItem(
    int Code,
    int ItemId,
    int ItemRank,
    int ItemCount,
    string ItemDescription,
    string StoreDescription,
    string BuyButtonText,
    int NpcImageType,
    long RequireMoney,
    int RequireItemId,
    int RequireItemRank,
    int RequireItemCount);

/// <summary>
/// CSmartRecommendShopTable (guess/smartrecommendshoptable.cpp, @0x140815ac0): reads table/smartrecommendshop.xml.
/// Both KMS restore and GMS2 data currently ship an empty &lt;ms2 /&gt; root; the table also accepts a parsed XDocument for tests.
/// </summary>
public sealed class SmartRecommendShopTable
{
    public static readonly SmartRecommendShopTable Empty = new(Array.Empty<SmartRecommendItem>());

    readonly Dictionary<int, SmartRecommendItem> byCode;
    public IReadOnlyList<SmartRecommendItem> Items { get; }

    public SmartRecommendShopTable(IReadOnlyList<SmartRecommendItem> items)
    {
        Items = items;
        byCode = new Dictionary<int, SmartRecommendItem>(items.Count);
        foreach (var item in items) byCode[item.Code] = item;
    }

    public SmartRecommendItem Find(int code) => byCode.TryGetValue(code, out var item) ? item : null;

    public static SmartRecommendShopTable Load(PackSet packs)
    {
        if (packs == null || !packs.Exists("Xml", "table/smartrecommendshop.xml")) return Empty;
        return Parse(GameStrings.Parse(packs.Read("Xml", "table/smartrecommendshop.xml")));
    }

    public static SmartRecommendShopTable Parse(XDocument doc)
    {
        var root = doc?.Element("ms2");
        if (root == null) return Empty;
        var list = new List<SmartRecommendItem>();
        foreach (var node in root.Elements("recommend"))
        {
            list.Add(new SmartRecommendItem(
                IntAttr(node, "code"),
                IntAttr(node, "itemID"),
                IntAttr(node, "itemRank", 1),
                IntAttr(node, "itemCount"),
                (string)node.Attribute("itemDescription") ?? "",
                (string)node.Attribute("storeDescription") ?? "",
                (string)node.Attribute("buyButtonText") ?? "",
                IntAttr(node, "npcImageType"),
                LongAttr(node, "requireMoney"),
                IntAttr(node, "requireItemID"),
                IntAttr(node, "requireItemRank", 1),
                IntAttr(node, "requireItemCount")));
        }
        return list.Count == 0 ? Empty : new SmartRecommendShopTable(list);
    }

    static int IntAttr(XElement e, string name, int def = 0) =>
        int.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : def;

    static long LongAttr(XElement e, string name, long def = 0) =>
        long.TryParse((string)e.Attribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? v : def;
}
