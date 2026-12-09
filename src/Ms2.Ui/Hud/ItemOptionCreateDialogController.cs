using System.Globalization;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// The GM item create window UIItemOptionCreateDialog (uiitemoptioncreatedialog.cpp, swf "ItemOptionCreateDialog", UI 0x4ecd),
/// toggled by left Ctrl+O in the field (UISceneGamePlay::HandleDebugHotkeys, uiscenegame.cpp:1290) for a GM account
/// (<see cref="HotkeyOpens"/>). It lists the item name file's ids by a group or a search text, offers the picked item's ranks and
/// sends RequestItemCreate for the item, the count and the rank; the server answers only a GM.
/// <para>The client answers six callbacks (vfunc_28 @0x1412d2980); the shipped movie calls OnItemChange, OnGroupChange,
/// OnCreateItem (three arguments: the level and the option rows stay 0 and empty) and OnSearchItem. OnItemRank and OnOptionInit
/// are answered but never called. STILL-OPEN: the random and constant option tables (UpdateRandomOptionTable @0x1412d3740,
/// FUN_1412d3a60) fill m_optionSheet and m_optionResult, which the shipped movie lacks in both data sets, so they return at their
/// GetChild and are not ported.</para>
/// </summary>
public sealed class ItemOptionCreateDialogController : UiController
{
    public override string Movie => "uiitemoptioncreatedialog";
    protected override string EntityMethod => "alignment";
    public override string TypeName => "ItemOptionCreateDialog";   // GetTypeName (@0x1412d2700)
    public override bool KeysWhileTextFocused => true;              // FUN_1422dc3b0(1) in the ctor (@0x1412d2660)
    /// <summary>The ctor (uiitemoptioncreatedialog.cpp:100) has no SetTweenEnabled: the dialog opens and closes without the
    /// movie's tween.</summary>
    protected override bool TweenEnabled => false;

    public const int UiId = 0x4ecd;
    /// <summary>The option rows' kinds 0-4 (FUN_1412d2e50 skips the others).</summary>
    public const int OptionKinds = ItemCreateBody.Groups;

    /// <summary>
    /// Whether the field's left Ctrl+O opens the window for an account of <paramref name="gmLevel"/>. The developer build's
    /// HandleDebugHotkeys toggles 0x4ecd on O without a grade test (uiscenegame.cpp:1289), but the retail build compiles it out:
    /// the GMS2 x64 client has neither the UIItemOptionCreateDialog class nor a 0x4ecd toggle (nor the dev hotkeys around it), so
    /// a player never reaches it. The GM command level (<see cref="UserCommands.GmCommandLevel"/>) keeps it for a GM account, as
    /// the sibling dev hotkeys test the account's GM level (DAT_143ab2914) too.
    /// </summary>
    public static bool HotkeyOpens(int gmLevel) => gmLevel >= UserCommands.GmCommandLevel;

    /// <summary>FUN_140710590: the send.</summary>
    public Action<IOutPacket> Send = _ => { };

    IReadOnlyList<int> ids = Array.Empty<int>();

    /// <summary>m_nItemId and m_nRank: the picked item and rank (1 after the first load).</summary>
    public int ItemId { get; private set; }
    public int Rank { get; private set; }
    /// <summary>The ids the list holds after the last UpdateItemList, in order.</summary>
    public IReadOnlyList<int> ListedIds => listed;
    readonly List<int> listed = new();
    /// <summary>The rank combo's rows after the last UpdateRankCombo.</summary>
    public IReadOnlyList<int> ComboRanks => comboRanks;
    readonly List<int> comboRanks = new();

    /// <summary>OnLoadInit (@0x1412d2750): the item name ids once (LoadItemNameIds), with the item 0 and the rank 1.</summary>
    public override void OnLoadCompleteBeforeBase()
    {
        if (ids.Count > 0 || Model == null) return;
        ids = Model.Tables.ItemNameIds();
        ItemId = 0;
        Rank = 1;
    }

