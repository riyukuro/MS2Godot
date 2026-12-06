// The gamble dialog's packets (client/ms2/uigambledialog.cpp, uitalkcinematic.cpp:1146).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>SendOp::Gamble: the talk action StartGambleDialog (UITalkManager::FUN_141b1eb90, uitalkcinematic.cpp:1146-1149) sends
/// u8 0; the server answers with the reward items and <see cref="GambleMessage"/>.</summary>
public sealed record GambleRequest(byte Mode) : IOutPacket {
    public Outbound Op => Outbound.Gamble;
    public void Write(ByteWriter w) => w.WriteByte(Mode);
}

/// <summary>RecvOp::Gamble (UIGambleDialog::vfunc_79, uigambledialog.cpp): u8 result. 1 destroys the old binds, binds the talk's reward
/// items to the movie and starts the box animation.</summary>
public sealed record GambleMessage(byte Result) {
    public const byte Open = 1;
    public static GambleMessage Read(ByteReader r) => new(r.ReadByte());
}
