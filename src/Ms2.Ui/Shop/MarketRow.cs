using System.Globalization;
using Ms2.Avm2;

namespace Ms2.Ui.Shop;

/// <summary>What the sale of a home offer counts down to.</summary>
public enum MarketClock { None, Soon, Next, Ends }

/// <summary>
/// An offer as a page of the Meret Market shows it, read from the members the controller makes for a row
/// (<see cref="MeratMarketRows"/>). A later answer brings only some of them; the others stay as they are.
/// </summary>
public sealed class MarketRow
{
    readonly Dictionary<string, object> values = new(StringComparer.Ordinal);

    public MarketRow(IReadOnlyDictionary<string, object> from) => Take(from);

    /// <summary>The offer's key as the controller knows it, and its place in the basket.</summary>
    public string Oid { get; private set; } = "";
    public int Index { get; private set; }
    internal void MoveUp() => values["index"] = --Index;
    public string ItemId { get; private set; } = "";
    /// <summary>A name can hold colours; what a player typed in it is escaped, but not in the own shop, whose names are plain.</summary>
    public string Name { get; private set; } = "";
    public string Icon { get; private set; } = "";
    public string Desc { get; private set; } = "";
    public string Remain { get; private set; } = "";
    public int Grade { get; private set; }
    public int Count { get; private set; }
    public int Season { get; private set; }

    /// <summary>The price asked and, before a sale, the one it was; the second pair is in the other money of an offer that has two.</summary>
    public string Price { get; private set; } = "";
    public string SalePrice { get; private set; } = "";
    public string Price2 { get; private set; } = "";
    public string SalePrice2 { get; private set; } = "";
    public int PriceType { get; private set; }
    public int PriceType2 { get; private set; }
    public bool TwoPrices => SalePrice2.Length > 0;
    /// <summary>The offer costs nothing (ASMeratMarketLimitedProduct's showFreeText, @0x1409be9b0, asitemslot.cpp:2334): its button says
    /// <see cref="Receive"/> where a price stands.</summary>
    public bool Free { get; private set; }
    public const string Receive = "$s_meratmarket_btn_receive_center";
    public int SaleTag { get; private set; }
    public string SaleTagText { get; private set; } = "";
    /// <summary>The offers of the special tag have a ground of their own.</summary>
    public bool Special { get; private set; }

    public bool Premium { get; private set; }
    public bool SoldOut { get; private set; }
    public bool LimitReached { get; private set; }
    public bool Expired { get; private set; }
    /// <summary>Not for the player's gender or job: it is greyed out and can be bought all the same.</summary>
    public bool Greyed { get; private set; }
    public bool PcBang { get; private set; }
    public bool Blind { get; private set; }
    public bool HasRecipe { get; private set; }
    public bool HasInside { get; private set; }
    public bool HasBlueprint { get; private set; }
    /// <summary>The trophy it asks for, as a text; empty when the player has it.</summary>
    public string Needs { get; private set; } = "";
    /// <summary>It asks for a trophy the player has not; the text can be empty for a trophy without a name.</summary>
    public bool Locked { get; private set; }
    public string StarPoint { get; private set; } = "";
    public string Seller { get; private set; } = "";
    public string SellerId { get; private set; } = "";
    /// <summary>0 for men, 1 for women, 2 for all; and what the favourites are sorted by.</summary>
    public int Gender { get; private set; } = 2;
    public long SoldLately { get; private set; }
    public long SoldInAll { get; private set; }
    public double Made { get; private set; }

    // ---- the own shop
    public int State { get; private set; }
    /// <summary>The states of an own design: being looked at, on sale, taken off the market or over.</summary>
    public const int Waits = 1, OnSale = 2, Stopped = 3;
    public string StateText => State switch { Waits => "$s_meratmarket_text_wait", OnSale => "$s_meratmarket_text_sale", Stopped => "$s_meratmarket_text_stopsale", _ => "$s_meratmarket_text_unknown" };
    public string Sold { get; private set; } = "";
    public string Period { get; private set; } = "";
    public string Uid { get; private set; } = "";
    public bool FreeResale { get; private set; }

