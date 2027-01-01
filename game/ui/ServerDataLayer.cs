using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui.Hud;
using Ms2.Ui.Launch;
using Ms2Godot.Ui.Launch;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>
/// The question about a server's own data (<see cref="ServerDataForm"/>) over the login screen. It lies under the tree's root, so it
/// stays when the login scene is made anew under it (another language, the way back from the game). A message box and the options go
/// before it.
/// </summary>
public sealed partial class ServerDataLayer : CanvasLayer
{
    const double LookSeconds = 0.2;

    static ServerDataLayer instance;

    ServerDataForm form;
    UiAssets assets;
    ServerDataPage page;
    Task<NativeWindowArt> art;
    Viewport sizeSource;
    double since;
    bool broken, screenOn;

    public static bool IsOpen => instance is { form: not null } && IsInstanceValid(instance);
    /// <summary>The page while it is there, for the checks.</summary>
    internal static ServerDataPage Page => IsOpen ? instance.page : null;

    /// <summary>Shows the form until it ends. A question that is still open ends first, as if the player went back.</summary>
    public static void Show(Node any, ServerDataForm form)
    {
        Drop();
        var layer = new ServerDataLayer { Name = "ServerDataLayer", Layer = UiCanvasOrder.Dialogs, ProcessMode = ProcessModeEnum.Always, form = form };
        layer.assets = UiAssets.Shared(PackSet.Shared(Settings.DataDir));
        instance = layer;
        form.Changed = layer.Follow;
        form.Ended += (_, _) => layer.Leave();
        layer.StartArt(any.GetTree().Root);
        any.GetTree().Root.CallDeferred(Node.MethodName.AddChild, layer);
    }

    /// <summary>The login screen goes: the question ends as if the player went back.</summary>
    public static void Drop()
    {
        if (!IsOpen) return;
        var layer = instance;
        layer.form.Drop();
        layer.Leave();
    }

    /// <summary>A device's back button; false when no question is open or something lies over it.</summary>
    public static bool GoBack()
    {
        if (!IsOpen || Covered) return false;
        instance.form.Back();
        return true;
    }

    void Leave()
    {
        if (form == null) return;
        form = null;
        if (instance == this) instance = null;
        QueueFree();
    }

    /// <summary>Something over the page has the mouse and the keys: the options, a message box.</summary>
    static bool Covered => MessageBoxQueue.Current() != null || instance.IsInsideTree() && instance.GetTree().CurrentScene is LoginScene { Options.IsOpen: true };

    static bool OnPhone(Window w) => PhoneUi.Chosen(w);

    void StartArt(Window w)
    {
        if (OnPhone(w)) PhoneUi.Start(assets, w, ServerDataPhoneWindow.LayoutWidth);
        else art ??= NativeWindowArt.StartPage(assets, ServerDataCanvas.Movie, ServerDataCanvas.Ask);
    }

    public override void _EnterTree()
    {
        sizeSource = GetViewport();
        sizeSource.SizeChanged += Relayout;
        UiScale.Changed += Relayout;
    }

    public override void _ExitTree()
    {
        if (sizeSource != null) { sizeSource.SizeChanged -= Relayout; sizeSource = null; }
        UiScale.Changed -= Relayout;
        KeepScreen(false);
        if (art is { IsCompletedSuccessfully: true } made) made.Result.EndReads();
        if (form is { } open) { form = null; open.Drop(); }
        if (instance == this) instance = null;
    }

    public override void _Ready()
    {
        if (form == null) return;
        MakePage();
    }

    void MakePage()
    {
        page?.QueueFree();
        page = null;
        if (form == null || broken) return;
        try
        {
            var w = GetWindow();
            if (OnPhone(w) && PhoneUi.For(assets, w, ServerDataPhoneWindow.LayoutWidth) is { } set) page = new ServerDataPhonePage(form, assets, set, Missing);
            else
            {
                var made = NativeWindowArt.Finish(art, assets, ServerDataCanvas.Movie, ServerDataCanvas.Ask);
                art = Task.FromResult(made);
                if (made.Pictures.Broken is { } what) throw new System.IO.FileNotFoundException(what);
                page = new ServerDataDesktopPage(form, assets, made, Missing);
            }
            AddChild(page);
            Follow();
        }
        catch (Exception e) { Missing(e.Message); }
    }

    /// <summary>The player's UI packs lack a part of the window: the question ends as if the player went back.</summary>
    void Missing(string what)
    {
        if (broken) return;
        broken = true;
        GD.PushWarning("server data: no window for the question, the UI packs lack a part of it (" + what + ")");
        Callable.From(() => { if (form is { } open) { open.Drop(); Leave(); } }).CallDeferred();
    }

    void Relayout()
    {
        if (form == null || !IsInsideTree()) return;
        var w = GetWindow();
        StartArt(w);
        bool phone = OnPhone(w);
        if (page is ServerDataPhonePage p ? phone && p.Window.M.Screen.Layout == PhoneUi.ScreenOf(w).Layout : page != null && !phone) page.Relayout();
        else MakePage();
    }

    /// <summary>The form shows something else.</summary>
    void Follow()
    {
        if (form == null || page == null) return;
        page.Follow();
        KeepScreen(form.Works);
    }

    /// <summary>A phone that goes dark stops the game, and the download with it.</summary>
    void KeepScreen(bool on)
    {
        if (screenOn == on || !TouchDisplay.Device) return;
        DisplayServer.ScreenSetKeepOn(screenOn = on);
    }

    public override void _Process(double delta)
    {
        if (form == null || page == null) return;
        var takes = Covered ? Control.MouseBehaviorRecursiveEnum.Disabled : Control.MouseBehaviorRecursiveEnum.Inherited;
        if (page.MouseBehaviorRecursive != takes) page.MouseBehaviorRecursive = takes;
        if (!form.Works || (since += delta) < LookSeconds) return;
        since = 0;
        form.Look();
    }

    public override void _Input(InputEvent e)
    {
        if (form == null || page == null || e is not InputEventKey key || Covered) return;
        GetViewport().SetInputAsHandled();      // nothing types into the login form under the page
        if (key.Pressed) page.Pressed(key);
    }
}
