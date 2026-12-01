using System.Xml.Linq;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// CQuest::RequestTrackingState (questmanager_1.cpp:215) and the three calls that make it: the quest log's star (onRegister),
/// the tracker's close button (onClose) and its overflow (onEntityOverflow). The tracking packet goes out only for a quest the
/// character holds, that is not forced into the tracker, and whose tracking state would change.
/// </summary>
public class QuestTrackingAskTests
{
    const int Plain = 1, Forced = 2, NotHeld = 3;

    static QuestTable Table()
    {
        var t = new QuestTable("KR", _ => true);
        t.AddQuests(XDocument.Parse(@"<ms2>
            <quest id=""1""><basic questType=""0"" standardLevel=""3"" /><condition type=""npc"" code=""7"" value=""1"" /></quest>
            <quest id=""2""><basic questType=""0"" standardLevel=""3"" forceRegistGuide=""1"" /><condition type=""npc"" code=""7"" value=""1"" /></quest>
            <quest id=""3""><basic questType=""0"" standardLevel=""3"" /><condition type=""npc"" code=""7"" value=""1"" /></quest></ms2>"));
        t.BuildIndexes();
        return t;
    }

    sealed class Held : IQuestState
    {
        public readonly List<QuestRecord> List = new();
        public IReadOnlyList<QuestRecord> Records => List;
        public QuestRecord Get(int questId) => List.Find(r => r.Id == questId);
        public bool CanStart(int questId) => false;
        public int PlayerLevel => 10;
        public long CharacterId => 0;
        public bool NpcFieldOpen(int npcId, int fieldId) => false;
    }

    static Held State(int plainTracking)
    {
        var s = new Held();
        s.List.Add(new QuestRecord(Plain, 1, 100, 0, plainTracking, false, false, new long[] { 0 }));
        s.List.Add(new QuestRecord(Forced, 1, 100, 0, 0, false, false, new long[] { 0 }));
        return s;
    }

    [TestCase(0, true, true)]
    [TestCase(1, false, true)]
    [TestCase(1, true, false)]
    [TestCase(0, false, false)]
    public void AskGoesOutOnlyWhenTheStateChanges(int now, bool asked, bool sent)
    {
        Assert.That(QuestTrackingAsk.Sends(Table(), State(now), Plain, asked), Is.EqualTo(sent));
    }

    [Test]
    public void AForcedQuestAndAQuestNotHeldAreNotAsked()
    {
        var t = Table();
        var s = State(1);
        Assert.That(QuestTrackingAsk.Sends(t, s, Forced, false), Is.False, "a forced quest is always tracked");
        Assert.That(QuestTrackingAsk.Sends(t, s, NotHeld, true), Is.False, "the character holds no record of it");
    }

    [Test]
    public void TheQuestLogStarAsksForTheQuestAndState()
    {
        var c = new QuestDialogController();
        var asked = new List<(int, bool)>();
        c.RegisterQuest += (id, on) => asked.Add((id, on));
        c.OnCallback("onRegister", new object[] { (uint)Plain, false });
        c.OnCallback("onRegister", new object[] { (uint)Plain, true });
        Assert.That(asked, Is.EqualTo(new[] { (Plain, false), (Plain, true) }));
    }

    [TestCase("onClose")]
    [TestCase("onEntityOverflow")]
    public void TheTrackersCloseAndOverflowStopTrackingTheQuest(string call)
    {
        var c = new QuestGuideController { Table = Table(), State = State(1) };
        var stopped = new List<int>();
        var notices = new List<int>();
        c.StopTracking += stopped.Add;
        c.Notice = notices.Add;
        c.OnCallback(call, new object[] { Plain });
        Assert.That(stopped, Is.EqualTo(new[] { Plain }));
        Assert.That(notices, call == "onEntityOverflow" ? Is.EqualTo(new[] { 0x5f1 }) : Is.Empty);
    }

    [TestCase("onClose")]
    [TestCase("onEntityOverflow")]
    public void TheTrackersCloseAndOverflowOfAQuestNotHeldDoNothing(string call)
    {
        // uiquesteventlistener.cpp:455-460 and :486-492: both run only when vfunc_o10_3 finds the quest; the overflow's
        // notice 0x5f1 sits inside that test too
        var c = new QuestGuideController { Table = Table(), State = State(1) };
        var stopped = new List<int>();
        var notices = new List<int>();
        c.StopTracking += stopped.Add;
        c.Notice = notices.Add;
        c.OnCallback(call, new object[] { NotHeld });
        Assert.That(stopped, Is.Empty);
        Assert.That(notices, Is.Empty);
    }

    [Test]
    public void AStoredTrackingValueOtherThanOneIsComparedAsTheClientsInt()
    {
        // RequestTrackingState: `GetTrackingState() == state` compares the int m_trackingState with the 0 or 1 it would send
        Assert.That(QuestTrackingAsk.Sends(Table(), State(2), Plain, true), Is.True);
    }
}
