using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>
/// The player menu drawn by the engine, on the stage of the dialogs. It takes what <see cref="PopupMenuController"/> gives the
/// movie: "open" with the head and the lines returns the list, whose "visible" goes off when a line is picked or the menu is pressed
/// away, and "close". A line sends "MenuItemClick" as the movie does, so which lines there are and what each sends stays the
/// controller's. A line that would not be in the menu any more does nothing (<see cref="PopupMenuController.StillOffers"/>).
/// </summary>
public sealed class PlayerMenuHost : NativeWindowHost
{
    public readonly PlayerMenuWindow Window;
    readonly PopupMenuController controller;
    readonly Func<UiHost, AsObject> opening;
    AsSprite list;

    public PlayerMenuHost(PopupMenuController controller) : this(controller, new PlayerMenuWindow()) { }

    PlayerMenuHost(PopupMenuController controller, PlayerMenuWindow window)
        : base(controller.Movie, window, ChatWindowHost.StageWidth, ChatWindowHost.StageHeight)
    {
        (this.controller, Window) = (controller, window);
        controller.Opening = opening = Build;
        window.Picked = Pick;
        window.Resized = () =>
        {
            Resize();
            if (list != null) list.visible = window.Open;
        };
    }

    void Pick(int id)
    {
        if (!controller.StillOffers(id)) return;
        var before = MessageBoxQueue.Current();
        Send("MenuItemClick", id);
        // the line asks first: the second press of a double click is not the answer
        if (MessageBoxQueue.Current() is { } asks && asks != before) MessageBoxQueue.Layer.StartInputGrace();
    }

    protected override (double Width, double Height, double BarWidth, double BarHeight) Sizes =>
        Window.Open ? (PlayerMenuWindow.Width, Window.Height, 0, 0) : (0, 0, 0, 0);
    protected override (double X, double Y, double BarX, double BarY) Places => Window.Open ? (Window.X, Window.Y, 0, 0) : (-2, -2, -2, -2);
    /// <summary>The menu lies over every window already.</summary>
    protected override bool RaisedByPress => false;
    protected override WindowLook? Finds(double x, double y) =>
        new(Window.LineAt(x, y) >= 0 ? FingerHit.Target : FingerHit.None, FingerSpot.Plain);

    protected override void Built(AsMovieClip e)
    {
        list = Box(e, "m_menu", 1, 1);
        (list.visible, list.mouseEnabled) = (false, false);
        e.SetDynamic("open", Method("open", a => Open(a.Length > 0 ? a[0] : null)));
        Function(e, "setProfileImage", a => Window.SetPicture(Words(a.Length > 0 ? a[0] : null)));
        list.SetDynamic("close", Method("close", _ => { Window.ClosePopup(); return Rt.Undef; }));
        // the wheel, wherever the mouse is, and any key put the menu away, as in the movie
        Listen(Player.Stage, "mouseWheel", _ => Window.ClosePopup());
        Listen(Player.Stage, "keyDown", _ => Window.ClosePopup());
    }

    AsPlainFunction Method(string name, Func<object[], object> f) => new(Player.RT, new NativeMethod(name, (_, a) => f(a)));

    static string Words(object value) => value == null || value == Rt.Undef ? "" : Rt.ToString(value);

    object Open(object menu)
    {
        var lines = new List<PlayerMenuLine>();
        if (Host.Get(menu, "menu") is AsArray given)
            foreach (var l in given.Items)
            {
                string label = Words(Host.Get(l, "label"));
                if (string.IsNullOrWhiteSpace(label)) continue;     // a line the client's data has no words for
                lines.Add(new PlayerMenuLine((int)Rt.ToNumber(Host.Get(l, "id")), label));
            }
        if (lines.Count == 0) return null;
        double Number(string name) => Rt.ToNumber(Host.Get(menu, name));
        string level = Words(Host.Get(menu, "level"));
        var head = new PlayerMenuHead(Number("type") == 1 && level.Length > 0, Words(Host.Get(menu, "name")), level, Words(Host.Get(menu, "imgpath")),
            Words(Host.Get(menu, "trophy")), Host.Get(menu, "jobcode") is { } job && job != Rt.Undef ? (int)Rt.ToNumber(job) : 0);
        Window.Show(head, lines, Number("posx"), Number("posy"), Number("dirx"), Number("diry"), Player.StageW, Player.StageH);
        return list;
    }

    public override void Release()
    {
        if (controller.Opening == opening) controller.Opening = null;
        Window.ClosePopup();
    }
}
