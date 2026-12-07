using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// CGameEventValueBattlePetSpawn (commonfiles/gameeventvalue.cpp:948-1149), GameEventBattlePetSpawn
/// (commonfiles/gameevent.cpp:4730-4765) and TabContentsPetCollect's event capture places tooltip
/// (tabcontentspetcollect.cpp:419-444).
/// </summary>
public class BattlePetSpawnEventsTests
{
    static GameEventMessage Packet(byte kind, params (int Id, byte Mode, string Xml)[] entries)
    {
        var w = new ByteWriter();
        w.WriteByte(kind);
        w.WriteInt(entries.Length);
        foreach (var (id, mode, xml) in entries)
        {
            w.WriteUnicodeString("BattlePetSpawn");
            w.WriteInt(id);
            w.WriteByte(mode);
            w.WriteUnicodeString(xml);
        }
        return GameEventMessage.Read(new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()));
    }

    static GameEventMessage RemovePacket(params int[] ids)
    {
        var w = new ByteWriter();
        w.WriteByte(2);
        w.WriteInt(ids.Length);
        foreach (int id in ids) w.WriteInt(id);
        return GameEventMessage.Read(new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()));
    }

    static string SpawnXml(string fields, string probs, string counts, string pets) =>
        $"<v targetFieldIDs=\"{fields}\" spawnProbabilities=\"{probs}\" spawnCounts=\"{counts}\" spawnPetIDs=\"{pets}\"/>";

    [Test]
    public void SpawnEventPacketAddsUpdatesRemovesAndClearsPetFieldsInOrder()
    {
        var state = new BattlePetSpawnEvents();
        Assert.That(state.GetFields(50000001), Is.Empty, "inactive: no event fields");

        // Kind 0 (Packet0) adds the spawn; order matches targetFieldIDs across every listed pet
        string xml1 = SpawnXml("2000003,2000001", "100,200", "1,2", "50000001,50000002");
        state.Apply(Packet(0, (10, 0, xml1)));
        Assert.That(state.GetFields(50000001), Is.EqualTo(new[] { 2000003u, 2000001u }));
        Assert.That(state.GetFields(50000002), Is.EqualTo(new[] { 2000003u, 2000001u }));
        Assert.That(state.GetFields(50000099), Is.Empty);

        // Duplicate id on Kind 1 (Packet1 -> Add) is ignored and does not double-insert
        state.Apply(Packet(1, (10, 0, SpawnXml("2000009", "100", "1", "50000001"))));
        Assert.That(state.GetFields(50000001), Is.EqualTo(new[] { 2000003u, 2000001u }));

        // Second active event appends its fields without deduplicating (CRBMultiMap::Insert)
        string xml2 = SpawnXml("2000001,2000005", "50,50", "1,1", "50000001");
        state.Apply(Packet(1, (20, 0, xml2)));
        Assert.That(state.GetFields(50000001), Is.EqualTo(new[] { 2000003u, 2000001u, 2000001u, 2000005u }));

        // Removing event 10 removes field 2000003 (owned by 10) and leaves 2000001 alone because m_spawns[2000001].m_eventId == 20
        state.Apply(RemovePacket(10));
        Assert.That(state.GetFields(50000001), Is.EqualTo(new[] { 2000001u, 2000001u, 2000005u }));

        // Kind 3 (Packet3 -> Update -> vfunc_7) runs prev->vfunc_6 (removing all 2000001 and 2000005 for 20) then OnStart
        state.Apply(Packet(3, (20, 0, SpawnXml("2000008", "100", "1", "50000001"))));
        Assert.That(state.GetFields(50000001), Is.EqualTo(new[] { 2000008u }));

        // Removing unknown id changes nothing; Clear drops every event
        state.Apply(RemovePacket(999));
        Assert.That(state.GetFields(50000001), Is.EqualTo(new[] { 2000008u }));
        state.Clear();
        Assert.That(state.GetFields(50000001), Is.Empty);
    }

    [Test]
    public void Mode1ImproveAndInvalidSpawnXmlDoNotAddCaptureFields()
    {
        var state = new BattlePetSpawnEvents();

        // Mode 1 (AddImprove / RemoveImprove): updates improve probabilities (field 0 fallback) and leaves GetFields empty
        state.Apply(Packet(0, (30, 1, "<v targetFieldIDs=\"0,2000001\" improveProbabilities=\"250,500\"/>")));
        Assert.That(state.GetFields(50000001), Is.Empty);
        Assert.That(state.GetImproveProbability(2000001), Is.EqualTo(500u));
        Assert.That(state.GetImproveProbability(2000099), Is.EqualTo(250u), "field 0 fallback");
        state.Apply(RemovePacket(30));
        Assert.That(state.GetImproveProbability(2000001), Is.Zero);
        Assert.That(state.GetImproveProbability(2000099), Is.Zero);

        // Mode other than 0 or 1 does nothing (gameevent.cpp:4732-4735)
        state.Apply(Packet(1, (31, 2, SpawnXml("2000001", "100", "1", "50000001"))));
        Assert.That(state.GetFields(50000001), Is.Empty);

        // AddSpawn rejects malformed XML, missing attributes, or mismatched counts (gameeventvalue.cpp:952-986)
        state.Apply(Packet(1,
            (40, 0, "not xml"),
            (41, 0, SpawnXml("", "100", "1", "50000001")),
            (42, 0, SpawnXml("2000001,2000002", "100", "1,1", "50000001")),
            (43, 0, SpawnXml("2000001,2000002", "100,100", "1", "50000001")),
            (44, 0, SpawnXml("2000001", "100", "1", ""))));
        Assert.That(state.GetFields(50000001), Is.Empty);
    }
}
