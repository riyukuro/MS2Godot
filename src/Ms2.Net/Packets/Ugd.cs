using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>
/// Outbound Ugd (SendOp 0xAE; GMS2 0xB0) from the game maker console, UIGameMakerMainDialog OnPlay/OnExecute: i16 0x1e, then the
/// Lua text (a file's content or the typed command) as the narrow string WriteString writes (u16 length, bytes).
/// </summary>
public sealed record UgdScriptRequest(string Script) : IOutPacket
{
    public const short ScriptCommand = 0x1e;
    public Outbound Op => Outbound.Ugd;
    public void Write(ByteWriter w) { w.WriteShort(ScriptCommand); w.WriteString(Script ?? ""); }
}

/// <summary>
/// Outbound HomeAction sub command 0xE, UIUgcPvpControlDialog::OnStart (uiugcpvpcontroldialog.cpp:109): u8 0xe, u8 1, six u8
/// the dialog's flags (in the order the movie's setData got them), sent before the dialog closes.
/// </summary>
public sealed record HomeActionPvpControlRequest(byte Flag0, byte Flag1, byte Flag2, byte Flag3, byte Flag4, byte Flag5) : IOutPacket
{
    public const byte Mode = 0xe;
    public Outbound Op => Outbound.HomeAction;
    public void Write(ByteWriter w)
    {
        w.WriteByte(Mode); w.WriteByte(1);
        w.WriteByte(Flag0); w.WriteByte(Flag1); w.WriteByte(Flag2); w.WriteByte(Flag3); w.WriteByte(Flag4); w.WriteByte(Flag5);
    }
}
