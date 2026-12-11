using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The lapenshard window's equip page: six worn slots over the real movie (needs MS2_DATA).</summary>
[DataFixture]
public class LapenshardEquipTabTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    static PackSet Packs()
    {
        if (packs == null)
        {
            var d = DataSets.Dir();
            packs = TestData.Packs(d);
            src = TestData.Movies(packs);
        }
        return packs;
    }

    /// <summary>Table items of a kind: a worn id without a table row never reaches the client's tables (EquipLapenshard).</summary>
    static int[] Ids(int mask) => GameTables.Shared(Packs(), "en") is var t ? t.Lapenshards.ItemIds().Where(i => t.Lapenshards.Mask(i) == (uint)mask).OrderBy(i => i).Take(3).ToArray() : null;

    [ThreadStatic] static List<Runtime> opened;
    [SetUp] public void ForgetOpenedMovies() => opened = new List<Runtime>();
    /// <summary>An AS3 error in any movie a test opened fails it (the movies run without errors on this data).</summary>
    [TearDown]
    public void NoAs3Errors()
    {
        var all = (opened ?? new()).SelectMany(r => r.Errors).ToList(); opened = null;
        Assert.That(all, Is.Empty, "AS3 errors during the test");
    }

    static (UiHost, LapenshardSystemController, List<IOutPacket> sent, List<string> boxes) Load(bool battle = false, bool fieldLimit = false)
    {
        var model = new UiModel(GameTables.Shared(Packs(), "en")) { FeatureEnabledByName = f => LobbyFeatures.IsEnabled(Packs(), f), HasLocalPlayer = true };
        model.Player.Lapenshards.Apply(new LapenshardMessage.Worn(new[] { (1, Ids(1)[0]), (4, Ids(2)[0]) }));
        var sent = new List<IOutPacket>();
        var boxes = new List<string>();
        var c = new LapenshardSystemController
        {
            Text = k => k,
            Send = p => { sent.Add(p); return true; },
            InBattle = () => battle,
            FieldLimitsLapenshard = () => fieldLimit,
            ShowBox = b => boxes.Add(b.Msg),
        };
        c.AddTab(new LapenshardEquipTabPage());
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 40_000_000);
        opened?.Add(rt);
        p.StageW = 1280; p.StageH = 720;
        var h = new UiHost(p, c, model);
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 30; i++) p.Tick();
        return (h, c, sent, boxes);
    }

    [Test]
    [GameData]
    public void EverySlotIsBoundToTheWornBagAndFlaggedByWhatIsWorn()
    {
        var (h, c, _, _) = Load();
        var page = (LapenshardEquipTabPage)c.Page;
        Assert.That(page.GetBagSlotBindings(LapenshardEquipTabPage.Bag), Is.EqualTo(new[]
            { "LapenshardEquipSlotBag.0", "LapenshardEquipSlotBag.1", "LapenshardEquipSlotBag.2", "LapenshardEquipSlotBag.3", "LapenshardEquipSlotBag.4", "LapenshardEquipSlotBag.5" }));
        Assert.That(page.Root, Is.Not.Null);
        for (int i = 1; i <= 6; i++)
        {
            var slot = h.Get(page.Root, $"m_equipSlot{i}");
            Assert.That(slot, Is.Not.Null, $"m_equipSlot{i}");
            Assert.That(Rt.ToString(h.Get(h.Get(slot, "m_slot"), "binding")), Is.EqualTo($"LapenshardEquipSlotBag.{i - 1}"));
            Assert.That(Rt.ToBoolean(h.Get(slot, "m_equip")), Is.EqualTo(i is 1 or 4), $"isEquip {i}");
        }
    }

    [Test]
    public void KindsAreRedBlueGreenInPairs()
    {
        Assert.That(Enumerable.Range(1, 6).Select(LapenshardEquipTabPage.KindOfSlot), Is.EqualTo(new[] { 1, 1, 2, 2, 4, 4 }));
    }

    [Test]
    [GameData]
    public void UnmountSendsModeTwoOnlyForAWornSlot()
    {
        var (_, c, sent, boxes) = Load();
        c.OnCallback("OnUnmountEquipSlot", new object[] { 1u });
        c.OnCallback("OnUnmountEquipSlot", new object[] { 2u });
        Assert.That(sent, Is.EqualTo(new IOutPacket[] { new LapenshardUnequip(1) }));
        Assert.That(boxes, Is.Empty);
    }

    [Test]
    [GameData]
    public void UnmountInBattleShowsTheBoxAndSendsNothing()
    {
        var (_, c, sent, boxes) = Load(battle: true);
        c.OnCallback("OnUnmountEquipSlot", new object[] { 1u });
        Assert.That(sent, Is.Empty);
        Assert.That(boxes, Is.EqualTo(new[] { "s_lapenshard_disable_battle" }));
    }

    [Test]
    [GameData]
    public void UnmountOnALimitedFieldShowsTheFieldBoxAndSendsNothing()
    {
        var (_, c, sent, boxes) = Load(fieldLimit: true);
        c.OnCallback("OnUnmountEquipSlot", new object[] { 1u });
        Assert.That(sent, Is.Empty);
        Assert.That(boxes, Is.EqualTo(new[] { "s_lapenshard_disable_field" }));
    }

    [Test]
    [GameData]
    public void AnEquippedPacketRebuildsThePanel()
    {
        var (h, c, _, _) = Load();
        c.Model.Player.Lapenshards.Apply(new LapenshardMessage.Equipped(2, Ids(1)[1]));
        c.OnPacket(new LapenshardMessage.Equipped(2, Ids(1)[1]));
        var slot = h.Get(((LapenshardEquipTabPage)c.Page).Root, "m_equipSlot2");
        Assert.That(Rt.ToBoolean(h.Get(slot, "m_equip")), Is.True);
    }

    /// <summary>A press on a worn lapenshard slot. LapenshardEquipSlot.handleMousePress only calls its base (unlike the skill
    /// window's SkillSlot it does not re-dispatch the press), so a press runs the listeners once, raises no AS3 error and stays
    /// under 64 KB allocated.</summary>
    [Test]
    [GameData]
    public void PressingAWornSlotRunsOnceWithoutAnErrorAndAllocatesLittle()
    {
        var (h, c, _, _) = Load();
        var p = h.Player;
        var root = ((LapenshardEquipTabPage)c.Page).Root;
        var slot = (AsDisplayObject)h.Get(root, "m_equipSlot1");
        Assert.That(Rt.ToBoolean(h.Get(slot, "m_equip")), Is.True, "slot 1 holds a lapenshard");
        var b = ((AsDisplayObject)h.Get(slot, "m_slot")).GetBounds(null);
        double x = b.X + b.W / 2, y = b.Y + b.H / 2;
        int presses = 0;
        void Count(string m) { if (m.EndsWith("LapenshardEquipSlot/handleMousePress", StringComparison.Ordinal)) presses++; }
        int before = h.RT.Errors.Count;
        var ms = new List<double>(); var bytes = new List<long>();
        try
        {
            for (int r = 0; r < 25; r++)
            {
                p.MouseMove(x, y);
                if (r == 5) Interp.OnCall += Count;
                long a0 = GC.GetAllocatedBytesForCurrentThread(); long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                p.MouseButton(true);
                long t1 = System.Diagnostics.Stopwatch.GetTimestamp(); long a1 = GC.GetAllocatedBytesForCurrentThread();
                if (r == 5) Interp.OnCall -= Count;
                p.MouseButton(false);
                for (int i = 0; i < 2; i++) p.Tick();
                if (r >= 5) { ms.Add((t1 - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency); bytes.Add(a1 - a0); }
            }
        }
        finally { Interp.OnCall -= Count; }      // a press that throws leaves no hook on the shared interpreter
        TestContext.WriteLine($"PRESS lapenshard equip slot: handleMousePress calls {presses}; ms avg {ms.Average():F3} max {ms.Max():F3}; bytes avg {bytes.Average():F0} max {bytes.Max()}");
        Assert.That(presses, Is.EqualTo(1), "one press run, no re-dispatch");
        Assert.That(h.RT.Errors.Skip(before), Is.Empty);
        Assert.That(bytes.Max(), Is.LessThan(64 * 1024), "bytes allocated by one press");
    }
}
