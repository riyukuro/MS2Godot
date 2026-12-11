using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The main panel's SP and EP: the status events call m_playerInfo.setSP(cur, max) and setEP(old, cur, max)
/// (UIMainPlayerInfo::vfunc_oa0_4 / vfunc_oa0_5, uimainplayerinfo.cpp:739-764). The movie does not expose the old EP argument, so
/// the checks read what it draws: the stat bar's SP texts and the six EP gauges' frame labels (calcFrame: normal below the
/// lower of old and new, consume between them on a drop, recovery on a rise, empty above), on each data set.
/// </summary>
[DataFixture]
public class MainPlayerInfoSpEpTests
{
    sealed class Rig
    {
        public UiHost Host;
        public UiModel Model;
        public Player Player;
        public object Stat => Host.Child("m_stat", Host.Child("m_playerInfo"));

        public string Text(string name) => Rt.ToString(Host.Get(Host.Get(Stat, name), "text"));
        public string[] Gauges()
        {
            var ep = Host.Child("m_ep", Stat);
            var l = new string[6];
            for (int i = 0; i < 6; i++) l[i] = Rt.ToString(Host.Get(Host.Child("gauge" + i, ep), "currentLabel"));
            return l;
        }

        public void Sp(long cur, long max) { Model.Player.SpCur = cur; Model.Player.SpMax = max; Model.Notify(StatusEvent.Sp); Frames(); }
        public void Ep(long cur, long max) { Model.Player.EpCur = cur; Model.Player.EpMax = max; Model.Notify(StatusEvent.Ep); Frames(); }
        void Frames() { for (int i = 0; i < 6; i++) Player.Tick(); }
    }

    static Rig Load()
    {
        var packs = TestData.Packs(DataSets.Dir());   // the run-long set: never disposed here (other fixtures read it at the same time)
        var src = TestData.Movies(packs);
        var r = new Rig { Model = new UiModel(GameTables.Shared(packs, "en")) { Keys = new KeyTable(packs, "en"), HasLocalPlayer = true } };
        UiFixture.Apply(r.Model);                                    // sp 82 / 100, ep 100 / 120
        var c = new MainPlayerInfoController();
        var (rt, p) = src.Open(c.Movie, x => x.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        r.Player = p;
        r.Host = new UiHost(p, c, r.Model);
        Assert.That(r.Host.Load(), Is.True, "uimainplayerinfo load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 10; i++) p.Tick();
        return r;
    }

    [Test, GameData]
    public void AnSpChangeSetsTheCurrentAndMaximumTexts()
    {
        var r = Load();
        r.Sp(30, 100);
        Assert.That((r.Text("m_curSp"), r.Text("m_maxSp")), Is.EqualTo(("30", "100")), "a drop");
        r.Sp(95, 100);
        Assert.That((r.Text("m_curSp"), r.Text("m_maxSp")), Is.EqualTo(("95", "100")), "a rise");
        r.Sp(95, 140);
        Assert.That((r.Text("m_curSp"), r.Text("m_maxSp")), Is.EqualTo(("95", "140")), "a new maximum");
    }

    [Test, GameData]
    public void AnEpDropConsumesTheGaugesBetweenTheOldAndNewSixths()
    {
        var r = Load();
        r.Ep(40, 120);                  // 100 -> 40 of 120: sixths 5 -> 2
        Assert.That(r.Gauges(), Is.EqualTo(new[] { "normal", "normal", "consume", "consume", "consume", "empty" }));
    }

    [Test, GameData]
    public void AnEpRiseRecoversTheGaugesFromTheLastValueNotTheLastDrop()
    {
        var r = Load();
        r.Ep(40, 120);
        r.Ep(110, 120);                 // 40 -> 110: sixths 2 -> 5 (the old argument is the previous event's value)
        Assert.That(r.Gauges(), Is.EqualTo(new[] { "normal", "normal", "recovery", "recovery", "recovery", "empty" }));
    }

    [Test, GameData]
    public void AnEpRiseFromTheSeededValueRecoversTheLastSixth()
    {
        var r = Load();
        r.Ep(120, 120);                 // 100 -> 120: sixths 5 -> 6, the sixth gauge recovers
        Assert.That(r.Gauges(), Is.EqualTo(new[] { "normal", "normal", "normal", "normal", "normal", "recovery" }));
    }
}
