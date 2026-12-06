using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound Payback (RecvOp 0x12D, no GMS2 row): PaybackManagerClient::OnPaybackPacket (@0x140a8afb0, paybackmanagerclient.cpp:114), read
/// only while feature 0x109 is on. u8 kind: 0 the player's status, FUN_1407a9710 (packetserializers.cpp:1065): i32 level (the payback
/// level) and i32 merat (read as an unsigned); 1 the product list: i32 count, each a CMeratMarketProduct (u8 kind, the key, the premium
/// or the ugc product); any other kind reads nothing.
/// </summary>
public abstract record PaybackMessage(byte Kind)
{
    public const byte Status = 0, Products = 1;

    public static PaybackMessage Read(ByteReader r)
    {
        byte kind = r.ReadByte();
        switch (kind)
        {
            case Status:
                return new PaybackStatus(r.ReadInt(), (uint)r.ReadInt());
            case Products:
                int count = r.ReadInt();
                var list = new List<MeratProduct>();
                for (int i = 0; i < count; i++) list.Add(MeratProduct.Read(r, false));
                return new PaybackProducts(list);
            default:
                return new PaybackOther(kind);
        }
    }
}

/// <summary>Kind 0: m_nLevel and m_nMerat of the manager.</summary>
public sealed record PaybackStatus(int Level, uint Merat) : PaybackMessage(Status);

/// <summary>Kind 1: the product list replaces the manager's (sorted by start date, FUN_140a8c0c0, a stable-in-effect std::sort).</summary>
public sealed record PaybackProducts(List<MeratProduct> List) : PaybackMessage(Products);

/// <summary>A kind the client does not handle.</summary>
public sealed record PaybackOther(byte Other) : PaybackMessage(Other);
