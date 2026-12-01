using System.Numerics;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Guide;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The tutorial field's guide chain on the data's own tables (needs MS2_DATA): a fresh record (ReceiveStates with no steps,
/// CGuideManager @0x14138b280) in field 52000065, walked by a player who does what each open event's close conditions ask
/// (steps into the marked cube, opens and closes the named dialogs, equips the tutorial weapon, waits out the timeouts). The
/// chain reaches the tutorial item request and then the server trigger event 251 (the crystal's spawn signal), the two
/// sends the server waits on in the recordings.
/// </summary>
[DataFixture]
public class GuideChainWalkTests
{
    sealed class Pane : IGuideEventPane
    {
        public bool Loaded => true;
        public void ShowTutorial(int entityId, int textId, bool first) { }
        public void HideTutorial(int entityId) { }
        public bool TutorialShowing => false;
        public void ShowSummary(int entityId, int textId, int durationMs = 0) { }
        public void HideSummary(int entityId) { }
        public bool SummaryShowing => false;
        public void AddArrow(GuideArrow arrow) { }
        public void ReleaseArrow(int entityId) { }
        public void QueueOrShowTextTip(int entityId, int textId) { }
        public void AdvanceTextTip(int entityId) { }
        public int LastClosedTip => 0;
    }

    sealed class OpenDialog(string name) : GuideDialog
    {
        public override string TypeName => name;
        public override bool Hidden => false;
    }

    sealed class TutorialWorld(int job) : GuideWorld
    {
        readonly Pane pane = new();
        public uint Time = 1000;
        public Vector3 Position = new(-675, 525, 625);
        public readonly Dictionary<string, OpenDialog> Open = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, int> Worn = new(StringComparer.OrdinalIgnoreCase);
        public readonly List<Ms2.Net.Wire.IOutPacket> Sent = new();
        public override uint Now => Time;
        public override IGuideEventPane Pane => pane;
        public override int SceneId => 0x620000c;
        public override bool HasPlayer => true;
        public override Vector3 PlayerPosition => Position;
        public override int FieldId => 52000065;
        public override int JobGroup => job;
        public override GuideDialog FindDialog(string name) => GuideDialogLookup.Resolve(name, n => Open.GetValueOrDefault(n));
        public override GuideEquipSlot? Equip(string slotName, int slotType) =>
            slotType == 0 && Worn.TryGetValue(slotName, out int id) ? new GuideEquipSlot(id, true) : null;
        public override void Send(Ms2.Net.Wire.IOutPacket packet) => Sent.Add(packet);
    }

    static PackSet Packs()
    {
        var d = DataSets.Dir();
        return new PackSet(d);
    }

    /// <summary>What the player does for one close condition: false when nothing the player does meets it (a job, a
    /// cleared event, a server trigger, a negation), true when it was done or only time meets it.</summary>
    static bool Satisfy(TutorialWorld w, GuideManager g, GuideCondition c)
    {
        if (c.Not) return false;
        switch (c)
        {
            case PositionCondition p when p.Cubes.Count > 0:
                w.Position = p.Cubes[0].Pos;
                return true;
            case DialogCondition d:
                if (d.IsOpen == 1) w.Open[d.DialogName] = new OpenDialog(d.DialogName);
                else w.Open.Remove(d.DialogName);
                g.QueueOccurrence(GuideOccurrence.Dialog, 0);
                return true;
            case EquipItemCondition e when e.ItemId != 0 && e.SlotType == 0:
                w.Worn[e.SlotName] = e.ItemId;
                return true;
            case JobCodeCondition j:
                return j.Value == w.JobGroup;
            case AnyOneCondition any:
                foreach (var child in any.Children)
                    if (Satisfy(w, g, child)) return true;
                return false;
            case AllOfCondition all:
                foreach (var child in all.Children)
                    if (!Satisfy(w, g, child)) return false;
                return true;
            case TimeoutCondition:
                return true;
            default:
                return false;
        }
    }

    /// <summary>Walks the tutorial field's chain from the manager's current record: each update the open events' close
    /// conditions are met as the player would meet them. The events in their first-open order, and the update steps at
    /// which the tutorial item request and the server trigger event 251 were first sent (-1 never).</summary>
    static (List<int> Opened, int ItemAt, int TriggerAt) Walk(TutorialWorld w, GuideManager g)
    {
        g.QueueOccurrence(GuideOccurrence.FieldId, 52000065);
        var opened = new List<int>();
        int tutorialItemAt = -1, triggerAt = -1;
        for (int step = 0; step < 4000 && triggerAt < 0; step++)
        {
            w.Time += 300;
            g.OwnPcTick();
            foreach (var e in g.Entities)
            {
                if (e.State != 2) continue;
                if (!opened.Contains(e.Id)) opened.Add(e.Id);
                foreach (var c in e.CloseConditions) Satisfy(w, g, c);
            }
            for (int i = 0; i < w.Sent.Count; i++)
            {
                if (w.Sent[i] is RequestTutorialItem && tutorialItemAt < 0) tutorialItemAt = step;
                if (w.Sent[i] is GuideServerTriggerEvent { EventId: 251 }) triggerAt = step;
            }
        }
        return (opened, tutorialItemAt, triggerAt);
    }

    // the job groups of the five weapon events' close conditions: the one-hand pick (210), knight (220), priest (230),
    // thief (240), and a group none of 220-240 names
    [TestCase(10)]
    [TestCase(40)]
    [TestCase(70)]
    [TestCase(30)]
    [TestCase(50)]
    [GameData]
    public void FreshRecordWalksToTheServerTriggerEvent(int job)
    {
        var w = new TutorialWorld(job);
        var g = new GuideManager(w);
        g.Load(GuideTable.Load(Packs()));
        g.ReceiveStates(new GuideRecordIn(Array.Empty<(int, int)>(), 0));

        var (opened, tutorialItemAt, triggerAt) = Walk(w, g);
        TestContext.Out.WriteLine($"job {job}: opened {string.Join(" ", opened)}; item at {tutorialItemAt}, 251 at {triggerAt}");
        Assert.That(tutorialItemAt, Is.GreaterThanOrEqualTo(0), "the tutorial item request was sent");
        Assert.That(triggerAt, Is.GreaterThan(tutorialItemAt), "the server trigger event 251 follows it");
        Assert.That(w.Sent.OfType<GuideServerTriggerEvent>().Count(), Is.EqualTo(1), "251 is sent once");
    }

    /// <summary>
    /// A new character entered after another one in the same process: the first one's record held the finished tutorial
    /// (save id 110 at step 150, the barrier step's event 250, as the server keeps it), or save id 1 (everything cleared).
    /// UIServerListDialog::EnterGame (uiserverlistdialog.cpp:634) runs WorldService FUN_141bca1e0, whose
    /// CGuideManager::ClearStates (worldservice_1.cpp:798) drops those steps, so the new character's empty record
    /// (ReceiveStates keeps the steps it is not sent, @0x14138b280) starts the chain at its first step. Without the clear,
    /// 250 counts as cleared and 251 goes out at once, which opens the barrier step (260) on the new character.
    /// </summary>
    // the four weapon branches (240 the Assassin, 220 the Knight, 230 the Priest, 210 the Wizard), then save id 1
    [DataCase("MS2_DATA", 80, 110, 150)]
    [DataCase("MS2_GMS2_DATA", 80, 110, 150)]
    [DataCase("MS2_DATA", 10, 110, 150)]
    [DataCase("MS2_GMS2_DATA", 10, 110, 150)]
    [DataCase("MS2_DATA", 40, 110, 150)]
    [DataCase("MS2_GMS2_DATA", 40, 110, 150)]
    [DataCase("MS2_DATA", 30, 110, 150)]
    [DataCase("MS2_GMS2_DATA", 30, 110, 150)]
    [DataCase("MS2_DATA", 80, 1, 1)]
    [DataCase("MS2_GMS2_DATA", 80, 1, 1)]
    [GameData]
    public void NextCharacterStartsTheTutorialFromItsOwnRecord(string set, int job, int saveId, int step)
    {
        var w = new TutorialWorld(job);
        var g = new GuideManager(w);
        g.Load(GuideTable.Load(Packs()));
        var records = new BattleRecordManager();
        // the first character: its record, and the individual meter running
        g.ReceiveStates(new GuideRecordIn(new[] { (saveId, step), (147, 0) }, 0));
        records.StartGroup(BattleRecordGroup.Individual);
        Assert.That(g.IsCleared(250), "the first character's record clears the tutorial up to 250");

        // back at character select, the next character's start: EnterGame's reset, then its own (empty) record
        EnterGameReset.Apply(g, records);
        g.ReceiveStates(new GuideRecordIn(Array.Empty<(int, int)>(), 0));
        var kept = g.SavedSteps.ToList();
        bool meterRuns = records.Group(BattleRecordGroup.Individual).Running;

        var (opened, tutorialItemAt, triggerAt) = Walk(w, g);
        TestContext.Out.WriteLine($"{set} job {job} after {saveId}:{step}: opened {string.Join(" ", opened)}; item at {tutorialItemAt}, 251 at {triggerAt}");
        var table = g.Entities.Where(e => e.SaveId == 110 && e.SaveStep > 0).ToDictionary(e => e.Id, e => e.SaveStep);
        int firstSaved = opened.FirstOrDefault(table.ContainsKey);
        Assert.That(firstSaved, Is.Not.Zero, "a saved tutorial step opened");
        Assert.That(table[firstSaved], Is.EqualTo(table.Values.Min()), "the first saved step opened is the chain's first");
        Assert.That(tutorialItemAt, Is.GreaterThanOrEqualTo(0), "the tutorial item request was sent");
        Assert.That(triggerAt, Is.GreaterThan(tutorialItemAt), "251 follows the walk, not the entry");
        Assert.That(opened.IndexOf(250), Is.GreaterThan(opened.IndexOf(firstSaved)), "250 opens after the first step");
        Assert.That(kept, Is.Empty, "no step of the first character is kept");
        Assert.That(meterRuns, Is.False, "the individual meter's group is stopped");
    }

    /// <summary>
    /// The first character walks the tutorial in this session and sends 251; the next one, created and entered from the same
    /// character select, walks it too. Besides the saved steps the manager keeps the events closed this session (IsCleared's
    /// m_map90, @0x14138caa0), and 251 (isNoSave) is cleared only there; ClearStates drops both. Kept, the next character never
    /// sends 251, and the field's trigger waits on it for good (52000065's state after the opening movie: WidgetCondition Guide
    /// IsTriggerEvent 251), so no crystal comes, the barrier stays and no job portal opens.
    /// </summary>
    [DataCase("MS2_DATA", 80)]
    [DataCase("MS2_GMS2_DATA", 80)]
    [DataCase("MS2_DATA", 10)]
    [DataCase("MS2_GMS2_DATA", 10)]
    [GameData]
    public void NextCharacterSendsTheServerTriggerEventAgain(string set, int job)
    {
        var w = new TutorialWorld(job);
        var g = new GuideManager(w);
        g.Load(GuideTable.Load(Packs()));
        var records = new BattleRecordManager();
        g.ReceiveStates(new GuideRecordIn(Array.Empty<(int, int)>(), 0));
        var first = Walk(w, g);
        Assert.That(first.TriggerAt, Is.GreaterThan(first.ItemAt), "the first character sends 251 after its walk");

        // the next character: a new player in the same field, after EnterGame's reset and its own empty record
        w.Sent.Clear(); w.Open.Clear(); w.Worn.Clear(); w.Position = new(-675, 525, 625);
        EnterGameReset.Apply(g, records);
        g.ReceiveStates(new GuideRecordIn(Array.Empty<(int, int)>(), 0));
        var (opened, itemAt, triggerAt) = Walk(w, g);
        TestContext.Out.WriteLine($"{set} job {job}: first {string.Join(" ", first.Opened)}; next {string.Join(" ", opened)}; item at {itemAt}, 251 at {triggerAt}");
        Assert.That(itemAt, Is.GreaterThanOrEqualTo(0), "the next character's tutorial item request was sent");
        Assert.That(triggerAt, Is.GreaterThan(itemAt), "the next character sends 251 after its own walk");
        Assert.That(w.Sent.OfType<GuideServerTriggerEvent>().Count(e => e.EventId == 251), Is.EqualTo(1), "251 is sent once");
    }
}
