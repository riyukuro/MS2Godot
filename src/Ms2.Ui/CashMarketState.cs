using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// Session-lived cash shop state mirroring CCashMarketMan (cashinventorybag.cpp:284-961):
/// enabled flag (mode 9, default true), cash balance (mode 1), sale products (mode 0), and inventory page (mode 5).
/// </summary>
public sealed class CashMarketState
{
    readonly Dictionary<int, CashSaleProduct> saleById = new();
    readonly Dictionary<int, BuyLimit> limits = new();

    /// <summary>CMarketBuyLimitHistory (m_mapLimit's value): the bought count and item uids of one product.</summary>
    sealed class BuyLimit
    {
        public long AccountId, CharacterId;
        public byte Type;
        public int ProductId, Count;
        public readonly List<long> ItemUids = new();
    }

    /// <summary>CCashMarketMan::m_bFlag (cashinventorybag.cpp:285): default true; false causes entry 16 to show box 0xa69.</summary>
    public bool Enabled { get; private set; } = true;
    public int Balance { get; private set; }
    public int InventoryPage { get; private set; } = 1;
    public IReadOnlyList<CashSaleProduct> SaleProducts { get; private set; } = Array.Empty<CashSaleProduct>();
    public IReadOnlyList<CashInventoryProduct> InventoryProducts { get; private set; } = Array.Empty<CashInventoryProduct>();

    public event Action SaleListChanged;
    public event Action<int> BalanceChanged;
    public event Action<int> InventoryPageChanged;
    public event Action<IReadOnlyList<int>> BuySucceeded;
    public event Action<int> ErrorBoxId;
    public event Action<int> ErrorNoticeId;
    /// <summary>Raised after a 0xC9 history or a 0xCA row changed the buy limit counts.</summary>
    public event Action BuyLimitsChanged;

    public void Reset()
    {
        Enabled = true;
        Balance = 0;
        InventoryPage = 1;
        saleById.Clear();
        SaleProducts = Array.Empty<CashSaleProduct>();
        InventoryProducts = Array.Empty<CashInventoryProduct>();
        limits.Clear();
    }

    /// <summary>GetBuyLimitCount (@0x140b06ed0, cashinventorybag.cpp:569): the bought count of a product, 0 when unknown.</summary>
    public int BuyLimitCount(int productId) => limits.TryGetValue(productId, out var l) ? l.Count : 0;

    /// <summary>The bought item uids of a product's history (CMarketBuyLimitHistory +0x38).</summary>
    public IReadOnlyList<long> BuyLimitItemUids(int productId) =>
        limits.TryGetValue(productId, out var l) ? l.ItemUids : Array.Empty<long>();

    /// <summary>
    /// FUN_140b06f90 / FUN_140b07060 (cashinventorybag.cpp:582-596): a product with a limit has reached it when its bought
    /// count is at least the limit.
    /// </summary>
    public bool BuyLimitReached(int productId, bool hasLimit, int limit) => hasLimit && BuyLimitCount(productId) >= limit;

    public CashSaleProduct FindSaleProduct(int id) => saleById.TryGetValue(id, out var p) ? p : null;

    /// <summary>
    /// FUN_140b06600 / FUN_140b06680 (cashinventorybag.cpp:418-436): 0x6d when the product is not listed, 0x6a when
    /// <paramref name="now"/> is before its sale start or at/after its sale end, else 0 (buyable). A start or end of 0 reads
    /// as open, as the sale list always read it here (the client compares without that case).
    /// </summary>
    public int PendingCode(int productId, long now)
    {
        var p = FindSaleProduct(productId);
        if (p == null) return 0x6d;
        if (p.Data.SaleStart > 0 && now < p.Data.SaleStart) return 0x6a;
        if (p.Data.SaleEnd > 0 && now >= p.Data.SaleEnd) return 0x6a;
        return 0;
    }

    /// <summary>FUN_140b06980 (cashinventorybag.cpp:466) for a code found on the client side before sending.</summary>
    public void ShowCommonError(int code) => DispatchCommonError(code);

