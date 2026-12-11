using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The own SP bar's infinity mark: UIMainPlayerInfo::SetInfinity (uimainplayerinfo.cpp:973) plays m_playerInfo.onShowInfinity
/// while the own buffs hold an &lt;UI infinitySP&gt; effect and onHideInfinity when it goes (AdditionalCliList::UpdateInfinitySP,
/// additionalcli_2.cpp:1150), forced once at load (:499). The movie's StatInfo shows m_sp's "infinity" child and draws the SP
/// text white (16777215) while shown, hides it and draws the text 8969727 while hidden. An HP change refreshes the slots only
/// while the summed spConsumeChangeHpRate is not 0 (vfunc_oa0_3, :733).
/// </summary>
[DataFixture]
public class MainPlayerInfoInfinityTests
{
    sealed class Rig
    {
        public UiHost Host;
        public UiModel Model;
        public Player Player;
        public MainPlayerInfoController C;
        public object Stat => Host.Child("m_stat", Host.Child("m_playerInfo"));
        public bool MarkVisible => Host.Child("infinity", Host.Child("m_sp", Stat)) is { } m && Rt.ToBoolean(Host.Get(m, "visible"));
        public string Infinity => Rt.ToString(Host.Get(Host.Child("m_infinity", Stat), "currentLabel"));
        public void Frames() { for (int i = 0; i < 4; i++) Player.Tick(); }
    }

    static Rig Load(AdditionalBuffList own)
    {
        var packs = TestData.Packs(DataSets.Dir());   // the run-long set: never disposed here (other fixtures read it at the same time)
        var src = TestData.Movies(packs);
        var r = new Rig { Model = new UiModel(GameTables.Shared(packs, "en")) { Keys = new KeyTable(packs, "en"), HasLocalPlayer = true } };
        UiFixture.Apply(r.Model);
        r.C = new MainPlayerInfoController { OwnBuffs = own };
        var (rt, p) = src.Open(r.C.Movie, x => x.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        r.Player = p;
        r.Host = new UiHost(p, r.C, r.Model);
        Assert.That(r.Host.Load(), Is.True, "uimainplayerinfo load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 10; i++) p.Tick();
        return r;
    }

    static AdditionalLevelData Infinity() => new() { Level = 1, InfinitySp = true };

    [Test, GameData]
    public void TheMarkShowsWhileAnInfinityEffectIsHeldAndHidesWhenItGoes()
    {
        var own = new AdditionalBuffList((_, _) => null);
        var r = Load(own);
        Assert.That(r.MarkVisible, Is.False, "hidden at load without the effect");
        string hidden = r.Infinity;

        var held = SkillSpCostTests.Held(Infinity());
        r.C.OwnBuffs = held;
        r.C.UpdateInfinitySp();
        r.Frames();
        Assert.That(r.MarkVisible, Is.True, "shown while 10500181-like effect is held");
        Assert.That(r.Infinity, Is.Not.EqualTo(hidden), "m_infinity plays show");

        r.C.OwnBuffs = own;
        r.C.UpdateInfinitySp();
        r.Frames();
        Assert.That(r.MarkVisible, Is.False, "hidden after the effect goes");
    }

    [Test, GameData]
    public void TheLoadForcesTheMarkFromTheHeldBuffs()
    {
        var r = Load(SkillSpCostTests.Held(Infinity()));
        r.Frames();
        Assert.That(r.MarkVisible, Is.True, "an effect held at load shows the mark (:499)");
    }

    [Test, GameData]
    public void AnHpChangeRefreshesTheSlotsOnlyUnderAnHpRate()
    {
        var r = Load(new AdditionalBuffList((_, _) => null));
        r.C.FlushSlotRefresh();
        Assert.That(r.C.PendingSlotRefresh, Is.Zero, "flushed");
        r.Model.Player.HpCur = r.Model.Player.HpMax / 2;
        r.Model.Notify(StatusEvent.Hp);
        Assert.That(r.C.PendingSlotRefresh, Is.Zero,
            "no spConsumeChangeHpRate: an HP change queues no refresh");

        r.C.OwnBuffs = SkillSpCostTests.Held(new AdditionalLevelData { Level = 1, ConsumeSpChangeHpRate = 0.5f });
        r.Model.Player.HpCur = r.Model.Player.HpMax / 3;
        r.Model.Notify(StatusEvent.Hp);
        Assert.That(r.C.PendingSlotRefresh & MainPlayerInfoController.RefreshGray, Is.Not.Zero, "under an HP rate it does");
    }
}
