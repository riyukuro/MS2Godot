using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound SuperWorldChat (RecvOp 0x112; GMS2 0x114): CNetworkService::FUN_14153f8c0 (@0x14153f8c0, networkservice.cpp:1204) reads a u8 kind
/// and an i32 object id; kind 0 then reads an i32 item id (the player's selected super chat item, PC::FUN_141663a00), kind 1 clears it.
/// Any other kind reads nothing more (the client's switch has no other case).
/// </summary>
public abstract record SuperWorldChatMessage(int ObjectId)
{
    /// <summary>Kind 0: the player's super chat item is this item id.</summary>
    public sealed record Select(int ObjectId, int ItemId) : SuperWorldChatMessage(ObjectId);
    /// <summary>Kind 1: the player has no super chat item.</summary>
    public sealed record Deselect(int ObjectId) : SuperWorldChatMessage(ObjectId);
    /// <summary>A kind the client's switch does not take; the body after the object id is not read.</summary>
    public sealed record Other(byte Kind, int ObjectId) : SuperWorldChatMessage(ObjectId);

    /// <summary>The item id the player holds after this packet (FUN_141663a00's value); null for a kind that sets nothing.</summary>
    public int? ItemAfter => this switch { Select s => s.ItemId, Deselect => 0, _ => null };

    public static SuperWorldChatMessage Read(ByteReader r)
    {
        byte kind = r.ReadByte();
        int id = r.ReadInt();
        SuperWorldChatMessage m;
        switch (kind)
        {
            case 0: m = new Select(id, r.ReadInt()); break;
            case 1: m = new Deselect(id); break;
            default: return new Other(kind, id);
        }
        r.ExpectEnd("SuperWorldChat");
        return m;
    }
}

/// <summary>
/// SendOp::SuperWorldChat (0xA7; GMS2 0xA8): UISelectSuperWorldChatDialog's OK (@0x140e8c790) and close button (@0x140e8c8e0)
/// (uisidepopuptalk_2.cpp:139-187) and CUserCommandCli::SendSuperWorldChat (@0x14136d0a0, usercommandcli.cpp:2059). Select writes u8 0 and the
/// i32 item id; deselect writes u8 1.
/// </summary>
public sealed record SuperWorldChatRequest(bool Deselect, int ItemId) : IOutPacket
{
    public Outbound Op => Outbound.SuperWorldChat;
    public static SuperWorldChatRequest Select(int itemId) => new(false, itemId);
    public static SuperWorldChatRequest Clear() => new(true, 0);
    public void Write(ByteWriter w)
    {
        if (Deselect) { w.WriteByte(1); return; }
        w.WriteByte(0);
        w.WriteInt(ItemId);
    }
}
