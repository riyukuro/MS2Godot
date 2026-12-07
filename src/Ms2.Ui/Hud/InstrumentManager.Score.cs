using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;

namespace Ms2.Ui.Hud;

/// <summary>The score being sent (client Unk_WmScore, 0x28 bytes; the payload of CInstrumentManager::SendCompose, serialized by FUN_1401ffdc0
/// @0x1401ffdc0): the blank score item, its play time, the instrument category, the title and the tabs joined by ':'. Reset by FUN_1401ffd60.</summary>
public sealed class ScoreDraft
{
    public long ItemUid;
    public int Length, Instrument;
    public string Title = "", Mml = "";

    public void Reset() { ItemUid = 0; Length = 0; Instrument = 0; Title = ""; Mml = ""; }

    /// <summary>FUN_1401ffdc0: i64 uid, i32 length, i32 instrument, unicode title, string mml.</summary>
    public byte[] ToStream()
    {
        var w = new ByteWriter();
        w.WriteLong(ItemUid);
        w.WriteInt(Length);
        w.WriteInt(Instrument);
        w.WriteUnicodeString(Title ?? "");
        w.WriteString(Mml ?? "");
        return w.ToArray();
    }
}

public sealed partial class InstrumentManager
{
    public Func<int, InstrumentTable.Category?> FindCategory = _ => null;

    /// <summary>PreviewScore(text, category, offset) @0x140d099c0 (instrumentmanager.cpp:1029-1051): the editor's play.
    /// The local voice plays the text from <c>now - offset</c>; true when the score ends after now, <paramref name="duration"/>
    /// its length from its start.</summary>
    public bool PreviewScore(string text, int category, int offset, out int duration)
    {
        duration = 0;
        if (FindCategory(category) is not { } cat) return false;
        int owner = LocalObjectId();
        int slot = GetSlot(0, new Voice(0, owner, LocalPosition(), cat.GmId, cat.PercussionId));
        uint now = unchecked((uint)ClientTick());
        uint start = unchecked(now - (uint)offset); // unsigned, instrumentmanager.cpp:1045-1046
        int endSigned = PlayScoreText(text, unchecked((int)start), cat.GmId, cat.PercussionId, slot, 0, owner);
        Sound.PlayScore(slot, 1, text, unchecked((int)start));
        uint end = unchecked((uint)endSigned);
        duration = unchecked((int)(end - start));
        return end > now;
    }

    /// <summary>StopPreview @0x140d09bc0: the local voice's channel is reset and its slot freed.</summary>
    public void StopPreview()
    {
        if (!slotOfKey.TryGetValue(0, out int slot) || slot == NoSlot) return;
        RemoveSlot(0, slot);
    }

    int flags;

    /// <summary>AddFlags @0x140d09cf0: sets the flag bits (the score editor holds bit 1) and takes a reference when they were not all set.</summary>
    public void AddFlags(int bits)
    {
        if ((flags & bits) == bits) return;
        flags |= bits;
        AddRef();
    }

    /// <summary>RemoveFlags @0x140d09d40.</summary>
    public void RemoveFlags(int bits)
    {
        if ((flags & bits) != bits) return;
        Release();
        flags &= ~bits;
    }

    /// <summary>HasOtherFlags @0x140d09d90: a flag other than <paramref name="bits"/> is set.</summary>
    public bool HasOtherFlags(int bits) => flags != 0 && (flags & ~bits) != 0;

    /// <summary>SendCompose @0x140d09c10: mode 8 and the score stream.</summary>
    public void SendCompose(ScoreDraft score) => Send(PlayInstrumentRequest.Compose(score.ToStream()));

    /// <summary>SendScoreText @0x140d09c80 (instrumentmanager.cpp:1075-1080): mode 10, the text of a written score, through
    /// SendPacketThrottled(key 10, 3000 ms).</summary>
    public void SendScoreText(long itemUid) => Throttle.Send(PlayInstrumentRequest.ScoreText(itemUid), 10, 3000, ThrottleTick(), Send);

    /// <summary>SendPacketThrottled's clock, GetTickCountMs2 (packet.cpp:241): the process tick, not the session's
    /// <see cref="ClientTick"/>, which starts again at 0 on a reconnect or a server move and would hold a key for the old
    /// session's time.</summary>
    public Func<long> ThrottleTick = () => Environment.TickCount64;

    /// <summary>SendPacketThrottled's table (the client's one global table).</summary>
    public PacketThrottle Throttle = PacketThrottle.Global;
}
