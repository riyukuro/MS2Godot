using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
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

    static (UiHost, SceneGameBeautyShopController, Runtime) Load(BeautyShopScene scene, int wide = 1280, int high = 720)
    {
        if (packs == null) { packs = TestData.Packs(DataSets.Dir()); src = TestData.Movies(packs); }
        var model = new UiModel(GameTables.Shared(packs, "en"));
        var c = new SceneGameBeautyShopController { Scene = scene };
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = wide; p.StageH = high;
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

    /// <summary>The engine's button stands where the movie's does on every stage, says the same and answers the same way.</summary>
    [Test]
    [GameData]
    public void TheEnginesButtonIsTheMovies([Values(1920, 2560, 3440)] int wide)
    {
        int high = wide == 3440 ? 1440 : wide * 9 / 16;
        var scene = new BeautyShopScene();
        int left = 0;
        scene.LeaveToField = () => left++;
        var (movie, _, _) = Load(scene, wide, high);
        var exit = (AsDisplayObject)movie.Child("m_exit");

        var c = new SceneGameBeautyShopController { Scene = scene };
        var host = new SceneExitHost(c);
        (host.Player.StageW, host.Player.StageH) = (wide, high);
        var own = new UiHost(host.Player, c, movie.Model);
        Assert.That(own.Load(), Is.True);
        var root = (AsDisplayObject)own.Entity;
        Assert.That((root.x, root.y), Is.EqualTo((exit.x, exit.y)));
        Assert.That(host.Window.On(wide, high), Is.EqualTo((exit.x, exit.y)));
        host.Window.View.Press();
        host.Window.View.Press();
        Assert.That(left, Is.EqualTo(1), "a double press leaves once");
        Assert.That(host.Window.Counting, Is.True);
        host.Window.Advance(0.6);
        Assert.That(host.Window.Counting, Is.False);
        host.Window.View.Press();
        Assert.That(left, Is.EqualTo(2));
    }

    /// <summary>On a phone it is as high as a page's buttons, inside the safe part of the screen.</summary>
    [Test]
    public void OnAPhoneItIsLargeEnoughAndInside()
    {
        foreach (var s in new PhoneScreen[] { new(3120, 1440, 512, Left: 145), new(2400, 1080, 400, Right: 110), new(1280, 720, 320) })
        {
            var m = new PhoneMetrics(s, PhoneServiceBillWindow.LayoutWidth);
            var w = new SceneExitWindow(new SceneExitView(), SceneExitRoom.Of(m));
            var (x, y) = w.On(s.Width, s.Height);
            Assert.That(w.Height, Is.GreaterThanOrEqualTo(m.Foot - 1e-6));
            Assert.That(x + w.Width, Is.LessThanOrEqualTo(m.SafeRight));
            Assert.That(y + w.Height, Is.LessThanOrEqualTo(m.SafeBottom));
        }
    }
}
