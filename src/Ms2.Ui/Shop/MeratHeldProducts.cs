using Ms2.Net.Packets;

namespace Ms2.Ui.Shop;

/// <summary>
/// CMeratMarketMan's held products, the player's own listings (m_products, a map of the product key to CMeratMarketProduct,
/// meratmarketman.cpp), fed by the MeretMarket answers of the seller's own list:
/// <list type="bullet">
/// <item>0x0b OnMySaleProducts (@0x140d5cb90): the map emptied, m_n1b0 (the sales total) kept, every product that exists added.</item>
/// <item>0x0d OnProductRegistered (@0x140d5cfa0): AddProduct; a new one is announced (the market's OnRegisterItem, the register
/// dialog's FUN_141318aa0 and the s_designUpload sound).</item>
/// <item>0x0e OnProductRemoved (@0x140d5d140): removed when the held product of the key has that uid (m_ugc.m_n20).</item>
/// <item>0x12 OnProductUpdated (@0x140d5d2c0) and 0x13 FUN_140d5d3e0: the held product of the key takes the read ugc part
/// (m_ugc.CopyFrom); an unknown key changes nothing.</item>
/// <item>0x16 OnBookMarkList, 0x17 OnBookMarkAdded and 0x18 OnBookMarkRemoved: the bookmark ids (m_bookMarks, at most 16).</item>
/// <item>0x15 OnProductSaleStateChanged (@0x140d5d760): the held product's state m_n28, kind m_n70 and end m_n68; announced to
/// the register dialog's OnProductChanged.</item>
/// <item>0x1a OnSaleNoticeTimes (@0x140d5de90): m_n1b0 from the first i64, the second into every held product's m_ugc.m_n88.</item>
/// <item>0x67 OnAdProducts (@0x140d5c2f0): the ad products (m_270), see <see cref="AdProducts"/>.</item>
/// <item>0x65 OnMainPageProducts (@0x140d5bc30) and 0x66 OnUgcProductsPacket (@0x140d5c2f0): the market's page lists (m_228 and
/// m_248), see <see cref="Premium"/>; the open market builds its page from them (<see cref="ListsArrived"/>).</item>
/// </list>
/// The lists live as long as the process, as CMeratMarketMan does: its destructor (meratmarketman.cpp:322-333) is the only place
/// that empties them all, run by DestroyMeratMarketMan (unit_1414a1c30.cpp:635) at the app's teardown (ms2.cpp:2174); nothing clears
/// them at the character select or a server change, every answer above replaces its own list. The ads also go with each 0x67
/// request and when the field's play sub-scene closes (<see cref="CloseMarketAndClearAds"/>, uiservice.cpp:1154). The page lists
/// go when the market closes (OnDialogClosed(0x4ec1) @0x140d5a1f0: ClearLists) and with every new page.
/// </summary>
public sealed class MeratHeldProducts
{
    readonly Dictionary<MeratKey, MeratProduct> products = new();

    /// <summary>m_n1b0: the seller's sales total of the last 0x0b list.</summary>
    public long SalesTotal { get; private set; }
    /// <summary>GetProductCount (@0x140d56160): every held product. GetRegisteredDesignCount (@0x140d5b170) is
    /// <see cref="DesignCount"/>.</summary>
    public int Count => products.Count;
    public IEnumerable<MeratProduct> All => products.Values;

    /// <summary>OnProductRegistered with a product that was not held yet.</summary>
    public event Action<MeratProduct> Registered;
    /// <summary>OnProductSaleStateChanged of a held product.</summary>
    public event Action<MeratProduct> StateChanged;
    /// <summary>OnProductRemoved (@0x140d5d140) of a held product: the open market's OnRemoveItem (@0x14130e560).</summary>
    public event Action<MeratProduct> Removed;
    /// <summary>OnProductUpdated (@0x140d5d2c0) of a held product: the open market's OnUpdateItem (@0x14130e790).</summary>
    public event Action<MeratProduct> Updated;
    /// <summary>The page lists of a 0x65 (its page 0..2) or 0x66 (3) answer: the open market's BuildItemList(page)
    /// (meratmarketman.cpp:2058-2060, 2206-2208).</summary>
    public event Action<int> ListsArrived;

    readonly List<MeratProduct> premium = new(), second = new();
    /// <summary>m_228: the home page's products (its three groups, then the flagged ones) or a category page's, or the ugc
    /// products of home category 1 (0x66).</summary>
    public IReadOnlyList<MeratProduct> Premium => premium;
    /// <summary>m_248: the ugc products of home category 2 (0x66).</summary>
    public IReadOnlyList<MeratProduct> Second => second;

    /// <summary>ClearLists (@0x140d57e40, meratmarketman.cpp:1213): m_1f8, m_228 and m_248 emptied.</summary>
    public void ClearLists() { premium.Clear(); second.Clear(); }