    // ---- the basket
    public string Option { get; private set; } = "";
    public bool Picked { get; set; }

    // ---- the home and the limited sets
    /// <summary>The picture is one that was loaded for a banner; else it is one of the window's own, by its name.</summary>
    public bool Banner { get; private set; }
    public string Ground { get; private set; } = "";
    /// <summary>1 a sale at set hours, 2 a payback by luck, 3 a discount by luck, 4 a set.</summary>
    public int Kind { get; private set; }
    public bool Preview { get; private set; }
    public string Extra { get; private set; } = "";
    /// <summary>The luck was tried: the price holds what it gave.</summary>
    public bool Drawn { get; private set; }
    public string DrawnUntil { get; private set; } = "";
    public string Luck { get; private set; } = "";
    public MarketClock Clock { get; private set; }
    /// <summary>When the count ends, in seconds of the market's own clock.</summary>
    public double ClockEnd { get; private set; }
    long left;

    /// <summary>It can be neither bought nor picked.</summary>
    public bool Gone => SoldOut || LimitReached || Expired;
    /// <summary>The offer is one whose luck can be tried, and nobody did so today.</summary>
    public bool Undrawn => Kind is 2 or 3 && !Drawn && !Preview;

    /// <summary>The controller's row changed some members.</summary>
    public void Take(IReadOnlyDictionary<string, object> from)
    {
        foreach (var (key, value) in from) values[key] = value;
        // what these say depends on which of them the newer row has
        if (from.ContainsKey("salePrice2") || from.ContainsKey("salePrice") && (values.ContainsKey("priceType") || values.ContainsKey("priceType2")))
            foreach (string key in priceKeys) if (!from.ContainsKey(key)) values.Remove(key);
        if (from.ContainsKey("soldOut") && values.ContainsKey("productUIType"))
            foreach (string key in stateKeys) if (!from.ContainsKey(key)) values.Remove(key);
        Read();
        if (from.ContainsKey("startNextSaleRemainTime") || from.ContainsKey("endSaleRemainTime")) clockSet = false;
    }

    /// <summary>The whole row anew: members the newer one lacks are gone.</summary>
    public void Replace(IReadOnlyDictionary<string, object> with)
    {
        values.Clear();
        Take(with);
    }

    static readonly string[] priceKeys = ["price", "salePrice", "priceType", "price2", "salePrice2", "priceType2", "showFreeText", "randomSaleID", "randomExpiredDate", "randomPaybackPrice", "randomPaybackPrice2", "randomCouponRate", "randomCouponRate2"];
    static readonly string[] stateKeys = ["remain", "soldOutBuyLimit", "expired", "startNextSaleRemainTime", "endSaleRemainTime", "firstSaleTimeBefore"];

    bool clockSet;
    /// <summary>Starts the count of a row that has one; <paramref name="now"/> is the time of the market's own clock.</summary>
    public bool StartClock(double now)
    {
        if (Clock == MarketClock.None) return false;
        if (!clockSet) { ClockEnd = now + left; clockSet = true; }
        return true;
    }

