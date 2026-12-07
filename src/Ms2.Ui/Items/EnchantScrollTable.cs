using System.Xml.Linq;

namespace Ms2.Ui.Items;

/// <summary>
/// CEnchantScrollTable's scrolls (commonfiles/enchantscrolldata.cpp). LoadScrolls (@0x14034de20, :238) reads
/// Table/enchantScroll.xml's &lt;ms2&gt;&lt;scroll&gt; rows: an unavailable row (IsElementAvailable: feature and locale) is skipped,
/// a row <see cref="EnchantScroll.Read"/> rejects is skipped, and a later row of an id replaces the earlier one (SetAt).
/// FindScroll (@0x14034e360, :290) looks an id up; null for none.
/// <para>LoadRecipes (@0x14034e0d0) reads Table/enchantScrollRecipe.xml's &lt;recipe&gt; rows into
/// <see cref="FindRecipe"/> / <see cref="FindRecipes"/> / <see cref="HasRecipe"/>. STILL-OPEN: GetMinKey / GetMaxKey's
/// m_map is not read here.</para>
/// </summary>
public sealed class EnchantScrollTable
{
    public static readonly EnchantScrollTable Empty = new(null, _ => true);

    readonly Dictionary<uint, EnchantScroll> scrolls = new();
    readonly Dictionary<uint, EnchantScrollRecipe> recipes = new();

    /// <param name="recipeDoc">Table/enchantScrollRecipe.xml; a missing file is no recipes (LoadRecipes returns 1).</param>
    /// <param name="item">CItemDataTable's data of an item id (FUN_14053f870), null for none.</param>
    /// <param name="mesoFactor">CGloabalFactor::GetMultiControlFactor(1, 0): the enchantScrollReceipe factor.</param>
    public EnchantScrollTable(XDocument doc, Func<XElement, bool> available, XDocument recipeDoc = null, Func<int, ItemData> item = null, float mesoFactor = 1f)
    {
        var root = doc?.Root;
        if (root == null || root.Name.LocalName != "ms2") return;
        foreach (var e in root.Elements("scroll"))
        {
            if (!available(e)) continue;
            int id = 0;
            ItemData.Int(e, "id", ref id);
            if (EnchantScroll.Read(e) is not { } s) continue;
            scrolls[(uint)id] = s;
        }
        var rroot = recipeDoc?.Root;
        if (rroot == null || rroot.Name.LocalName != "ms2" || item == null) return;
        foreach (var e in rroot.Elements("recipe"))
        {
            if (!available(e)) continue;
            if (EnchantScrollRecipe.Read(e, item, scrolls, mesoFactor) is not { } r) continue;
            recipes[(uint)r.Id] = r;                                  // m_recipes.SetAt
        }
    }

    /// <summary>FindRecipe (@0x14034e3e0): the recipe of an id, null for none.</summary>
    public EnchantScrollRecipe FindRecipe(int id) => recipes.GetValueOrDefault((uint)id);

    /// <summary>FindRecipes (@0x14034e460): the recipes of a type and slot whose scroll's largest rank is <paramref name="rank"/>
    /// (m_recipes is a hash map, the client's order is its bucket order: here the id order).</summary>
    public List<EnchantScrollRecipe> FindRecipes(int type, int slot, int rank)
    {
        var o = new List<EnchantScrollRecipe>();
        foreach (var r in recipes.Values.OrderBy(x => x.Id))
        {
            if (r.Slot != slot || r.RecipeType != type) continue;
            if (Find(r.ScrollId) is not { } s || s.MaxRank != rank) continue;
            o.Add(r);
        }
        return o;
    }

    /// <summary>HasRecipe (@0x14034e5e0): a recipe of the type whose scroll's largest rank is <paramref name="rank"/>.</summary>
    public bool HasRecipe(int type, int rank)
    {
        foreach (var r in recipes.Values)
            if (r.RecipeType == type && Find(r.ScrollId) is { } s && s.MaxRank == rank) return true;
        return false;
    }

