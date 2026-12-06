using Ms2.Net.Packets;

namespace Ms2.Ui.Shop;

/// <summary>
/// ASMeratMarketProduct::vfunc_1 (@asitemslot.cpp:1987-2125), the member map of one market row of the meret market dialogs. The
/// common members are the product type, the key text (<c>productOID</c>: "P_" and the premium id, "U_" and the design id, "0_0" with
/// neither), the item id and the premium flag; the user-designed branch follows. STILL-OPEN: createtime (FUN_1407194b0 text), the
/// icon path of the look and of a music note (the client's local cache path), the can-use flag against the player's job and level
/// (FUN_140ebb780), saleState / resale (the packet's fields are not named), soldOut (FUN_1408961a0), saleCountTotal and the blind
/// manager's block list.
/// </summary>
public static class MeratMarketRows
{
    /// <summary>The key text (the row's productOID).</summary>
    public static string Key(MeratKey key) => key.PremiumId != 0 ? "P_" + key.PremiumId : key.UgcId != 0 ? "U_" + key.UgcId : "0_0";

    /// <summary>FUN_140222b90 (@0x140222b90): the packet's gender as the movie's (3 to 2, 1 to 0, 2 to 1, else 3).</summary>
    public static int Gender(int g) => g switch { 3 => 2, 1 => 0, 2 => 1, _ => 3 };

    /// <summary>The user-designed row of <paramref name="p"/> (null for a premium product or none).</summary>
    public static Dictionary<string, object> Ugc(MeratProduct p, UiModel model)
    {
        if (p?.Ugc is not { } u) return null;
        var data = model.Tables.Items.Get(u.ItemId);
        var row = new Dictionary<string, object>
        {
            ["asProductType"] = p.Kind,
            ["productOID"] = Key(p.Key),
            ["itemID"] = u.ItemId.ToString(System.Globalization.CultureInfo.InvariantCulture),   // FUN_141b71990: the id as text
            ["isPremium"] = false,
            ["itemGrade"] = data?.Rank ?? 0,
            ["gender"] = Gender(u.Gender),
            ["sn"] = u.User?.AccountId.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "0",
            ["ugctag"] = data != null ? 1 : 0,
            ["itemName"] = u.Title ?? "",
            ["seller"] = u.SellerName ?? "",
            ["sellerCharSN"] = u.User?.CharacterId.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "0",
            ["saleCount"] = u.SalesCount,
            ["isBlind"] = false,
        };
        return row;
    }
}
