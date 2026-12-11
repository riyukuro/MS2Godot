using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The micro game banner (uibanner, UIBanner 0x4e30) run by its own ActionScript and fed by PCBase::FUN_1416700b0
/// (@0x1416700b0) as the banner state calls it (needs MS2_DATA).
/// </summary>
[DataFixture]
public class BannerTests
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
        public BannerController C;
        public UiHost H;
        public BannerController.Actor A = new() { ObjectId = 600, CharacterId = 7000L };
        public (float, float)? Point = (640f, 360f);
        public void Frame() { C.Process(_ => Point); H.Player.Tick(); }
    }

    static Rig New()
    {
        var g = new Rig { C = new BannerController() };
        g.H = Load(g.C);
        return g;
    }

    /// <summary>BannerBody's m_popup, the one child of its m_dummy.</summary>
    static object Popup(Rig g, BannerController.Entity e)
    {
        var dummy = g.H.Get(e.Clip, "m_dummy");
        return Rt.ToNumber(g.H.Get(dummy, "numChildren")) > 0 ? g.H.Invoke(dummy, "getChildAt", 0.0) : null;
    }
    /// <summary>A slot of the object by its local name, whatever its namespace (BannerEntity's m_gameOID is not public).</summary>
    static object SlotOf(object o, string local)
    {
        var a = (AsObject)o;
        var b = a.Class.InstanceTraits.All.First(x => x.Local == local && x.Kind == BindingKind.Slot);
        return a.Slots[b.Slot];
    }
    static string PopupClass(Rig g, BannerController.Entity e) => (Popup(g, e) as AsObject)?.Class?.Name;

    [Test, GameData]
    public void TheBannerOpensItsTypeOverTheFeetAndClosesOnTypeZero()
    {
        var g = New();
        g.C.SetBanner(g.A, BannerController.BannerRps);
        var e = g.A.Banner;
        Assert.That(e, Is.Not.Null, "PC::vfunc_87 made it");
        Assert.That(e.ClipVisible, Is.False, "the Entity ctor hides the clip until the first frame");
        g.Frame();
        Assert.That((e.Opens, e.ClipVisible), Is.EqualTo((1, true)), "vfunc_5: open({type, gameOID})");
        Assert.That(PopupClass(g, e), Does.EndWith("banner_rps"), "BannerBody.getBannerEntityClassName(1)");
        Assert.That(Rt.ToNumber(SlotOf(Popup(g, e), "m_gameOID")), Is.EqualTo(600), "BannerEntity.open keeps the gameOID");
        Assert.That((e.X, e.Y), Is.EqualTo((640f - 110f, 360f)), "vfunc_6: x less 110");
        g.Frame();
        Assert.That(e.Opens, Is.EqualTo(1), "opened once");

        g.C.SetBanner(g.A, 0);
        Assert.That((e.Closes, e.Active), Is.EqualTo((1, false)), "vfunc_3: m_4c cleared, close()");
        g.Frame();
        Assert.That(g.H.Get(e.Clip, "currentLabel"), Is.EqualTo("close"), "BannerBody.close plays the close label");

        g.C.SetBanner(g.A, BannerController.BannerCoupleDance);
        g.Frame();
        Assert.That(e.Opens, Is.EqualTo(2));
        Assert.That(PopupClass(g, e), Does.EndWith("banner_couple_dance"), "another type makes a new banner");
        Assert.That(g.H.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void AFarOrHiddenPcHidesTheBannerOnceAndOpensItAgain()
    {
        var g = New();
        g.C.SetBanner(g.A, BannerController.BannerRps);
        var e = g.A.Banner;
        g.Frame();
        g.A.Distance = 1501;
        g.Frame(); g.Frame();
        Assert.That((e.Closes, e.Hidden), Is.EqualTo((1, true)), "past HpBarDistance: hidden once (vfunc_7)");
        g.A.Distance = 1500;
        g.Frame();
        Assert.That((e.Opens, e.Hidden), Is.EqualTo((2, false)), "shown again: m_48 opens it");
        g.A.StateHidden = true;
        g.Frame();
        Assert.That(e.Closes, Is.EqualTo(2), "state 0x3f hides it");
        g.A.StateHidden = false; g.A.Hidden = true; g.A.Dead = true;
        g.Frame();
        Assert.That(e.Opens, Is.EqualTo(3), "a dead PC skips the hidden tests");
        g.A.Dead = false;
        g.Frame();
        Assert.That(e.Closes, Is.EqualTo(3), "a hidden living PC hides it");
        g.A.Hidden = false;
        g.Point = null;
        g.Frame();
        Assert.That(e.Closes, Is.EqualTo(3), "already hidden");
        g.Point = (100f, 100f);
        g.C.CameraReady = () => false;
        g.Frame();
        Assert.That((e.Opens, e.ClipVisible, e.Reopen), Is.EqualTo((3, true, false)), "vfunc_5 without the camera: shown, no open");
        Assert.That(g.H.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void AClickRunsTheListenerOfTheBannersTypeWithThePc()
    {
        var g = New();
        var got = new List<(int type, long cid)>();
        g.C.Listeners[BannerController.BannerRps] = a => got.Add((1, a.CharacterId));
        g.C.Listeners[BannerController.BannerCoupleDance] = a => got.Add((2, a.CharacterId));
        g.C.SetBanner(g.A, BannerController.BannerCoupleDance);
        g.Frame();
        Assert.That(g.C.OnCallback("onClick", new object[] { 600.0 }), Is.True);
        Assert.That(got, Is.EqualTo(new[] { (2, 7000L) }), "OnClick: FindEntity, then the listener of m_60");
        Assert.That(g.C.OnCallback("onClick", new object[] { 601.0 }), Is.True, "no entity: nothing");
        Assert.That(g.C.OnCallback("onClick", System.Array.Empty<object>()), Is.False,
            "BannerBody.onClick sends no gameOID: SetArgsIfAny fails");
        Assert.That(g.C.OnCallback("other", null), Is.True, "vfunc_28 takes every other name");
        Assert.That((g.C.Clicks, g.C.LastClicked), Is.EqualTo((1, 600)));
    }

    [Test, GameData]
    public void ALeavingPcsBannerGoesToThePoolForTheNextPc()
    {
        var g = New();
        g.C.SetBanner(g.A, BannerController.BannerRps);
        var e = g.A.Banner;
        g.Frame();
        g.C.Remove(g.A);
        Assert.That((g.A.Banner, g.C.Entities.ContainsKey(600), e.ClipVisible), Is.EqualTo(((BannerController.Entity)null, false, false)));
        Assert.That(e.Type, Is.EqualTo(BannerController.BannerRps), "m_60 stays");
        var next = new BannerController.Actor { ObjectId = 601 };
        g.C.SetBanner(next, 0);
        Assert.That(next.Banner, Is.SameAs(e), "handed over without a new clip");
        Assert.That((g.C.ClipsMade, e.Active), Is.EqualTo((1, false)));
        g.Frame();
        Assert.That(e.Opens, Is.EqualTo(1), "type 0: not started");
        Assert.That(g.H.RT.Errors, Is.Empty);
    }
}
