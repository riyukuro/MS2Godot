using System.Globalization;
using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// UICashShopDialog (client/ms2/uicashshopdialog.cpp, @0x141033360-0x141039da0, UI id 0x4ebc, movie uicashshopdialog,
/// type name "CashShopDialog"): sends Balance (1), SaleProducts (0) and InventoryPage(1) (5) on load, renders cash
/// balance (m_cash), sale products (m_saleProduct), basket (m_basketProduct), and inventory pagination
/// (m_btnPrev, m_btnNext, m_page). External real-money charge/unlock flows stay no-ops showing the client's notice.
/// </summary>
public sealed class CashShopDialogController : UiController
{
    public const int UiId = 0x4ebc;
    public const int ClosedBoxStringId = 0xa69;     // s_cashshop_err_closed (uigamemenudialog.cpp:1807)
    public const int LackBalanceStringId = 0xa5e;   // s_cashshop_lack_balance
    public const int InventoryPageSize = 30;        // 0x1e slots per cash inventory page (uicashshopdialog.cpp:815)

    public override string Movie => "uicashshopdialog";
    protected override string EntityMethod => "alignment";
    /// <summary>GetTypeName (@0x141033660, uicashshopdialog.cpp:359).</summary>
    public override string TypeName => "CashShopDialog";

    readonly CashMarketState state;
    readonly List<int> basket = new();
    bool subscribed;
    int cash;
    int page = 1;

    public CashShopDialogController(CashMarketState state)
    {
        this.state = state;
        Unloaded += OnUnloaded;
    }

    public CashMarketState State => state;
    public int Page => page;
    public int Cash => cash;
    public IReadOnlyList<int> Basket => basket;
    bool Loaded => Host?.Entity != null && !IsClosed;

