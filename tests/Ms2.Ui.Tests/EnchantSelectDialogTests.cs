using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The enchant npc choice (uienchantselectdialog as UIEnchantSelectDialog, UI 0x4e91): OnLoadComplete's buttons and
/// recommend marker (@0x140e29410) and OnTypeButtonClick (@0x140e29860).</summary>
[DataFixture]
public class EnchantSelectDialogTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    static void Packs()
    {
        if (packs != null) return;
        packs = TestData.Packs(DataSets.Dir());
        src = TestData.Movies(packs);
    }

    sealed class Rig
    {
        public EnchantSelectDialogController C = new();
        public List<int> Talks = new();
        public List<(string, string)> Opened = new();
        public List<string> Notices = new();
        public bool Battle, HasScript = true;
        public UiModel Model;
        public UiHost Host;
        public Player Player;

        public Rig(bool recommend = false)
        {
            Packs();
            Model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
            if (recommend) Model.Features.Add(EnchantSelectDialogController.RecommendFeature);
            C.TalkRefused = () => Battle;
            C.BeginTalk = npc => { Talks.Add(npc); return HasScript; };
            C.OpenTalkDialog = (d, m) => Opened.Add((d, m));
            C.NoticeText += Notices.Add;
            var (rt, p) = src.Open(C.Movie, r => r.Budget = 20_000_000);
            p.StageW = 1280; p.StageH = 720;
            p.Translate = k => k.TrimStart('$');
            Player = p;
            Host = new UiHost(p, C, Model);
            Assert.That(Host.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 10; i++) Player.Tick();
        }

        public bool Closed() { for (int i = 0; i < 120 && !C.IsClosed; i++) Player.Tick(); return C.IsClosed; }

        public bool Listens(string child) => Host.Child(child) is { } b && Rt.ToBoolean(Host.Invoke(b, "hasEventListener", "buttonClick"));
    }

    [GameData]
    [Test]
    public void TheButtonsListenAndTheMarkerFollowsTheFeature()
    {
        var r = new Rig();
        Assert.That(r.Listens("m_type1Button"), Is.True);
        Assert.That(r.Listens("m_type2Button"), Is.True);
        Assert.That(r.Listens("m_close"), Is.True);
        Assert.That(r.Host.Child("m_recommendType2"), Is.Not.Null);
        Assert.That(r.C.RecommendShown, Is.False);
        Assert.That(new Rig(recommend: true).C.RecommendShown, Is.True);
    }

    [GameData]
    [TestCase(1, EnchantSelectDialogController.LotteryNpc, "lottery")]
    [TestCase(2, EnchantSelectDialogController.ExpNpc, "expMode")]
    public void ATypeBeginsItsNpcTalkOpensTheEnchantModeAndCloses(int button, int npc, string mode)
    {
        var r = new Rig();
        r.C.OnTypeButtonClick(button);
        Assert.That(r.Talks, Is.EqualTo(new[] { npc }));
        Assert.That(r.Opened, Is.EqualTo(new[] { ("ItemEnchantDialog", mode) }));
        Assert.That(r.Closed(), Is.True);
    }

    [GameData]
    [Test]
    public void TheBattleStateRefusesAndKeepsTheWindow()
    {
        var r = new Rig { };
        r.Battle = true;
        r.C.OnTypeButtonClick(1);
        Assert.That(r.Talks, Is.Empty);
        Assert.That(r.Notices, Is.EqualTo(new[] { r.Model.Tables.Common("s_error_talk_battle_state_force_talk") ?? "" }));
        Assert.That(r.Closed(), Is.False);
    }

    [GameData]
    [Test]
    public void NoScriptOrNoNpcOpensNothingButCloses()
    {
        var r = new Rig { };
        r.HasScript = false;
        r.C.OnTypeButtonClick(2);
        Assert.That(r.Talks, Is.EqualTo(new[] { EnchantSelectDialogController.ExpNpc }));
        Assert.That(r.Opened, Is.Empty);
        Assert.That(r.Closed(), Is.True);
        var r2 = new Rig();
        r2.C.OnTypeButtonClick(3);
        Assert.That(r2.Talks, Is.Empty);
        Assert.That(r2.Closed(), Is.True);
    }
}