    /// <summary>CloseMarketAndClearAds (@0x140d5a290, meratmarketman.cpp:1615): OnDialogClosed(0x4ec1) (ClearLists, the pending
    /// purchases finished: <see cref="MeratPurchaseQueue.Cancel"/> by the caller), OnDialogClosed(0x4f7f) (nothing for that id)
    /// and ClearAdProducts (@0x140d59ce0: m_270 and the level watch). STILL-OPEN: OnDialogClosed's m_bf8 (not read by a ported
    /// path).</summary>
    public void CloseMarketAndClearAds()
    {
        ClearLists();
        adProducts.Clear();
    }

    /// <summary>FindProduct: the held product of a key, null when none.</summary>
    public MeratProduct Find(MeratKey key) => products.TryGetValue(key, out var p) ? p : null;

    /// <summary>FindProductByDesignUid (meratmarketman.cpp:769): the first product whose look uid
    /// (m_ugc.m_look.m_n18) is the design's ugc uid.</summary>
    public MeratProduct FindByDesignUid(long ugcUid)
    {
        foreach (var p in products.Values) if (p?.Ugc?.Look is { } l && l.Uid == ugcUid) return p;
        return null;
    }

    /// <summary>FindProductByMusicUid (meratmarketman.cpp:783): the first music product (IsMusicType: category 400..499)
    /// whose music block names the item uid (m_music.m_n18).</summary>
    public MeratProduct FindByMusicUid(long itemUid)
    {
        foreach (var p in products.Values)
            if (p?.Ugc is { } u && IsMusicType(u) && u.Music is { } m && m.ItemUid == itemUid) return p;
        return null;
    }

    /// <summary>UIMeratMarketRegisterDialog::IsAlreadyListed (@0x141319f10): a design (HasCubeTextureMesh or ugc type) is listed
    /// when a held product has its ugc uid; a written score (CItem::FUN_140525790: a music block that is not empty) when a
    /// held music product names its item uid.</summary>
    public bool IsListed(Ms2.Ui.Items.Item item)
    {
        if (item?.Data == null) return false;
        if (item.Data.HasCubeTextureMesh || item.Data.IsUgcType)
            return item.Record?.Ugc is { } look && FindByDesignUid(look.Uid) != null;
        if (item.Record is { HasMusic: true } rec && !string.IsNullOrEmpty(rec.MusicWriter))
            return FindByMusicUid(item.Uid) != null;
        return false;
    }

    /// <summary>GetRegisteredDesignCount (@0x140d5b170) for the register fee: FUN_1406a50b0(m_products)
    /// (meratmarketbasketinfo.cpp:2355) counts the held ugc products that are not music and are on sale (m_n28 == 2; the CN
    /// region also counts state 1, neither KMS nor GMS2 is CN). The Maple2 server counts its active listings the same way.</summary>
    public int DesignCount => products.Values.Count(p => p?.Ugc is { } u && !IsMusicType(u) && u.State == 2);

    /// <summary>The register fee script (calcMarketRegisterFee, not readable) as the Maple2 server works it out: nothing for
    /// a music score or without a listing yet, 30 from one listing, 50 from two, 100 from nine.</summary>
    public static long RegisterFee(int designCount) =>
        designCount <= 0 ? 0 : designCount >= 9 ? 100 : designCount >= 2 ? 50 : 30;

    /// <summary>CUgcMarketProduct::IsMusicType (ugcdef.cpp:2195): the category m_n30 is in 400..499.</summary>
    public static bool IsMusicType(MeratUgcProduct u) => u.CategoryId >= 400 && u.CategoryId <= 499;

    /// <summary>AddProduct (@0x140d55620): only a ugc product (kind 1) is held; true when its key was not held before.</summary>
    public bool Add(MeratProduct p)
    {
        if (p == null || p.Kind != 1) return false;
        bool added = !products.ContainsKey(p.Key);
        products[p.Key] = p;
        return added;
    }

    readonly HashSet<long> bookMarks = new();

    /// <summary>GetBookMarkCount (@0x140d56e40): the held bookmarks (m_bookMarks).</summary>
    public int BookMarkCount => bookMarks.Count;
    public bool HasBookMark(long id) => bookMarks.Contains(id);

    /// <summary>AddBookMark (@0x140d56b40, meratmarketman.cpp:1002): none past 16 (0x10), none twice.</summary>
    void AddBookMark(long id)
    {
        if (bookMarks.Count >= BookMarkCap) return;
        bookMarks.Add(id);
    }

    /// <summary>The bookmark cap of AddBookMark and the market's onClickBookMark (0x10).</summary>
    public const int BookMarkCap = 16;

    /// <summary>~CMeratMarketMan (meratmarketman.cpp:322-333): everything held; see the class text for when the client runs it.</summary>
    public void Clear()
    {
        products.Clear(); bookMarks.Clear(); SalesTotal = 0;
        adProducts.Clear(); AdFlags = 0; SellerState = 0;
        ClearLists();
    }

