using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound BirthdayCard (RecvOp 0x111; GMS2 0x113): CSceneStateGame::OnBirthdayCard (@0x14173c7a0, scenestategame.cpp:6683) reads a u8 mode and
/// acts on mode 1 only: i32 object id, i64 birthday value; the player found by that id (FindPCById) takes the value (PC::FUN_141660000 stores
/// it at +0x11e8). Any other mode reads nothing more.
/// </summary>
public abstract record BirthdayCardMessage
{
    /// <summary>Mode 1: a player's birthday value (a time stamp, 0 when none is set).</summary>
    public sealed record Set(int ObjectId, long Birthday) : BirthdayCardMessage;
    /// <summary>A mode the client's handler does not act on.</summary>
    public sealed record Other(byte Mode) : BirthdayCardMessage;

    public static BirthdayCardMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        if (mode != 1) return new Other(mode);
        var m = new Set(r.ReadInt(), r.ReadLong());
        r.ExpectEnd("BirthdayCard");
        return m;
    }
}

/// <summary>SendOp::BirthdayCard (0xA6; GMS2 0xA7) mode 0 (UIBirthdayCardDialog::SendBirthdayCard @0x140bb9900): the card loaded, the server answers with the birthday.</summary>
public sealed record BirthdayCardRequest : IOutPacket
{
    public Outbound Op => Outbound.BirthdayCard;
    public void Write(ByteWriter w) => w.WriteByte(0);
}
