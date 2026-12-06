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
/// </list>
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

    public void Clear() { products.Clear(); bookMarks.Clear(); SalesTotal = 0; }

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
                if (Find(m.Key) is { Ugc: { } u } && u.Uid == m.Uid) products.Remove(m.Key);
                break;
            case 0x12: case 0x13:
                if (m.Products.Count > 0 && m.Products[0] is { Ugc: { } read } np && Find(np.Key) is { } held) held.Ugc = read;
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