    public int RecipeCount => recipes.Count;

    /// <summary>FindScroll (@0x14034e360): the scroll of an id, null for none.</summary>
    public EnchantScroll Find(int id) => scrolls.GetValueOrDefault((uint)id);

    /// <summary>
    /// UIItemEnchantDialog::GetProtectorRank (@0x1419c86b0, uiitemenchantdialog.cpp:1844): an EnchantSuperProtect item's
    /// function argument 0; an EnchantScroll item's scroll (FindScroll(argument 0)) max rank; else, or with no data or no
    /// scroll, 0.
    /// </summary>
    public static int ProtectorRank(ItemData d, EnchantScrollTable scrolls) => d?.FunctionName switch
    {
        "EnchantSuperProtect" => d.FunctionArgInt(0, 0),
        "EnchantScroll" => (int)((scrolls ?? Empty).Find(d.FunctionArgInt(0, 0))?.MaxRank ?? 0),
        _ => 0,
    };

    /// <summary>
    /// GetProtectorCount (@0x1419c8830, :1861): an EnchantSuperProtect item's function argument 1; an EnchantScroll item's
    /// scroll grade (m_1c); else 0.
    /// </summary>
    public static int ProtectorCount(ItemData d, EnchantScrollTable scrolls) => d?.FunctionName switch
    {
        "EnchantSuperProtect" => d.FunctionArgInt(1, 0),
        "EnchantScroll" => (scrolls ?? Empty).Find(d.FunctionArgInt(0, 0))?.Grade ?? 0,
        _ => 0,
    };

    /// <summary>The ids that have a scroll.</summary>
    public IEnumerable<int> Ids => scrolls.Keys.Select(k => (int)k);
    public int Count => scrolls.Count;
}

/// <summary>CEnchantScrollData (enchantscrolldata.h, 0xc0 bytes): one &lt;scroll&gt; row.</summary>
public sealed class EnchantScroll
{
    /// <summary>m_nScrollType (+0x18): 1 enchant, 2 restore, 3 random, 4, 5 (0 is no scroll).</summary>
    public int ScrollType;
    /// <summary>m_nGrade (+0x1c): the enchant level; not read for type 3.</summary>
    public int Grade;
    public ushort MinLv, MaxLv;
    public bool LockTrade, DisableBreak;
    /// <summary>m_nMinGrade / m_nMaxGrade (+0x2c / +0x30), read for type 4 only.</summary>
    public int MinGrade, MaxGrade;
    public IReadOnlyList<uint> Slots = Array.Empty<uint>(), Ranks = Array.Empty<uint>();

    /// <summary>
    /// CEnchantScrollData::Read (@0x14034d190, enchantscrolldata.cpp:80): scrollType (XmlQuery, FUN_14034e730), minLv, maxLv,
    /// isLockTrade and disableBreak; scrollType 0 rejects the row (null). Then grade unless the type is 3, minGrade and maxGrade
    /// for type 4, and the slot and rank lists split at ',' (XmlSplitImpl, xmlattr.h:91: atoi per token, empty tokens skipped).
    /// </summary>
    public static EnchantScroll Read(XElement e)
    {
        var s = new EnchantScroll();
        int type = 0, minLv = 0, maxLv = 0;
        ItemData.Int(e, "scrollType", ref type);
        ItemData.Int(e, "minLv", ref minLv);
        ItemData.Int(e, "maxLv", ref maxLv);
        ItemData.Bool(e, "isLockTrade", ref s.LockTrade);
        ItemData.Bool(e, "disableBreak", ref s.DisableBreak);
        if (type == 0) return null;
        s.ScrollType = type;
        s.MinLv = (ushort)minLv;
        s.MaxLv = (ushort)maxLv;
        if (type != 3) ItemData.Int(e, "grade", ref s.Grade);
        if (type == 4)
        {
            ItemData.Int(e, "minGrade", ref s.MinGrade);
            ItemData.Int(e, "maxGrade", ref s.MaxGrade);
        }
        s.Slots = Split((string)e.Attribute("slot"));
        s.Ranks = Split((string)e.Attribute("rank"));
        return s;
    }

