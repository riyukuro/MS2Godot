using System.Xml.Linq;

namespace Ms2.Ui.Items;

/// <summary>
/// CItemEnchantTransformTable (Table/ItemEnchantTransform.xml, itemenchanttransformtable.cpp:97): per input item id, the
/// lowest inputEnchantLevel of its transform rows (m_mapLimit, GetLowestLimitLevel :254), and the rows by key (m_map) that
/// the enchant transform window reads (<see cref="FindByItem"/>, <see cref="CanTransform"/>).
/// LoadItemEnchantTransform skips unavailable rows and stops at the first bad one (inputRank 0, an empty inputSlot or
/// inputItemId list, or a missing output1Id, output1Rank or output1Count), keeping the limits set before it; a bad
/// output still comes after that row's limits are set.
/// <para>MakeKey's format is "{0}-{1}-{2}-{3}-(4)": the limit level is never written into the key, so a row matches an item of
/// its id, slot, enchant level and rarity at any required level (kept as the client does).</para>
/// </summary>
public sealed class ItemEnchantTransformTable
{
    public static readonly ItemEnchantTransformTable Empty = new(null, _ => true);

    readonly Dictionary<uint, uint> lowest = new();
    readonly Dictionary<string, Row> rows = new();

    /// <summary>CEnchantTransformData: needMeso, then output1 (always) and output2 (when its id, rank and count are all set).</summary>
    public sealed record Row(long NeedMeso, IReadOnlyList<Output> Outputs);
    /// <summary>One output: m_arrOutputId / m_arrOutputRank / m_arrOutputCount.</summary>
    public readonly record struct Output(int Id, int Rank, int Count);

    public ItemEnchantTransformTable(XDocument doc, Func<XElement, bool> available)
    {
        var root = doc?.Root;
        if (root == null || root.Name.LocalName != "ms2") return;
        foreach (var e in root.Elements("transform"))
        {
            if (!available(e)) continue;
            uint rank = U(e, "inputRank");
            if (rank == 0) return;
            uint limitLevel = U(e, "inputLimitLevel");
            uint enchantLevel = U(e, "inputEnchantLevel");
            var slots = Split(e, "inputSlot");
            if (slots.Count == 0) return;
            var ids = Split(e, "inputItemId");
            if (ids.Count == 0) return;
            foreach (uint id in ids)
                if (!lowest.TryGetValue(id, out uint l) || l > enchantLevel) lowest[id] = enchantLevel;
            long needMeso = long.TryParse((string)e.Attribute("needMeso"), out long m) ? m : 0;
            if (U(e, "output1Id") == 0 || U(e, "output1Rank") == 0 || U(e, "output1Count") == 0) return;
            var outputs = new List<Output> { new((int)U(e, "output1Id"), (int)U(e, "output1Rank"), (int)U(e, "output1Count")) };
            if (U(e, "output2Id") != 0 && U(e, "output2Rank") != 0 && U(e, "output2Count") != 0)
                outputs.Add(new((int)U(e, "output2Id"), (int)U(e, "output2Rank"), (int)U(e, "output2Count")));
            var row = new Row(needMeso, outputs);
            foreach (uint slot in slots)
                foreach (uint id in ids)
                    rows[MakeKey((int)id, (int)rank, (int)limitLevel, (int)enchantLevel, (int)slot)] = row;
        }
    }

    /// <summary>MakeKey (@0x140592090): "{0}-{1}-{2}-{3}-(4)" of the id, slot, enchant level and rank; the limit level is unused.</summary>
    public static string MakeKey(int itemId, int rank, int limitLevel, int enchantLevel, int slot) =>
        string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{itemId}-{slot}-{enchantLevel}-{rank}-(4)");

    /// <summary>Find (@0x140592430): the row of the key, null without.</summary>
    public Row Find(int itemId, int rank, int limitLevel, int enchantLevel, int slot) =>
        rows.TryGetValue(MakeKey(itemId, rank, limitLevel, enchantLevel, slot), out var r) ? r : null;

    /// <summary>FindByItem (@0x1405924d0): the row of the item's id, rarity, required level, enchant level and equip subtype.</summary>
    public Row FindByItem(Item item) =>
        item?.Data == null ? null : Find(item.ItemId, item.Rarity, item.Data.LevelLimit, item.EnchantLevel, item.Data.EquipSubtype);

    /// <summary>CanTransform (@0x140592110): the item has a row and is not locked (lock state 1, or state 0 with an unlock time
    /// still ahead of <paramref name="now"/>, server seconds).</summary>
    public bool CanTransform(Item item, long now)
    {
        if (FindByItem(item) == null) return false;
        if (item.LockState == 0 && item.UnlockTime > now) return false;
        return item.LockState != 1;
    }

    /// <summary>The rows loaded (m_map's count).</summary>
    public int RowCount => rows.Count;

    /// <summary>GetLowestLimitLevel: the item's lowest transform enchant level, 0 for an item with no row.</summary>
    public uint LowestLimitLevel(int itemId) => lowest.TryGetValue((uint)itemId, out uint l) ? l : 0;

    /// <summary>The input item ids that have rows.</summary>
    public IEnumerable<int> ItemIds => lowest.Keys.Select(k => (int)k);

    static uint U(XElement e, string name) => uint.TryParse((string)e.Attribute(name), out uint v) ? v : 0;

    /// <summary>XmlSplitImpl(str, arr, ","): the comma-separated numbers, empty entries dropped.</summary>
    static List<uint> Split(XElement e, string name)
    {
        var list = new List<uint>();
        foreach (var s in ((string)e.Attribute(name) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (uint.TryParse(s, out uint v)) list.Add(v);
        return list;
    }
}
