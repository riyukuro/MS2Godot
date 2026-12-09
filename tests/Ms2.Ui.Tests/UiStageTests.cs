using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

[TestFixture]
public class UiStageTests
{
    /// <summary>A movie with the dialogs' IDragSlot interface and one slot class implementing it (binding + handleDropEvent).</summary>
    static (Player P, AsClass Slot, List<object> Drops) Movie()
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var p = new Player(rt, layout);
        var iface = rt.NewNativeClass(UiStage.DragSlotInterface, null);
        iface.IsInterface = true;
        var slot = rt.NewNativeClass("t.Slot", rt.GetClass("flash.display.Sprite"), dynamic: true);
        slot.Interfaces.Add(iface);
        var drops = new List<object>();
        Runtime.Method(slot.InstanceTraits, "handleDropEvent", (self, a) => { drops.Add(self); return true; });
        return (p, slot, drops);
    }

    static AsSprite Box(Player p, AsClass cls, double x, string binding = null)
    {
        var b = (AsSprite)cls.Construct();
        b.graphics.beginFill(0xffffff); b.graphics.drawRect(0, 0, 40, 40);
        b.x = x;
        if (binding != null) b.SetDynamic("binding", binding);
        p.Stage.addChild(b);
        return b;
    }

    [Test]
    public void TheWindowImeGoesOnOnlyForAFieldTheImeMayWriteInto()
    {
        // IMEManager::HandleFocus: EnableIME(new focus is a TextField && IsIMEEnabled()) (sfr_as3_20.cpp:444); a password
        // or IME-disabled input field still takes the keys
        var (b, _, _) = Movie();
        var tf = (AsTextField)b.RT.GetClass("flash.text.TextField").Construct();
        b.Stage.addChild(tf);
        tf.type = "input";
        Assert.That((WindowIme.TakesText(tf), WindowIme.WantsIme(tf)), Is.EqualTo((true, true)), "an input field");
        tf.displayAsPassword = true;
        Assert.That((WindowIme.TakesText(tf), WindowIme.WantsIme(tf)), Is.EqualTo((true, false)), "a password field");
        tf.displayAsPassword = false;
        b.RT.Natives["scaleform.gfx.TextFieldEx/setIMEEnabled"].Invoke(null, new object[] { tf, false });
        Assert.That((WindowIme.TakesText(tf), WindowIme.WantsIme(tf)), Is.EqualTo((true, false)), "TextFieldEx.setIMEEnabled(false)");
        b.RT.Natives["scaleform.gfx.TextFieldEx/setIMEEnabled"].Invoke(null, new object[] { tf, true });
        tf.type = "dynamic";
        Assert.That((WindowIme.TakesText(tf), WindowIme.WantsIme(tf)), Is.EqualTo((false, false)), "a dynamic field");
    }

    [Test]
    public void AFocusedInputFieldOfAShownMovieIsTheTextFieldFocus()
    {
        // CUIService::IsTextFieldFocused -> IMEManager::IsTextFieldFocused (sfr_as3_20.cpp:335): the stage's focus is a
        // TextField with IsIMEEnabled (gfx_textfield.h:275): an input field, no password, IME not disabled
        var (a, _, _) = Movie();
        var (b, _, _) = Movie();
        bool bShown = true;
        var stage = new UiStage();
        stage.Add(a, () => (0, 0), () => 0);
        stage.Add(b, () => (0, 0), () => 1, () => bShown);
        var tf = (AsTextField)b.RT.GetClass("flash.text.TextField").Construct();
        b.Stage.addChild(tf);
        Assert.That(stage.TextFieldFocused, Is.False, "nothing focused");

        b.Stage.focus = tf;
        Assert.That(b.Focus, Is.SameAs(tf));
        Assert.That(stage.TextFieldFocused, Is.False, "a dynamic field");
        tf.type = "input";
        Assert.That(stage.TextFieldFocused, Is.True, "an input field");
        tf.displayAsPassword = true;
        Assert.That(stage.TextFieldFocused, Is.False, "a password field");
        tf.displayAsPassword = false;
        var setIme = b.RT.Natives["scaleform.gfx.TextFieldEx/setIMEEnabled"];
        setIme.Invoke(null, new object[] { tf, false });
        Assert.That(stage.TextFieldFocused, Is.False, "TextFieldEx.setIMEEnabled(false)");
        setIme.Invoke(null, new object[] { tf, true });
        Assert.That(stage.TextFieldFocused, Is.True, "TextFieldEx.setIMEEnabled(true)");
        bShown = false;
        Assert.That(stage.TextFieldFocused, Is.False, "a hidden movie");
        bShown = true;
        b.Stage.removeChild(tf);
        Assert.That(stage.TextFieldFocused, Is.False, "the field left the stage");
        b.Stage.addChild(tf);
        b.Stage.focus = tf;
        stage.Remove(b);
        Assert.That(stage.TextFieldFocused, Is.False, "the movie left the stage");
    }

    [Test]
    public void ALeftPressOnNothingFocusableClearsTheTextFieldFocus()
    {
        // MovieImpl's mouse handling (sfr_gfx_01i.cpp:3673) queues the focus to the top-most entity on every left press;
        // QueueSetFocusTo (:2672) takes NULL for one not focus enabled (a sprite without buttonMode or tabEnabled, the
        // stage), so the field loses the focus and CUIService::IsTextFieldFocused turns false
        var (p, slot, _) = Movie();
        var stage = new UiStage();
        stage.Add(p, () => (0, 0), () => 0);
        var tf = (AsTextField)p.RT.GetClass("flash.text.TextField").Construct();
        tf.type = "input";
        p.Stage.addChild(tf);
        var box = Box(p, slot, 300);
        var changes = new List<object>();
        p.Stage.addEventListener("mouseFocusChange", new AsPlainFunction(p.RT, new NativeMethod("f", (self, a) => { changes.Add(((AsFocusEvent)a[0]).relatedObject); return Rt.Undef; })));
        void Press(double x, double y, int button = Player.LeftButton) { p.MouseMove(x, y); p.MouseButton(true, button); p.MouseButton(false, button); }

        p.Stage.focus = tf;
        Assert.That(stage.TextFieldFocused, Is.True);
        Press(310, 10);
        Assert.That(p.Focus, Is.Null, "a press on a plain sprite");
        Assert.That(stage.TextFieldFocused, Is.False);
        Assert.That(changes, Is.EqualTo(new object[] { box }), "mouseFocusChange names the sprite pressed");

        p.Stage.focus = tf;
        Press(700, 500);
        Assert.That(p.Focus, Is.Null, "a press on the empty stage");

        p.Stage.focus = tf;
        Press(700, 500, Player.RightButton);
        Assert.That(p.Focus, Is.SameAs(tf), "only the left button moves the focus");

        box.tabEnabled = true;
        Press(310, 10);
        Assert.That(p.Focus, Is.SameAs(box), "a tab-enabled sprite takes it");
        Assert.That(p.RT.Errors, Is.Empty);
    }

    [Test]
    public void ALeftPressOnNothingFocusableWithNoFocusStillSendsMouseFocusChange()
    {
        // QueueSetFocusTo (sfr_gfx_01i.cpp:2688) compares the entity pressed, before IsFocusEnabled, with the focus, so a
        // plain sprite pressed while nothing has the focus still gets the stage its mouseFocusChange; the focus stays NULL
        var (p, slot, _) = Movie();
        var box = Box(p, slot, 300);
        var changes = new List<object>();
        int focusIns = 0;
        p.Stage.addEventListener("mouseFocusChange", new AsPlainFunction(p.RT, new NativeMethod("f", (self, a) => { changes.Add(((AsFocusEvent)a[0]).relatedObject); return Rt.Undef; })));
        p.Stage.addEventListener("focusIn", new AsPlainFunction(p.RT, new NativeMethod("f", (self, a) => { focusIns++; return Rt.Undef; })), true);
        void Press(double x, double y) { p.MouseMove(x, y); p.MouseButton(true); p.MouseButton(false); }

        Assert.That(p.Focus, Is.Null);
        Press(310, 10);
        Press(310, 10);
        Assert.That(changes, Is.EqualTo(new object[] { box, box }), "one per press, naming the sprite");
        Assert.That((p.Focus, focusIns), Is.EqualTo(((object)null, 0)), "no focus moved, so no focusIn");
        Assert.That(p.RT.Errors, Is.Empty);
    }

    [Test]
    public void ALeftPressOnAButtonModeSpriteFocusesItWithTabEnabledOff()
    {
        // AvmSprite::IsFocusEnabled by mouse (@0x1425142a0) is true for Flag_ButtonMode before it asks IsTabable, so a CLIK
        // button (buttonMode on, tabEnabled off when it is not focusable) takes the focus from the field on a press
        var (p, slot, _) = Movie();
        var tf = (AsTextField)p.RT.GetClass("flash.text.TextField").Construct();
        tf.type = "input";
        p.Stage.addChild(tf);
        var box = Box(p, slot, 300);
        box.buttonMode = true;
        box.tabEnabled = false;
        void Press(double x, double y) { p.MouseMove(x, y); p.MouseButton(true); p.MouseButton(false); }

        p.Stage.focus = tf;
        Press(310, 10);
        Assert.That(p.Focus, Is.SameAs(box), "buttonMode with tabEnabled off");

        box.buttonMode = false;
        p.Stage.focus = tf;
        Press(310, 10);
        Assert.That(p.Focus, Is.Null, "neither buttonMode nor tabEnabled");
        Assert.That(p.RT.Errors, Is.Empty);
    }

    [Test]
    public void ALeftPressAsksOnlyTheTopMostEntityAndAnyTextFieldOrSimpleButtonTakesTheFocus()
    {
        // MovieImpl's mouse handling (sfr_gfx_01i.cpp:3673) passes the top-most entity alone to QueueSetFocusTo, so a plain
        // sprite inside a tab-enabled one clears the focus; AvmTextField (as3_avm.h:651) and AvmButton (:595) are focus
        // enabled by mouse whatever their type or tabEnabled
        var (p, slot, _) = Movie();
        var tf = (AsTextField)p.RT.GetClass("flash.text.TextField").Construct();
        tf.type = "input";
        p.Stage.addChild(tf);
        void Press(double x, double y) { p.MouseMove(x, y); p.MouseButton(true); p.MouseButton(false); }

        var outer = Box(p, slot, 300);
        outer.tabEnabled = true;
        var inner = (AsSprite)p.RT.GetClass("flash.display.Sprite").Construct();
        inner.graphics.beginFill(0xffffff); inner.graphics.drawRect(0, 0, 40, 40);
        outer.addChild(inner);
        p.Stage.focus = tf;
        Press(310, 10);
        Assert.That(p.Focus, Is.Null, "a plain sprite in a tab-enabled one");

        var label = (AsTextField)p.RT.GetClass("flash.text.TextField").Construct();
        label.x = 400; label.width = 40; label.height = 40;
        p.Stage.addChild(label);
        p.Stage.focus = tf;
        Press(410, 10);
        Assert.That(p.Focus, Is.SameAs(label), "a selectable dynamic text field");

        var hit = (AsSprite)p.RT.GetClass("flash.display.Sprite").Construct();
        hit.graphics.beginFill(0xffffff); hit.graphics.drawRect(0, 0, 40, 40);
        var button = (AsSimpleButton)p.RT.GetClass("flash.display.SimpleButton").Construct();
        button.upState = hit; button.hitTestState = hit;
        button.x = 500;
        button.tabEnabled = false;
        p.Stage.addChild(button);
        p.Stage.focus = tf;
        Press(510, 10);
        Assert.That(p.Focus, Is.SameAs(button), "a SimpleButton with tabEnabled off");
        Assert.That(p.RT.Errors, Is.Empty);
    }

    [Test]
    public void ADropOnAnotherMoviesSlotReachesItThroughAProxy()
    {
        var (a, aSlot, aDrops) = Movie();
        var (b, bSlot, bDrops) = Movie();
        var sprite = a.RT.GetClass("flash.display.Sprite");
        var own = Box(a, aSlot, 100, "InventoryDialog.0");
        var dragged = Box(a, sprite, 100);
        var icon = b.RT.GetClass("flash.display.Sprite");
        var other = Box(b, bSlot, 100, "EquipSlot.3");
        var child = Box(b, icon, 0);                      // an icon inside the other movie's slot is what the mouse hits
        b.Stage.removeChild(child); other.addChild(child);

        int aOrder = 0, bOrder = 1;
        var stage = new UiStage();
        stage.Add(a, () => (110, 10), () => aOrder);
        stage.Add(b, () => (110, 10), () => bOrder);

        // the other movie is in front: its slot, as a proxy that is an IDragSlot of the dragging movie
        var t = dragged.dropTarget;
        Assert.That(t, Is.Not.Null.And.Not.SameAs(own));
        Assert.That(a.RT.IsType(t, a.RT.GetClass(UiStage.DragSlotInterface)), Is.True, "passes DragManager's is IDragSlot");
        Assert.That(a.RT.GetProperty(t, Name.Public("binding")), Is.EqualTo("EquipSlot.3"));
        Assert.That(t.parent, Is.Null);
        Assert.That(UiStage.OtherMovieSlotOf(t)?.Slot, Is.SameAs(other));
        Assert.That(Rt.ToBoolean(a.Call(t, "handleDropEvent", new object[] { null })), Is.True);
        Assert.That(bDrops, Is.EqualTo(new object[] { other }), "the other movie's own handleDropEvent ran");
        Assert.That(aDrops, Is.Empty);

        // the dragging movie in front: its own slot, as before
        aOrder = 2;
        Assert.That(dragged.dropTarget, Is.SameAs(own));

        // nothing of the front movie under the mouse: the movie behind decides; a hit with no slot above it is null
        own.x = 300;
        Assert.That(UiStage.OtherMovieSlotOf(dragged.dropTarget)?.Slot, Is.SameAs(other));
        other.x = 300; child.x = 0;
        var plain = Box(b, icon, 100);
        Assert.That(dragged.dropTarget, Is.Null);

        stage.Remove(b);
        Assert.That(b.DropStage, Is.Null);
    }

    /// <summary>The drag event class a movie's DragManager and Main use, with its two type names.</summary>
    static AsClass DragEvents(Runtime rt)
    {
        var cls = rt.NewNativeClass(UiStage.DragEventClass, rt.GetClass("flash.events.Event"), dynamic: true);
        rt.SetProperty(cls, Name.Public("DRAG_START"), "dragStart");
        rt.SetProperty(cls, Name.Public("DRAG_END"), "dragEnd");
        return cls;
    }

    static void Dispatch(Player p, AsClass cls, string type, AsDisplayObject from, object dropTarget, AsDisplayObject sprite)
    {
        var e = (AsObject)cls.Construct(type, true, true);
        e.SetDynamic("dragTarget", from);
        e.SetDynamic("dropTarget", dropTarget);
        e.SetDynamic("dragSprite", sprite);
        p.Call(from, "dispatchEvent", new object[] { e });
    }

    sealed class Slots(string prefix, List<string> log) : IDragSlotOwner
    {
        public bool IsDragSlot(string name) => name.StartsWith(prefix, StringComparison.Ordinal);
        public void RefreshSlot(string name) => log.Add("refresh " + name);
        public void SlotDroppedOn(string name, string source, IDragSlotOwner sourceOwner) => log.Add($"on {name} from {source}");
        public void SlotDropUnresolved(string name) => log.Add("unresolved " + name);
        public void SlotDragStarted(string name) => log.Add("start " + name);
        public void SlotDragDone(string name) => log.Add("done " + name);
    }

    [Test]
    public void TheStagesDragEventsGoToTheSlotOwnersAsMainSendsThem()
    {
        var (a, aSlot, _) = Movie();
        var (b, bSlot, _) = Movie();
        var aEvents = DragEvents(a.RT);
        DragEvents(b.RT);
        var bag = Box(a, aSlot, 100, "Bag.1");
        var dragged = Box(a, a.RT.GetClass("flash.display.Sprite"), 100);
        var panel = Box(b, b.RT.GetClass("flash.display.Sprite"), 100, "Equip.panel");
        var equip = Box(b, bSlot, 0, "");
        b.Stage.removeChild(equip); panel.addChild(equip);
        var stage = new UiStage();
        stage.Add(a, () => (110, 10), () => 0);
        stage.Add(b, () => (110, 10), () => 1);
        var log = new List<string>();
        stage.DragSlots.Add(new Slots("Bag.", log));
        stage.DragSlots.Add(new Slots("Equip.", log));

        Dispatch(a, aEvents, "dragStart", bag, null, dragged);
        Assert.That(log, Is.EqualTo(new[] { "start Bag.1" }));
        Assert.That(dragged.HitTestDisabled, Is.True, "setHitTestDisable(dragSprite, true)");

        // the drop slot is in the other movie and has an empty binding: its parent's binding is the destination
        Dispatch(a, aEvents, "dragEnd", bag, dragged.dropTarget, dragged);
        Assert.That(log.Skip(1), Is.EqualTo(new[] { "on Equip.panel from Bag.1", "done Bag.1" }));

        // no drop slot: the source's open branch, then done; a drag end with no drag started sends nothing
        log.Clear();
        Dispatch(a, aEvents, "dragStart", bag, null, dragged);
        Dispatch(a, aEvents, "dragEnd", bag, null, dragged);
        Dispatch(a, aEvents, "dragEnd", bag, null, dragged);
        Assert.That(log, Is.EqualTo(new[] { "start Bag.1", "unresolved Bag.1", "done Bag.1" }));

        // a drop back on the source slot itself: vfunc_12, a refresh
        log.Clear();
        Dispatch(a, aEvents, "dragStart", bag, null, dragged);
        Dispatch(a, aEvents, "dragEnd", bag, bag, dragged);
        Assert.That(log, Is.EqualTo(new[] { "start Bag.1", "refresh Bag.1", "done Bag.1" }));
    }

    /// <summary>A kept C++ side that answers nothing (the system text's is kept for the HUD's life).</summary>
    sealed class Kept : UiController
    {
        public override string Movie => "t";
        protected override string EntityMethod => "init";
        protected override bool IsDialog => false;
        public override bool OnCallback(string name, object[] args) => true;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static WeakReference LoadAndLeave(UiStage stage, UiController kept)
    {
        var (p, _, _) = Movie();
        var host = new UiHost(p, kept, new UiModel(null));
        stage.Add(host, () => (0, 0), () => 0);
        host.Unload();          // unloaded without a close (no onendclose), as the system text is on a field change
        stage.Remove(host);     // its dialog leaves the tree
        return new WeakReference(p);
    }

    /// <summary>
    /// A movie loaded under a controller kept across loads and unloaded without a close leaves nothing on that controller:
    /// each load's player goes with its movie, not one more kept per load.
    /// </summary>
    [Test]
    public void AMovieUnloadedWithoutACloseLeavesNoPlayerOnItsKeptController()
    {
        var stage = new UiStage();
        var kept = new Kept();
        var gone = new List<WeakReference>();
        for (int i = 0; i < 3; i++) gone.Add(LoadAndLeave(stage, kept));
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        // the last load's host stays as the controller's Host until its next load
        Assert.That(gone.Take(2).Count(w => w.IsAlive), Is.Zero, "the earlier loads' players are collected");
        GC.KeepAlive(kept);
    }

    [Test]
    public void AMovieThatLeavesAndComesBackSendsEachDragEndOnce()
    {
        var (a, aSlot, _) = Movie();
        var events = DragEvents(a.RT);
        var bag = Box(a, aSlot, 100, "Bag.1");
        var dragged = Box(a, a.RT.GetClass("flash.display.Sprite"), 100);
        var stage = new UiStage();
        var log = new List<string>();
        stage.DragSlots.Add(new Slots("Bag.", log));
        stage.Add(a, () => (110, 10), () => 0);
        stage.Remove(a);
        stage.Add(a, () => (110, 10), () => 0);

        Dispatch(a, events, "dragStart", bag, null, dragged);
        Assert.That(a.DrawnOnTop, Is.SameAs(dragged), "DragManager's drag sprite is drawn over the other movies");
        Dispatch(a, events, "dragEnd", bag, bag, dragged);
        Assert.That(log, Is.EqualTo(new[] { "start Bag.1", "refresh Bag.1", "done Bag.1" }), "one pair of listeners");
        Assert.That(a.DrawnOnTop, Is.Null);

        stage.Remove(a);
        Dispatch(a, events, "dragStart", bag, null, dragged);
        Assert.That(log, Has.Count.EqualTo(3), "a movie that left sends nothing");
    }

    [Test]
    public void CrossMovieDragEndForwardsDragEventToTargetStage()
    {
        var (a, aSlot, _) = Movie();
        var (b, bSlot, _) = Movie();
        var aEvents = DragEvents(a.RT);
        DragEvents(b.RT);
        var bag = Box(a, aSlot, 100, "InventoryDialog.4");
        var dragged = Box(a, a.RT.GetClass("flash.display.Sprite"), 100);
        var target = Box(b, bSlot, 100, "");
        var stage = new UiStage();
        stage.Add(a, () => (110, 10), () => 0);
        stage.Add(b, () => (110, 10), () => 1);

        string heardBinding = null;
        object heardDrop = null;
        var listener = new AsPlainFunction(b.RT, new NativeMethod("test.dragEnd", (_, args) =>
        {
            if (args.Length > 0 && args[0] is AsObject ev)
            {
                heardDrop = b.RT.GetProperty(ev, Name.Public("dropTarget"));
                var dt = b.RT.GetProperty(ev, Name.Public("dragTarget"));
                if (dt != null) heardBinding = Rt.ToString(b.RT.GetProperty(dt, Name.Public("binding")));
            }
            return Rt.Undef;
        }));
        b.Call(b.Stage, "addEventListener", new object[] { "dragEnd", listener });

        Dispatch(a, aEvents, "dragStart", bag, null, dragged);
        Dispatch(a, aEvents, "dragEnd", bag, dragged.dropTarget, dragged);
        Assert.That(heardDrop, Is.SameAs(target));
        Assert.That(heardBinding, Is.EqualTo("InventoryDialog.4"));
    }
}
