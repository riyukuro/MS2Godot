using Ms2.Quest;

namespace Ms2.Ui.Items;

/// <summary>
/// The global client's title items: an item whose row has a title count (<see cref="ItemData.TitleMaxCount"/>) shows in its name how
/// far the count has come (CItem's name, GMS2 item.cpp:2875), and its title options count once it is complete.
/// </summary>
public static class ItemTitle
{
    /// <summary>The count is complete (GMS2 item.cpp:3864).</summary>
    public static bool Complete(int max, int count) => max != 0 && (uint)max <= (uint)count;

    /// <summary>The name of an item: as given for a row without a title count.</summary>
    public static string Name(GameTables tables, int max, int count, string itemName)
    {
        if (max == 0) return itemName;
        if (Complete(max, count)) return Format(tables, "s_word_item_title_master", itemName);      // 0x58a
        if (count != 0) return Format(tables, "s_word_item_title_kill", (uint)count, itemName);     // 0x589
        return Format(tables, "s_word_item_title_none", itemName);                                  // 0x588
    }

    /// <summary>The notice of a count that is complete (0x58b).</summary>
    public static string CreatedNotice(GameTables tables, int itemId) => Format(tables, "s_word_item_title_create", tables.ItemName(itemId));

    static string Format(GameTables tables, string key, params object[] args) => ClientFormat.Format(tables.Common(key) ?? "", args);
}
