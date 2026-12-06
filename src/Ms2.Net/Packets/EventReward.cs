// The EventReward send (SendOp::EventReward 0x97) as UICommunityDialog's OnVIPGMClick (client/ms2/uibuddyeventlistener.cpp,
// vfunc_28 @0x1418d3d70) writes it.
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>EventReward: u8 mode, u8 value. OnVIPGMClick sends mode 5, value 1; what the server does with it is
/// STILL-OPEN.</summary>
public sealed record EventRewardRequest(byte Mode, byte Value) : IOutPacket {
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) { w.WriteByte(Mode); w.WriteByte(Value); }
}

/// <summary>SendOp::EventReward from the event item box dialog's request button (UIItemEventOpenBoxDialog::SendEventReward
/// @0x140e48600, uiitemeventopenboxdialog.cpp:226): u8 2 and nothing else.</summary>
public sealed record EventRewardBoxRequest() : IOutPacket {
    public const byte Mode = 2;
    public Outbound Op => Outbound.EventReward;
    public void Write(ByteWriter w) => w.WriteByte(Mode);
}

/// <summary>RecvOp::EventReward (UIItemEventOpenBoxDialog::FUN_140e47f10 @0x140e47f10, :120-): u8 result; result 2 carries a bool
/// (false shows the failure notice) and closes the dialog. Other results are not read.</summary>
public sealed record EventRewardMessage(byte Result, bool Ok) {
    public static EventRewardMessage Read(ByteReader r)
    {
        byte result = r.ReadByte();
        return new(result, result == 2 && r.ReadBool());
    }
}
