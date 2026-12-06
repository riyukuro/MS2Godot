// Inbound 0x12B HideAndSeek (GMS2 0x12D): CSceneStateGame::OnHideAndSeek @0x14173e5b0 (scenestategame.cpp:5208).
using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>Inbound HideAndSeek: u8 mode, then a mode's body. Modes 0 (a player's record) and 7 (the watch dialog) are read;
/// the others (1 hidden props, 2 life bar, 3 end, 4 life, 5/6 skill sets, 8 result) keep only their mode.</summary>
public abstract record HideAndSeekMessage(byte Mode)
{
    public const byte InfoMode = 0, WatchMode = 7;

    public static HideAndSeekMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        return mode switch
        {
            InfoMode => HideAndSeekInfo.ReadBody(r),
            WatchMode => new HideAndSeekWatch(r.ReadInt(), r.ReadInt(), r.ReadBool(), r.ReadBool()),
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

/// <summary>Mode 7 (scenestategame.cpp:5318-5340): i32 the player's id, i32 the value, bool show, bool the fold flag. For the
/// own PC only: show sets the watch dialog's value, character and flag and opens it (0x4f91), else closes it.</summary>
public sealed record HideAndSeekWatch(int ObjectId, int Value, bool Show, bool Flag) : HideAndSeekMessage(WatchMode);

/// <summary>The modes not read here.</summary>
public sealed record HideAndSeekOther(byte OtherMode) : HideAndSeekMessage(OtherMode);