    void Read()
    {
        Oid = S("productOID");
        Index = (int)L("index");
        ItemId = S("itemID");
        Name = S("itemName");
        Icon = S("iconPath");
        Desc = S("desc");
        Remain = S("remain");
        Grade = (int)L("itemGrade");
        Count = (int)L("itemCount");
        Season = (int)L("itemSeason");
        (Price, SalePrice, Price2, SalePrice2) = (S("price"), S("salePrice"), S("price2"), S("salePrice2"));
        (PriceType, PriceType2) = ((int)L("priceType"), (int)L("priceType2"));
        // an offer in the second money alone has one price, and that is it
        if (SalePrice.Length == 0 && SalePrice2.Length > 0) (Price, SalePrice, PriceType, Price2, SalePrice2, PriceType2) = (Price2, SalePrice2, PriceType2, "", "", 0);
        Free = B("showFreeText");
        SaleTag = (int)L("saleTag");
        SaleTagText = S("saleTagText");
        Special = B("specialBg");
        Premium = B("isPremium");
        SoldOut = B("soldOut");
        LimitReached = B("soldOutBuyLimit");
        Expired = B("expired");
        Greyed = B("disable");
        PcBang = B("isPcBang");
        Blind = B("isBlind");
        HasRecipe = B("showRecipe");
        HasInside = B("showPreview");
        HasBlueprint = values.ContainsKey("funcClickModelhouse");
        (Locked, Needs) = (values.ContainsKey("requireAchieve"), S("requireAchieve"));
        StarPoint = S("starPoint");
        Seller = S("seller");
        SellerId = S("sellerCharSN");
        Gender = values.ContainsKey("gender") ? (int)L("gender") : 2;
        (SoldLately, SoldInAll) = (L("saleCount"), L("saleCountTotal"));
        Made = double.TryParse(S("createtime"), NumberStyles.Float, CultureInfo.InvariantCulture, out double made) ? made : 0;
        State = (int)L("saleState");
        Sold = S("sellCount");
        Period = S("period");
        Uid = S("sn");
        FreeResale = values.ContainsKey("resaleTooltip");
        Option = S("selectedOption");
        Banner = S("type") == "banner";
        Ground = S("bgPath");
        Kind = (int)L("productUIType");
        Preview = B("isPreview");
        Extra = B("showExtraButton") ? S("extraButtonText") : "";
        Drawn = values.ContainsKey("randomSaleID");
        DrawnUntil = S("randomExpiredDate");
        Luck = First("randomPaybackPrice", "randomPaybackPrice2", "randomCouponRate", "randomCouponRate2");
        (Clock, left) = !values.ContainsKey("endSaleRemainTime")
            ? values.ContainsKey("startNextSaleRemainTime") ? (B("firstSaleTimeBefore") ? MarketClock.Soon : MarketClock.Next, L("startNextSaleRemainTime")) : (MarketClock.None, 0)
            : L("endSaleRemainTime") > 0 ? (MarketClock.Ends, L("endSaleRemainTime")) : (MarketClock.Next, L("startNextSaleRemainTime"));
        if (left <= 0) Clock = MarketClock.None;
    }

    string S(string key) => values.TryGetValue(key, out var v) && !Rt.IsNullish(v) ? v as string ?? Rt.ToString(v) ?? "" : "";
    long L(string key) => values.TryGetValue(key, out var v) && !Rt.IsNullish(v) ? v is string s ? long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n) ? n : 0 : Convert.ToInt64(v, CultureInfo.InvariantCulture) : 0;
    bool B(string key) => values.TryGetValue(key, out var v) && !Rt.IsNullish(v) && Rt.ToBoolean(v);
    string First(params string[] keys) { foreach (string key in keys) if (S(key) is { Length: > 0 } text) return text; return ""; }

    /// <summary>A row function of the controller (the price of a design, its model house).</summary>
    public void Call(string function, params object[] args) { if (values.TryGetValue(function, out var f) && f is Func<object[], object> call) call(args); }
}

/// <summary>A row of a page's category list. <paramref name="Best"/>: it shows what the market picked, not a search.</summary>
public sealed record MarketCategory(int Id, string Name, int Depth, bool AlwaysOpen, bool Best)
{
    /// <summary>The name of the small picture before its text; "" for none.</summary>
    public string Symbol { get; init; } = "";
    /// <summary>It has rows below it, and the row it stands under, -1 for none.</summary>
    public bool HasLower { get; internal set; }
    public int Upper { get; internal set; } = -1;
}

/// <summary>A choice of a drop-down list: its text and the number the controller reads.</summary>
public readonly record struct MeratChoice(string Label, int Value);

/// <summary>A saved designer in the list of the favourites.</summary>
public sealed record MarketSeller(string Id, string Name, string Tooltip)
{
    public string Picture { get; set; } = "";
}
