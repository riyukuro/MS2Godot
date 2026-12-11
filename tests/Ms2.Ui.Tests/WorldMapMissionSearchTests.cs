using Ms2.Avm2.Flash;
using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class WorldMapTests
{
    sealed class MissionBook : IQuestState
    {
        public readonly Dictionary<int, QuestRecord> Map = new();
        public IReadOnlyList<QuestRecord> Records => Map.Values.OrderBy(r => r.Id).ToList();
        public QuestRecord Get(int questId) => Map.TryGetValue(questId, out var r) ? r : null;
        public bool CanStart(int questId) => false;
        public int PlayerLevel => 60;
        public long CharacterId => 0;
        public bool NpcFieldOpen(int npcId, int fieldId) => false;
    }

    static List<string> PanelTexts(AsDisplayObject o)
    {
        var l = new List<string>();
        void Walk(AsDisplayObject d)
        {
            if (d is AsTextField t && !string.IsNullOrEmpty(t.Text)) l.Add(t.Text);
            if (d is AsContainer k) foreach (var x in k.Children) Walk(x);
        }
        Walk(o);
        return l;
    }

    /// <summary>
    /// The "Show" toggle (onCllckFieldMission, uiworldmapdialog.cpp:732-741) sets the side panel through SetFieldSearchInfo
    /// with the mission flag, BuildMissionSearch (@0x141b9bf10, worldmapmanager.cpp:1403): the field's title and one
    /// "mission" line per condition of each of its field mission quests (GetQuestConditionTexts, with the count suffix
    /// "(current/goal)"), which the panel lists under Exploration Goals. A rewarded quest's lines show the goal reached.
    /// Turning Show off gives the field's details back.
    /// </summary>
    [Test]
    [GameData]
    public void ShowListsTheFieldsExplorationGoalsInThePanel()
    {
        var (h, c, rt) = Load();
        var missions = FieldMissions.Load(packs, new Ms2.Formats.World.GameStrings(packs, "en").Languages, LobbyFeatures.LocaleOf(packs),
            f => LobbyFeatures.IsEnabled(packs, f));
        var book = new MissionBook();
        c.Missions = missions;
        c.MissionState = book;
        var ids = missions.QuestIds((int)Tria);
        Assert.That(ids, Is.Not.Empty, "Tria has field missions");
        book.Map[ids[0]] = new QuestRecord(ids[0], 2, 0, 0, 0, false, false);       // rewarded: its lines show the goal

        var o = c.MissionSearch(Tria);
        var lines = ((List<object>)o["mission"]).Select(m => (string)((Dictionary<string, object>)m)["text"]).ToList();
        int conditions = ids.Sum(id => missions.Quest(id)?.Conditions.Length ?? 0);
        foreach (var l in lines) TestContext.WriteLine("  " + l);
        Assert.That(lines, Has.Count.EqualTo(conditions), "one line per condition of each quest");
        Assert.That(lines, Has.All.Not.Empty);
        Assert.That(lines, Has.All.Match(@"\(\d+/\d+\)$"), "every Tria goal has a count");
        var firstGoal = missions.Quest(ids[0]).Conditions[0].Goal;
        Assert.That(lines[0], Does.EndWith($"({firstGoal}/{firstGoal})"), "a rewarded quest shows its goal reached");
        Assert.That(o["title"], Is.EqualTo(c.FieldDetails(Tria)["title"]));
        Assert.That(o["fieldSN"], Is.EqualTo(Tria));

        var info = (AsDisplayObject)h.Child("m_searchInfo");
        Assert.That(c.OnCallback("onCllckFieldMission", new object[] { Tria, true }), Is.True);
        for (int i = 0; i < 5; i++) h.Player.Tick();
        var shown = PanelTexts(info);
        foreach (var l in lines) Assert.That(shown, Does.Contain(l), "the panel lists " + l);
        Assert.That(rt.Errors, Is.Empty);

        Assert.That(c.OnCallback("onCllckFieldMission", new object[] { Tria, false }), Is.True);
        for (int i = 0; i < 5; i++) h.Player.Tick();
        shown = PanelTexts(info);
        Assert.That(shown.Intersect(lines), Is.Empty, "Show off lists the field's details again");
        Assert.That(rt.Errors, Is.Empty);
    }
}
