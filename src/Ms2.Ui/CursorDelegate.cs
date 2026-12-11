using Ms2.Avm2;
using Ms2.Avm2.Flash;

namespace Ms2.Ui;

/// <summary>
/// main.gfx's scaleform.ms2.delegate.DelegateMouseCursor, which scaleform.ms2.Main.addedToStage makes on its stage
/// (m_mouseCursor = new DelegateMouseCursor(stage), after TooltipManager.init and DragManager.init). In the client every dialog
/// is in main.gfx's one stage, so this one delegate sees the mouse over every dialog's objects. Here each movie has its own
/// stage (as for Main's right button, Player.ListenForRightButton), so each game movie gets one. It sends the cursor type by
/// what the mouse is over, through ExternalInterface "MouseCursor" (GFxMovieMain::vfunc_4, gfxmoviemain.cpp:139-146) to the
/// cursor movie (<see cref="MouseCursorController.Call"/>):
/// <list type="bullet">
/// <item>mouseOver (checkTargetOver): a DragButton (a dialog's title bar) the move cursor, an input text field the text
/// cursor, a ResizeButton its own cursor (6 by default), a TalkCursorMovie the talk cursor with the hint $s_cursor_talk; an
/// MDragTarget (a slot) leaves it. Then the cursor's "over" label, and for a type other than the hand the target is watched
/// for leaving the stage (the hand again then).</item>
/// <item>mouseOut (checkTargetOut): the hand for any of those five, then the "default" label and the watch ends.</item>
/// <item>Neither while a drag (DragManager.inDrag), a button or the right button (rightMouseDown / rightMouseUp on the stage)
/// is down.</item>
/// <item>mouseDown (checkTargetDown): an MDragTarget whose content is an Icon, the drag cursor.</item>
/// <item>mouseUp (checkTargetUp): as for the over, except an MDragTarget, which falls to the hand like any other target.</item>
/// </list>
/// The press's "down" label and the release's hand and "up" label come for every left press and release, over a dialog or the
/// field, from the cursor layer (<see cref="MouseCursorController.MouseDown"/>, <see cref="MouseCursorController.MouseUp"/>),
/// which hears them before the movies do. So the press here only adds the drag, and the release only the types other than the
/// hand, set after the layer's hand as checkTargetUp's are before its "up".
/// </summary>
public sealed class CursorDelegate
{
    /// <summary>DelegateMouseCursor's CURSOR_ constants used here.</summary>
    public const uint Hand = 0, Move = 2, Text = 3, Drag = 5, Talk = 9;

    readonly Player player;
    readonly AsPlainFunction removed;
    bool rightDown;                 // m_rightDown
    uint current = Hand;            // m_currentCursor
    AsClass dragButton, textField, dragTarget, resizeButton, talkMovie, icon, dragManager;
    bool classesKnown;

    /// <summary>The class's full name in main.gfx (and in the movies that carry a copy).</summary>
    public const string ClassName = "scaleform.ms2.delegate.DelegateMouseCursor";

    /// <summary>
    /// Makes the delegate on <paramref name="player"/>'s stage. A movie that carries the class itself (every movie with a
    /// scaleform.ms2.entity.AvatarController 3D view, whose onAvatarMouseDown calls DelegateMouseCursor.getInstance()
    /// .changeType(CURSOR_ROTATE) while a button turns the view and onAvatarMouseUp changeType(CURSOR_HAND)) gets its copy
    /// constructed on its stage, as Main does: in the client the name resolves to main's class in main's VM, whose
    /// getInstance() is main's delegate, and without one made the copy's getInstance() is null and the view never sets the
    /// rotate cursor. That copy's press and release also send the "down" label, the hand and the "up" label the cursor layer
    /// sent just before, the same frame and type again. Null then. Any other movie gets this port of it.
    /// </summary>
    public static CursorDelegate Listen(Player player)
    {
        if (player.RT.GetClass(ClassName) is { } own) { own.Construct(player.Stage); return null; }
        return new(player);
    }

