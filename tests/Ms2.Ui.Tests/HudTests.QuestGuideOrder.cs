using System.Xml.Linq;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Quest;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class HudTests
{
    [Test, GameData]
    public void QuestGuideListsTheTrackedQuestsInTheMoviesOwnOrder()
    {
        // BuildAll hands the movie the quests in quest-id order and does not sort them: the movie's own buildAll sorts its
        // entities (onSortEntity) by getPriority of the quest data, then by acceptedDate, the start time, earliest first.
        // So the row order follows the start times, not the ids, whatever order the list came in.
        var model = Model();
        var t = new QuestTable("KR", _ => true) { Common = k => k == "s_quest_name_with_level" ? "{0} (Lv. {1})" : "" };
        t.AddQuests(XDocument.Parse(@"<ms2>
            <quest id=""1""><basic questType=""0"" standardLevel=""3"" /><condition type=""npc"" code=""7"" value=""1"" /></quest>
            <quest id=""2""><basic questType=""0"" standardLevel=""4"" /><condition type=""npc"" code=""7"" value=""2"" /></quest>
            <quest id=""3""><basic questType=""0"" standardLevel=""5"" /><condition type=""npc"" code=""7"" value=""1"" /></quest></ms2>"));
        t.BuildIndexes();
        t.AddDescriptions(XDocument.Parse(@"<ms2>
            <quest questID=""1"" name=""First"" /><quest questID=""2"" name=""Second"" /><quest questID=""3"" name=""Third"" /></ms2>"));
        static QuestRecord Q(int id, long started) => new(id, 1, started, 0, 1, false, false, new long[] { 0 });
        var state = new ChangingQuests();
        state.Set(Q(1, 300));
        state.Set(Q(2, 100));
        state.Set(Q(3, 200));
        var c = new QuestGuideController { Table = t, State = state };
        var h = Load(c, model);
        var container = (AsContainer)h.Get(h.Entity, "m_dragContainer");
        string Name(AsDisplayObject e) => AllTexts(e).First(s => s.Contains("Lv.")).Split('=')[1].Split(" (")[0];
        var rows = container.Children.OrderBy(e => Rt.ToNumber(h.Get(e, "y"))).Select(e => Name((AsDisplayObject)e)).ToArray();
        Assert.That(rows, Is.EqualTo(new[] { "Second", "Third", "First" }), "earliest accepted first, not quest id order");
        Assert.That(h.RT.Errors, Is.Empty);
    }
}
