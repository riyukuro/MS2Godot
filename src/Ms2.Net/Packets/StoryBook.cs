using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// StoryBook inbound (KMS 0x88), UICartoonDialog::OnBookPacket (@0x1418dfc60, uicameraeditdialog.cpp:724): i32 the book id
/// (a CStoryBookTable id), nothing else.
/// </summary>
public sealed record StoryBookPacket(int BookId)
{
    public static StoryBookPacket Read(ByteReader r)
    {
        int id = r.ReadInt();
        r.ExpectEnd("StoryBook");
        return new StoryBookPacket(id);
    }
}
