using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// A list row whose icon slot shows a loaded picture: row (a drawn background, mouseChildren on) &gt; slot (mouseChildren
/// off, nothing drawn of its own) &gt; Loader &gt; Bitmap. Scaleform hits a bitmap with an image inside the image's rectangle
/// and gives the hit to its parent (AvmBitmap::GetTopMostMouseEntity @0x14250f660, sfr_as3_18.cpp:5881); the mouse target
/// is then the first mouse-enabled interactive object up from there, the slot, as its mouseChildren is off. One click is one
/// CLICK at the slot, bubbling once through the row. A row's icon slot (CLIK BaseSlot / DragSlot) answers its own mouseUp
/// with a ButtonEvent.CLICK; a click that took the row instead skipped it.
/// </summary>
public class BitmapClickTargetTests
{
    sealed class Rig
    {
        public Runtime Rt;
        public Player P;
        public AsSprite Row, Slot;
        public AsBitmap Picture;
        public readonly List<string> Log = new();
    }

    static Rig Make(int w, int h)
    {
        var rt = new Runtime();
        var layout = new JsonObject
        {
            ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 },
            ["symbols"] = new JsonObject(), ["root"] = new JsonObject { ["frames"] = 1 },
        };
        var p = new Player(rt, layout);
        Runtime.Current = rt;
        Assert.That(p.Start(), Is.True);
        var root = (AsContainer)p.Root;
        AsSprite Sprite() => (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        var row = Sprite();
        row.x = 100; row.y = 50;
        var g = rt.GetProperty(row, Name.Public("graphics"));
        rt.CallProperty(g, Name.Public("beginFill"), new object[] { 0x202020u, 1.0 });
        rt.CallProperty(g, Name.Public("drawRect"), new object[] { 0.0, 0.0, 300.0, 60.0 });
        rt.CallProperty(g, Name.Public("endFill"), Array.Empty<object>());
        root.addChild(row);
        var slot = Sprite();
        slot.x = 10; slot.y = 10;
        slot.mouseChildren = false;
        row.addChild(slot);
        var loader = (AsLoader)rt.GetClass("flash.display.Loader").Construct();
        slot.addChild(loader);
        var bm = p.NewBitmap("icon.png", w, h);
        // as Player.LoadInto puts a loaded picture: the loader's only child
        loader.Children.Add(bm); bm.Parent = loader;
        p.Tick();
        var r = new Rig { Rt = rt, P = p, Row = row, Slot = slot, Picture = bm };
        AsFunction F(string who) => new AsPlainFunction(rt, new NativeMethod(who, (_, a) =>
        {
            var e = (AsEvent)a[0];
            r.Log.Add(who + ":" + e.type + ":" + (ReferenceEquals(e.target, slot) ? "slot" : ReferenceEquals(e.target, row) ? "row" : "other"));
            return Rt.Undef;
        }));
        foreach (var t in new[] { "mouseDown", "mouseUp", "click" })
        {
            row.addEventListener(t, F("row"));
            slot.addEventListener(t, F("slot"));
        }
        return r;
    }

    [Test]
    public void AClickOnALoadedPictureTargetsItsSlotOnceAndBubblesOnceThroughTheRow()
    {
        var r = Make(40, 40);
        // the picture's centre: row 100,50 + slot 10,10 + 20,20
        Assert.That(r.P.MouseTarget(130, 80), Is.SameAs(r.Slot));
        r.P.Click(130, 80);
        Assert.That(r.Log, Is.EqualTo(new[]
        {
            "slot:mouseDown:slot", "row:mouseDown:slot",
            "slot:mouseUp:slot", "row:mouseUp:slot",
            "slot:click:slot", "row:click:slot",
        }));
        Assert.That(r.Rt.Errors, Is.Empty);
    }

    [Test]
    public void ThePicturesRectangleIsItsImageSizeFromItsOrigin()
    {
        var r = Make(40, 40);
        // inclusive edges as RectF::Contains; outside the picture the row's own drawing takes it
        Assert.That(r.P.MouseTarget(110, 60), Is.SameAs(r.Slot), "top left corner");
        Assert.That(r.P.MouseTarget(150, 100), Is.SameAs(r.Slot), "bottom right corner");
        Assert.That(r.P.MouseTarget(151, 80), Is.SameAs(r.Row), "right of the picture");
        Assert.That(r.P.MouseTarget(130, 101), Is.SameAs(r.Row), "below the picture");
        r.Picture.scaleX = 2;
        Assert.That(r.P.MouseTarget(185, 80), Is.SameAs(r.Slot), "scaled by its matrix");
    }