    CursorDelegate(Player player)
    {
        this.player = player;
        var rt = player.RT;
        removed = Fn("handlerRemovedFromStage", _ => Fire(Hand));
        var stage = player.Stage;
        stage.addEventListener("mouseUp", Fn("handlerMouseUp", e => Up(e.target)));
        stage.addEventListener("mouseDown", Fn("handlerMouseDown", e => Down(e.target)));
        stage.addEventListener("mouseOut", Fn("handlerMouseOut", Out));
        stage.addEventListener("mouseOver", Fn("handlerMouseOver", Over));
        stage.addEventListener("rightMouseUp", Fn("handlerMouseRUp", _ => rightDown = false));
        stage.addEventListener("rightMouseDown", Fn("handlerMouseRDown", _ => rightDown = true));

        AsPlainFunction Fn(string name, System.Action<AsEvent> f) =>
            new(rt, new NativeMethod("DelegateMouseCursor." + name, (_, a) =>
            {
                if (a.Length > 0 && a[0] is AsEvent e) f(e);
                return Rt.Undef;
            }));
    }

    /// <summary>The last type this delegate sent (m_currentCursor).</summary>
    public uint Current => current;

    void Classes()
    {
        if (classesKnown) return;
        classesKnown = true;
        var rt = player.RT;
        dragButton = rt.GetClass("scaleform.ms2.controls.DragButton");
        textField = rt.GetClass("flash.text.TextField");
        dragTarget = rt.GetClass("com.scaleform.mmo.core.MDragTarget");
        resizeButton = rt.GetClass("scaleform.ms2.controls.ResizeButton");
        talkMovie = rt.GetClass("scaleform.ms2.controls.TalkCursorMovie");
        icon = rt.GetClass("com.scaleform.mmo.core.Icon");
        dragManager = rt.GetClass("scaleform.clik.managers.DragManager");
    }

    bool Is(object o, AsClass c) => o != null && c != null && player.RT.IsType(o, c);

    bool InputField(object o) => Is(o, textField) && Rt.ToString(player.RT.GetProperty(o, Name.Public("type"))) == "input";

    /// <summary>handlerMouseOver / handlerMouseOut's guard: DragManager.inDrag() || buttonDown || m_rightDown.</summary>
    bool Held(AsEvent e) =>
        (dragManager != null && Rt.ToBoolean(player.RT.CallProperty(dragManager, Name.Public("inDrag"), System.Array.Empty<object>())))
        || (e as AsMouseEvent)?.buttonDown == true || rightDown;

    void Over(AsEvent e)
    {
        Classes();
        if (Held(e)) return;
        var t = e.target;
        if (Is(t, dragButton)) Fire(Move);
        else if (Is(t, textField)) { if (InputField(t)) Fire(Text); }
        else if (Is(t, dragTarget)) { }
        else if (Is(t, resizeButton)) Fire(CursorOf(t));
        else if (Is(t, talkMovie)) TalkCursor();
        Label("over");
        if (t is AsEventDispatcher d && current != Hand) d.addEventListener("removedFromStage", removed);   // checkTargetRemoveFromStage(t, true)
    }

    void Out(AsEvent e)
    {
        Classes();
        if (Held(e)) return;
        var t = e.target;
        if (Is(t, dragButton) || Is(t, textField) || Is(t, dragTarget) || Is(t, resizeButton) || Is(t, talkMovie)) Fire(Hand);
        Label("default");
        (t as AsEventDispatcher)?.removeEventListener("removedFromStage", removed);                                  // checkTargetRemoveFromStage(t, false)
    }

    void Down(AsObject t)
    {
        Classes();
        if (Is(t, dragTarget) && Is(player.RT.GetProperty(t, Name.Public("content")), icon)) Fire(Drag);
    }

    void Up(AsObject t)
    {
        Classes();
        if (Is(t, dragButton)) Fire(Move);
        else if (InputField(t)) Fire(Text);
        else if (Is(t, textField) || Is(t, dragTarget)) current = Hand;
        else if (Is(t, resizeButton)) Fire(CursorOf(t));
        else if (Is(t, talkMovie)) TalkCursor();
        else current = Hand;        // the last branch's hand: the cursor layer sent it
    }

    uint CursorOf(AsObject t) => (uint)Rt.ToNumber(player.RT.GetProperty(t, Name.Public("cursor")));

    void TalkCursor()
    {
        Fire(Talk);
        UiHost.MouseCursor?.Call("setText", new object[] { "$s_cursor_talk" });
    }

    /// <summary>fireCursorEvent(type): m_currentCursor, then ExternalInterface "MouseCursor" "fireCursorEvent".</summary>
    void Fire(uint type)
    {
        current = type;
        UiHost.MouseCursor?.Call("fireCursorEvent", new object[] { type });
    }

    /// <summary>fireCursorMouseEvent(label).</summary>
    static void Label(string label) => UiHost.MouseCursor?.Call("fireCursorMouseEvent", new object[] { label });
}