    /// <summary>GetMaxRank (@0x14034d370, :106): the largest rank in the list, 0 for none.</summary>
    public uint MaxRank
    {
        get
        {
            uint max = 0;
            foreach (uint r in Ranks) if (r > max) max = r;
            return max;
        }
    }

    static uint[] Split(string s)
    {
        if (string.IsNullOrEmpty(s)) return Array.Empty<uint>();
        var parts = s.Split(',', StringSplitOptions.RemoveEmptyEntries);
        var a = new uint[parts.Length];
        for (int i = 0; i < parts.Length; i++) a[i] = (uint)ItemData.Atoi(parts[i]);
        return a;
    }
}

/// <summary>CEnchantScrollRecipe (enchantscrolldata.h): one &lt;recipe&gt; row of Table/enchantScrollRecipe.xml.</summary>
public sealed class EnchantScrollRecipe
{
    public int Id, RecipeType, ScrollId, Slot;
    /// <summary>m_nMaxLv: the scroll's maximum level.</summary>
    public ushort MaxLv;
    /// <summary>m_scroll (rewardScroll): the item, rank and count made.</summary>
    public MasteryRecipeTable.Reward Scroll;
    public long Meso;
    public IReadOnlyList<MasteryRecipeTable.Ingredient> Ingredients = Array.Empty<MasteryRecipeTable.Ingredient>();
    public IReadOnlyList<MasteryRecipeTable.Reward> Rewards = Array.Empty<MasteryRecipeTable.Reward>();

    /// <summary>
    /// CEnchantScrollRecipe::Read (@0x14034d660, :80+): id, recipeType, slot, rewardScroll (an item entity "id,rank,count"; item 0,
    /// no item data, a function other than EnchantScroll, no function argument or no scroll row for argument 0 reject the row), the
    /// scroll's maximum level, requireMeso (times the enchantScrollReceipe multicontrol factor when not 1, rounded to the 100), the
    /// five requireItem ingredients and the five rewardItem entities that have an id.
    /// </summary>
    public static EnchantScrollRecipe Read(XElement e, Func<int, ItemData> item, IReadOnlyDictionary<uint, EnchantScroll> scrolls, float mesoFactor)
    {
        var r = new EnchantScrollRecipe();
        ItemData.Int(e, "id", ref r.Id);
        ItemData.Int(e, "recipeType", ref r.RecipeType);
        ItemData.Int(e, "slot", ref r.Slot);
        r.Scroll = MasteryRecipeTable.ParseReward((string)e.Attribute("rewardScroll"));
        if (r.Scroll.ItemId == 0) return null;
        var d = item(r.Scroll.ItemId);
        if (d == null || d.FunctionName != "EnchantScroll" || d.FunctionArgs.Count == 0) return null;
        r.ScrollId = d.FunctionArgInt(0, 0);
        if (!scrolls.TryGetValue((uint)r.ScrollId, out var scroll)) return null;
        r.MaxLv = scroll.MaxLv;
        r.Meso = long.TryParse(((string)e.Attribute("requireMeso"))?.Trim(), out var m) ? m : 0;
        if (mesoFactor != 1f)
        {
            r.Meso = (long)(r.Meso * mesoFactor);
            r.Meso = (r.Meso + 50) / 100 * 100;
        }
        var ings = new List<MasteryRecipeTable.Ingredient>();
        for (int i = 1; i <= 5; i++)
            if (MasteryRecipeTable.ParseIngredient((string)e.Attribute("requireItem" + i)) is { } ing) ings.Add(ing);
        var rewards = new List<MasteryRecipeTable.Reward>();
        for (int i = 1; i <= 5; i++)
            if (MasteryRecipeTable.ParseReward((string)e.Attribute("rewardItem" + i)) is { ItemId: not 0 } rw) rewards.Add(rw);
        r.Ingredients = ings;
        r.Rewards = rewards;
        return r;
    }
}
