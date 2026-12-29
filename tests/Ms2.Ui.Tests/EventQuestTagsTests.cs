using Maple2.PacketLib.Tools;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>GameEventQuestTag (gameevent.cpp:1287-1360) and CGameRule's event quests (gamerule.cpp:1401-1424): what the global client
/// asks (HasEventQuest, cubespawnobject.cpp:324) where the Korean client asks the term tags (HasTermTag).</summary>
public class EventQuestTagsTests
{
    const string Nurturing = "NurturingEvent";

    static GameEventMessage Read(byte kind, params (int Id, string Tag, long Begin, long End)[] events)
    {
        var w = new ByteWriter();
        w.WriteByte(kind); w.WriteInt(events.Length);
        foreach (var e in events)
        {
            w.WriteUnicodeString("QuestTag"); w.WriteInt(e.Id); w.WriteUnicodeString(e.Tag); w.WriteLong(e.Begin); w.WriteLong(e.End);
        }
        return GameEventMessage.Read(new ByteReader(w.Buffer.AsSpan(0, w.Length).ToArray()));
    }

    static GameEventMessage Removed(params int[] ids) =>
        new(2, Array.Empty<ShutdownInteractObjectEvent>(), ids, false);

    static TermTagContext Term(string name) => new(1, name, 0, long.MaxValue, false);

    [SetUp, TearDown]
    public void NoTermTags() => TermTagStore.Instance.Clear();

    [Test]
    public void TheEventBodyIsReadAsTagBeginAndEnd()
    {
        var m = Read(0, (5, Nurturing, 100, 900));
        Assert.That(m.Truncated, Is.False);
        var e = m.EventContexts.OfType<QuestTagEvent>().Single();
        Assert.That((e.Id, e.Tag, e.Begin, e.End), Is.EqualTo((5, Nurturing, 100L, 900L)));
        Assert.That(m.Names.Select(n => n.Item2), Is.EqualTo(new[] { "QuestTag" }));
    }

    [Test]
    public void TheLoginListAndAnAddStartTheTagAndARemoveEndsIt()
    {
        var q = new EventQuestTags();
        Assert.That(q.Loaded, Is.False, "before the login list the set is not known");
        q.Apply(Read(0, (5, Nurturing, 100, 900), (6, "Other", 0, 0)));
        Assert.That(q.Loaded, Is.True);
        Assert.That(q.Has(Nurturing), Is.True, "HasEventQuest");
        Assert.That(q.Get(Nurturing).End, Is.EqualTo(900), "the context carries the end time");
        Assert.That(q.Has("Missing"), Is.False);

        q.Apply(Read(1, (7, "Added", 0, 50)));
        Assert.That(q.Has("Added"), Is.True, "kind 1 adds");
        q.Apply(Read(1, (7, "Again", 0, 60)));
        Assert.That(q.Has("Again"), Is.False, "an id the manager holds starts nothing again (GameEventManagerCli::Add)");
        Assert.That(q.Get("Added").End, Is.EqualTo(50));

        q.Apply(Removed(5));
        Assert.That(q.Has(Nurturing), Is.False, "vfunc_6: RemoveEventQuest");
        Assert.That(q.Has("Other"), Is.True, "another event stays");
        q.Apply(Removed(99));
        Assert.That(q.Count, Is.EqualTo(2), "an id nothing holds is ignored");
    }

    [Test]
    public void AnUpdateEndsTheOldEventAndStartsTheNewOne()
    {
        var q = new EventQuestTags();
        q.Apply(Read(0, (5, "Old", 0, 10)));
        q.Apply(Read(3, (5, "New", 0, 20)));
        Assert.That(q.Has("Old"), Is.False, "GameEvent::vfunc_7: the previous event's vfunc_6 first");
        Assert.That(q.Get("New").End, Is.EqualTo(20));
        q.Apply(Read(3, (8, "Fresh", 0, 30)));
        Assert.That(q.Has("Fresh"), Is.True, "an update of an id nothing held only starts");
    }

    [Test]
    public void LeavingTheSceneEndsEveryEvent()
    {
        var q = new EventQuestTags();
        q.Apply(Read(0, (5, Nurturing, 0, 9)));
        q.Clear();
        Assert.That(q.Has(Nurturing), Is.False, "GameEventManagerCli::Clear");
        Assert.That(q.Loaded, Is.False);
        q.Apply(Read(0, (5, Nurturing, 0, 9)));
        Assert.That(q.Has(Nurturing), Is.True, "the same id starts again after a clear (a relogin, a new connection)");
    }

    [Test]
    public void TheGlobalProtocolAsksTheEventQuestsAndTheKoreanOneTheTermTags()
    {
        var q = new EventQuestTags();
        q.Apply(Read(0, (5, Nurturing, 0, 9)));
        Assert.That(q.Runs(true, Nurturing), Is.True, "a global server sends the QuestTag event");
        Assert.That(q.Runs(false, Nurturing), Is.False, "the Korean client never asked the event quests: byte-identical for it");

        var k = new EventQuestTags();
        TermTagStore.Instance.Apply(new TermTagMessage(0, [], [Term(Nurturing)]));
        Assert.That(k.Runs(false, Nurturing), Is.True, "a Korean server sends the TermTag packet");
        Assert.That(k.Runs(true, Nurturing), Is.False, "and a global client has no term tags to ask");
        Assert.That(k.Runs(false, "Missing"), Is.False);
        Assert.That(k.Runs(false, null), Is.False);
        Assert.That(k.Runs(true, null), Is.False);
    }
}
