using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound DarkStream (opcode 0xC5 on the KMS2 profile, 0xC7 on GMS2), CSceneStateGame::OnDarkStream (@0x141734ca0,
/// scenestategame.cpp:8120): u8 mode, then 0 = open the score dialog 0x4ee4 with score 0 (nothing more), 1 = set its score (i32),
/// 2 = close 0x4ee4, open the result dialog 0x4ee5 and read the result (UIDarkStreamResultDialog::ReadResultPacket @0x140f34ab0,
/// uidarkstreamresultdialog.cpp): five i32 and a byte-counted list of ItemEntity (<see cref="GuildStorageItem"/>). Another mode
/// reads nothing (the chain has no else). The client leaves the rest of a body unread, so there is no ExpectEnd.
/// </summary>
public sealed record DarkStreamPacket(byte Mode, int Score, DarkStreamResult Result)
{
    public const byte Open = 0, SetScore = 1, ShowResult = 2;

    public static DarkStreamPacket Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        switch (mode)
        {
            case SetScore:
                return new DarkStreamPacket(mode, r.ReadInt(), null);
            case ShowResult:
                return new DarkStreamPacket(mode, 0, DarkStreamResult.Read(r));
            default:
                return new DarkStreamPacket(mode, 0, null);
        }
    }
}

/// <summary>The five numbers (m_nValue0..4, the arguments of the movie's setResult) and the reward items of a dark stream result.</summary>
public sealed record DarkStreamResult(int Value0, int Value1, int Value2, int Value3, int Value4, IReadOnlyList<GuildStorageItem> Items)
{
    public static DarkStreamResult Read(ByteReader r)
    {
        int v0 = r.ReadInt(), v1 = r.ReadInt(), v2 = r.ReadInt(), v3 = r.ReadInt(), v4 = r.ReadInt();
        int n = r.ReadByte();
        var items = new List<GuildStorageItem>(n);
        for (int i = 0; i < n; i++) items.Add(GuildStorageItem.Read(r));
        return new DarkStreamResult(v0, v1, v2, v3, v4, items);
    }
}
