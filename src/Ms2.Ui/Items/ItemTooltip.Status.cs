using System.Text;
using Ms2.Quest;

namespace Ms2.Ui.Items;

/// <summary>
/// The tooltip's "itemStatus" member (client/ms2/astooltip.cpp): the dispatcher FUN_1409c7fc0 (:305), the option block
/// FUN_1409c9170 (:1102) and the compact count block FUN_1409cc090 (:1494). The texts are the unit statics
/// FUN_1409e5480 (:644) loads.
/// The item data's additional effects (&lt;AdditionalEffect id level&gt;) are rows of the constant kind, and count in the compact
/// block (<see cref="VisibleAdditionalEffectNames"/>).
/// A pet item's block is <see cref="SetPetItemStatus"/>. STILL-OPEN, left out (no "itemStatus" member): merge items (subtype 2, FUN_1409cb7b0), and the compact block of an item whose socket max count comes from Lua
/// (no socketDataId).
/// </summary>
public sealed partial class ItemTooltip
{
    /// <summary>s_wsKindLabel (FUN_1409e5480): kinds 0, 2 and 4 have a label; 1 and 3 are empty.</summary>
    string KindLabel(int kind) => kind switch
    {
        0 => Common("s_tooltip_itemoption_kinds_constant"),                // 0xbf3
        2 => Common("s_tooltip_itemoption_kinds_random"),                  // 0xbf4
        4 => Common("s_tooltip_itemoption_kinds_merge_1step"),
        _ => "",
    };

    /// <summary>StringFormat(s_wsText0xbf8, value): one option row.</summary>
    string StatusRow(string value) => ClientFormat.Format(Common("s_tooltip_itemoption_stat_row"), value);

    /// <summary>
    /// FUN_1409c7cc0 (astooltip.cpp:871), "itemMovie": without flag 0x40, the item data's movie, set even when empty. A UGC
    /// item (type 0x16) uses its UGC look's movie instead, and only when it has UGC info.
    /// STILL-OPEN: that UGC movie (CUgcManager::FUN_1418859f0, the common resource's UGC movie or the download path of the
    /// UGC name); a UGC item sets nothing here.
    /// </summary>
    void SetItemMovie(Item item)
    {
        if ((Flags & 0x40) != 0) return;
        if (item.Data.Type == 0x16) return;
        Data["itemMovie"] = item.Data.Movie;
    }

    /// <summary>
    /// FUN_1409c7fc0 (:305): flag 0x800 without 0x10000 fills the compact block FUN_1409cc090, else the option block
    /// FUN_1409c9170.
    /// </summary>
    void SetItemStatus(Item item)
    {
        if ((Flags & 0x800) != 0 && (Flags & 0x10000) == 0) SetItemStatusCount(item);
        else SetItemStatusOptions(item);
    }

    /// <summary>
    /// FormatRandomOptionValue / FormatRandomSpecialOptionValue (:687, :725). Kind 4 wraps the value in its label; kind 2
    /// marks the top of the roll range (the range's last value, with s_word_stat_max) or a high roll (IsHighRollValue)
    /// as s_tooltip_itemoption_stat_row_best. <paramref name="stat"/> -1 means the <paramref name="special"/> twin.
    /// </summary>
    string RandomOptionRow(Item item, int kind, int stat, int special, int value, string text)
    {
        var o = Tables.ItemOptions;
        if (kind != 2)
            return StatusRow(kind == 4 ? ClientFormat.Format(KindLabel(kind), text) : text);   // FUN_1409e5450: kind == 4
        var range = o.RandomOptionRange(item.Data, item.Rarity, stat, special);
        if (range.Last == value)
            return ClientFormat.Format(Common("s_tooltip_itemoption_stat_row_best"), ClientFormat.Format(Common("s_word_stat_max"), text));   // 0x48d
        if (o.IsHighRoll(item.Data, stat, special, value))
            return ClientFormat.Format(Common("s_tooltip_itemoption_stat_row_best"), text);
        return StatusRow(text);
    }

