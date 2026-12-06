using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>One reward of the arcade result: ItemEntity::Read, i32 id, i16 rank, i32 count, 4 bools.</summary>
public sealed record ArcadeResultItem(int ItemId, short Rank, int Count, bool Flag0, bool Flag1, bool Flag2, bool Flag3);

/// <summary>One row of the arcade ranking list (mode 9): the arcade id and its best score.</summary>
public sealed record ArcadeScore(int ArcadeId, int Score);

/// <summary>
/// UIDarkStreamResultDialog::ReadResultPacket (@0x140f34ab0, uidarkstreamresultdialog.cpp:153): five i32 values, u8 count,
/// count x ItemEntity::Read.
/// </summary>
public sealed record ArcadeResult(int Value0, int Value1, int Value2, int Value3, int Value4, IReadOnlyList<ArcadeResultItem> Items)
{
    public static ArcadeResult Read(ByteReader r)
    {
        int v0 = r.ReadInt(), v1 = r.ReadInt(), v2 = r.ReadInt(), v3 = r.ReadInt(), v4 = r.ReadInt();
        int count = r.ReadByte();
        var items = new List<ArcadeResultItem>(count);
        for (int i = 0; i < count; i++)
            items.Add(new ArcadeResultItem(r.ReadInt(), r.ReadShort(), r.ReadInt(), r.ReadBool(), r.ReadBool(), r.ReadBool(), r.ReadBool()));
        return new ArcadeResult(v0, v1, v2, v3, v4, items);
    }
}

/// <summary>
/// Inbound PlayArcade (RecvOp 0xD8, commonfiles/opcodes.h; GMS2 0xDA), CNetworkService::OnPlayArcade (@0x141734e00,
/// scenestategame.cpp:8208): u8 mode, then per mode
/// 0 start: i32 the arcade type (the score dialog's place follows the type);
/// 1 score: i32 the score;
/// 2 result: <see cref="ArcadeResult"/>;
/// 5 lifebar init: i32 init, i32 life, i32 max life (UIArcadeLifeBar::OnLifePacket);
/// 6 lifebar: i32 life, i32 max life;
/// 8 text effect: u8 flag, flag 0 then i32 the consecutive win count (UIArcadeTextEffectDialog @0x140ba7fe0);
/// 9 ranking: i32 region, i32 count, count x (i32 arcade id, i32 score) (UIArcadeMainDialog @0x140ef7d30);
/// 12 score dialog: u8 align; 13 close the score dialog; 14 bool the player's input on.
/// Other modes read nothing.
/// </summary>
public sealed record PlayArcadeMessage(
    byte Mode, int Type, int Score, ArcadeResult Result, int Init, int Life, int MaxLife, byte Flag, int Count,
    int Region, IReadOnlyList<ArcadeScore> Scores, byte Align, bool On)
{
    public const byte Start = 0, ScoreUpdate = 1, ResultMode = 2, LifeInit = 5, LifeUpdate = 6, TextEffect = 8, Ranking = 9,
        ScoreDialog = 12, CloseScore = 13, Input = 14;

    public static PlayArcadeMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        var m = new PlayArcadeMessage(mode, 0, 0, null, 0, 0, 0, 0, 0, 0, null, 0, false);
        switch (mode)
        {
            case Start: return m with { Type = r.ReadInt() };
            case ScoreUpdate: return m with { Score = r.ReadInt() };
            case ResultMode: return m with { Result = ArcadeResult.Read(r) };
            case LifeInit: return m with { Init = r.ReadInt(), Life = r.ReadInt(), MaxLife = r.ReadInt() };
            case LifeUpdate: return m with { Life = r.ReadInt(), MaxLife = r.ReadInt() };
            case TextEffect:
            {
                byte flag = r.ReadByte();
                return flag == 0 ? m with { Flag = flag, Count = r.ReadInt() } : m with { Flag = flag };
            }
            case Ranking:
            {
                int region = r.ReadInt();
                int n = r.ReadInt();
                var list = new List<ArcadeScore>(Math.Max(0, Math.Min(n, 64)));
                for (int i = 0; i < n; i++) list.Add(new ArcadeScore(r.ReadInt(), r.ReadInt()));
                return m with { Region = region, Scores = list };
            }
            case ScoreDialog: return m with { Align = r.ReadByte() };
            case Input: return m with { On = r.ReadBool() };
            default: return m;
        }
    }
}

/// <summary>
/// Outbound PlayArcade (SendOp 0x84; GMS2 0x85) enter request, UIArcadeMainDialog @0x140ef7a00 (uiarcademaindialog.cpp:559):
/// u8 10, i32 the arcade id, sent throttled (10 per 1000 ms).
/// </summary>
public sealed record PlayArcadeEnterRequest(int ArcadeId) : IOutPacket
{
    public Outbound Op => Outbound.PlayArcade;
    public void Write(ByteWriter w) { w.WriteByte(10); w.WriteInt(ArcadeId); }
}

/// <summary>
/// Outbound PlayArcade ranking region request, UIArcadeMainDialog::OnLoadComplete (uiarcademaindialog.cpp:309): the client
/// writes a single Encode4(9), when the season's region differs from the stored one. STILL-OPEN: the decompile shows an
/// i32 here where every other mode of this opcode is a u8, so the width of the mode is unconfirmed; ported as decompiled.
/// </summary>
public sealed record PlayArcadeRegionRequest() : IOutPacket
{
    public Outbound Op => Outbound.PlayArcade;
    public void Write(ByteWriter w) { w.WriteInt(9); }
}
