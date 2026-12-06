// Layouts from the restored client: UIItemEnchantTransformDialog::OnSubmitTransform (@0x140c3e820) and vfunc_79
// (@0x140c3d3d0, uiitemenchanttransformdialog.cpp), which takes RecvOp 0x104 as OnTransformResult without reading it.
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>Outbound TransferEnchant (OnSubmitTransform): i64 the selected item's uid.</summary>
public sealed record TransferEnchantRequest(long Uid) : IOutPacket {
    public Outbound Op => Outbound.TransferEnchant;
    public void Write(ByteWriter w) => w.WriteLong(Uid);
}
