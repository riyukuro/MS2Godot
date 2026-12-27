using Ms2.Avm2.Flash;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A guide's arrow finds the controls it names in the windows drawn by the engine where it finds them in the movies.</summary>
static class GuidePlaces
{
    /// <summary>The place an arrow gets: over the middle of the control, counted from the window's corner.</summary>
    public static (double X, double Y)? Of(UiHost h, string name)
    {
        var root = GuideControllerDialog.Of(h.Controller).Root;
        if (root.Child(name) is not { Visible: true } at) return null;
        var (x, y, _) = at.Position;
        return (x + at.WidthCeil / 2, y);
    }

    public static void Same(UiHost movie, UiHost drawn, params string[] names)
    {
        foreach (string name in names)
        {
            var (a, b) = (Of(movie, name), Of(drawn, name));
            Assert.That(b.HasValue, Is.EqualTo(a.HasValue), $"{name}: movie {a}, drawn {b}");
            if (a is not { } want || b is not { } got) continue;
            Assert.That(Math.Abs(want.X - got.X), Is.LessThanOrEqualTo(3), $"{name}: movie {want}, drawn {got}");
            Assert.That(Math.Abs(want.Y - got.Y), Is.LessThanOrEqualTo(3), $"{name}: movie {want}, drawn {got}");
        }
    }

    public static GuideDialogArrow Arrow(int id, string dialog, string kind = "", int value = 0, params string[] path) =>
        new(id, default, 0, 0, 0, 0, dialog, -1, path, Array.Empty<string>(), kind, value);
}

public partial class InventoryTests
{
    [Test, GameData]
    public void AGuideFindsTheBagsButtons()
    {
        Packs();
        var model = NewModel();
        model.HasLocalPlayer = true;
        var (movie, _, _) = Load(model, NativeBook());
        var (n, h, _) = LoadNative(model);
        GuidePlaces.Same(movie, h, n.Window.Buttons.Select(b => b.Name).Append("m_noSuchButton").ToArray());
        Assert.That(GuidePlaces.Of(h, "m_itemEnchant"), Is.Not.Null);
        // the same node each frame an arrow asks
        var root = GuideControllerDialog.Of(h.Controller).Root;
        Assert.That(root.Child("m_itemEnchant"), Is.SameAs(root.Child("m_itemEnchant")));
    }

    [Test, GameData]
    public void AGuideFindsWhatThePhonesBagHas()
    {
        var p = LoadPhone();
        var h = p.C.Host;
        // drawn at two pixels to a unit, a little in from the left
        p.N.Place(40, 0, 2);
        var grid = p.W.Grid;
        var first = grid.List.Parts.First(s => s.Slot >= 0);
        var top = p.N.SlotTop(first.Slot);
        var root = GuideControllerDialog.Of(h.Controller).Root.Position;
        Assert.That(top, Is.Not.Null);
        Assert.That((root.X + top.Value.X) * 2 + 40, Is.EqualTo(grid.List.View.X + first.Box.X + first.Box.W / 2.0).Within(1));
        Assert.That((root.Y + top.Value.Y) * 2, Is.EqualTo(grid.List.View.Y + first.Box.Y).Within(1));
        Assert.That(p.N.SlotTop(100000), Is.Null);
        grid.List.Scroll.Jump(1e6);
        if (grid.List.Scroll.Offset > first.Box.H) Assert.That(p.N.SlotTop(first.Slot), Is.Null, "scrolled away");
        Assert.That(p.N.KindAt(0), Is.Not.Null);
        Assert.That(p.N.KindAt(99), Is.Null);
        // the later categories are under the list's end: the button that goes on to them is shown, then they
        var kinds = p.W.Kinds;
        int last = kinds.List.Parts.Count - 1;
        var next = kinds.Find("categories next").Box;
        Assert.That((root.Y + p.N.KindAt(last).Value.Y) * 2, Is.EqualTo(next.Y).Within(1));
        kinds.List.Scroll.Jump(1e6);
        Assert.That((root.Y + p.N.KindAt(last).Value.Y) * 2, Is.LessThan(next.Y - 1));
        // what stands in a menu is shown at the menu's button
        Assert.That(GuidePlaces.Of(h, "m_itemOption"), Is.Not.Null);
        Assert.That(GuidePlaces.Of(h, "m_itemEnchant"), Is.Null, "no item is chosen");
        Assert.That(h.RT.Errors, Is.Empty);
    }