    [Test]
    public void APictureWithNoImageOrHiddenTakesNoHit()
    {
        var none = Make(0, 0);
        Assert.That(none.P.MouseTarget(130, 80), Is.SameAs(none.Row), "no image loaded");
        Assert.That(none.P.MouseTarget(110, 60), Is.SameAs(none.Row), "no image loaded, at its origin");
        var hidden = Make(40, 40);
        hidden.Picture.visible = false;
        Assert.That(hidden.P.MouseTarget(130, 80), Is.SameAs(hidden.Row), "hidden");
        var cleared = Make(40, 40);
        cleared.Picture.bitmapData = null;
        Assert.That(cleared.P.MouseTarget(130, 80), Is.SameAs(cleared.Row), "bitmapData null");
    }
    static AsSprite Drawn(Rig r, AsContainer parent, double x, double y, double w, double h)
    {
        var s = (AsSprite)r.Rt.GetClass("flash.display.Sprite").Construct();
        s.x = x; s.y = y;
        var g = r.Rt.GetProperty(s, Name.Public("graphics"));
        r.Rt.CallProperty(g, Name.Public("beginFill"), new object[] { 0xffffffu, 0.5 });
        r.Rt.CallProperty(g, Name.Public("drawRect"), new object[] { 0.0, 0.0, w, h });
        r.Rt.CallProperty(g, Name.Public("endFill"), Array.Empty<object>());
        parent.addChild(s);
        return s;
    }

    /// <summary>
    /// A row's mouse-disabled highlight drawn over its icon slot (the super world chat pick list's m_effect over m_icon): the
    /// highlight's shape is the topmost hit, but Scaleform's walk goes on to the container's lower children when a hit is
    /// mouse-disabled (DisplayObjContainer::GetTopMostMouseEntity @0x1425fc5f0, sfr_gfx_06d.cpp:376-380), so the slot under it
    /// takes the click; where nothing lower is hit the row keeps it (:451-455).
    /// </summary>
    [Test]
    public void AMouseDisabledHighlightOverTheSlotLeavesTheClickToTheSlot()
    {
        var r = Make(40, 40);
        var glow = Drawn(r, r.Row, 0, 0, 300, 60);
        glow.mouseEnabled = false;
        Assert.That(r.P.MouseTarget(130, 80), Is.SameAs(r.Slot), "over the picture");
        Assert.That(r.P.MouseTarget(250, 80), Is.SameAs(r.Row), "over the row's own drawing only");
        r.P.Click(130, 80);
        Assert.That(r.Log, Is.EqualTo(new[]
        {
            "slot:mouseDown:slot", "row:mouseDown:slot",
            "slot:mouseUp:slot", "row:mouseUp:slot",
            "slot:click:slot", "row:click:slot",
        }));
        Assert.That(r.Rt.Errors, Is.Empty);
    }

    /// <summary>
    /// A disabled button (CLIK Button.enabled false turns off mouseEnabled and mouseChildren) over a sibling with its own
    /// drawing (the revival dialog's m_btn2 over m_dragBar): the walk skips the disabled button and the sibling takes it.
    /// A mouse-enabled button over the same sibling keeps the click, as before.
    /// </summary>
    [Test]
    public void ADisabledButtonLeavesTheClickToTheSiblingUnderIt()
    {
        var r = Make(40, 40);
        var bar = Drawn(r, r.Row, 200, 0, 100, 60);
        var button = Drawn(r, r.Row, 210, 10, 40, 40);
        Assert.That(r.P.MouseTarget(330, 80), Is.SameAs(button), "enabled button");
        button.mouseEnabled = false; button.mouseChildren = false;
        Assert.That(r.P.MouseTarget(330, 80), Is.SameAs(bar), "disabled button");
        Assert.That(r.Rt.Errors, Is.Empty);
    }
}
