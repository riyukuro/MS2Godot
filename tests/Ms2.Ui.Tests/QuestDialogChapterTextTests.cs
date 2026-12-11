using System.Xml.Linq;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The quest log builds its tree from a chapter the table has no text for (uiquestdialog.cpp:1305-1318: a node without a
/// renderer is an empty object, not a movie row).</summary>
[DataFixture]
public class QuestDialogChapterTextTests
{
    sealed class State : IQuestState
    {
        public readonly SortedDictionary<int, QuestRecord> ById = new();
        public IReadOnlyList<QuestRecord> Records => ById.Values.ToList();
        public QuestRecord Get(int questId) => ById.TryGetValue(questId, out var q) ? q : null;
        public bool CanStart(int questId) => false;
        public int PlayerLevel => 10;
        public long CharacterId => 7;
        public bool NpcFieldOpen(int npcId, int fieldId) => false;
    }

    sealed class Folder : ICharacterFolder
    {
        public string Read(string file) => null;
        public void Write(string file, string text) { }
    }

    [Test]
    [GameData]
    public void AChapterWithoutChapterTextOpensWithoutThrowing()
    {
        var t = new QuestTable("KR", _ => true);
        t.AddQuests(XDocument.Parse(@"<ms2><quest id=""50001""><basic chapterID=""99999"" questType=""0"" standardLevel=""1"" /><require quest="""" /><start npc=""0"" /></quest></ms2>"));
        t.BuildIndexes();   // no chapter 99999 text on purpose
        var state = new State();
        state.ById[50001] = new QuestRecord(50001, 1, 0, 0, 0, false, false);
        var c = new QuestDialogController { Log = new QuestLog(t, state), OpenSubTab = 1 };
        var packs = TestData.Packs(DataSets.Dir());
        var src = TestData.Movies(packs);
        var (rt, p) = src.Open(c.Movie, r => { r.Budget = 20_000_000; r.FixedWallClock = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc); });
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(GameTables.Shared(packs, "en"))) { Folder = new Folder(), ClientStageW = 1920, ClientStageH = 1080 };
        Assert.DoesNotThrow(() =>
        {
            Assert.That(h.Load(), Is.True, string.Join("; ", rt.Errors));
            for (int i = 0; i < 30; i++) p.Tick();
            c.RefreshTab();
        });
    }
}
