using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Ui.Guide;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The "Join a guild." text tip over the guild dialog's first page is the guide's own event 10591 (table/guide_common.xml:
/// opens when GuildDialog is open, shows the tip text 10591 on the guide pane, and clears itself through forceClear so its save
/// id 10591 is sent to the server). Whether it opens is the character's saved guide record (GuideRecord, CGuideManager::
/// ReceiveStates @0x14138b280), nothing the dialog decides: a character without the step gets it at the first open, once.</summary>
[DataFixture]
public class GuildDialogTipTests
{
    sealed class Pane : IGuideEventPane
    {
        public readonly List<(int Id, int TextId)> Tips = new();
        public bool Loaded => true;
        public void ShowTutorial(int entityId, int textId, bool first) { }
        public void HideTutorial(int entityId) { }
        public bool TutorialShowing => false;
        public void ShowSummary(int entityId, int textId, int durationMs = 0) { }
        public void HideSummary(int entityId) { }
        public bool SummaryShowing => false;
        public void AddArrow(GuideArrow arrow) { }
        public void ReleaseArrow(int entityId) { }
        public void QueueOrShowTextTip(int entityId, int textId) => Tips.Add((entityId, textId));
        public void AdvanceTextTip(int entityId) { }
        public int LastClosedTip => 0;
    }

    sealed class Dlg : GuideDialog
    {
        readonly string n;
        public Dlg(string n) { this.n = n; }
        public override string TypeName => n;
        public override bool Hidden => false;
    }

    sealed class World : GuideWorld
    {
        public readonly Pane Tip = new();
        public uint Time = 1000;
        public readonly HashSet<string> Open = new();
        public override uint Now => Time;
        public override IGuideEventPane Pane => Tip;
        public override int GuideMode => 1;
        public override void GuideLog(string text) { }
        public override GuideDialog FindDialog(string name) =>
            GuideDialogLookup.Resolve(name, n => Open.Contains(n) ? new Dlg(n) : null);
    }

    static (World w, GuideManager g) Character(GuideTable table, params (int SaveId, int Step)[] record)
    {
        var w = new World();
        var g = new GuideManager(w);
        g.Load(table);
        Assert.That(g.LoadErrors, Is.Empty);
        g.ReceiveStates(new GuideRecordIn(record, 0));
        w.Time += 300; g.Tick();
        return (w, g);
    }

    static void Open(World w, GuideManager g, bool open)
    {
        if (open) w.Open.Add("GuildDialog"); else w.Open.Remove("GuildDialog");
        g.QueueOccurrence(GuideOccurrence.Dialog, 0);
        for (int i = 0; i < 4; i++) { w.Time += 300; g.Tick(); }
    }

    static int GuildTips(World w) => w.Tip.Tips.Count(t => t.Id == 10591);

    [Test]
    [GameData]
    public void AFirstOpenShowsTheTipOnceThenTheCharacterHasItSaved()
    {
        var table = GuideTable.Load(new PackSet(DataSets.Dir()));
        var (w, g) = Character(table);
        Assert.That(g.FindEntity(10591), Is.Not.Null, "the data's event");
        Assert.That(g.IsCleared(10591), Is.False);
        Assert.That(g.StateChanged, Is.False, "nothing to send before the open");
        Open(w, g, true);
        Assert.That(w.Tip.Tips.Where(t => t.Id == 10591).ToList(), Is.EqualTo(new[] { (10591, 10591) }), "the tip text 10591 shows once");
        Assert.That(g.IsCleared(10591), Is.True, "forceClear finishes the event at once");
        // MyPC::SendFunctionCube (mypc.cpp:2835) sends GuideRecord only when GetStateChanged is set: the live session's
        // SendGuideStates at the next portal move or quit checks the same flag
        Assert.That(g.StateChanged, Is.True, "the cleared step is marked for the next GuideRecord send");
        Assert.That(g.SendStates().Steps.Select(s => s.SaveId), Does.Contain(10591), "its save id goes to the server");
        Assert.That(g.StateChanged, Is.False, "sent once");
        Open(w, g, false);
        Open(w, g, true);
        Assert.That(GuildTips(w), Is.EqualTo(1), "a second open of the dialog shows no second tip");
        Assert.That(g.StateChanged, Is.False, "and nothing new to send");
    }

    [Test]
    [GameData]
    public void ACharacterWhoseRecordHasTheStepNeverGetsTheTip()
    {
        var table = GuideTable.Load(new PackSet(DataSets.Dir()));
        var (w0, g0) = Character(table);
        Open(w0, g0, true);
        var saved = g0.SendStates().Steps.ToArray();
        var (w, g) = Character(table, saved);      // the record the server keeps for that character at the next login
        Open(w, g, true);
        Assert.That(GuildTips(w), Is.Zero, "the saved step keeps it closed");
        var (w2, g2) = Character(table);           // another character of the account has its own record
        Open(w2, g2, true);
        Assert.That(GuildTips(w2), Is.EqualTo(1), "the flag belongs to the character, not the account");
    }
}
