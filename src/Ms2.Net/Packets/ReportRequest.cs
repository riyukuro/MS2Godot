using Maple2.PacketLib.Tools;
using Ms2.Net.Wire;

namespace Ms2.Net.Packets;

/// <summary>The target kinds of a report, the u8 UIReportDialog::SendReport writes after the text (uireportdialog.cpp).</summary>
public enum ReportKind : byte {
    Character = 0,      // "OnSelectCharacter"
    Chatting = 1,       // "OnSelectChatting"
    WallPoster = 2,     // "OnSelectWallPoster"
    DesignItem = 3,     // "OnSelectDesignItem"
    RealEstate = 4,     // "OnSelectRealStateItem" (the packet's method name; the movie's mode is "OnSelectRealStatePage")
    Pet = 7,            // "OnSelectPet"
}

/// <summary>
/// RequestReport (SendOp 0x52 on KMS, 0x53 on GMS2), UIReportDialog::SendReport (@0x141ab9d70, client/ms2/uireportdialog.cpp):
/// the target's name, the report text (1..4000 characters), the kind (u8), the category flags (i32: bit 0 to 3 the first four
/// check boxes, 0x80 the fifth), then the kind's own fields: chatting the reported line; wall poster the poster id (i64) and
/// its url; design item the item id (i64); real estate page the page id (i64) and two i32; pet the pet's name.
/// </summary>
public sealed record ReportRequest(ReportKind Kind, string Target, string Text, int Flags,
    string Chat = "", long Id = 0, string Url = "", int PageArg1 = 0, int PageArg2 = 0, string Pet = "") : IOutPacket {
    /// <summary>The report text limit (nLength > 0xfa0 refuses).</summary>
    public const int TextMax = 0xfa0;

    public Outbound Op => Outbound.RequestReport;

    public void Write(ByteWriter w) {
        w.WriteUnicodeString(Target ?? "");
        w.WriteUnicodeString(Text ?? "");
        w.WriteByte((byte)Kind);
        w.WriteInt(Flags);
        switch (Kind) {
            case ReportKind.Chatting: w.WriteUnicodeString(Chat ?? ""); break;
            case ReportKind.WallPoster: w.WriteLong(Id); w.WriteUnicodeString(Url ?? ""); break;
            case ReportKind.DesignItem: w.WriteLong(Id); break;
            case ReportKind.RealEstate: w.WriteLong(Id); w.WriteInt(PageArg1); w.WriteInt(PageArg2); break;
            case ReportKind.Pet: w.WriteUnicodeString(Pet ?? ""); break;
        }
    }
}