    /// <summary>vfunc_13 (@0x1412d27d0), Enter: UpdateItemList("", the search input's text); the key is taken.</summary>
    public bool EnterKey()
    {
        if (IsClosed) return false;
        object input = Host?.Child("m_searchInput");
        UpdateItemList("", input == null ? "" : Rt.ToString(Host.Get(input, "text")) ?? "");
        return true;
    }

    /// <summary>vfunc_13, Tab: the root's onTabKey; the key is taken.</summary>
    public bool TabKey()
    {
        if (IsClosed) return false;
        Host?.Invoke("onTabKey");
        return true;
    }

    public override bool OnCallback(string name, object[] args)
    {
        switch (name.ToLowerInvariant())
        {
            case "onitemchange":
                if (args.Length > 0) { ItemId = (int)UInt(args, 0); Rank = (int)UInt(args, 1); UpdateRankCombo(); }
                return true;
            case "onitemrank":
                if (args.Length > 0) Rank = (int)UInt(args, 1);
                return true;
            case "ongroupchange":
                if (args.Length > 0) UpdateItemList(Rt.ToString(args[0]) ?? "", "");
                return true;
            case "oncreateitem":
                if (args.Length > 0) CreateItem(UInt(args, 0), UInt(args, 1), (int)UInt(args, 2), (int)UInt(args, 3), args.Length > 4 ? args[4] : null);
                return true;
            case "onsearchitem":
                if (args.Length > 0) UpdateItemList("", Rt.ToString(args[0]) ?? "");
                return true;
            case "onoptioninit":
                if (args.Length > 0) { ItemId = (int)UInt(args, 0); Rank = (int)UInt(args, 1); }
                return true;
        }
        return false;
    }

    /// <summary>ASData::PopUInt: 0 past the arguments.</summary>
    static uint UInt(object[] args, int i) => i < args.Length ? Rt.ToUint32(args[i]) : 0;

    /// <summary>
    /// FUN_1412d2e50 (@0x1412d2e50): nothing for an unknown item; the count 1 for equipment (FUN_14053cbc0), else at least 1; the
    /// rank and level as given; each option row {kinds, type, index, value} with kinds 0-4 goes to the kind's "stat" or
    /// "specialAbility" rows (a repeated index replaces the earlier value: CAtlMap::SetAt).
    /// </summary>
    public void CreateItem(uint itemId, uint count, int rank, int level, object options = null)
    {
        if (Model?.Tables.Items.Get((int)itemId) is not { } item) return;
        uint wanted = item.IsEquip ? 1 : count;
        var body = new ItemCreateBody((int)itemId, (int)Math.Max(wanted, 1u), (byte)rank, 0, level, 0);
        if (options is AsArray rows)
            foreach (var row in rows.Items)
            {
                int kind = (int)Rt.ToUint32(Host.Get(row, "kinds"));
                if (kind is < 0 or >= OptionKinds) continue;
                string type = Rt.ToString(Host.Get(row, "type")) ?? "";
                int index = (int)Rt.ToUint32(Host.Get(row, "index")), value = Rt.ToInt32(Host.Get(row, "value"));
                var set = string.Equals(type, "stat", StringComparison.OrdinalIgnoreCase) ? body.StatOptions
                    : string.Equals(type, "specialAbility", StringComparison.OrdinalIgnoreCase) ? body.AbilityOptions : null;
                if (set != null) set[kind][index] = value;
            }
        Send(new ItemCreateRequest(body));
    }

