using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The npc duel bar (UINpcDuelHPBarDialog, uinpcduelhpbardialog.cpp) run by its movie: the Trigger 0x15 show and
/// hide, the countdown, both sides and the npc's hp cut into bars (needs MS2_DATA).</summary>
[DataFixture]
public class NpcDuelHpBarTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    sealed class Rig
    {
        public NpcDuelHpBarController C;
        public UiHost H;
        public Runtime RT;
        public Player P;
        public uint Now = 10_000;
        public int Opens;
        public long NpcHp = 1000, NpcMax = 1000;
        public readonly List<bool> Upper = new();
    }

    static Rig New()
    {
        var d = DataSets.Dir();
        if (packs == null)
        {
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        var g = new Rig();
        g.C = new NpcDuelHpBarController
        {
            NowMs = () => g.Now,
            LocalPlayer = () => new NpcDuelHpBarController.Player("Tester", 100, "", 400, 800),
            FindNpc = id => id == 77 ? new NpcDuelHpBarController.Npc(21000003, 0, "", 37, g.NpcHp, g.NpcMax) : null,
            OpenRequested = () => g.Opens++,
        };
        return g;
    }

    static void Load(Rig g)
    {
        var (rt, p) = src.Open(g.C.Movie, r => r.Budget = 20_000_000, g.C.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        g.RT = rt; g.P = p;
        g.H = new UiHost(p, g.C, new UiModel(tables));
        Assert.That(g.H.Load(), Is.True, g.C.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
    }

    static object Member(Rig g, string child, string member) => g.H.Get(g.H.FindNamed(child), member);

    [Test]
    [GameData]
    public void AShowStartsTheDuelOpensTheDialogAndUnloadsTheUpperBarAndAHideUndoesIt()
    {
        var g = New();
        g.C.Apply(new TriggerDuelHpBar(true, 77, 125_000, 0), g.Upper.Add);
        Assert.That((g.C.ObjectId, g.C.BarCount, g.Opens), Is.EqualTo((77, 1, 1)), "a bar count of 0 counts as 1");
        Assert.That(g.Upper, Is.EqualTo(new[] { false }));
        g.C.Apply(new TriggerDuelHpBar(false, 0, 0, 0), g.Upper.Add);
        Assert.That(g.Upper, Is.EqualTo(new[] { false, true }));
        Assert.That(g.Opens, Is.EqualTo(1), "a hide opens nothing");
    }

    [Test]
    [GameData]
    public void TheLoadFillsBothSidesAndTheTimeCountsDownToZero()
    {
        var g = New();
        g.C.StartDuelBar(77, 125_000, 4);
        Load(g);
        Assert.That(Member(g, "m_leftName", "text"), Is.EqualTo("Tester"));
        Assert.That(Member(g, "m_rightLevel", "text"), Is.EqualTo("37"));
        g.Now += 500;
        g.C.Update();
        Assert.That(g.C.ShownTime, Is.EqualTo("0204"), "124.5 s left: whole seconds");
        g.Now += 200_000;
        g.C.Update();
        Assert.That(g.C.ShownTime, Is.EqualTo("0000"), "past the end tick");
        for (int i = 0; i < 10; i++) g.P.Tick();
        Assert.That(g.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void TheNpcHpIsCutIntoTheBarCountsEqualBars()
    {
        var g = New();
        g.C.StartDuelBar(77, 60_000, 4);
        Load(g);
        g.C.Update();
        Assert.That(g.C.RightBar, Is.EqualTo((250L, 250L, 4)), "full hp: the top bar is full (1000 / 250 + 1 = 5, held at 4)");
        Assert.That(Member(g, "m_rightBarCount", "visible"), Is.EqualTo(true));
        Assert.That(Member(g, "m_rightBarCount", "text"),
            Is.EqualTo(ClientFormat.Format(tables.Common("s_npc_duelhpbar_dialog_barCount") ?? "", 4)));
        Assert.That(Member(g, "m_rightHP_BG", "visible"), Is.EqualTo(true), "the movie shows the next bar's colour under it");
        g.NpcHp = 600;
        g.C.Update();
        Assert.That(g.C.RightBar, Is.EqualTo((100L, 250L, 3)));
        g.NpcHp = 100;
        g.C.Update();
        Assert.That(g.C.RightBar, Is.EqualTo((100L, 250L, 1)));
        Assert.That(Member(g, "m_rightBarCount", "visible"), Is.EqualTo(false), "one bar: no count");
        Assert.That(Member(g, "m_rightHP_BG", "visible"), Is.EqualTo(false));
        g.NpcHp = 0;
        g.C.Update();
        Assert.That(g.C.RightBar, Is.EqualTo((0L, 250L, 1)));
        // a max hp of 0 sends nothing
        g.NpcHp = 5; g.NpcMax = 0;
        g.C.Update();
        Assert.That(g.C.RightBar, Is.EqualTo((0L, 250L, 1)));
        Assert.That(g.RT.Errors, Is.Empty);
    }

    [Test]
    [GameData]
    public void AnUnknownNpcLeavesTheRightSideAndTheCloseForgetsTheDuel()
    {
        var g = New();
        g.C.StartDuelBar(5, 60_000, 3);
        Load(g);
        g.C.Update();
        Assert.That(g.C.RightBar, Is.EqualTo((0L, 0L, 0)), "no npc of that id: setHpBarRight is not called");
        Assert.That(Member(g, "m_leftName", "text"), Is.EqualTo("Tester"), "the left side is filled");
        g.C.Close();
        for (int i = 0; i < 120 && !g.C.IsClosed; i++) g.P.Tick();     // the close tween ends with OnEndClose
        Assert.That(g.C.IsClosed, Is.True);
        Assert.That((g.C.ObjectId, g.C.BarCount), Is.EqualTo((0, 1)), "vfunc_67: object 0, one bar");
    }

    const uint DuelPlain = 1, DuelMineOnly = 2, DuelCategory9 = 3;

    static AdditionalLevelData DuelLevel(uint id, ushort level) => id switch
    {
        DuelPlain => new AdditionalLevelData { Level = level, IconOnOff = 1, Icon = "a.png", Parent = new AdditionalData { Id = id } },
        DuelMineOnly => new AdditionalLevelData { Level = level, IconOnOff = 2, Icon = "b.png", Parent = new AdditionalData { Id = id } },
        DuelCategory9 => new AdditionalLevelData { Level = level, IconOnOff = 1, Icon = "c.png", Parent = new AdditionalData { Id = id, Category = 9 } },
        _ => null,
    };

    static BuffPacket DuelAdd(int owner, int key, uint id, int caster) =>
        new(BuffPacket.Add, owner, key, caster, 0, new BuffState(0, 0, id, 1, 1, 1), 0);
    static BuffPacket DuelModify(int owner, int key, uint id, int count) =>
        new(BuffPacket.Modify, owner, key, owner, BuffPacket.ModifyState, new BuffState(0, 0, id, 1, count, 1), null);
    static BuffPacket DuelRemove(int owner, int key) => new(BuffPacket.Remove, owner, key, owner, 0, null, null);

    [Test]
    [GameData]
    public void TheDuelNpcsEffectsFillTheClipAtTheStartAndFollowItsList()
    {
        const int self = 5;
        var g = New();
        var lists = new Dictionary<int, AdditionalBuffList>();
        g.C.NpcBuffs = id => lists.TryGetValue(id, out var l) ? l.Buffs : null;
        g.C.IsUpperTargetId = id => id == self;
        AdditionalBuffList NpcList() => new(DuelLevel) { OwnerIsNpc = true, UpperTargetId = self, DuelBar = () => g.C };
        var npc = lists[77] = NpcList();
        var other = lists[78] = NpcList();
        // a normal npc's category 0 effect does not reach the bar through AddBuffUI (FUN_140973680), but the start's
        // FUN_140e6bc10 takes every effect of the npc whose icon shows for the caster (uinpcduelhpbardialog.cpp:150-160)
        npc.Apply(DuelAdd(77, 1, DuelPlain, 77));
        npc.Apply(DuelAdd(77, 2, DuelMineOnly, 77));      // iconOnOff 2: shown only when the caster is the local player
        npc.Apply(DuelAdd(77, 3, DuelMineOnly, self));
        g.C.StartDuelBar(77, 60_000, 1);
        Load(g);
        Assert.That(g.C.BuffKeys, Is.EquivalentTo(new[] { 1, 3 }), "the start fills the clip with the shown effects");
        Assert.That(g.C.Effects.Max, Is.EqualTo(10), "the clip keeps the ASEffectManager defaults (aseffect.cpp:325)");

        npc.Apply(DuelAdd(77, 4, DuelPlain, 77));
        Assert.That(g.C.BuffKeys, Is.EquivalentTo(new[] { 1, 3 }), "a later category 0 effect of a normal npc goes nowhere");
        npc.Apply(DuelAdd(77, 5, DuelCategory9, 77));
        Assert.That(g.C.BuffKeys, Is.EquivalentTo(new[] { 1, 3, 5 }), "a category 9 effect is added (AddBuffEffect)");
        other.Apply(DuelAdd(78, 6, DuelCategory9, 78));
        Assert.That(g.C.BuffKeys, Is.EquivalentTo(new[] { 1, 3, 5 }), "another npc's effect is filtered by the object id");
        npc.Apply(DuelModify(77, 5, DuelCategory9, 2));
        Assert.That(g.C.BuffKeys, Is.EquivalentTo(new[] { 1, 3, 5 }), "an update keeps the effect");
        npc.Apply(DuelRemove(77, 5));
        Assert.That(g.C.BuffKeys, Is.EquivalentTo(new[] { 1, 3 }), "the remove drops it");

        // vfunc_72: the clip's Update attaches the effects into its containers
        g.C.Update();
        g.P.Tick();
        Assert.That(Rt.ToNumber(g.H.Get(g.C.Effects.ContainerA, "numChildren")), Is.EqualTo(2));
        Assert.That(g.RT.Errors, Is.Empty);
    }
}