    readonly List<MeratProduct> adProducts = new();

    /// <summary>m_270: the premium products of the last 0x67 answer (AddAdProduct; OnAdProducts skips a ugc product).</summary>
    public IReadOnlyList<MeratProduct> AdProducts => adProducts;
    /// <summary>m_nFlags: the bits of the 0x67 requests not answered yet (1 the ad push dialog, 2 the market's limited tab).</summary>
    public int AdFlags { get; private set; }
    /// <summary>OnAdProducts with the flags of its requests, before ClearFlags: the market refreshes its limited tab on flag 2
    /// (meratmarketman.cpp:2158-2161).</summary>
    public event Action<int> AdProductsArrived;

    /// <summary>SendMeretMarketMode103 (@0x140d543c0, meratmarketman.cpp:420): the 0x67 request; the held ads are dropped
    /// (ClearAdProducts @0x140d59ce0) and the flag marked.</summary>
    public MeretMarketModeRequest RequestAds(int flag)
    {
        adProducts.Clear();
        AdFlags |= flag;
        return new MeretMarketModeRequest(0x67);
    }

    /// <summary>m_nSellerState: 1 while a seller's sales are settled (FUN_140d54ac0, meratmarketman.cpp:545), else 0.</summary>
    public int SellerState { get; private set; }

    /// <summary>SetSellerState (@0x140d566f0, meratmarketman.cpp:955): true when the state changed (the open market's
    /// SetCollectState then).</summary>
    public bool SetSellerState(int state)
    {
        bool changed = SellerState != state;
        SellerState = state;
        return changed;
    }

    /// <summary>One MeretMarket answer; the modes of other lists change nothing.</summary>
    public void Apply(MeretMarketBrowse m)
    {
        if (m == null) return;
        switch (m.Mode)
        {
            case 0x0b:
                products.Clear();
                SalesTotal = m.SalesTotal;
                foreach (var p in m.Products) Add(p);
                break;
            case 0x0d:
                if (m.Products.Count > 0 && Add(m.Products[0])) Registered?.Invoke(m.Products[0]);
                break;
            case 0x0e:
                if (Find(m.Key) is { Ugc: { } u } gone && u.Uid == m.Uid) { products.Remove(m.Key); Removed?.Invoke(gone); }
                break;
            case 0x12: case 0x13:
                if (m.Products.Count > 0 && m.Products[0] is { Ugc: { } read } np && Find(np.Key) is { } held)
                {
                    held.Ugc = read;
                    Updated?.Invoke(held);
                }
                break;
            case 0x65:                                       // OnMainPageProducts (meratmarketman.cpp:2043-2128)
                if (m.Page <= 2)
                {
                    ClearLists();                            // ReadHomePage / ReadCategoryPage
                    if (m.Page == 0 && m.HomeGroups != null)
                        foreach (var g in m.HomeGroups) if (g != null) foreach (var p in g) if (p != null) premium.Add(p);
                    foreach (var p in m.Products) if (p != null) premium.Add(p);
                }
                ListsArrived?.Invoke(m.Page);
                break;
            case 0x66:                                       // OnUgcProductsPacket (meratmarketman.cpp:2182-2209)
                ClearLists();
                foreach (var p in m.Products)
                    if (p?.Ugc is { } hu) { if (hu.HomeCategory == 1) premium.Add(p); else if (hu.HomeCategory == 2) second.Add(p); }
                ListsArrived?.Invoke(3);
                break;
            case 0x16:                                       // OnBookMarkList (@0x140d5da10): ClearBookMarks, then each read
                bookMarks.Clear();
                if (m.BookMarks != null) foreach (var b in m.BookMarks) AddBookMark(b.Id);
                break;
            case 0x17:                                       // OnBookMarkAdded (@0x140d5dba0): a held id changes nothing
                if (m.BookMarks is { Count: > 0 } added) AddBookMark(added[0].Id);
                break;
            case 0x18:                                       // OnBookMarkRemoved (@0x140d5dcf0)
                bookMarks.Remove(m.Id);
                break;
            case 0x1a:                                       // OnSaleNoticeTimes (meratmarketman.cpp:2454-2466)
                SalesTotal = m.SalesTotal;
                foreach (var p in products.Values) if (p?.Ugc is { } saleUgc) saleUgc.Time88 = m.SaleEnd;
                break;
            case 0x67:                                       // OnAdProducts (meratmarketman.cpp:2129-2181)
                adProducts.Clear();
                foreach (var p in m.Products) if (p is { Kind: not 1 }) adProducts.Add(p);
                AdProductsArrived?.Invoke(AdFlags);
                AdFlags = 0;
                break;
            case 0x15:
                if (Find(m.Key) is { Ugc: { } s } changed)
                {
                    s.State = m.State;
                    s.SellKind = m.SaleKind;
                    s.SaleEnd = m.Time;
                    StateChanged?.Invoke(changed);
                }
                break;
        }
    }
}
