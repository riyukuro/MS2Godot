using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// The rock paper scissors state's fields after a state 60 (0x3c) sync record: StateMicroGameRpsData::vfunc_1 (@0x1417c1590,
/// state.cpp:2171-2179) copies them into StateSyncObjectMicroGameRps (m_nB8, m_nBC, m_nC0, m_strC8) and vfunc_2 (@0x1417c1620)
/// reads them back on the other side. On the wire (the tail <see cref="StateSync"/> keeps raw): i32 the partner's object id,
/// s8 the played card (0 rock, 1 paper, 2 scissors, -1 none), s8 the mode (the round's result: 0 draw, 1 win, 2 lose, -1 none),
/// unicode the action (the emotion the PC plays).
/// </summary>
public readonly record struct RpsSyncTail(int Partner, sbyte Card, sbyte Mode, string Action)
{
    /// <summary>The record's tail bytes.</summary>
    public byte[] ToBytes()
    {
        var w = new ByteWriter();
        w.WriteInt(Partner);
        w.WriteByte((byte)Card);
        w.WriteByte((byte)Mode);
        w.WriteUnicodeString(Action ?? "");
        return w.Buffer.AsSpan(0, w.Length).ToArray();
    }

    /// <summary>The fields of a state 60 tail; false when the tail is too short.</summary>
    public static bool TryRead(byte[] tail, out RpsSyncTail t)
    {
        t = default;
        if (tail == null || tail.Length < 4 + 1 + 1 + 2) return false;
        var r = new ByteReader(tail);
        int partner = r.ReadInt();
        sbyte card = (sbyte)r.ReadByte(), mode = (sbyte)r.ReadByte();
        int len = r.ReadShort();
        if (len < 0 || tail.Length - 8 < len * 2) return false;
        t = new RpsSyncTail(partner, card, mode, len == 0 ? "" : System.Text.Encoding.Unicode.GetString(tail, 8, len * 2));
        return true;
    }
}