    /// <summary>Sends outbound Cash requests (modes 0, 1, 5, etc.).</summary>
    public Action<IOutPacket> Send = _ => { };
    /// <summary>Shows a client message box by string common id (e.g. 0xa69 closed, 0xa5e lack balance).</summary>
    public Action<int> ShowBoxId = _ => { };
    /// <summary>Current server time (Unix seconds) for filtering expired sale products.</summary>
    public Func<long> ServerTime = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>OnLoadComplete (@0x141033970, uicashshopdialog.cpp:413): resets balance/page and sends modes 1, 0, 5(1).</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        Subscribe();
        cash = 0;
        page = 1;
        UpdatePageControls();
        RefreshBasket();
        Send(CashRequest.Balance());
        Send(CashRequest.SaleProducts());
        Send(CashRequest.InventoryPage(page));
    }

    void Subscribe()
    {
        if (subscribed) return;
        subscribed = true;
        state.SaleListChanged += OnSaleListChanged;
        state.BalanceChanged += OnBalanceChanged;
        state.InventoryPageChanged += OnInventoryPageChanged;
        state.BuySucceeded += OnBuySucceeded;
    }

    void OnUnloaded()
    {
        if (!subscribed) return;
        subscribed = false;
        state.SaleListChanged -= OnSaleListChanged;
        state.BalanceChanged -= OnBalanceChanged;
        state.InventoryPageChanged -= OnInventoryPageChanged;
        state.BuySucceeded -= OnBuySucceeded;
    }

    void OnSaleListChanged()
    {
        if (Loaded) RefreshSaleProducts();
    }

    void OnBalanceChanged(int amount)
    {
        cash = amount;
        if (Loaded && Host.Child("m_cash") is { } field)
            Host.Set(field, "text", amount.ToString("#,0", CultureInfo.InvariantCulture));
    }

    void OnInventoryPageChanged(int newPage)
    {
        page = newPage;
        if (Loaded) UpdatePageControls();
    }

    void OnBuySucceeded(IReadOnlyList<int> productIds)
    {
        bool changed = false;
        foreach (int id in productIds)
            if (basket.Remove(id)) changed = true;
        if (changed && Loaded) RefreshBasket();
    }

    /// <summary>vfunc_28 (@0x141034350, uicashshopdialog.cpp:531).</summary>
    public override bool OnCallback(string method, object[] args)
    {
        if (base.OnCallback(method, args)) return true;
        if (method.Equals("onPrevPage", StringComparison.OrdinalIgnoreCase))
        {
            if (page > 1) Send(CashRequest.InventoryPage(page - 1));
            return true;
        }
        if (method.Equals("onNextPage", StringComparison.OrdinalIgnoreCase))
        {
            Send(CashRequest.InventoryPage(page + 1));
            return true;
        }
        if (method.Equals("onChargeCash", StringComparison.OrdinalIgnoreCase))
        {
            // No real-money external payment page: stay a no-op with the client's closed cash shop notice.
            ShowBoxId(ClosedBoxStringId);
            return true;
        }
        if (method.Equals("onBuyProduct", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length == 0 || !int.TryParse(Rt.ToString(args[0]), out int productId)) return false;
            var product = state.FindSaleProduct(productId);
            if (product == null) return false;
            if (cash < product.SalePrice)
                ShowBoxId(LackBalanceStringId);
            return true;
        }
        if (method.Equals("onClickRemoveBasketItem", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length > 0 && int.TryParse(Rt.ToString(args[0]), out int productId) && basket.Remove(productId))
                RefreshBasket();
            return true;
        }
        return false;
    }

    /// <summary>vfunc_49 (@0x1410337e0, uicashshopdialog.cpp:392): tooltip of a listed cash product.</summary>
    public override IDictionary<string, object> GetTooltip(object[] args)
    {
        if (args.Length == 0 || !int.TryParse(Rt.ToString(args[0]), out int productId)) return null;
        var product = state.FindSaleProduct(productId);
        if (product == null) return null;
        return ItemTooltip.ById(Model, 0x20, product.Data.ItemId, product.Data.ItemRank);
    }

    /// <summary>FUN_141035e40 (@0x141035e40, uicashshopdialog.cpp:811): updates m_btnNext, m_btnPrev and m_page.</summary>
    public void UpdatePageControls()
    {
        if (!Loaded) return;
        if (Host.Child("m_btnNext") is { } next) Host.Set(next, "enabled", state.InventoryProducts.Count == InventoryPageSize);
        if (Host.Child("m_btnPrev") is { } prev) Host.Set(prev, "enabled", page > 1);
        if (Host.Child("m_page") is { } txt) Host.Set(txt, "text", page.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>FUN_1410360c0 (@0x1410360c0, uicashshopdialog.cpp:825): populates m_saleProduct with 3 page bands and empty1..3.</summary>
    public void RefreshSaleProducts()
    {
        if (!Loaded) return;
        if (Host.Child("m_saleProduct") is not { } list) return;
        Host.Invoke(list, "resetRenderer");
        var dp = Host.Get(list, "dataProvider");
        if (!Rt.IsNullish(dp)) Host.Invoke(dp, "cleanUp");

        var pages = new SortedDictionary<int, SortedDictionary<int, object>>
        {
            [1] = new(), [2] = new(), [3] = new(),
        };
        long now = ServerTime();
        foreach (var p in state.SaleProducts)
        {
            if (p.Data.SaleStart > 0 && now < p.Data.SaleStart) continue;
            if (p.Data.SaleEnd > 0 && now >= p.Data.SaleEnd) continue;
            var item = Model.Tables.Items.Get(p.Data.ItemId);
            if (item == null) continue;
            bool discounted = p.Data.Price > p.SalePrice;
            var fields = new List<(string, object)>
            {
                ("productSN", p.Data.ProductSn.ToString(CultureInfo.InvariantCulture)),
                ("itemName", Model.Tables.ItemName(p.Data.ItemId) ?? ""),
                ("iconPath", item.IconPath ?? ""),
                ("saleTag", (int)p.Data.SaleTag),
                ("salePrice", p.SalePrice.ToString("#,0", CultureInfo.InvariantCulture)),
                ("originalPrice", discounted ? p.Data.Price.ToString("#,0", CultureInfo.InvariantCulture) : ""),
                ("tooltip", 1),
            };
            if (p.Data.LimitType == 3)
                fields.Add(("soldout", p.Data.LimitBought >= p.Data.LimitMax));
            if (!pages.TryGetValue(p.Data.Page, out var slots))
                pages[p.Data.Page] = slots = new SortedDictionary<int, object>();
            slots[p.Data.Slot] = Host.Obj(fields.ToArray());
        }

        var rows = new List<object> { null }; // leading null header (uicashshopdialog.cpp:832)
        foreach (var (pageKey, slots) in pages)
        {
            int cap = pageKey == 1 ? 5 : 6;
            if (Host.Child($"empty{pageKey}") is { } emptyClip)
                Host.SetVisible(emptyClip, slots.Count == 0);
            int added = 0;
            foreach (var (_, rowObj) in slots)
            {
                rows.Add(rowObj);
                if (++added >= cap) break;
            }
            for (int j = added; j < cap; j++) rows.Add(null);
        }

        if (!Rt.IsNullish(dp))
        {
            foreach (var r in rows) Host.Invoke(dp, "push", r);
        }
        else
        {
            var fresh = Host.RT.Construct(Host.RT.GetClass("scaleform.clik.data.DataProvider"), Array.Empty<object>());
            foreach (var r in rows) Host.Invoke(fresh, "push", r);
            Host.Set(list, "dataProvider", fresh);
        }
        Host.Invoke(list, "invalidate");
        Host.Invoke(list, "validateNow");
    }

    /// <summary>FUN_141036ca0 (@0x141036ca0, uicashshopdialog.cpp:898): refreshes m_basketProduct.</summary>
    public void RefreshBasket()
    {
        if (!Loaded) return;
        if (Host.Child("m_basketProduct") is not { } list) return;
        Host.Invoke(list, "resetRenderer");
        var dp = Host.Get(list, "dataProvider");
        if (!Rt.IsNullish(dp)) Host.Invoke(dp, "cleanUp");
        var rows = new List<object>();
        foreach (int id in basket)
        {
            var p = state.FindSaleProduct(id);
            if (p == null) continue;
            var item = Model.Tables.Items.Get(p.Data.ItemId);
            if (item == null) continue;
            var obj = Host.Obj(
                ("productSN", p.Data.ProductSn.ToString(CultureInfo.InvariantCulture)),
                ("itemName", Model.Tables.ItemName(p.Data.ItemId) ?? ""),
                ("iconPath", item.IconPath ?? ""),
                ("salePrice", p.SalePrice.ToString("#,0", CultureInfo.InvariantCulture)));
            if (!Rt.IsNullish(dp)) Host.Invoke(dp, "push", obj);
            else rows.Add(obj);
        }
        if (Rt.IsNullish(dp))
        {
            var fresh = Host.RT.Construct(Host.RT.GetClass("scaleform.clik.data.DataProvider"), Array.Empty<object>());
            foreach (var r in rows) Host.Invoke(fresh, "push", r);
            Host.Set(list, "dataProvider", fresh);
        }
        Host.Invoke(list, "invalidate");
        Host.Invoke(list, "validateNow");
    }
}
