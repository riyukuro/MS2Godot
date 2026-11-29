using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

// The meso market (mesos sold for the meso market token): RecvOp::MesoMarket 0x99, which networkservice.cpp:691 hands to
// CMesoMarketMan::OnMesoMarket (client/ms2/mesomarketproductcli.cpp:203), and SendOp::MesoMarket 0x81, built by
// CMesoMarketMan::SendMesoMarket (:192) and the meso pages (uiblackmarketpagemeso.cpp:280, :405, :615, :631). The layout of
// one product is CMesoMarketProduct::Read (guess/mesomarketproduct.cpp:55).

/// <summary>
/// One product, CMesoMarketProduct::Read (@0x1406aed20): i64 the listing id (m_n18, the key of both maps), i64 the mesos sold
/// (m_n20), i64 the price in tokens (m_n28), i64 the listing time (m_30), i64 the end of the sale (m_40), bool own (m_b50: the
/// market rows mark the reader's own listings).
/// </summary>
public sealed class MesoMarketProduct {
    public long Id, Meso, Price, CreateTime, ExpireTime;
    public bool Own;

    public static MesoMarketProduct Read(ByteReader r) => new() {
        Id = r.ReadLong(), Meso = r.ReadLong(), Price = r.ReadLong(), CreateTime = r.ReadLong(), ExpireTime = r.ReadLong(),
        Own = r.ReadBool(),
    };

    /// <summary>CMesoMarketProductCli::IsExpired (@0x140d6d900): the server time is at or after the end of the sale.</summary>
    public bool IsExpired(long serverTime) => serverTime >= ExpireTime;

    /// <summary>
    /// CMesoMarketProduct::GetUnitPrice (@0x1406aebe0): the price over the mesos in base units, m_n28 / (m_n20 / base). The
    /// row filler (FillCommonRow @0x140d6db30) divides only when the mesos are above the base and keeps the price otherwise;
    /// <see cref="RowUnitPrice"/> is that one. Integer division, as both; 0 when the base or the units are 0 (the client
    /// would fault).
    /// </summary>
    public long UnitPrice(long basePrice) {
        long units = basePrice == 0 ? 0 : Meso / basePrice;
        return units == 0 ? 0 : Price / units;
    }

    /// <summary>FillCommonRow's unit price (@0x140d6db30): the price, divided by mesos / base when the mesos are above the
    /// base.</summary>
    public long RowUnitPrice(long basePrice) => basePrice > 0 && Meso > basePrice ? Price / (Meso / basePrice) : Price;
}

/// <summary>
/// The market's limits, Unk_MesoLimits::Read (@0x140d6dfc0, mesomarketproductcli.cpp:145): f32 the tax rate (m_fRateA), f32
/// the price range rate (m_fRateB), i64 the market price in tokens of one MesoMarketBasePrice of mesos (m_nBase; the server
/// sends its recent average), then i32 each: the own listing limit (m_n18), the daily register limit (m_n1C), the monthly
/// buy limit (m_n20), the sale days (m_n24), the search page size (m_n28), the lowest and the highest price in tokens
/// (m_nMin, m_nMax). The pages read them: the register page's notice (uiblackmarketpagemeso.cpp:757-768: sale days, tax,
/// daily limit) and counts (:721, :774), the search page's text (:354: monthly limit, page size; :366), the buy price
/// field's cap (:599, the highest price).
/// </summary>
public sealed record MesoMarketLimits(float TaxRate, float RangeRate, long MarketPrice, int OwnLimit, int DailyRegisterLimit,
                                      int MonthlyBuyLimit, int SaleDays, int PageSize, int MinPrice, int MaxPrice) {
    public static MesoMarketLimits Read(ByteReader r) => new(r.ReadFloat(), r.ReadFloat(), r.ReadLong(), r.ReadInt(), r.ReadInt(),
        r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadInt());

    /// <summary>FUN_140d6e1f0 (@0x140d6e1f0): the tax rate × 100f.</summary>
    public float TaxPercent => TaxRate * 100.0f;
    /// <summary>FUN_140d6e210 (@0x140d6e210): the range rate × 100f.</summary>
    public float RangePercent => RangeRate * 100.0f;
}

/// <summary>
/// MesoMarket (0x99), CMesoMarketMan::OnMesoMarket (@0x140d6e490, mesomarketproductcli.cpp:203): u8 mode, then per mode. The
/// client ignores modes 3 and 9 up (<see cref="Other"/>) and reads no tail.
/// </summary>
public abstract record MesoMarketMessage {
    /// <summary>Mode 0, OnMesoMarketResult (@0x140d6eb90): i32 result code, shown by ShowResultMessage.</summary>
    public sealed record Result(int Code) : MesoMarketMessage;
    /// <summary>Mode 1, OnMesoMarketLimits (@0x140d6ebe0): the limits.</summary>
    public sealed record Limits(MesoMarketLimits Values) : MesoMarketMessage;
    /// <summary>Mode 2, OnMesoMarketCounts (@0x140d6ec20): i32 registered today (m_nOwn), i32 bought this month (m_nBuy).</summary>
    public sealed record Counts(int RegisteredToday, int BoughtThisMonth) : MesoMarketMessage;
    /// <summary>Mode 4, OnMesoMarketOwnList (@0x140d6eca0) with ReadProductMap (@0x140d701a0): i32 n, then n × (i64 key,
    /// product); the whole own map, each product kept under its key.</summary>
    public sealed record OwnList(IReadOnlyList<(long Key, MesoMarketProduct Product)> Products) : MesoMarketMessage;
    /// <summary>Mode 5, OnMesoMarketRegistered (@0x140d6ecf0): a product (added to the own map under its id), i32 registered
    /// today.</summary>
    public sealed record Registered(MesoMarketProduct Product, int RegisteredToday) : MesoMarketMessage;
    /// <summary>Mode 6, OnMesoMarketOwnRemoved (@0x140d6ee00): i32 result code, i64 listing id.</summary>
    public sealed record OwnRemoved(int Code, long Id) : MesoMarketMessage;
    /// <summary>Mode 7, OnMesoMarketMarketList (@0x140d6eec0) with ReadProductArray (@0x140d70240): i32 n × product, the
    /// search result in the server's order.</summary>
    public sealed record MarketList(IReadOnlyList<MesoMarketProduct> Products) : MesoMarketMessage;
    /// <summary>Mode 8, OnBuyResult (@0x140d6efb0): i32 result code, i64 listing id, i32 bought this month.</summary>
    public sealed record BuyResult(int Code, long Id, int BoughtThisMonth) : MesoMarketMessage;
    public sealed record Other : MesoMarketMessage;

