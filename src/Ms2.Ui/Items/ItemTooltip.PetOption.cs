using System.Text;
using Ms2.Quest;

namespace Ms2.Ui.Items;

public sealed partial class ItemTooltip
{
    /// <summary>GetOptionKindLabel (astooltip.cpp:5380): a pet item's kind 0 and kind 2 have their own labels.</summary>
    string OptionKindLabel(int kind, Item item)
    {
        if (item.Data.IsPetItem && kind == 0) return Common("s_tooltip_itemoption_kinds_constant_pet");
        if (item.Data.IsPetItem && kind == 2) return Common("s_tooltip_itemoption_kinds_random_pet");
        return KindLabel(kind);
    }

    /// <summary>
    /// FUN_1409e34e0 (astooltip.cpp:5107): the option text of an item, the pet window's stat box (PetInfoStat::vfunc_3). Per option
    /// kind 0, 2, 3 and 4 the rows of its stat and special options (looked up again by name, as <see cref="SetItemStatusOptions"/>);
    /// a kind 0 stat the data has is skipped. A pet's kind 0 rows grow with its level: the rate is floor(value * the pet row's
    /// constantOptionFactor), the value shown is value + rate * (level - 1), and each row is followed by
    /// s_tooltip_itemoption_stat_row_pet_constant_desc with the base, the value at PetMaxLevel and the rate. The kinds (not 4) are
    /// joined with s_tooltip_itemoption_kinds_space, each in its label (<see cref="OptionKindLabel"/>); "" without options.
    /// A pet's kind 2 rows are in display order (<see cref="PetGroupNames"/>, CItemOption::FUN_1405cb900, astooltip.cpp:5136).
    /// </summary>
    public string OptionDescription(Item item)
    {
        if (item?.Data == null || item.Record?.Options is not { } options) return "";
        var d = item.Data;
        var o = Tables.ItemOptions;
        bool pet = d.IsPetItem;
        var petRow = pet ? Tables.Pets.Find((uint)d.PetId) : null;
        int petLevel = item.Record.PetLevel;
        var kinds = new StringBuilder[5];
        for (int i = 0; i < 5; i++)
        {
            kinds[i] = new StringBuilder();
            if (i == 1) continue;
            var stats = options.Stat[i] ?? new Dictionary<int, int>();
            var specials = options.Special[i] ?? new Dictionary<int, int>();
            var texts = pet && i == 2 ? PetGroupNames(options, i) : new List<string>();
            if (!(pet && i == 2))
            {
                foreach (int s in AtlMapOrder(stats.Keys)) texts.Add(Tables.StatOption(s));
                foreach (int s in AtlMapOrder(specials.Keys)) texts.Add(o.SpecialOption(s));
            }
            bool constantPet = i == 0 && petRow != null;
            foreach (var name in texts)
            {
                int stat = o.FindStatByName(name);
                if (stat != -1)
                {
                    if (!stats.TryGetValue(stat, out int v)) continue;
                    if (i == 0 && d.HasStat(stat)) continue;
                    if (!constantPet)
                    {
                        kinds[i].Append(RandomOptionRow(item, i, stat, 0, v, StatValue(stat, v)));
                        continue;
                    }
                    float rate = (float)Math.Floor((double)ScaleValue(v, petRow.ConstantOptionFactor));
                    long max = (long)(v + rate * (float)(Tables.PetMaxLevel - 1));
                    int shown = (int)(v + rate * (float)(petLevel - 1));
                    kinds[i].Append(RandomOptionRow(item, i, stat, 0, v, StatValue(stat, shown)));
                    kinds[i].Append(ClientFormat.Format(Common("s_tooltip_itemoption_stat_row_pet_constant_desc"), v, (int)max, (int)rate));
                    continue;
                }
                int special = o.FindSpecialByName(name);
                if (special == 0 || !specials.TryGetValue(special, out int sv)) continue;
                if (!constantPet)
                {
                    kinds[i].Append(RandomOptionRow(item, i, -1, special, sv, SpecialValue(special, sv, d)));
                    continue;
                }
                float srate = (float)Math.Floor((double)(int)(sv * (double)petRow.ConstantOptionFactor + 1e-06));   // FUN_1406198a0
                float smax = sv + srate * (float)(Tables.PetMaxLevel - 1);
                int sshown = (int)(sv + srate * (float)(petLevel - 1));
                kinds[i].Append(RandomOptionRow(item, i, -1, special, sv, SpecialValue(special, sshown, d)));
                kinds[i].Append(ClientFormat.Format(Common("s_tooltip_itemoption_stat_row_pet_constant_desc"),
                    ClientFormat.Format("{0:0.1f}", (float)sv), ClientFormat.Format("{0:0.1f}", smax), ClientFormat.Format("{0:0.1f}", srate)));
            }
        }
        string separator = Common("s_tooltip_itemoption_kinds_space");   // s_wsText0xbf5
        var text = new StringBuilder();
        for (int k = 0; k < 5; k++)
        {
            if (k == 4 || kinds[k].Length == 0) continue;                // FUN_1409e5450: kind 4
            if (separator.Length != 0 && text.Length != 0) text.Append(separator);
            text.Append(ClientFormat.Format(OptionKindLabel(k, item), kinds[k].ToString()));
        }
        return text.ToString();
    }
}
