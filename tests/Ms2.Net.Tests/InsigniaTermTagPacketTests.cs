using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Net.Tests;

/// <summary>The name tag symbol send (UINameTagSymbolSettingDialog onOk, MyPC::SendNametag @0x14152fc20) and the term tag receive
/// (TermTagManagerCli::OnPacket @0x140ad5f00).</summary>
public class InsigniaTermTagPacketTests {
    static ByteReader Reader(ByteWriter w) => new(w.Buffer.AsSpan(0, w.Length).ToArray());

    [Test] public void TheSymbolIsOneShort() {
        var w = new ByteWriter(); new InsigniaRequest(0x1234).Write(w);
        Assert.That(w.Length, Is.EqualTo(2));
        var r = Reader(w);
        Assert.That(r.ReadShort(), Is.EqualTo(0x1234));
        Assert.That(new InsigniaRequest(1).Op, Is.EqualTo(Outbound.Insignia));
    }

    [Test] public void TheNumbersFollowTheProfiles() {
        Assert.That(ProtocolProfile.Kms2525.Number(Outbound.Insignia), Is.EqualTo(0x6B));
        Assert.That(ProtocolProfile.Gms2.Number(Outbound.Insignia), Is.EqualTo(0x6C));
        Assert.That(ProtocolProfile.Kms2525.Number(Inbound.TermTag), Is.EqualTo(0x137));
        Assert.That(ProtocolProfile.Gms2.Is(0x137, Inbound.TermTag), Is.False, "GMS2 has no TermTag row");
    }

    static void Ctx(ByteWriter w, int id, string name, long start, long end, bool check) {
        w.WriteInt(id); w.WriteUnicodeString(name); w.WriteLong(start); w.WriteLong(end); w.WriteBool(check);
    }

    [Test] public void LoadReadsFinishedThenRunning() {
        var w = new ByteWriter(); w.WriteByte(0); w.WriteInt(1); w.WriteInt(2);
        Ctx(w, 1, "old", 10, 20, false); Ctx(w, 2, "now", 100, 200, true); Ctx(w, 3, "soon", 150, 900, false);
        var r = Reader(w);
        var m = TermTagMessage.Read(r);
        r.ExpectEnd("t");
        Assert.That(m.Finished.Select(c => c.Name), Is.EqualTo(new[] { "old" }));
        Assert.That(m.Running.Select(c => c.Name), Is.EqualTo(new[] { "now", "soon" }));
        Assert.That(m.Running[0], Is.EqualTo(new TermTagContext(2, "now", 100, 200, true)));
        Assert.That(m.Running[0].IsActiveAt(100) && m.Running[0].IsActiveAt(199) && !m.Running[0].IsActiveAt(200) && !m.Running[0].IsActiveAt(99));
    }

    [Test] public void StartAndEndMoveTagsBetweenTheSets() {
        var store = new TermTagStore();
        Assert.That(store.Loaded, Is.False, "no login list yet: the quest rules leave scheduled quests undecided");
        var load = new ByteWriter(); load.WriteByte(0); load.WriteInt(1); load.WriteInt(1);
        Ctx(load, 1, "old", 10, 20, false); Ctx(load, 2, "now", 100, 200, false);
        store.Apply(TermTagMessage.Read(Reader(load)));
        Assert.That((store.RunningCount, store.FinishedCount), Is.EqualTo((1, 1)));
        Assert.That(store.Loaded, Is.True);
        Assert.That(store.GetEndTime("now"), Is.EqualTo(200));
        Assert.That(store.GetEndTime("old"), Is.EqualTo(20), "a finished tag still has its end time");
        Assert.That(store.GetEndTime("none"), Is.EqualTo(0));
        Assert.That(store.Running("old"), Is.Null, "only running tags are the game rule's");

        var start = new ByteWriter(); start.WriteByte(1); start.WriteInt(1); Ctx(start, 3, "next", 300, 400, true);
        store.Apply(TermTagMessage.Read(Reader(start)));
        Assert.That(store.Running("next")!.CheckCharacterTime, Is.True);

        var end = new ByteWriter(); end.WriteByte(2); end.WriteInt(1); Ctx(end, 2, "now", 100, 200, false);
        store.Apply(TermTagMessage.Read(Reader(end)));
        Assert.That(store.Running("now"), Is.Null);
        Assert.That((store.RunningCount, store.FinishedCount), Is.EqualTo((1, 2)));
        Assert.That(store.GetEndTime("now"), Is.EqualTo(200));

        store.Clear();
        Assert.That((store.RunningCount, store.FinishedCount, store.GetEndTime("next")), Is.EqualTo((0, 0, 0L)));
        Assert.That(store.Loaded, Is.False, "leaving the game forgets the list");
    }

    [Test] public void AnUnknownModeReadsNothing() {
        var w = new ByteWriter(); w.WriteByte(7); w.WriteInt(5);
        var r = Reader(w);
        var m = TermTagMessage.Read(r);
        Assert.That((m.Finished.Count, m.Running.Count), Is.EqualTo((0, 0)));
    }
}
