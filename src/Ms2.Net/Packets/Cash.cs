// Inbound 0xAD Cash (GMS2 0xAF): CCashMarketMan::OnCash (@0x140b06020, cashinventorybag.cpp:304, networkservice.cpp:694).
// Outbound 0x6A Cash (GMS2 0x6B): CCashMarketMan::SendCashMode0..7 (cashinventorybag.cpp:332-415).
// Product wire formats: commonfiles/cashproductdata.cpp (@0x1401d4f40, @0x1401d5580, @0x1401d5840).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

public enum CashPacketKind
{
    Unknown,
    SaleList,
    Balance,
    BuyResult,
    GiftResult,
    RefundResult,
    InventoryPage,
    PickupResult,
    Error,
    Enabled,
}

/// <summary>CCashProductData::Read (@0x1401d4f40, cashproductdata.cpp:138).</summary>
public sealed record CashProductData(
    int ProductSn,
    string Name,
    int ItemId,
    byte ItemRank,
    long Price,
    long OriginalValue,
    byte SaleTag,
    byte CategoryA,
    byte CategoryB,
    int Slot,
    int Page,
    byte CanGift,
    byte CanRefund,
    long Timestamp,
    long SaleStart,
    long SaleEnd,
    byte LimitType,
    int LimitMax,
    int LimitBought)
{
    public static CashProductData Read(ByteReader r)
    {
        int sn = r.ReadInt();
        string name = r.ReadUnicodeString();
        int itemId = r.ReadInt();
        byte rank = r.ReadByte();
        long price = r.ReadLong();
        long val = r.ReadLong();
        byte saleTag = r.ReadByte();
        byte catA = r.ReadByte();
        byte catB = r.ReadByte();
        int slot = r.ReadInt();
        int page = r.ReadInt();
        byte canGift = r.ReadByte();
        byte canRefund = r.ReadByte();
        long ts = r.ReadLong();
        long start = r.ReadLong();
        long end = r.ReadLong();
        byte limitType = r.ReadByte();
        int limitMax = r.ReadInt();
        int limitBought = r.ReadInt();
        return new CashProductData(sn, name, itemId, rank, price, val, saleTag, catA, catB,
            slot, page, canGift, canRefund, ts, start, end, limitType, limitMax, limitBought);
    }
}

/// <summary>CCashSaleProduct::Read (@0x1401d5580, cashproductdata.cpp:198).</summary>
public sealed record CashSaleProduct(int Id, int SalePrice, CashProductData Data)
{
    public static CashSaleProduct Read(ByteReader r) => new(r.ReadInt(), r.ReadInt(), CashProductData.Read(r));
}

/// <summary>CCashInventoryProduct::Read (@0x1401d5840, cashproductdata.cpp:234).</summary>
public sealed record CashInventoryProduct(
    int SubId,
    int ProductId,
    int OrderId,
    int ItemCount,
    byte Flags,
    string SenderName,
    string GiftMessage,
    CashProductData Data)
{
    public static CashInventoryProduct Read(ByteReader r) => new(
        r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadByte(),
        r.ReadUnicodeString(), r.ReadUnicodeString(), CashProductData.Read(r));
}