    /// <summary>FUN_140631600 (itemsocketsystemutil.cpp:2203): a stat value in its value text; a rate stat
    /// (IsStatKindTwo) in tenths (FUN_1409e0bf0), else the int (FUN_1409e0970).</summary>
    string StatValue(int stat, int value)
    {
        var o = Tables.ItemOptions;
        return o.IsStatRate(stat) ? ClientFormat.Format(o.StatValueText(stat), value / 10.0f) : ClientFormat.Format(o.StatValueText(stat), value);
    }

    /// <summary>FUN_140631830 (itemsocketsystemutil.cpp:2227): a special value in its value text; a rate special
    /// (FUN_14081dcd0) in tenths; a skill level-up tier (IsSkillLevelUpTier, 0x4d-0x5a) its job lines
    /// (<see cref="SkillTierText"/>) for the item data.</summary>
    string SpecialValue(int special, int value, ItemData data)
    {
        var o = Tables.ItemOptions;
        if (o.IsSpecialRate(special)) return ClientFormat.Format(o.SpecialValueText(special), value / 10.0f);
        if (Skills.SkillTierOptionTable.IsTierAbility(special)) return SkillTierText(special, value, data);
        return ClientFormat.Format(o.SpecialValueText(special), value);
    }

    /// <summary>DAT_142cf60e0: the job group ids FUN_140222be0 walks (each kept when the server offers it, FUN_1402226b0).</summary>
    static readonly int[] TierJobs = { 1, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110 };

    /// <summary>
    /// FUN_140630ea0 (itemsocketsystemutil.cpp:2143): "" without a local player. Per job group the server offers (FUN_140222be0)
    /// that the item data allows (IsJobAllowed; no data = every job) and that has skills of the tier (FUN_14080c370): the
    /// first line starts with the ability's name (GetSATypeName), each line then a newline, "   -" and s_item_opt_sa_skill_levelup_tier_v
    /// with the job's name (string table 6 of GetSubJob1), its skill names (table 4) joined by ", " (FUN_1406334d0 strips the
    /// leading comma, the space stays) and the value as an unsigned short; the player's own job group's line in
    /// s_item_opt_sa_skill_levelup_tier_v_active.
    /// </summary>
    internal string SkillTierText(int special, int value, ItemData data)
    {
        if (!model.HasLocalPlayer) return "";
        var result = new StringBuilder();
        var skills = new List<uint>();
        uint tier = Skills.SkillTierOptionTable.TierOf(special);
        foreach (int job in TierJobs)
        {
            if (!JobOffered(job)) continue;
            bool mine = model.Player.JobGroup == job;
            if (data != null && !data.IsJobAllowed(job)) continue;
            skills.Clear();
            Tables.SkillTiers.SkillsOf(tier, job, skills);
            if (skills.Count == 0) continue;
            string jobName = Tables.JobNameOrEmpty(Tables.Skills.Jobs.GetSubJob1(job));
            var list = new StringBuilder();
            foreach (uint s in skills) list.Append(", ").Append(Tables.SkillName(s));
            if (list.Length > 0 && list[0] == ',') list.Remove(0, 1);
            if (list.Length > 0 && list[^1] == ',') list.Remove(list.Length - 1, 1);
            if (result.Length == 0) result.Append(Tables.SpecialAbilityName(special));
            string line = (result.Length != 0 ? "\n   -" : "") + CommonF("s_item_opt_sa_skill_levelup_tier_v", jobName, list.ToString(), (ushort)value);
            if (mine) line = CommonF("s_item_opt_sa_skill_levelup_tier_v_active", line);
            result.Append(line);
        }
        return result.ToString();
    }

    /// <summary>
    /// GetEnchantStatText (itemsocketsystemutil.cpp:2255): with a value (BaseOption::HasValue, value != 0), the stat's
    /// option 0 value (CItemStatus::GetStatValue(stat, 0, 0)) times the rate (BaseOption::GetRate, value / 1000); a zero
    /// result formats s_word_stat_increase_near_zero (0x48c) with the stat's common text, else the int in its value text.
    /// </summary>
    string EnchantStatText(Item item, int stat, int value)
    {
        if (value == 0) return "";
        int b = item.Record != null && item.Record.Options.Stat[0].TryGetValue(stat, out var v) ? v : 0;
        long extra = (long)((float)(long)b * ((float)value / 1000.0f));
        if (extra == 0) return ClientFormat.Format(Common("s_word_stat_increase_near_zero"), Tables.StatName(stat));
        return ClientFormat.Format(Tables.ItemOptions.StatValueText(stat), (int)extra);
    }

