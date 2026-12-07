using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound WeddingBillboard (RecvOp 0x12A): the raw handler UIWeddingBillboardDialog registers while it is open (FUN_140fc3300, uiweddingbillboarddialog.cpp)
/// reads a u8 type; type 4 clears the list and reads an i32 count and per entry an i64 wedding sn and a WeddingHallTicket (<see cref="WeddingHallTicket.Read"/>).
/// Other types are not acted on. The GMS2 profile maps this op to 0x12C (the upstream server's SendOp, KMS 0x12A + 2 inside the confirmed
/// +2 band; Gms2Opcodes), a by-model number not checked against a GMS2 client reader.
/// </summary>
public abstract record WeddingBillboardMessage
{
    /// <summary>Type 4: the listed halls, in packet order (the dialog sorts them itself).</summary>
    public sealed record List(IReadOnlyList<WeddingBillboardEntry> Entries) : WeddingBillboardMessage;
    /// <summary>A type the client's handler does not act on.</summary>
    public sealed record Other(byte Type) : WeddingBillboardMessage;

    public static WeddingBillboardMessage Read(ByteReader r)
    {
        byte type = r.ReadByte();
        if (type != 4) return new Other(type);
        int count = r.ReadInt();
        if (count < 0 || count > r.Available / 32) throw new InvalidDataException($"WeddingBillboard count {count} with {r.Available} bytes left");
        var list = new List<WeddingBillboardEntry>(count);
        for (int i = 0; i < count; i++) list.Add(new WeddingBillboardEntry(r.ReadLong(), WeddingHallTicket.Read(r)));
        r.ExpectEnd("WeddingBillboard");
        return new List(list);
    }
}

/// <summary>One billboard row: the wedding sn (the attend button's argument) and the hall ticket.</summary>
public readonly record struct WeddingBillboardEntry(long WeddingSn, WeddingHallTicket Ticket);

/// <summary>SendOp::WeddingBillboard (0xBB; GMS2 0xBD) type 4 (OnLoadComplete and the refresh button): ask for the list; the i32 is always 0.</summary>
public sealed record WeddingBillboardRequest : IOutPacket
{
    public Outbound Op => Outbound.WeddingBillboard;
    public void Write(ByteWriter w) { w.WriteByte(4); w.WriteInt(0); }
}