    /// <summary>CCashMarketMan::OnCash (@0x140b06020, cashinventorybag.cpp:304).</summary>
    public void Apply(CashPacket m)
    {
        switch (m.Kind)
        {
            case CashPacketKind.SaleList:
                saleById.Clear();
                SaleProducts = m.SaleProducts;
                foreach (var p in m.SaleProducts) saleById[p.Id] = p;
                SaleListChanged?.Invoke();
                break;

            case CashPacketKind.Balance:
                if (m.ResultCode == 1)
                {
                    Balance = m.CashBalance;
                    BalanceChanged?.Invoke(m.CashBalance);
                }
                else
                {
                    DispatchBalanceError(m.ResultCode);
                }
                break;

            case CashPacketKind.BuyLimitHistory:
                // FUN_140b06bd0 (cashinventorybag.cpp:528-545): the history replaces the map; a later row of the same
                // product replaces the earlier one (SetAt).
                limits.Clear();
                if (m.LimitHistory != null)
                    foreach (var h in m.LimitHistory)
                    {
                        var l = new BuyLimit { AccountId = h.AccountId, CharacterId = h.CharacterId, Type = h.Type, ProductId = h.ProductId, Count = h.Count };
                        l.ItemUids.AddRange(h.ItemUids);
                        limits[h.ProductId] = l;
                    }
                BuyLimitsChanged?.Invoke();
                break;

            case CashPacketKind.BuyLimitUpdate:
                if (m.LimitHistory is { Count: > 0 } && m.LimitHistory[0] is { } row)
                {
                    // OnBuyLimitHistoryUpdate (cashinventorybag.cpp:547-567): a new product starts from the row's keys with
                    // count 0; CMarketBuyLimitHistory::Merge (@0x140268ca0) adds the row only when the account, type,
                    // product and (type 2) character match.
                    if (!limits.TryGetValue(row.ProductId, out var l))
                    {
                        l = new BuyLimit { AccountId = row.AccountId, CharacterId = row.CharacterId, Type = row.Type, ProductId = row.ProductId };
                        limits[row.ProductId] = l;
                    }
                    if (row.AccountId == l.AccountId && row.Type == l.Type && (l.Type != 2 || row.CharacterId == l.CharacterId)
                        && row.ProductId == l.ProductId)
                    {
                        l.Count += row.Count;
                        l.ItemUids.AddRange(row.ItemUids);
                    }
                    BuyLimitsChanged?.Invoke();
                }
                break;

            case CashPacketKind.BuyResult:
                if (m.ResultCode == 1) BuySucceeded?.Invoke(m.BoughtProductIds);
                else DispatchBuyError(m.ResultCode);
                break;

            case CashPacketKind.InventoryPage:
                if (m.ResultCode == 1)
                {
                    InventoryPage = m.Page;
                    InventoryProducts = m.InventoryProducts;
                    InventoryPageChanged?.Invoke(m.Page);
                }
                else if (m.ResultCode == 0xff)
                {
                    ErrorNoticeId?.Invoke(0xa8d);
                }
                else
                {
                    ErrorNoticeId?.Invoke(0xa8c);
                }
                break;

            case CashPacketKind.Enabled:
                Enabled = m.EnabledFlag;
                break;

            case CashPacketKind.Error:
                DispatchCommonError(m.ResultCode);
                break;
        }
    }

    void DispatchBalanceError(int code)
    {
        switch (code)
        {
            case 0x2ee1: ErrorBoxId?.Invoke(0xa79); break;
            case 0x2ee2: ErrorBoxId?.Invoke(0xa7b); break;
            case 0xff: ErrorNoticeId?.Invoke(0xa7a); break;
            default: ErrorNoticeId?.Invoke(0xa78); break;
        }
    }

    void DispatchBuyError(int code)
    {
        int box = code switch
        {
            3 => 0xa7d, 4 => 0xa7e, 0x16 => 0xa7f, 0x1a => 0xa80, 0x1e => 0xa81, 0x1f => 0xa82,
            0x2af9 => 0xa84, 0x2afa => 0xa85, 0x2ee1 => 0xa86, 0x2ee2 => 0xa87, 0x2f08 => 0xa88,
            0x2f0c => 0xa89, 0x1d4eb => 0xa8a, 0x1d4fe => 0xa8b, _ => 0,
        };
        if (box != 0) ErrorBoxId?.Invoke(box);
        else if (code == 0xff) ErrorNoticeId?.Invoke(0xa83);
        else ErrorNoticeId?.Invoke(0xa7c);
    }

    void DispatchCommonError(int code)
    {
        int id = code switch
        {
            2 or 0x65 => 0xa6b, 0x66 => 0xa6c, 0x67 => 0xa6d, 0x68 => 0xa6e, 0x69 => 0xa6f,
            0x6a => 0xa71, 0x6b => 0xa72, 0x6c => 0xa73, 0x6d => 0xa74, 0x6e => 0xa75,
            0x6f => 0xa76, 0x70 => 0xa7d, 0x73 or 0x74 => 0xa48, 0x75 => 0xd56, 0x76 => 0xa70,
            _ => 0,
        };
        if (id == 0xa6b) ErrorNoticeId?.Invoke(id);
        else if (id != 0) ErrorBoxId?.Invoke(id);
        else ErrorNoticeId?.Invoke(0xa68);
    }
}
