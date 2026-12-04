using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2Godot.Net;

/// <summary>StoryBook (in 0x88, GMS2 0x8A), which UICartoonDialog's ctor registers (OnBookPacket @0x1418dfc60).</summary>
public partial class LiveSession
{
    /// <summary>StoryBook: the book id to the HUD's story book viewer; read and dropped when no HUD listens.</summary>
    void OnStoryBook(RawPacket p)
    {
        var m = StoryBookPacket.Read(p.Reader());
        if (LiveCheck) Godot.GD.Print($"live: story book {m.BookId}");
        if (StoryBookReceived == null) { ReadNotApplied("StoryBook", 0); return; }
        StoryBookReceived.Invoke(m.BookId);
    }
}