    [Test, GameData]
    public void AnArrowStandsOnAWindowDrawnLarger()
    {
        Packs();
        var model = NewModel();
        model.HasLocalPlayer = true;
        var (n, h, _) = LoadNative(model);
        (double, double, double)? place = null;
        var pane = new GuideEventController { DialogOfName = _ => GuideControllerDialog.Of(h.Controller), DialogOfId = _ => GuideControllerDialog.Of(h.Controller), DialogPlace = _ => place };
        var g = GuidePane(pane);
        pane.AddArrow(GuidePlaces.Arrow(1, "InventoryDialog", path: "m_itemEnchant"));
        pane.AddArrow(GuidePlaces.Arrow(2, "InventoryDialog", path: "m_noSuchButton"));
        pane.Process();
        var button = GuidePlaces.Of(h, "m_itemEnchant").Value;
        var at = pane.ArrowPosition(1).Value;
        Assert.That(at.X, Is.EqualTo(n.Entity.x + button.X).Within(1e-6));
        Assert.That(at.Y, Is.EqualTo(n.Entity.y + button.Y).Within(1e-6));
        Assert.That(pane.ArrowPosition(2), Is.Null, "nothing is pointed at that is not there");
        // the window moves, and the arrow with it
        n.Entity.x += 25;
        pane.Process();
        Assert.That(pane.ArrowPosition(1).Value.X, Is.EqualTo(at.X + 25).Within(1e-6));
        place = (1.5, 10, -20);
        pane.Process();
        Assert.That(pane.ArrowPosition(1).Value, Is.EqualTo(((at.X + 25) * 1.5 + 10, at.Y * 1.5 - 20)));
        Assert.That(g.RT.Errors, Is.Empty);
    }

    internal static UiHost GuidePane(GuideEventController c)
    {
        var (rt, p) = TestData.Movies(Packs()).Open(c.Movie, r => r.Budget = 20_000_000);
        (p.StageW, p.StageH) = (1920, 1080);
        var h = new UiHost(p, c, NewModel());
        Assert.That(h.Load(), Is.True, string.Join("; ", rt.Errors));
        for (int i = 0; i < 5; i++) p.Tick();
        return h;
    }
}

public partial class MyInfoTests
{
    [Test, GameData]
    public void AGuideFindsTheTitle()
    {
        var movie = Load().Item1;
        var (n, h, _, _) = LoadNative();
        // the button is as wide as its text, which only a canvas measures: both begin at the same place, and the arrow is over their middle
        var at = GuidePlaces.Of(h, "m_title").Value;
        Assert.That(at.X - n.Window.TitleButtonWidth / 2, Is.EqualTo(CharacterWindow.TitleX).Within(.5));
        var want = GuidePlaces.Of(movie, "m_title").Value;
        Assert.That(want.Y, Is.EqualTo(at.Y).Within(1));
        Assert.That(want.X - ((AsDisplayObject)movie.Child("m_title")).width / 2, Is.EqualTo(CharacterWindow.TitleX).Within(1));
    }

    [Test, GameData]
    public void AnArrowOfAnotherWindowShowsOverOneThatShowsBoth()
    {
        var (n, h, _, _) = LoadNative();
        string top = "MyInfoDialog", also = null;
        var pane = new GuideEventController { DialogOfName = _ => GuideControllerDialog.Of(h.Controller), TopDialogName = () => top, TopDialogAlso = () => also };
        var g = InventoryTests.GuidePane(pane);
        pane.AddArrow(new GuideDialogArrow(1, default, 0, 1, 0, 0, "MyInfoDialog", -1, ["m_title"], ["MyInfoDialog"], "", 0));
        bool Shows() { pane.Process(); return pane.ArrowPosition(1) != null; }
        Assert.That(Shows());
        top = "InventoryDialog";
        Assert.That(Shows(), Is.False, "another window is on top");
        also = "MyInfoDialog";
        Assert.That(Shows(), "it is the character's too");
        Assert.That(g.RT.Errors, Is.Empty);
    }
}

public partial class ShopTests
{
    [Test, GameData]
    public void AGuideFindsTheRestock()
    {
        var (h, _, n) = LoadNativeHost(0, []);
        ((IShopWindow)n.Window).SetReset(null);
        Assert.That(GuidePlaces.Of(h, "m_resetList"), Is.Null, "a shop that does not restock");
        ((IShopWindow)n.Window).SetReset(new ShopResetLine(true, "", true, "100", "100"));
        var at = n.Window.Layout.Reset;
        Assert.That(GuidePlaces.Of(h, "m_resetList"), Is.EqualTo((at.X + Math.Ceiling(at.Width) / 2, at.Y)));
    }
}

public partial class WorldMapTests
{
    [Test, GameData]
    public void AGuideFindsTheMapsModes()
    {
        var (movie, drawn) = (Atlas.Open(false, null), Atlas.Open(true, null));
        GuidePlaces.Same(movie.H, drawn.H, "m_radio_hotplace", "m_radio_quest");
        Assert.That(GuidePlaces.Of(drawn.H, "m_radio_quest"), Is.Not.Null);
    }
}