    /// <summary>
    /// UpdateRankCombo (@0x1412d33b0), m_itemGrade: cleared; nothing more for an unknown item. An item with a rank gets that one
    /// row (and m_nRank becomes it); a rankless one rows 1-6 with the current rank selected. Then menuRowCount (at least 1), the
    /// selection and the redraw.
    /// </summary>
    public void UpdateRankCombo()
    {
        comboRanks.Clear();
        object combo = Host?.Child("m_itemGrade");
        if (combo == null) return;
        object dp = Host.Get(combo, "dataProvider");
        if (!Rt.IsNullish(dp)) Host.Invoke(dp, "cleanUp");                                   // ClearItems
        if (Model?.Tables.Items.Get(ItemId) is not { } item) return;
        int selected = 0;
        if (item.Rank != 0)
        {
            comboRanks.Add(item.Rank);
            Rank = item.Rank;
        }
        else
            for (int r = 1; r < 7; r++)
            {
                if (r == Rank) selected = comboRanks.Count;
                comboRanks.Add(r);
            }
        foreach (int r in comboRanks)
            if (!Rt.IsNullish(dp)) Host.Invoke(dp, "push", Host.Obj(("label", RankName(r)), ("itemRank", r)));   // AddItemRow
        Host.Set(combo, "menuRowCount", (uint)Math.Max(comboRanks.Count, 1));                // SetMenuRowCount
        Host.Set(combo, "selectedIndex", selected);
        Host.Invoke(combo, "invalidate");                                                    // vfunc_24(true)
        Host.Invoke(combo, "validateNow");
    }

    /// <summary>CStringTable::GetRankName: s_word_rank_%02d.</summary>
    string RankName(int rank) => Model?.Tables.Common("s_word_rank_" + rank.ToString("00", CultureInfo.InvariantCulture)) ?? "";

    /// <summary>
    /// UpdateItemList (@0x1412d3c10), m_items: cleared and unselected; each id with item data gets the row
    /// {"[id] [CASH|SKIN|GAME] [Lv.level] name", itemId}. A search text keeps the rows whose label holds it (case kept); without
    /// one the group picks: RHLH two-handed (FUN_14053d460), CLPA equip subtype 0x16 (FUN_14053d2b0), CONSUME types 2 and 0x18,
    /// ETC 4, MISSION 3, SKILL the skill items, INSTALL the install items, any other a model with fewer than two slot groups that
    /// has the group's slot (FUN_1405451c0). Then the first row is selected (the movie's change event asks OnItemChange).
    /// </summary>
    public void UpdateItemList(string group, string search)
    {
        listed.Clear();
        object list = Host?.Child("m_items");
        if (list == null || Model == null) return;
        var tables = Model.Tables;
        object dp = Host.Get(list, "dataProvider");
        if (!Rt.IsNullish(dp)) Host.Invoke(dp, "cleanUp");                                   // FUN_1422dd1d0
        Host.Set(list, "selectedIndex", -1);
        Host.Invoke(list, "invalidate");
        Host.Invoke(list, "validateNow");
        int slot = search.Length == 0 ? ItemModelTable.SlotType(group) : 0;
        foreach (int id in ids)
        {
            if (tables.Items.Get(id) is not { } item) continue;
            string label = "[" + id.ToString(CultureInfo.InvariantCulture) + "] [" + (item.IsCashItem ? "CASH" : item.HasSkinType ? "SKIN" : "GAME")
                + "] [Lv." + item.LevelLimit.ToString(CultureInfo.InvariantCulture) + "] " + tables.ItemName(id);
            bool add = search.Length != 0 ? label.Contains(search, StringComparison.Ordinal) : group switch
            {
                "RHLH" => WornEquipment.IsTwoHanded(item, tables.ItemModels),
                "CLPA" => item.EquipSubtype == 0x16,
                "CONSUME" => item.Type is 2 or 0x18,
                "ETC" => item.Type == 4,
                "MISSION" => item.Type == 3,
                "SKILL" => item.IsSkillItem,
                "INSTALL" => item.IsInstallItem,
                _ => tables.ItemModels.Get(item.ItemPreset) is { } m && m.SlotTypes.Count < 2 && m.HasSlotType(slot),
            };
            if (!add) continue;
            listed.Add(id);
            if (!Rt.IsNullish(dp)) Host.Invoke(dp, "push", Host.Obj(("label", label), ("itemId", (uint)id)));   // AddItem
        }
        Host.Set(list, "selectedIndex", 0);
        Host.Invoke(list, "invalidate");
        Host.Invoke(list, "validateNow");
    }
}
