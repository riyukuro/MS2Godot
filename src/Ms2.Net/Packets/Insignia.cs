using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>Outbound Insignia: the name tag symbol the local player picked. UINameTagSymbolSettingDialog::vfunc_28 (@0x14131df40,
/// onOk) and MyPC::SendNametag (@0x14152fc20) write one i16 symbol id.</summary>
public sealed record InsigniaRequest(ushort SymbolId) : IOutPacket
{
    public Outbound Op => Outbound.Insignia;

    public void Write(ByteWriter w) => w.WriteShort((short) SymbolId);
}
