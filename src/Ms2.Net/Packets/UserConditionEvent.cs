using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// UserConditionEvent (RecvOp 0xBD, GMS2 0xBF; commonfiles/opcodes.h:196): scenestategame.cpp:1783 hands it to the system mail notify
/// dialog (class 0x4edc, kept by the UI service even while closed), UISystemMailNotifyDialog::FUN_1412a53e0 (@0x1412a53e0,
/// uisystemmailnotifydialog.cpp:324): u8 mode; mode 0 (the pending event at login) and mode 1 (an event met now) read an i32 event
/// id. Another mode reads nothing; the handler returns with the body unread (:349), so such a body is left unread here too.
/// </summary>
public sealed record UserConditionEventPacket(byte Mode, int Id)
{
    public static UserConditionEventPacket Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        if (mode is not (0 or 1)) return new UserConditionEventPacket(mode, 0);
        var p = new UserConditionEventPacket(mode, r.ReadInt());
        r.ExpectEnd("UserConditionEvent");
        return p;
    }
}
