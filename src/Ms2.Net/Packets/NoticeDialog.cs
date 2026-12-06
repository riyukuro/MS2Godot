using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>Outbound NoticeDialog u8 1: the login notice has been shown. UILoginNotice::SendNoticeDialog @0x140ea64e0 (uiloginnotice.cpp:64-69)
/// encodes the one byte 1 and UILoginNotice::OnLoadComplete (@0x140ea61d0) sends it last. KMS2 0x7A, GMS2 0x7B (upstream RecvOp NoticeDialog).</summary>
public sealed record NoticeDialogShown : IOutPacket
{
    public const byte Shown = 1;

    public Outbound Op => Outbound.NoticeDialog;

    public void Write(ByteWriter w) => w.WriteByte(Shown);
}
