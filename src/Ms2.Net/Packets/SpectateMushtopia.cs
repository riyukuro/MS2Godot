using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound SpectateMushtopia (RecvOp 0x11A; GMS2 0x11C), CNetworkService::OnSpectateMushtopia (@0x14173d180): u8 mode; mode 1:
/// i64 the character id to watch (the local player enters the observer state 0x3f with it). Another mode reads nothing.
/// </summary>
public sealed record SpectateMushtopiaMessage(byte Mode, long TargetId)
{
    public const byte Watch = 1;

    public static SpectateMushtopiaMessage Read(ByteReader r)
    {
        byte mode = r.ReadByte();
        return mode == Watch ? new SpectateMushtopiaMessage(mode, r.ReadLong()) : new SpectateMushtopiaMessage(mode, 0);
    }
}

/// <summary>
/// Outbound SpectateMushtopia (SendOp 0xAB; GMS2 0xAD), StateObserver::FUN_140ac4c90 (@0x140ac4c90): u8 2, i64 the character id
/// to watch. The client drops it when the target is the current one or 300 ms have not passed since the last switch.
/// </summary>
public sealed record SpectateMushtopiaRequest(long TargetId) : IOutPacket
{
    public Outbound Op => Outbound.SpectateMushtopia;
    public void Write(ByteWriter w) { w.WriteByte(2); w.WriteLong(TargetId); }
}

/// <summary>
/// Outbound SpectateMushtopia (SendOp 0xAB; GMS2 0xAD), UISurvivalGameResultDialog's "OnWatch" (GMS 0x89a090, the restored client's
/// survivalgameresultdialog.cpp:191-194): u8 0, i64 the character id of the player who killed the local player (0: none known,
/// the server picks one). The server answers with SpectateMushtopia 0x11A mode 1.
/// </summary>
public sealed record SpectateMushtopiaWatch(long TargetId) : IOutPacket
{
    public Outbound Op => Outbound.SpectateMushtopia;
    public void Write(ByteWriter w) { w.WriteByte(0); w.WriteLong(TargetId); }
}

/// <summary>
/// Outbound SpectateMushtopia (SendOp 0xAB; GMS2 0xAD), UISurvivalObserverDialog's exit box OK (GMS 0x89c830, the restored client's
/// survivalobserverdialog.cpp:94-105): u8 3, stop watching; RequestMoveField 1 follows.
/// </summary>
public sealed record SpectateMushtopiaStop : IOutPacket
{
    public Outbound Op => Outbound.SpectateMushtopia;
    public void Write(ByteWriter w) => w.WriteByte(3);
}
