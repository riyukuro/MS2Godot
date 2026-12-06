// Inbound 0x12B HideAndSeek (GMS2 0x12D): CSceneStateGame::OnHideAndSeek @0x14173e5b0 (scenestategame.cpp:5208).
using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>Inbound HideAndSeek: u8 mode, then a mode's body. Modes 0 (a player's record), 3 (the end), 7 (the watch dialog) and 8
/// (the result dialog) are read; the others (1 hidden props, 2 life bar, 4 life, 5/6 skill sets) keep only their mode.</summary>
public abstract record HideAndSeekMessage(byte Mode)
{
    public const byte InfoMode = 0, EndMode = 3, WatchMode = 7, ResultMode = 8;

    public static HideAndSeekMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        return mode switch
        {
            InfoMode => HideAndSeekInfo.ReadBody(r),
            EndMode => new HideAndSeekEnd(r.ReadInt()),
            WatchMode => new HideAndSeekWatch(r.ReadInt(), r.ReadInt(), r.ReadBool(), r.ReadBool()),
            ResultMode => new HideAndSeekResult(r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadInt(), r.ReadInt()),
            _ => new HideAndSeekOther(mode),
        };
    }
}

/// <summary>Mode 0: i32 the player's id (WorldService::FindPCById), then HideAndSeek::Info::FUN_14050a320
/// (commonfiles/hideandseek.cpp:120-131): bool m_18 (in the game), bool m_19 (caught), bool m_1a, i64 m_20 (the exp),
/// i32 m_28 (the kills), u8 m_2c (the team), and an i32 m_30 when the team is 1.</summary>
public sealed record HideAndSeekInfo(int ObjectId, bool InGame, bool Caught, bool Flag3, long Exp, int Kills, byte Team, int HiderValue)
    : HideAndSeekMessage(InfoMode)
{
    internal static HideAndSeekInfo ReadBody(ByteReader r)
    {
        int id = r.ReadInt();
        bool inGame = r.ReadBool(), caught = r.ReadBool(), flag3 = r.ReadBool();
        long exp = r.ReadLong();
        int kills = r.ReadInt();
        byte team = r.ReadByte();
        // the client keeps the PC's previous m_30 when the team is not 1 (hideandseek.cpp:129-130); a record holds 0 there and
        // nothing reads HiderValue yet
        int hider = team == 1 ? r.ReadInt() : 0;
        return new HideAndSeekInfo(id, inGame, caught, flag3, exp, kills, team, hider);
    }
}

/// <summary>Mode 3 (scenestategame.cpp:5274-5287): i32 the player's id. For the own PC only: the main player info leaves its hide and
/// seek slot mode (SetHideAndSeekSlotMode(false), SetHideReason(2, true)) and the life bar 0x4efc closes. The arcade games end with it
/// too.</summary>
public sealed record HideAndSeekEnd(int ObjectId) : HideAndSeekMessage(EndMode);

/// <summary>Mode 7 (scenestategame.cpp:5318-5340): i32 the player's id, i32 the value, bool show, bool the fold flag. For the
/// own PC only: show sets the watch dialog's value, character and flag and opens it (0x4f91), else closes it.</summary>
public sealed record HideAndSeekWatch(int ObjectId, int Value, bool Show, bool Flag) : HideAndSeekMessage(WatchMode);

/// <summary>Mode 8 (scenestategame.cpp:5349-5365): i32 the player's id, i32 the round, i32 the winner reward item, i32 a value the
/// dialog keeps and never reads, i32 the reward count. For the own PC only: UIHideAndSeekResultDialog::SetResult, then OpenDialog 0x4f92.</summary>
public sealed record HideAndSeekResult(int ObjectId, int Round, int ItemId, int Unused, int Count) : HideAndSeekMessage(ResultMode);

/// <summary>The modes not read here.</summary>
public sealed record HideAndSeekOther(byte OtherMode) : HideAndSeekMessage(OtherMode);