/// <summary>
/// Inbound 0xAD / GMS2 0xAF (CCashMarketMan::OnCash, cashinventorybag.cpp:304).
/// STILL-OPEN: modes 0xC9/0xCA (CMarketBuyLimitHistory::Read) leave their body unread as Unknown.
/// </summary>
public sealed record CashPacket(
    CashPacketKind Kind,
    byte Mode,
    int ResultCode,
    int CashBalance,
    int Page,
    bool EnabledFlag,
    byte ErrorSub,
    string GiftTarget,
    IReadOnlyList<CashSaleProduct> SaleProducts,
    IReadOnlyList<CashInventoryProduct> InventoryProducts,
    IReadOnlyList<int> BoughtProductIds)
{
    static readonly IReadOnlyList<CashSaleProduct> NoSale = Array.Empty<CashSaleProduct>();
    static readonly IReadOnlyList<CashInventoryProduct> NoInv = Array.Empty<CashInventoryProduct>();
    static readonly IReadOnlyList<int> NoIds = Array.Empty<int>();

    public static CashPacket Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        switch (mode)
        {
            case 0:
            {
                int count = r.ReadInt();
                if (count < 0 || count > r.Available / 40)
                    throw new InvalidDataException($"Cash sale list count {count}");
                var list = new CashSaleProduct[count];
                for (int i = 0; i < count; i++) list[i] = CashSaleProduct.Read(r);
                r.ExpectEnd("Cash sale list");
                return new CashPacket(CashPacketKind.SaleList, mode, 1, 0, 0, false, 0, "", list, NoInv, NoIds);
            }
            case 1:
            {
                int code = r.ReadInt();
                int cash = r.ReadInt();
                r.ExpectEnd("Cash balance");
                return new CashPacket(CashPacketKind.Balance, mode, code, cash, 0, false, 0, "", NoSale, NoInv, NoIds);
            }
            case 2:
            {
                int code = r.ReadInt();
                var bought = NoIds;
                if (code == 1)
                {
                    _ = r.ReadInt();
                    int count = r.ReadInt();
                    if (count < 0 || count > r.Available / 4)
                        throw new InvalidDataException($"Cash buy result count {count}");
                    var ids = new int[count];
                    for (int i = 0; i < count; i++) ids[i] = r.ReadInt();
                    bought = ids;
                }
                r.ExpectEnd("Cash buy result");
                return new CashPacket(CashPacketKind.BuyResult, mode, code, 0, 0, false, 0, "", NoSale, NoInv, bought);
            }
            case 3:
            {
                int code = r.ReadInt();
                string target = r.ReadUnicodeString();
                r.ExpectEnd("Cash gift result");
                return new CashPacket(CashPacketKind.GiftResult, mode, code, 0, 0, false, 0, target, NoSale, NoInv, NoIds);
            }
            case 4:
            {
                int code = r.ReadInt();
                if (code == 1) { _ = r.ReadInt(); _ = r.ReadInt(); _ = r.ReadInt(); }
                r.ExpectEnd("Cash refund result");
                return new CashPacket(CashPacketKind.RefundResult, mode, code, 0, 0, false, 0, "", NoSale, NoInv, NoIds);
            }
            case 5:
            {
                int code = r.ReadInt();
                int page = 0;
                IReadOnlyList<CashInventoryProduct> inv = NoInv;
                if (code == 1)
                {
                    page = r.ReadInt();
                    int count = r.ReadInt();
                    if (count < 0 || count > r.Available / 40)
                        throw new InvalidDataException($"Cash inventory count {count}");
                    var arr = new CashInventoryProduct[count];
                    for (int i = 0; i < count; i++) arr[i] = CashInventoryProduct.Read(r);
                    inv = arr;
                }
                r.ExpectEnd("Cash inventory");
                return new CashPacket(CashPacketKind.InventoryPage, mode, code, 0, page, false, 0, "", NoSale, inv, NoIds);
            }
            case 7:
            {
                int code = r.ReadInt();
                if (code == 1) { _ = r.ReadInt(); _ = r.ReadInt(); _ = r.ReadInt(); _ = r.ReadInt(); }
                r.ExpectEnd("Cash pickup result");
                return new CashPacket(CashPacketKind.PickupResult, mode, code, 0, 0, false, 0, "", NoSale, NoInv, NoIds);
            }
            case 8:
            {
                byte sub = r.ReadByte();
                int res = r.ReadInt();
                r.ExpectEnd("Cash error");
                return new CashPacket(CashPacketKind.Error, mode, res, 0, 0, false, sub, "", NoSale, NoInv, NoIds);
            }
            case 9:
            {
                bool on = r.ReadByte() == 1;
                r.ExpectEnd("Cash enabled");
                return new CashPacket(CashPacketKind.Enabled, mode, 1, 0, 0, on, 0, "", NoSale, NoInv, NoIds);
            }
            default:
                return new CashPacket(CashPacketKind.Unknown, mode, 0, 0, 0, false, 0, "", NoSale, NoInv, NoIds);
        }
    }
}

/// <summary>
/// Outbound 0x6A / GMS2 0x6B (SendOp::Cash, CCashMarketMan::SendCashMode0..7, cashinventorybag.cpp:332-415):
/// 0 = request sale products; 1 = request balance; 2 = buy (i32, i32); 5 = request inventory page (i32 page);
/// 6 = (i32, i32); 7 = pickup (i32, i32, i32, u8).
/// </summary>
public sealed record CashRequest(byte Mode, int Arg0 = 0, int Arg1 = 0, int Arg2 = 0, byte Flag = 0,
    string Recipient = null, string Message = null) : IOutPacket
{
    public Outbound Op => Outbound.Cash;

    public static CashRequest SaleProducts() => new(0);
    public static CashRequest Balance() => new(1);
    public static CashRequest Buy(int productId, int count) => new(2, productId, count);
    /// <summary>Gift purchase, mode 3 (SendCashMode3 @0x140b062c0, cashinventorybag.cpp:358): product, count, recipient, message.</summary>
    public static CashRequest Gift(int productId, int count, string recipient, string message) =>
        new(3, productId, count, Recipient: recipient ?? "", Message: message ?? "");
    public static CashRequest InventoryPage(int page) => new(5, page);
    public static CashRequest Pickup(int serial, int subId, int count, byte flag) => new(7, serial, subId, count, flag);

    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode);
        switch (Mode)
        {
            case 2:
            case 6:
                w.WriteInt(Arg0);
                w.WriteInt(Arg1);
                break;
            case 3:
                w.WriteInt(Arg0);
                w.WriteInt(Arg1);
                w.WriteUnicodeString(Recipient ?? "");
                w.WriteUnicodeString(Message ?? "");
                break;
            case 5:
                w.WriteInt(Arg0);
                break;
            case 7:
                w.WriteInt(Arg0);
                w.WriteInt(Arg1);
                w.WriteInt(Arg2);
                w.WriteByte(Flag);
                break;
        }
    }
}
