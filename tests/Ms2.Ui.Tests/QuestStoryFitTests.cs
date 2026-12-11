using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// GitHub issue #19 on a field with no filter: the quest log's story text (m_questInfo.m_container.story), placed with no glow
/// or drop shadow on it or on a clip above it, so TextNode draws it with a new label's settings (shadow size 1, a transparent
/// shadow). A long story scrolled to its end at the 1600x900 and 1920x1080 label scales: the label draws the shown lines at
/// the field's advance and the last one ends inside the field.
/// </summary>
[DataFixture]
public class QuestStoryFitTests
{
    sealed class Folder : ICharacterFolder
    {
        public string Read(string file) => null;
        public void Write(string file, string text) { }
    }

    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static UiHost Open(QuestDialogController c)
    {
        if (packs == null)
        {
            var d = DataSets.Dir();
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        var (rt, p) = src.Open(c.Movie, r => { r.Budget = 20_000_000; r.FixedWallClock = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc); });
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(tables)) { Folder = new Folder(), ClientStageW = 1920, ClientStageH = 1080 };
        Assert.That(h.Load(), Is.True, string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) p.Tick();
        return h;
    }

    static AsTextField Story(UiHost h)
    {
        var st = new Stack<AsDisplayObject>();
        st.Push(h.Player.Stage);
        while (st.Count > 0)
        {
            var o = st.Pop();
            if (o is AsTextField tf && tf.InstanceName == "story" && tf.Parent?.InstanceName == "m_container") return tf;
            if (o is AsContainer c) foreach (var ch in c.Children) st.Push(ch);
        }
        return null;
    }

    /// <summary>The story field's font is 16 px: its label ramp size is 16 at 1280x720, 18 at 1600x900 and 22 at 1920x1080 (the
    /// label font's height is 1.5625 of its ramp size).</summary>
    [GameData]
    [TestCase(1.0, 16)]
    [TestCase(0.8888889, 18)]
    [TestCase(0.72727275, 22)]
    public void ALongStoryEndsInsideTheFieldAtTheFieldsAdvance(double labelScale, int ramp)
    {
        var h = Open(new QuestDialogController());
        var tf = Story(h);
        Assert.That(tf, Is.Not.Null, "the quest log has its story field");
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < 40; i++) sb.Append("Story line ").Append(i).Append(" of a long quest, with_underscores_below.\r");
        h.Invoke(h.Child("m_questInfo"), "setData", h.Obj(("id", 100u), ("title", "A quest"), ("level", ""), ("date", ""),
            ("story", sb.ToString()), ("disableGiveup", 1), ("main", true)));
        for (int i = 0; i < 3; i++) h.Player.Tick();
        Assert.That(Rt.ToNumber(h.Get(tf, "numLines")), Is.GreaterThan(40), "the story wraps");
        Assert.That(ChatScrollTests.LabelShadow(tf), Is.EqualTo((0, 1, 0f)), "the story has no filter: a new label's transparent shadow");
        ChatScrollTests.AssertDrawnLinesFit(h, tf, labelScale, ramp * 1.5625);
        Assert.That(h.RT.Errors, Is.Empty);
    }
}
