using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// The couple dance microgame state's fields after a state 69 (0x45) sync record: StateMicroGameCoupleDanceData::vfunc_1
/// (@0x1417c1890, state.cpp:2217-2225) and vfunc_2 (@0x1417c1910, :2228-2236): i32 partner actor id (m_n18), bool good
/// (m_b1c), unicode action name (m_str).
/// </summary>
public readonly record struct CoupleDanceSyncTail(int Partner, bool Good, string Action)
{
    /// <summary>The record's tail bytes.</summary>
    public byte[] ToBytes()
    {
        var w = new ByteWriter();
        w.WriteInt(Partner);
        w.WriteBool(Good);
        w.WriteUnicodeString(Action ?? "");
        return w.Buffer.AsSpan(0, w.Length).ToArray();
    }

    /// <summary>The fields of a state 69 (0x45) tail; false when the tail is too short.</summary>
    public static bool TryRead(byte[] tail, out CoupleDanceSyncTail t)
    {
        t = default;
        if (tail == null || tail.Length < 4 + 1 + 2) return false;
        var r = new ByteReader(tail);
        int partner = r.ReadInt();
        bool good = r.ReadBool();
        int len = r.ReadShort();
        if (len < 0 || tail.Length - 7 < len * 2) return false;
        t = new CoupleDanceSyncTail(partner, good, len == 0 ? "" : System.Text.Encoding.Unicode.GetString(tail, 7, len * 2));
        return true;
    }
}
