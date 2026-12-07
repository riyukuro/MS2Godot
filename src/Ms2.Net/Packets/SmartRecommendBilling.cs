// Inbound 0xA0 SmartRecommendBilling (GMS2 0xA2): UISmartRecommendBillingDialog::vfunc_79 (@0x14134cbd0, uismartrecommendbillingdialog.cpp:145).
// Outbound 0x64 SmartRecommendBilling (GMS2 0x65): UISmartRecommendBillingDialog::vfunc_28 OnConfirm (uismartrecommendbillingdialog.cpp:201).
using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>Inbound 0xA0 / GMS2 0xA2 (UISmartRecommendBillingDialog::vfunc_79, uismartrecommendbillingdialog.cpp:149): u8 accepted (1 = ok).</summary>
public sealed record SmartRecommendBillingReply(bool Accepted)
{
    public static SmartRecommendBillingReply Read(ByteReader r)
    {
        bool accepted = r.ReadByte() == 1;
        r.ExpectEnd("SmartRecommendBilling reply");
        return new SmartRecommendBillingReply(accepted);
    }
}

/// <summary>Outbound 0x64 / GMS2 0x65 (UISmartRecommendBillingDialog::vfunc_28 OnConfirm, uismartrecommendbillingdialog.cpp:201): u8(0), i32(code).</summary>
public sealed record SmartRecommendBillingRequest(int Code) : IOutPacket
{
    public Outbound Op => Outbound.SmartRecommendBilling;

    public void Write(ByteWriter w)
    {
        w.WriteByte(0);
        w.WriteInt(Code);
    }
}
