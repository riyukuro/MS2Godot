using System.Xml.Linq;
using Ms2.Formats.Pack;

namespace Ms2.Formats.World;

/// <summary>
/// The enchant glow part of Table/ItemData.xml: &lt;enchant weapon&gt;&lt;effect level name/&gt; rows (CItemDataTable::LoadEnchant,
/// itemdatatable.cpp:1073-1090) and &lt;unlimitedenchant weapon name/&gt; rows (LoadUnlimitedEnchant, :1092-1104), and the effect
/// a worn item's enchant and limit break levels pick from them (CItemDataTable::GetEnchantNif, itemdatatable.cpp:528-567).
/// </summary>
public sealed class EnchantEffectTable
{
    readonly Dictionary<int, string> enchant = new(), unlimited = new();

    public EnchantEffectTable(PackSet packs)
    {
        const string entry = "table/itemdata.xml";
        if (packs.Exists("Xml", entry)) Load(GameStrings.Parse(packs.Read("Xml", entry)).Root);
    }

    public EnchantEffectTable(XElement root) => Load(root);

    /// <summary>The number of enchant rows and limit break rows read.</summary>
    public int EnchantRows => enchant.Count;
    public int UnlimitedRows => unlimited.Count;

    void Load(XElement root)
    {
        if (root == null) return;
        foreach (var e in root.Elements("enchant"))
        {
            int.TryParse((string)e.Attribute("weapon"), out int weapon);
            foreach (var fx in e.Elements("effect"))
            {
                int.TryParse((string)fx.Attribute("level"), out int level);
                if ((string)fx.Attribute("name") is { Length: > 0 } name) enchant[Key(weapon, level)] = name;   // an empty name is skipped
            }
        }
        foreach (var e in root.Elements("unlimitedenchant"))
        {
            int.TryParse((string)e.Attribute("weapon"), out int weapon);
            if ((string)e.Attribute("name") is { Length: > 0 } name) unlimited[weapon] = name;
        }
    }

    /// <summary>CItemDataTable::GetEnchantKey (itemdatatable.cpp:1599-1602).</summary>
    static int Key(int weapon, int level) => weapon * 100000 + level;

    /// <summary>The glow grade of an enchant level (GetEnchantNif's ranges): 5-9 is 0, 10-12 is 1, 13-14 is 2, 15 is 3; -1 for
    /// any other level, which has no glow.</summary>
    public static int Grade(int enchantLevel) => enchantLevel switch
    {
        >= 5 and <= 9 => 0,
        >= 10 and <= 12 => 1,
        >= 13 and <= 14 => 2,
        15 => 3,
        _ => -1,
    };

    /// <summary>
    /// CItemDataTable::GetEnchantNif (itemdatatable.cpp:528-567): with a limit break level above 0 and a row for the weapon
    /// kind, that row's name; else the enchant row of the kind and <see cref="Grade"/>; either with ".xml" cut and
    /// "_Type{shape}.xml" added. "" when there is none (no glow).
    /// </summary>
    public string Nif(int weaponSubtype, int enchantLevel, int limitBreakLevel, int shape)
    {
        string name;
        if (limitBreakLevel > 0 && unlimited.TryGetValue(weaponSubtype, out name)) return Typed(name, shape);
        int grade = Grade(enchantLevel);
        if (grade < 0 || !enchant.TryGetValue(Key(weaponSubtype, grade), out name)) return "";
        return Typed(name, shape);
    }

    // CString::Replace(".xml", "") then Format("%s_Type%d.xml"): the case-sensitive cut of every ".xml"
    static string Typed(string name, int shape) => name.Replace(".xml", "", StringComparison.Ordinal) + "_Type" + shape + ".xml";

    /// <summary>
    /// CItemData::FUN_14053d2f0 (itemdata.cpp:853-921): whether an item can carry the glow. Type 1 with equip subtype 30-34,
    /// 40, 41 (FUN_14053d340) or 50-56, 80-83 (FUN_14053d460); type 8 always; type 23 when its model has group type 5 or 4
    /// (the two functions together cover every case of either).
    /// </summary>
    public static bool CanGlow(int type, int subtype, bool modelGroup4 = false, bool modelGroup5 = false) => type switch
    {
        1 => subtype is (>= 0x1e and <= 0x22) or 0x28 or 0x29 or (>= 0x32 and <= 0x38) or (>= 0x50 and <= 0x53),
        8 => true,
        0x17 => modelGroup4 || modelGroup5,
        _ => false,
    };
}
