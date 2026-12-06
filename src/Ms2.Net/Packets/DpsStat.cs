using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound DpsStat (KMS 0x86, GMS2 0x88), CSceneStateGame::OnDpsStat @0x141731730 (scenestategame.cpp:4289): the server's
/// part of CDPSMeterSystem's recovery block. The client returns at once unless the meter is running (CDPSMeterSystem) and a local
/// player exists; then a u8 mode:
/// <list type="bullet">
/// <item>0: u8 flag (natural), i32 stat type, u32 value; types 4, 7 and 10 (health, spirit, stamina) go to AddStat.</item>
/// <item>1: three u32 (AddStat with all three: the fork sends 0, spirit spent, stamina spent).</item>
/// <item>2: u8 kind, u32 value; kind 0 is AddHealEffective (given), kind 1 AddHealedEffective (received).</item>
/// </list>
/// Another mode reads nothing more.
/// </summary>
public sealed record DpsStat(byte Mode, byte Flag, int Type, uint A, uint B, uint C) {
    public static DpsStat Read(ByteReader r) {
        byte mode = r.ReadByte();
        DpsStat m = mode switch {
            0 => new DpsStat(0, r.ReadByte(), r.ReadInt(), r.ReadUInt(), 0, 0),
            1 => new DpsStat(1, 0, 0, r.ReadUInt(), r.ReadUInt(), r.ReadUInt()),
            2 => new DpsStat(2, r.ReadByte(), 0, r.ReadUInt(), 0, 0),
            _ => new DpsStat(mode, 0, 0, 0, 0, 0),
        };
        if (mode <= 2) r.ExpectEnd("DpsStat");
        return m;
    }

    /// <summary>Mode 0 counts only stat types 4, 7 and 10.</summary>
    public bool Counted => Mode switch { 0 => Type is 4 or 7 or 10, 1 => true, 2 => Flag is 0 or 1, _ => false };
}

/// <summary>
/// Outbound DpsMode (KMS 0x56, GMS2 0x57): UIDPSDialog (uidpsdialog.cpp) vfunc_65 @0x141928da0 sends u8 1 as the dialog
/// opens; the meter itself starts at the first hit (vfunc_72, uidpsdialog.cpp:146). vfunc_67 @0x141928e80 stops the
/// meter and sends u8 0 as the dialog closes. The Maple2 server sends DpsStat whether or not the meter is open; the
/// client drops it while the meter is off.
/// </summary>
public sealed record DpsModeRequest(bool Open) : IOutPacket {
    public Outbound Op => Outbound.DpsMode;
    public void Write(ByteWriter w) => w.WriteByte(Open ? (byte) 1 : (byte) 0);
}