    /// <summary>
    /// The iteration order of an ATL CAtlMap&lt;int, …&gt; (GetStartPosition / GetNext) built by SetAt in the dictionary's
    /// insertion order: the 17 bins in order (bin = key mod 17), the newest insert first in a bin. The rehash past 38
    /// entries (the high threshold 2.25) is not modelled; an option map is far below it.
    /// </summary>
    internal static List<int> AtlMapOrder(IEnumerable<int> keys)
    {
        var bins = new List<int>[17];
        foreach (int k in keys) (bins[(uint)k % 17] ??= new()).Insert(0, k);
        var order = new List<int>();
        foreach (var b in bins) if (b != null) order.AddRange(b);
        return order;
    }

    /// <summary>
    /// FUN_1409c9170 (:1102), "itemStatus": per option kind 0, 2, 3 and 4 the rows of its stat and special options in
    /// their map order, looked up again by option name (GetStatName / FUN_14081d380, then FindStatByName / FUN_14081d260);
    /// a kind 0 stat the data has (HasStat) is skipped. The kinds (not 4) are joined with s_tooltip_itemoption_kinds_space,
    /// each in its kind label. Then the enchant rows (s_tooltip_itemoption_enchant, 0xbf6; FUN_14058c8a0 is taken as 0),
    /// the enchant gauge when the item can be enchanted (CItemEnchantLimitTable::CanEnchant; itemEnchantExpString /
    /// itemEnchantExpPercent) and the unlimited enchant rows (s_tooltip_itemoption_unlimited).
    /// </summary>
    void SetItemStatusOptions(Item item)
    {
        var d = item.Data;
        if (d.Subtype == 2) return;                         // FUN_1409cb7b0: STILL-OPEN
        if (d.IsPetItem) { SetPetItemStatus(item); return; }
        var o = Tables.ItemOptions;
        var rec = item.Record;
        var kinds = new StringBuilder[5];
        for (int i = 0; i < 5; i++)
        {
            kinds[i] = new StringBuilder();
            if (i == 1) continue;
            var stats = rec?.Options.Stat[i] ?? new Dictionary<int, int>();
            var specials = rec?.Options.Special[i] ?? new Dictionary<int, int>();
            var texts = new List<string>();                 // Unk_OptionTextMap: by insertion index
            foreach (int s in AtlMapOrder(stats.Keys)) texts.Add(Tables.StatOption(s));
            foreach (int s in AtlMapOrder(specials.Keys)) texts.Add(o.SpecialOption(s));
            foreach (var name in texts)
            {
                int stat = o.FindStatByName(name);
                if (stat != -1)
                {
                    if (!stats.TryGetValue(stat, out int v)) continue;
                    if (i == 0 && d.HasStat(stat)) continue;
                    kinds[i].Append(RandomOptionRow(item, i, stat, 0, v, StatValue(stat, v)));
                    continue;
                }
                int special = o.FindSpecialByName(name);
                if (special == 0) continue;
                if (!specials.TryGetValue(special, out int sv)) continue;
                var value = SpecialValue(special, sv, d);
                kinds[i].Append(RandomOptionRow(item, i, -1, special, sv, value));
            }
        }
        // Flag 0x10000 adds a row only for a pet, and pets returned above.
        foreach (var name in VisibleAdditionalEffectNames(d)) kinds[0].Append(StatusRow(name));   // :1266-1281
        string separator = Common("s_tooltip_itemoption_kinds_space");   // 0xbf5
        var text = new StringBuilder();
        for (int k = 0; k < 5; k++)
        {
            if (k == 4 || kinds[k].Length == 0) continue;
            if (separator.Length != 0 && text.Length != 0) text.Append(separator);
            text.Append(ClientFormat.Format(KindLabel(k), kinds[k].ToString()));   // GetOptionKindLabel: not a pet
        }

        var enchant = rec?.Enchant;
        var enchantOptions = enchant?.Options ?? new Dictionary<int, int>();
        if (enchantOptions.Count > 0)
        {
            var rows = new StringBuilder();
            foreach (int s in AtlMapOrder(enchantOptions.Keys)) rows.Append(StatusRow(EnchantStatText(item, s, enchantOptions[s])));
            if (rows.Length != 0)
            {
                if (text.Length != 0) text.Append(separator);
                text.Append(ClientFormat.Format(Common("s_tooltip_itemoption_enchant"), rows.ToString()));   // 0xbf6
            }
        }
        if (o.CanEnchant(item))
        {
            int charge = enchant?.Charge ?? 0, version = enchant?.Version ?? 0;
            int percent = charge * 100 / 10000;
            int need = 0, cur = 0;
            int step = ItemOptionTables.EnchantStep(item.EnchantLevel, charge, version);   // FUN_140528f90
            if (step > 0)
            {
                need = (int)(10000.0f / step + 0.5f);
                cur = charge / step;
            }
            string exp = ClientFormat.Format("{0} / {1}", cur, need);
            // NeedsChargeVersionUpdate: a charge read with a version other than the current one (1).
            string label = version != 1 && charge != 0 ? Common("s_tooltip_itemoption_enchant_exp_refund")
                : ClientFormat.Format(Common("s_tooltip_itemoption_enchant_exp"));
            if (text.Length != 0) text.Append(separator);
            text.Append(label).Append("gauge:\n\n");
            Data["itemEnchantExpString"] = exp;
            Data["itemEnchantExpPercent"] = percent;
        }

        var limit = rec?.LimitBreak;
        if (limit != null && limit.Level > 0)
        {
            var rows = new StringBuilder();
            foreach (var (s, v) in limit.Stat.OrderBy(p => p.Key))    // std::map: by key
                rows.Append(StatusRow(s == 0x1c || s == 0x1b || s == 0x14 ? EnchantStatText(item, s, v) : StatValue(s, v)));
            foreach (var (s, v) in limit.Special.OrderBy(p => p.Key))
            {
                rows.Append(StatusRow(SpecialValue(s, v, d)));
            }
            if (rows.Length != 0)
            {
                if (text.Length != 0) text.Append(separator);
                text.Append(ClientFormat.Format(Common("s_tooltip_itemoption_unlimited"), limit.Level, rows.ToString()));
            }
        }
        Data["itemStatus"] = text.ToString();
    }

