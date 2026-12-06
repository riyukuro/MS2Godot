// Inbound 0xEA HomeAction (GMS2 0xEC): CSceneStateGame::OnHomeAction @0x141738b40 (scenestategame.cpp:8321-8404).
using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>Inbound HomeAction: u8 kind. Only kind 10, the UGC OX quiz event (FUN_140dff600, unit_140dfef30_ugcoxevent.cpp:244),
/// is read here, and of its u8 sub types only the stage (0xd, 0xe, 0xf); the other kinds and sub types keep their numbers.</summary>
public abstract record HomeActionMessage(byte Kind)
{
    public const byte UgcOxKind = 10;

    public static HomeActionMessage Read(ByteReader r)
    {
        byte kind = r.ReadByte();
        return kind != UgcOxKind ? new HomeActionOther(kind, 0) : ReadUgcOx(r);
    }

    /// <summary>Kind 10's body after the kind byte (FUN_140dff600): the u8 sub type, then the stage body for 0xd-0xf.</summary>
    public static HomeActionMessage ReadUgcOx(ByteReader r)
    {
        const byte kind = UgcOxKind;
        byte sub = r.ReadByte();
        return sub is >= UgcOxStage.First and <= UgcOxStage.Last ? UgcOxStage.ReadBody(sub, r) : new HomeActionOther(kind, sub);
    }
}

/// <summary>Sub types 0xd-0xf, FUN_140e00b40 (unit_140dfef30_ugcoxevent.cpp:533): i64 the host's account, u8 the step, u8 the
/// round, i64 the two prize amounts.</summary>
public sealed record UgcOxStage(byte Sub, long HostAccount, byte Step, byte Round, long Prize1, long Prize2) : HomeActionMessage(UgcOxKind)
{
    public const byte First = 0xd, Last = 0xf;

    internal static UgcOxStage ReadBody(byte sub, ByteReader r)
    {
        long host = r.ReadLong();
        byte step = r.ReadByte(), round = r.ReadByte();
        long p1 = r.ReadLong(), p2 = r.ReadLong();
        return new UgcOxStage(sub, host, step, round, p1, p2);
    }
}

/// <summary>The kinds and UGC OX sub types not read here.</summary>
public sealed record HomeActionOther(byte OtherKind, byte Sub) : HomeActionMessage(OtherKind);
