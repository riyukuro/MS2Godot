using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The nurturing pet's growth gauge (uislimeeventbar, UISlimeEventBar 0x4e65, uihpbar.cpp:594-975) run by its own
/// ActionScript: one slimeEventBar clip per pet, its arrows at the nest's two growth marks and its status bar at the growth
/// (FUN_141993420), shown while the pet's flag holds (needs MS2_DATA).
/// </summary>
[DataFixture]
public class SlimeEventBarTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static GameTables tables { get => tablesBySet.Value; set => tablesBySet.Value = value; }
    static readonly PerDataSet<GameTables> tablesBySet = new();

    static UiHost Load(UiController c)
    {
        if (packs == null)
        {
            packs = TestData.Packs(DataSets.Dir());
            src = TestData.Movies(packs);
            tables = GameTables.Shared(packs, "en");
        }
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000, c.Libraries);
        p.StageW = 1920; p.StageH = 1080;
        var h = new UiHost(p, c, new UiModel(tables));
        Assert.That(h.Load(), Is.True, c.Movie + " load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
        return h;
    }

    sealed class Rig
    {
        public SlimeEventBarController C;
        public UiHost H;
        public SlimeEventBarController.Actor A = new() { ObjectId = 1214, Offset = 5 };
        public (float, float, float)? Point = (640f, 360f, 0f);
        public void Frame() { C.Process(_ => Point); H.Player.Tick(); }
    }

    static Rig New()
    {
        var g = new Rig { C = new SlimeEventBarController() };
        g.H = Load(g.C);
        return g;
    }

    static double Num(Rig g, object o, string name) => Rt.ToNumber(g.H.Get(o, name));
    static bool Visible(Rig g, object clip) => Rt.ToBoolean(g.H.Get(clip, "visible"));

    /// <summary>GetSlimeEventBarEntity makes the clip hidden; the started, flagged bar opens at the anchor (y + offset - 35);
    /// setArrow places the arrows at the marks' share of the full width.</summary>
    [Test, GameData]
    public void ThePetsBarOpensWithItsArrowsAtTheMarks()
    {
        var g = New();
        var e = g.C.GetEntity(g.A);
        Assert.That(e?.Clip, Is.Not.Null, "createEntity made a slimeEventBar clip");
        Assert.That(Visible(g, e.Clip), Is.False, "a new clip is hidden");
        e.Start();
        e.Set(100, 200, 120, 300);
        g.Frame();
        Assert.That(Visible(g, e.Clip), Is.True);
        Assert.That((Num(g, e.Clip, "x"), Num(g, e.Clip, "y")), Is.EqualTo((640.0, 330.0)));
        var bar = g.H.Get(e.Clip, "m_statusBar");
        double full = Num(g, bar, "m_fullwidth");
        Assert.That(full, Is.GreaterThan(0));
        Assert.That(Num(g, g.H.Get(e.Clip, "m_arrow1"), "x"), Is.EqualTo(-101.6 + full * 100 / 300).Within(0.06));
        Assert.That(Num(g, g.H.Get(e.Clip, "m_arrow2"), "x"), Is.EqualTo(-101.6 + full * 200 / 300).Within(0.06));
        Assert.That((e.Cur, e.Max, e.IsFull), Is.EqualTo((120, 300, false)));
    }

    /// <summary>FUN_141993420 keeps the growth at most the maximum; FUN_141993560 is full there.</summary>
    [Test, GameData]
    public void TheGrowthIsClampedToTheMaximum()
    {
        var g = New();
        var e = g.C.GetEntity(g.A);
        e.Start();
        e.Set(100, 200, 900, 300);
        Assert.That((e.Cur, e.IsFull), Is.EqualTo((300, true)));
    }

    /// <summary>vfunc_8: without the flag (the term tag over), far away or without an anchor the bar hides; it shows again.</summary>
    [Test, GameData]
    public void TheBarHidesWithoutItsFlagOrPastTheDistance()
    {
        var g = New();
        var e = g.C.GetEntity(g.A);
        e.Start();
        g.Frame();
        Assert.That(Visible(g, e.Clip), Is.True);
        e.SetFlag(false);
        g.Frame();
        Assert.That(Visible(g, e.Clip), Is.False, "no flag");
        e.SetFlag(true);
        g.Frame();
        Assert.That(Visible(g, e.Clip), Is.True);
        g.A.Distance = 401;
        g.Frame();
        Assert.That(Visible(g, e.Clip), Is.False, "past HpBarDistance");
        g.A.Distance = 0;
        g.Point = null;
        g.Frame();
        Assert.That(Visible(g, e.Clip), Is.False, "behind the camera");
    }

    /// <summary>A released pet's entity is hidden and pooled; the next pet gets it without a new clip.</summary>
    [Test, GameData]
    public void AReleasedBarIsHandedToTheNextPet()
    {
        var g = New();
        var e = g.C.GetEntity(g.A);
        e.Start();
        g.Frame();
        g.C.Release(g.A.ObjectId);
        Assert.That(Visible(g, e.Clip), Is.False);
        Assert.That(g.C.Entities, Is.Empty);
        var next = g.C.GetEntity(new SlimeEventBarController.Actor { ObjectId = 1215 });
        Assert.That(next, Is.SameAs(e));
        Assert.That(g.C.ClipsMade, Is.EqualTo(1));
        Assert.That(next.Flag, Is.False, "the release clears the flag");
    }
}