    public byte Mode { get; init; }

    public static MesoMarketMessage Read(ByteReader r) => Read(r, ProtocolProfile.Kms2525);

    public static MesoMarketMessage Read(ByteReader r, ProtocolProfile profile) {
        byte mode = r.ReadByte();
        MesoMarketMessage m = mode switch {
            0 => new Result(r.ReadInt()),
            1 => new Limits(MesoMarketLimits.Read(r)),
            2 => new Counts(r.ReadInt(), r.ReadInt()),
            4 => new OwnList(ReadMap(r)),
            5 => new Registered(MesoMarketProduct.Read(r), r.ReadInt()),
            6 => new OwnRemoved(r.ReadInt(), r.ReadLong()),
            7 => new MarketList(ReadArray(r)),
            8 => new BuyResult(r.ReadInt(), r.ReadLong(), r.ReadInt()),
            _ => new Other(),
        };
        return m with { Mode = mode };
    }

    // The counts are read as an unsigned i32 (ReadProductMap / ReadProductArray: unsigned nCount); a count past the bytes
    // there runs off the packet, here the reader throws.
    static List<(long, MesoMarketProduct)> ReadMap(ByteReader r) {
        uint n = (uint)r.ReadInt();
        var list = new List<(long, MesoMarketProduct)>();
        for (uint i = 0; i < n; i++) { long key = r.ReadLong(); list.Add((key, MesoMarketProduct.Read(r))); }
        return list;
    }

    static List<MesoMarketProduct> ReadArray(ByteReader r) {
        uint n = (uint)r.ReadInt();
        var list = new List<MesoMarketProduct>();
        for (uint i = 0; i < n; i++) list.Add(MesoMarketProduct.Read(r));
        return list;
    }
}

/// <summary>CMesoMarketMan::SendMesoMarket (@0x140d6e400, mesomarketproductcli.cpp:192): ask for the limits, counts and own
/// listings (u8 3). The black market dialog sends it when it opens (UIBlackMarketDialog::vfunc_65, uiblackmarketdialog.cpp:126).</summary>
public sealed record MesoMarketLoadRequest : IOutPacket {
    public Outbound Op => Outbound.MesoMarket;
    public void Write(ByteWriter w) => w.WriteByte(3);
}

/// <summary>SendMesoMarketMode5 (@0x140f1cac0, uiblackmarketpagemeso.cpp:615): register a listing (u8 5, i64 mesos, i64 the
/// total price in tokens), the terms box's yes answer after CanRegister (:570). A money send.</summary>
public sealed record MesoMarketRegisterRequest(long Meso, long Price) : IOutPacket {
    public Outbound Op => Outbound.MesoMarket;
    public void Write(ByteWriter w) { w.WriteByte(5); w.WriteLong(Meso); w.WriteLong(Price); }
}

/// <summary>SendMesoMarketMode6 (@0x140f1cb70, uiblackmarketpagemeso.cpp:631): cancel an own listing (u8 6, i64 listing id).</summary>
public sealed record MesoMarketCancelRequest(long Id) : IOutPacket {
    public Outbound Op => Outbound.MesoMarket;
    public void Write(ByteWriter w) { w.WriteByte(6); w.WriteLong(Id); }
}

/// <summary>SendMesoMarketMode7 (@0x140f1ad40, uiblackmarketpagemeso.cpp:405): search (u8 7, i64 the lowest and i64 the
/// highest mesos amount). The page's show and reset send MesoMarketProductUnit's first amount as both (:153, :254); the
/// search button sends its two dropdowns' amounts, and nothing when the first is 0 or above the second (:263).</summary>
public sealed record MesoMarketSearchRequest(long MinMeso, long MaxMeso) : IOutPacket {
    public Outbound Op => Outbound.MesoMarket;
    public void Write(ByteWriter w) { w.WriteByte(7); w.WriteLong(MinMeso); w.WriteLong(MaxMeso); }
}

/// <summary>SendMesoMarketMode8 (@0x140f19ef0, uiblackmarketpagemeso.cpp:280): buy (u8 8, i64 listing id), the yes answer of
/// the buy box after CanBuy (:167). A money send.</summary>
public sealed record MesoMarketBuyRequest(long Id) : IOutPacket {
    public Outbound Op => Outbound.MesoMarket;
    public void Write(ByteWriter w) { w.WriteByte(8); w.WriteLong(Id); }
}
