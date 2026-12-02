using System.Xml.Linq;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The Maple Guide (UILearningQuestDialog) opens by itself, and from the game menu, only where FUN_140ea1e20
/// (uilearningquestdialog.cpp:312-355) lets it: the field scene is the current sub scene, the dialog is closed, and
/// FUN_140930b70 (unit_14092f420_accountsessionstate.cpp:794) is true, which reads the field entry's two bytes
/// (scenestategame.cpp:2341-2342): not field type 2, and instance type 0. No game data: the rows and the quest state are made here.
/// </summary>
public class LearningQuestGateTests
{
    sealed class State : IQuestState
    {
        public IReadOnlyList<QuestRecord> Records => new List<QuestRecord>();
        public QuestRecord Get(int questId) => null;
        public bool CanStart(int questId) => true;
        public int PlayerLevel => 50;
        public long CharacterId => 1;
        public bool NpcFieldOpen(int npcId, int fieldId) => false;
    }

    static LearningQuestController Guide(out List<string> log)
    {
        var table = new QuestTable("", null);
        table.AddQuests(XDocument.Parse(@"<ms2><quest id=""100""><basic questType=""0"" /><require /></quest></ms2>"));
        table.BuildIndexes();
        var l = log = new List<string>();
        var c = new LearningQuestController
        {
            Table = table,
            State = new State(),
            HasLocalPlayer = () => true,
            PlayerLevel = () => 50,
            FieldId = () => 2000001,
        };
        c.Rows[1] = new LearningQuestController.Learning(1, 1, "movie", 1, 100, 0, 2000001, 0, 0);
        c.OpenRequested += () => l.Add("open");
        c.LoadSeen();
        return c;
    }

    [Test]
    public void TheEntryRuleIsNotFieldType2AndInstanceType0ForEveryPair()
    {
        int allowed = 0;
        for (int ft = 0; ft < 256; ft++)
            for (int it = 0; it < 256; it++)
            {
                bool want = ft != 2 && it == 0;
                Assert.That(LearningQuestController.EntryAllows(ft, it), Is.EqualTo(want), $"field type {ft}, instance type {it}");
                if (want) allowed++;
            }
        Assert.That(allowed, Is.EqualTo(255), "every field type but 2 with instance type 0");
    }

    /// <summary>The field entries the client names: the instance types 7 (skillslot.cpp:3324), 8 (FUN_140930b40), 0xd (the
    /// instance entry sub scene, scenestategame.cpp:2360) and 0xf (the wedding progress, itemfunctiondispatch.cpp:1834).</summary>
    [TestCase(0, 0, true)]
    [TestCase(1, 0, true)]
    [TestCase(2, 0, false)]
    [TestCase(0, 7, false)]
    [TestCase(1, 8, false)]
    [TestCase(0, 0xd, false)]
    [TestCase(0, 0xf, false)]
    [TestCase(2, 8, false)]
    public void ARoomOrDungeonEntryKeepsTheGuideShut(int fieldType, int instanceType, bool opens)
    {
        var c = Guide(out var log);
        c.FieldEntry = () => (fieldType, instanceType);
        Assert.That(c.FieldAllows(), Is.EqualTo(opens));
        c.MarkDirty();
        c.Update();
        Assert.That(log, Is.EqualTo(opens ? new[] { "open" } : new string[0]), "the new learning quest opens on its own only where the field allows");
        Assert.That(c.PickFirst(false), Is.EqualTo(opens), "and so does the game menu's entry");
    }

    [Test]
    public void TheGuideOpensOnlyInTheFieldSceneOnAFieldThatAllowsIt()
    {
        foreach (bool scene in new[] { true, false })
            foreach (var (ft, it) in new[] { (0, 0), (1, 0), (2, 0), (0, 8) })
            {
                var c = Guide(out var log);
                c.InFieldScene = () => scene;
                c.FieldEntry = () => (ft, it);
                bool want = scene && ft != 2 && it == 0;
                Assert.That(c.PickFirst(true), Is.EqualTo(want), $"scene {scene}, entry {ft}/{it}");
                Assert.That(log.Count, Is.EqualTo(want ? 1 : 0), $"scene {scene}, entry {ft}/{it}");
            }
    }

    [Test]
    public void BeforeAnyEntryTheStaticsAreZeroAndTheGuideMayOpen()
    {
        var c = Guide(out var log);
        Assert.That(c.FieldAllows(), Is.True);
        Assert.That(c.PickFirst(true), Is.True);
        Assert.That(log, Is.EqualTo(new[] { "open" }));
    }

    /// <summary>FUN_140ea1e20's display flag stops only the new open: the game menu's entry (FUN_140930b70 still true) goes on.</summary>
    [Test]
    public void TheAutoOpenFlagStopsOnlyTheNewOpen()
    {
        var c = Guide(out var log);
        c.AutoOpenOff = () => true;
        Assert.That(c.PickFirst(true), Is.False);
        Assert.That(c.PickFirst(false), Is.True);
        Assert.That(log, Is.EqualTo(new[] { "open" }));
    }

    /// <summary>The ctor clears m_80 (uilearningquestdialog.cpp:113): no settings file, so no host is asked for one.</summary>
    [Test]
    public void TheGuideReadsAndWritesNoPlaceFile()
    {
        var c = Guide(out _);
        Assert.DoesNotThrow(() => { c.SaveTransform(); c.LoadTransform(); });
    }
}
