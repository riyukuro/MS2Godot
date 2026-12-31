using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Extended;

/// <summary>
/// The trophy send of an extended server that takes many rewards at once: the trophy op (<see cref="Outbound.Achieve"/>), u8 100, i32 how
/// many (at most <see cref="Most"/>), then each trophy's i32 id. A stock server knows no command 100, so only the extended profile may send it:
/// <see cref="SentOn"/> is false for every other, and the channel then sends nothing.
/// </summary>
public sealed record TrophyClaimAll(int[] Ids) : IProfileOutPacket
{
    public const byte Command = 100;
    public const int Most = 4096;
    /// <summary>The server takes one of these at most every this many milliseconds.</summary>
    public const long GapMs = 500;

    public Outbound Op => Outbound.Achieve;
    public bool SentOn(ProtocolProfile profile) => ExtendedWire.OwnPackets(profile) && Ids.Length is > 0 and <= Most;
    public void Write(ByteWriter w, ProtocolProfile profile) => Write(w);
    public void Write(ByteWriter w)
    {
        w.WriteByte(Command);
        w.WriteInt(Ids.Length);
        foreach (int id in Ids) w.WriteInt(id);
    }
}
