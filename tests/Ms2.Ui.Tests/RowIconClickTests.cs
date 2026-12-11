using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// A click on the item icon of a list row (needs MS2_DATA). The row pattern: a toggle renderer (CLIK ListItemRenderer, mouseChildren
/// on) holding an icon slot (BaseSlot, a DragSlot, mouseChildren off) with a mouse-disabled highlight (m_effect) drawn over it, in a
/// list that toggles the renderer on its ITEM_CLICK (MultiSelectTileCacheList). The highlight's shape is the topmost hit, but it is
/// mouse-disabled, so Scaleform's walk goes on to the lower children (DisplayObjContainer::GetTopMostMouseEntity @0x1425fc5f0,
/// sfr_gfx_06d.cpp:376-380) and the slot is under the mouse: its mouseDown arms its stage mouseUp, which answers with a bubbling
/// ButtonEvent.CLICK, and the row's own release toggles it and clicks once more. One mouse click is one MouseEvent.CLICK at the row
/// and the row ends picked; a second click unpicks it. A click given to the row itself gets only the row's own release and the
/// list's toggle, which cancel out. The movie used is the super world chat pick dialog's (uiselectsuperworldchatdialog).
/// </summary>
[DataFixture]
public class RowIconClickTests
{
    static PackSet packs { get => packsBySet.Value; set => packsBySet.Value = value; }
    static readonly PerDataSet<PackSet> packsBySet = new();
    static MovieSource src { get => srcBySet.Value; set => srcBySet.Value = value; }
    static readonly PerDataSet<MovieSource> srcBySet = new();

    const int ChatItem = 20800001;     // a SuperWorldChat item in both data sets

    /// <summary>Fills the list with one bound item row and empty rows after it, as the dialog's load does.</summary>
    sealed class Rows : UiController
    {
        public override string Movie => "uiselectsuperworldchatdialog";
        protected override string EntityMethod => "";
        public override AsObject FindEntity() => FindByClass("scaleform.ms2.controls.dialog.SelectSuperWorldChatDialog");
        public override string TypeName => "SelectSuperWorldChatDialog";
        ItemSlotBinder binder;

        public override void OnLoadComplete()
        {
            base.OnLoadComplete();
            binder = new ItemSlotBinder(Model, TypeName);
            var list = Host.Child("m_selectItemList");
            var dp = Host.RT.Construct(Host.RT.GetClass("scaleform.clik.data.DataProvider"), Array.Empty<object>());
            Host.Invoke(dp, "push", Host.Obj(("bindID", binder.BindNewItem(ChatItem, 1, 3))));
            for (int i = 1; i < 6; i++) Host.Invoke(dp, "push", Host.Obj());
            Host.Invoke(list, "resetRenderer");
            Host.Set(list, "dataProvider", dp);
            Host.Invoke(list, "invalidate");
            Host.Invoke(list, "validateNow");
        }
    }

    static (UiHost H, object List, object Row) Load()
    {
        if (packs == null) { packs = TestData.Packs(DataSets.Dir()); src = TestData.Movies(packs); }
        var model = new UiModel(GameTables.Shared(packs, "en")) { HasLocalPlayer = true };
        Assume.That(model.Tables.Items.Get(ChatItem)?.FunctionName, Is.EqualTo("SuperWorldChat"));
        var c = new Rows();
        var (rt, p) = src.Open(c.Movie, r => r.Budget = 20_000_000);
        p.StageW = 1280; p.StageH = 720;
        p.Translate = k => k.TrimStart('$');
        // every loaded icon picture is 60 x 60, the slot's size (ItemRendererSelectBox.configUI m_icon.setSize(60, 60))
        p.ImageSize = _ => (60, 60);
        var h = new UiHost(p, c, model);
        Assert.That(h.Load(), Is.True, "load: " + string.Join("; ", rt.Errors));
        for (int i = 0; i < 10; i++) p.Tick();
        var list = h.Child("m_selectItemList");
        Assert.That(list, Is.Not.Null);
        var row = h.Invoke(list, "getRendererAt", 0);
        Assert.That(row, Is.Not.Null);
        return (h, list, row);
    }

    static (double X, double Y) Centre(UiHost h, object o)
    {
        var b = h.Invoke(o, "getBounds", h.Get(o, "stage"));
        return (Rt.ToNumber(h.Get(b, "x")) + Rt.ToNumber(h.Get(b, "width")) / 2, Rt.ToNumber(h.Get(b, "y")) + Rt.ToNumber(h.Get(b, "height")) / 2);
    }

    static int Picked(UiHost h, object list) => (int)Rt.ToUint32(h.Invoke(list, "getSelectedCount"));

    [Test]
    [GameData]
    public void AClickOnARowsIconPicksTheRowOnceAndASecondClickUnpicksIt()
    {
        var (h, list, row) = Load();
        var icon = h.Get(row, "m_icon");
        Assert.That(h.Get(icon, "content"), Is.Not.Null, "the row's icon slot holds the item's picture");
        var clicks = new List<object>();
        var listener = new AsPlainFunction(h.RT, new NativeMethod("probe", (_, a) => { clicks.Add(h.Get(a[0], "target")); return null; }));
        h.Invoke(row, "addEventListener", "click", listener);
        var (x, y) = Centre(h, icon);
        Assert.That(Picked(h, list), Is.Zero);

        h.Player.MouseMove(x, y);
        h.Player.Click(x, y);
        Assert.That(clicks, Has.Count.EqualTo(1), "one MouseEvent.CLICK reaches the row");
        Assert.That(clicks[0], Is.Not.SameAs(row), "its target is inside the icon slot, not the row's own drawing");
        Assert.That(Rt.ToBoolean(h.Get(row, "selected")), Is.True);
        Assert.That(Picked(h, list), Is.EqualTo(1));

        h.Player.Click(x, y);
        Assert.That(clicks, Has.Count.EqualTo(2));
        Assert.That(Rt.ToBoolean(h.Get(row, "selected")), Is.False);
        Assert.That(Picked(h, list), Is.Zero);
        Assert.That(h.RT.Errors, Is.Empty);
    }
}
