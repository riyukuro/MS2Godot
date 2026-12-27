using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2Godot.Look;
using Ms2Godot.Ui.Create;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The create page's category accordion (uicharactercreatedialog, CharacterCreatePage) run by its own
/// ActionScript (needs MS2_DATA).</summary>
[DataFixture]
public class CharacterCreateMoverTests
{
    /// <summary>A C++ side that answers nothing: the page is driven by the test.</summary>
    class Quiet : UiController
    {
        public override string Movie => "uicharactercreatedialog";
        protected override string EntityMethod => "onChangeGenderComplete";
        protected override bool IsDialog => false;
        public override bool OnCallback(string name, object[] args) => true;
    }

    /// <summary>
    /// Opening the first category plays "_down" on the movers below it. At the end (frame 45) the page adds the mover's
    /// dummy offset to the mover and goes back to "_default" (onMoverEndAni). The dummy's placement there has an identity
    /// matrix, so the rewind puts the dummy back at 0 and the category stays where it was moved to, not twice as far.
    /// </summary>
    [Test]
    [GameData]
    public void MoverDummyReturnsToItsPlacementOnRewind()
    {
        var d = DataSets.Dir();
        using var packs = new PackSet(d);
        var src = TestData.Movies(packs);
        var c = new Quiet();
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        var h = new UiHost(p, c, new UiModel(GameTables.Shared(packs, "en")));
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
        h.Invoke(h.Entity, "initData", 0, h.Obj(("name", "x"), ("iconPath", "")));
        var rows = new List<object>();
        for (int i = 0; i < 7; i++)
            rows.Add(h.Obj(("tab", 0), ("category", i), ("itemname", "n" + i), ("itemcolor", 4294901760.0), ("itemid", i.ToString())));
        h.Invoke(h.Entity, "buildCurrentItems", rows);
        for (int i = 0; i < 30; i++) p.Tick();

        var list = h.Get(h.Get(h.Get(h.Entity, "m_content"), "m_page"), "m_categoryList");
        var mover = (AsMovieClip)h.Get(h.Get(list, "1"), "mover");
        var dummy = h.Get(mover, "dummy");
        Assert.That(mover.Frame, Is.EqualTo(0), "back at _default");
        Assert.That(Rt.ToNumber(h.Get(dummy, "y")), Is.EqualTo(0), "the dummy at its placement");
        Assert.That(Rt.ToNumber(h.Get(mover, "y")), Is.EqualTo(340).Within(1), "the mover moved by the tween's offset once");
    }

    /// <summary>The original page opened again (the option "Original windows" with the page open) stands as at its first opening, and the
    /// character is the one the player had.</summary>
    [Test]
    [GameData]
    public void ThePageOpenedAgainStandsAsAtFirst()
    {
        using var packs = new PackSet(DataSets.Dir());
        var look = new CreateLook(packs, ColorPalettes.Of(packs), "en") { Rng = new Random(7) };
        look.Create(1, 10, true);
        string Worn() { var w = look.Packet("x", 0); return System.Text.Json.JsonSerializer.Serialize(w, new System.Text.Json.JsonSerializerOptions { IncludeFields = true }); }
        var c = new CharacterCreateController { Look = look, Common = _ => "" };
        (string Place, string Worn, UiHost Host) Open()
        {
            var (rt, p) = TestData.Movies(packs).Open(c.Movie, r => r.Budget = 200_000_000);
            p.StageW = 1833; p.StageH = 1031;
            var h = new UiHost(p, c, new UiModel(GameTables.Shared(packs, "en")));
            Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
            for (int i = 0; i < 90; i++) p.Tick();
            string At(string name) => h.Get(h.Entity, name) is { } o ? $"{name} {h.Get(o, "x")} {h.Get(o, "y")} {h.Get(o, "alpha")} {h.Get(o, "visible")}; " : name + " none; ";
            var errors = string.Join("; ", rt.Errors);
            return (At("m_content") + At("m_guideBtn") + "category " + (h.Invoke(h.Get(h.Get(h.Entity, "m_content"), "m_page"), "getCurrentContent") != null) + errors,
                Worn(), h);
        }
        var first = Open();
        c.OnCallback("OnRandom", new object[] { 1 });
        var worn = Worn();
        first.Host.Unload();
        var again = Open();
        Assert.That(again.Place, Is.EqualTo(first.Place));
        Assert.That(again.Worn, Is.EqualTo(worn), "the character stays");
        Assert.That(c.State, Is.EqualTo(1));

        // the engine's window in between, as the option "Original windows" changes it: its host lets go before the movie loads
        again.Host.Unload();
        c.Native = new Ms2.Ui.Hud.CreateView();
        c.Native = null;
        var last = Open();
        Assert.That(last.Place, Is.EqualTo(first.Place));
    }
}
