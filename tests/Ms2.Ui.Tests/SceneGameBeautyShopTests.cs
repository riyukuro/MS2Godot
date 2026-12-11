using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The beauty shop sub scene's movie (uiscenegamebeautyshop) run by its own ActionScript with UISceneGameBeautyShop's
/// C++ side (needs MS2_DATA).</summary>
[DataFixture]
public class SceneGameBeautyShopTests
{
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();

    static (UiHost, SceneGameBeautyShopController, Runtime) Load(BeautyShopScene scene)
    {
        if (packs == null) { packs = TestData.Packs(DataSets.Dir()); src = TestData.Movies(packs); }
        var model = new UiModel(GameTables.Shared(packs, "en"));
        var c = new SceneGameBeautyShopController { Scene = scene };
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        var h = new UiHost(p, c, model);
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors) + " missing: " + string.Join("; ", rt.Missing.Keys));
        for (int i = 0; i < 3; i++) p.Tick();
        return (h, c, rt);
    }

    static void ClickExit(UiHost h)
    {
        var exit = h.Child("m_exit") as AsDisplayObject;
        Assert.That(exit, Is.Not.Null, "the exit button");
        var b = exit.GetBounds(null);
        var p = h.Player;
        p.MouseMove(b.X + b.W / 2, b.Y + b.H / 2); p.MouseButton(true); p.MouseButton(false); p.Tick();
    }

    /// <summary>The exit button's "OnExit" (vfunc_28 @0x141ac8370, uiscenegame.cpp:497-513): with the shop open (openDialog 0x4eee)
    /// the dialog answers; with none the scene goes back to the field.</summary>
    [Test]
    [GameData]
    public void TheExitButtonGoesToTheOpenDialogOrTheField()
    {
        var scene = new BeautyShopScene();
        var log = new List<string>();
        scene.DialogExit = () => log.Add("dialog");
        scene.LeaveToField = () => log.Add("field");
        var (h, _, rt) = Load(scene);
        ClickExit(h);
        // the button's NoReleaseButton click delay (m_delay 500) swallows a click until its timer runs out
        h.Player.AdvanceTime(600); h.Player.Tick();
        scene.OnMessage("openDialog", 0x4eee);
        ClickExit(h);
        Assert.That(log, Is.EqualTo(new[] { "field", "dialog" }));
        Assert.That(rt.Errors, Is.Empty);
    }
}
