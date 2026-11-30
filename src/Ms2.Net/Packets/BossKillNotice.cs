using Maple2.PacketLib.Tools;

namespace Ms2.Net.Packets;

/// <summary>
/// Inbound AppendMessageKillBoss (0x90), UIMessengerBrowser::FUN_141a22ee0 @0x141a22ee0 (uimessenger.cpp:2983): the killer's name
/// (u16 length + UTF-16) and the npc id. The client shows common string 0x898 of the name and the npc's display name as a system
/// line of kind 0x14 (FUN_141a247c0).
/// </summary>
public sealed record BossKillNotice(string Killer, int NpcId) {
    public const int MessageId = 0x898;
    public static BossKillNotice Read(ByteReader r) {
        var m = new BossKillNotice(r.ReadUnicodeString(), r.ReadInt());
        r.ExpectEnd("AppendMessageKillBoss");
        return m;
    }
}

/// <summary>
/// Inbound AppendMessageAssistBonus (0x92), UIMessengerBrowser::FUN_141a22fc0 @0x141a22fc0 (uimessenger.cpp:2994): the npc id. The
/// client shows common string 0xaf2 of the npc's display name as a system line of kind 0x14.
/// </summary>
public sealed record BossAssistNotice(int NpcId) {
    public const int MessageId = 0xaf2;
    public static BossAssistNotice Read(ByteReader r) {
        var m = new BossAssistNotice(r.ReadInt());
        r.ExpectEnd("AppendMessageAssistBonus");
        return m;
    }
}
