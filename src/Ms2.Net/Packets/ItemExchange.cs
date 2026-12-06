// Layouts from the restored client: UIItemExchangeScrollDialog::vfunc_79 (@0x140f51360, RecvOp ItemExchange), its readers
// FUN_140f52ca0 and CIngredientContainer::Read (commonstruct_wa.cpp:255), and the window's sends SendItemExchangeScrollMode1
// (@0x140f53950, FUN_140202470 unit_1401f9eb0_packetpayloadserializers.cpp:2075), ItemExchangeSlot::vfunc_18
// (itemexchangeslot.cpp:85-100) and the debug fills FUN_140f55b90 / FUN_140f55c50 (FUN_140202580)
// (uiitemexchangescrolldialog.cpp).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>CIngredientInfo as the packet carries it: m_a (the item id), m_b (the item tag, 0 for none), m_c (the count).</summary>
public readonly record struct ExchangeIngredient(int ItemId, int Tag, int Count);

/// <summary>
/// Inbound ItemExchange (vfunc_79 @0x140f51360): u8 kind, then
/// 0 (an upgrade target set, FUN_140f52ca0): i64 the scroll, i64 the target, the ingredients (u8 n x i32 id, i32 tag, i32 count);
/// 2 (FUN_140f55670): u16 the result (0 the exchange done: the window closes; else the error notice);
/// 3 (UpdateIngredientCounts @0x140f53300): nothing more (the window counts the held ingredients again).
/// </summary>
public sealed record ItemExchangePacket(byte Kind) {
    public long ScrollUid { get; init; }
    public long TargetUid { get; init; }
    public IReadOnlyList<ExchangeIngredient> Ingredients { get; init; } = Array.Empty<ExchangeIngredient>();
    public int Result { get; init; }

    public static ItemExchangePacket Read(ByteReader r) {
        byte kind = r.ReadByte();
        var p = new ItemExchangePacket(kind);
        switch (kind) {
            case 0: {
                long scroll = r.ReadLong(), target = r.ReadLong();
                int n = r.ReadByte();
                var list = new List<ExchangeIngredient>(n);
                for (int i = 0; i < n; i++) list.Add(new ExchangeIngredient(r.ReadInt(), r.ReadInt(), r.ReadInt()));
                return p with { ScrollUid = scroll, TargetUid = target, Ingredients = list };
            }
            case 2: return p with { Result = (ushort)r.ReadShort() };
            default: return p;
        }
    }
}

/// <summary>Outbound ItemExchangeScroll, ItemExchangeSlot::vfunc_18 (an item dropped on the upgrade slot): u8 0, i64 the
/// scroll (the slot's m_nTarget), i64 the dropped item.</summary>
public sealed record ItemExchangeTargetRequest(long ScrollUid, long ItemUid) : IOutPacket {
    public Outbound Op => Outbound.ItemExchangeScroll;
    public void Write(ByteWriter w) {
        w.WriteByte(0);
        w.WriteLong(ScrollUid);
        w.WriteLong(ItemUid);
    }
}

/// <summary>Outbound ItemExchangeScroll, SendItemExchangeScrollMode1 (@0x140f53950): u8 1, i64 the scroll, i64 the target
/// (m_uidTarget, 0 before an upgrade target), i32 the make count (ExchangeRequest, FUN_140202470).</summary>
public sealed record ItemExchangeScrollRequest(long ScrollUid, long TargetUid, int Count) : IOutPacket {
    public Outbound Op => Outbound.ItemExchangeScroll;
    public void Write(ByteWriter w) {
        w.WriteByte(1);
        w.WriteLong(ScrollUid);
        w.WriteLong(TargetUid);
        w.WriteInt(Count);
    }
}

/// <summary>Outbound ItemExchangeScroll, the debug fills FUN_140f55b90 (count 0, m_debugAddMax) and FUN_140f55c50 (count 10,
/// m_debugAdd10): u8 3, i64 the scroll, i64 the target, i32 the count (ForceFillIngredient, FUN_140202580).</summary>
public sealed record ItemExchangeFillRequest(long ScrollUid, long TargetUid, int Count) : IOutPacket {
    public Outbound Op => Outbound.ItemExchangeScroll;
    public void Write(ByteWriter w) {
        w.WriteByte(3);
        w.WriteLong(ScrollUid);
        w.WriteLong(TargetUid);
        w.WriteInt(Count);
    }
}