    /// <summary>
    /// A pet item's "itemStatus" (FUN_1409c9170 :1118-1440): the pet-scaled option rows (<see cref="OptionDescription"/>), then for a
    /// type 1 (taming) pet the exp gauge: the label s_pet_tooltip_exp with "gauge:", itemEnchantExpString = s_common_cur_max_ingredient
    /// (exp, GetPetExp(level, rarity, level limit)) and itemEnchantExpPercent = exp * 100 / need; at PetMaxLevel the string is
    /// s_mag_skillbook_max_level and the percent 100. STILL-OPEN: the pet option count row (flag 0x10000, FUN_14072fd00) and the
    /// additional effect rows after the kind 0 rows.
    /// </summary>
    void SetPetItemStatus(Item item)
    {
        var text = new StringBuilder(OptionDescription(item));
        var petRow = Tables.Pets.Find((uint)item.Data.PetId);
        if (petRow is { Type: 1 })
        {
            var rec = item.Record;
            long exp = rec?.PetExp ?? 0;
            long need = Tables.PetExp.Need((ushort)(rec?.PetLevel ?? 0), item.Rarity, (ushort)item.Data.LevelLimit);
            int percent = need > 0 ? (int)(exp * 100 / need) : 0;
            string separator = Common("s_tooltip_itemoption_kinds_space");
            if (text.Length != 0) text.Append(separator);
            text.Append(ClientFormat.Format(Common("s_pet_tooltip_exp"))).Append("gauge:\n\n");
            if ((rec?.PetLevel ?? 0) < Tables.PetMaxLevel)
            {
                Data["itemEnchantExpString"] = ClientFormat.Format(Common("s_common_cur_max_ingredient"), NumberText.Group(exp.ToString(System.Globalization.CultureInfo.InvariantCulture)), NumberText.Group(need.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                Data["itemEnchantExpPercent"] = percent;
            }
            else
            {
                Data["itemEnchantExpString"] = Common("s_mag_skillbook_max_level");
                Data["itemEnchantExpPercent"] = 100;
            }
        }
        Data["itemStatus"] = text.ToString();
    }

    /// <summary>
    /// The additional effect rows of an item data, as FUN_1409c9170 (:1266), FUN_1409cc090 (:1526) and SetItemSocket (:1652)
    /// build them: per id in order with the level at the same index, the effect's level (SkillDataTableCli::FUN_140aafef0
    /// @0x140aafef0: GetAdditional, then AdditionalData::GetLevel) when it has one and it is shown on items
    /// (IsVisibleItemOption @0x140175300), and its name (GetBuffName @0x1406319f0, CStringTable::FUN_141812290 "name") when
    /// not empty. The item gate CItem::FUN_140526390 (item.cpp:1812; also a socket gem or a special ability) only decides
    /// whether this loop runs over the data's own list, so an item without one has no rows either way.
    /// </summary>
    List<string> VisibleAdditionalEffectNames(ItemData d)
    {
        var names = new List<string>();
        if (!d.HasAdditionalEffect) return names;
        for (int j = 0; j < d.AdditionalEffectIds.Count; j++)
        {
            // the client reads levels[j] unchecked; every KMS2 and GMS2 item has one level per id (ItemAdditionalEffectSweep)
            if (j >= d.AdditionalEffectLevels.Count) break;
            uint id = (uint)ItemData.Atoi(d.AdditionalEffectIds[j]);
            ushort level = d.AdditionalEffectLevels[j];
            var lv = Tables.Additional.GetLevel(id, level);
            if (lv == null || !lv.VisibleItemOption) continue;
            string name = Tables.AdditionalDescription(id, level, "name");
            if (string.IsNullOrEmpty(name)) continue;
            names.Add(name);
        }
        return names;
    }

    /// <summary>
    /// FUN_1409cc090 (:1494), "itemStatus" in the compact tooltip: the option count (the kind 0 options, less the ones
    /// the data has (2 for stats 0x1b / 0x1c, else 1; the last such key wins), plus the random option pick count
    /// CItem::FUN_14052a060, plus the shown additional effects) as s_maid_recipe_item_option (0x7a8), and the socket max count
    /// (s_itemsocketsystem_socket_maxcount) unless flag 0x4000 is set, each in white.
    /// </summary>
    void SetItemStatusCount(Item item)
    {
        var d = item.Data;
        if (d.IsPetItem) return;                            // STILL-OPEN, see the class comment
        var rec = item.Record;
        var stats = rec?.Options.Stat[0] ?? new Dictionary<int, int>();
        int specials = rec?.Options.Special[0].Count ?? 0;
        int skip = 0;
        foreach (int s in AtlMapOrder(stats.Keys))
            if (d.HasStat(s)) skip = s == 0x1b || s == 0x1c ? 2 : 1;
        int picks = Tables.ItemOptions.PickCount(d, item.Rarity) ?? 0;
        int additional = VisibleAdditionalEffectNames(d).Count;                 // :1526-1541
        uint total = (uint)(stats.Count + specials - skip + picks + additional);
        const string white = "<font color='#ffffff'>{0}</font>";
        var text = new StringBuilder();
        if (total >= 1) text.Append(ClientFormat.Format(white, ClientFormat.Format(Common("s_maid_recipe_item_option"), total)));
        uint? max = Tables.ItemSockets.GetMaxSocketCount(d, item.Rarity, model.IsFeatureEnabled);
        if (max == null) return;                            // STILL-OPEN: the Lua socket max count
        if (max > 0 && (Flags & 0x4000) == 0)
        {
            if (text.Length != 0) text.Append('\n');
            text.Append(ClientFormat.Format(white, CommonF("s_itemsocketsystem_socket_maxcount", max.Value)));
        }
        Data["itemStatus"] = text.ToString();
    }
}
