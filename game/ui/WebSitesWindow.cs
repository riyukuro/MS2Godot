using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>
/// The sites that open without a question (<see cref="WebSitesController"/>), opened from the options' Windows section. Before a field
/// and in one it is the window of the client's room picker; on a phone that window's page. It lies under the tree's root, over the
/// windows of the scene. There is no movie for it, so the option "Original windows" does not change it.
/// </summary>
public sealed partial class WebSitesWindow : CanvasLayer
{
    public const string NodeName = "WebSitesLayer";
    const double LookSeconds = 0.5;

    static WebSitesWindow instance;
    static Task<NativeWindowArt> art;       // kept from the first open for the next ones
    static UiAssets artOf;

    UiAssets assets;
    UiModel model;
    WebSitesController c;
    Viewport sizeSource;
    PhoneRoomPickWindow page;               // the page for a phone while it is the one shown
    float pageScale;
    double since;
    bool phoneBroken;

    public static WebSitesWindow Current => instance is { c: not null } && IsInstanceValid(instance) ? instance : null;
    public MovieDialog Movie { get; private set; }
    public WebSitesController Controller => c;
    /// <summary>The window of the desktop while it is the one shown.</summary>
    internal RoomPickWindow Desktop => (Movie?.View?.Native as RoomPickCanvas)?.Window;
    internal PhoneRoomPickWindow Phone => page;
    public bool IsViewShown => c is { IsClosed: false } && MovieDialog.IsViewShown(Movie);

    /// <summary>Opens the window; an open one stays. Null when the player's UI packs lack a part of it.</summary>
    public static WebSitesWindow Open()
    {
        if (Current is { } open) return open;
        var root = ((SceneTree)Engine.GetMainLoop()).Root;
        if (!NativeUi.Init()) return null;
        var w = new WebSitesWindow { Name = NodeName, Layer = UiCanvasOrder.Dialogs, assets = NativeUi.Assets, c = new WebSitesController(WebBrowser.Questions.Sites) };
        w.model = StreamerView.Model(new UiModel(GameTables.Shared(w.assets.Packs, w.assets.Language)));
        root.AddChild(w);
        w.c.Unloaded += w.Leave;
        try { w.AddChild(w.Movie = w.Make()); }
        catch (Exception e)
        {
            w.Lacks(e.Message);
            return null;
        }
        instance = w;
        return w;
    }

    /// <summary>A phone's back key is the window's Cancel; false when it is not open or a message box lies over it.</summary>
    public static bool GoBack()
    {
        if (Current is not { IsViewShown: true } w || !MessageBoxQueue.IsIdle) return false;
        w.Cancel();
        return true;
    }

    void Cancel()
    {
        if (!c.EscapeKey()) c.Close();
    }

    void Leave()
    {
        if (c == null) return;
        c.Unloaded -= Leave;
        c = null;
        if (instance == this) instance = null;
        if (Movie is { } m && IsInstanceValid(m)) m.Host.Unload();
        Movie = null;
        QueueFree();
    }

    static void Lacking(string what) => GD.PushWarning("web sites: no window for the list, the UI packs lack a part of it (" + what + ")");

    void Lacks(string what)
    {
        Lacking(what);
        Leave();
    }

    PhoneSet PhoneArt() => !phoneBroken && PhoneUi.Chosen(GetWindow()) ? PhoneUi.For(assets, GetWindow(), PhonePlainWindow.LayoutWidth) : null;

    MovieDialog Make()
    {
        c.Native = null;
        page = null;
        var pixels = ScreenMode.PixelSize(GetWindow());
        string name = RoomPickCanvas.Select.Name;
        if (PhoneArt() is { } set)
        {
            pageScale = UiScale.For(pixels);
            page = new PhoneRoomPickWindow(set.Kit());
            var host = PhonePlainHost.Over(c, page);
            var shown = new MovieDialog(assets, c, model, pixels, native: host);
            shown.View?.ShowNative(new PhonePageCanvas(name, host, page, assets, set, shown.View.ResolveImage, what =>
            {
                GD.PushWarning($"web sites: the desktop's window opens, the phone's lacks {what}");
                phoneBroken = true;
                Callable.From(Replace).CallDeferred();
            }));
            return shown;
        }
        var pictures = Art();
        var desktop = new RoomPickWindowHost(c);
        var m = new MovieDialog(assets, c, model, pixels, native: desktop);
        m.View?.ShowNative(new RoomPickCanvas(RoomPickCanvas.Select, desktop, assets, pictures, m.View.ResolveImage, what => Callable.From(() => Lacks(what)).CallDeferred()));
        return m;
    }

    NativeWindowArt Art()
    {
        if (artOf != assets) (art, artOf) = (null, assets);
        var made = NativeWindowArt.Finish(art, assets, RoomPickCanvas.Select.Name, RoomPickCanvas.Select.Ask);
        if (made.Pictures.Broken is { } what)
        {
            made.EndReads();
            art = null;
            throw new System.IO.FileNotFoundException(what);
        }
        art = Task.FromResult(made);
        return made;
    }

    /// <summary>The window made anew for another screen or text size; the ticks stay.</summary>
    void Replace()
    {
        if (c is not { IsClosed: false } || !IsInsideTree() || !IsInstanceValid(Movie)) return;
        try { Movie = Movie.ReplacedBy(Make); }
        catch (Exception e) { Lacks(e.Message); }
    }

    public override void _EnterTree()
    {
        sizeSource = GetViewport();
        sizeSource.SizeChanged += QueueResize;
        UiScale.Changed += QueueResize;
    }

    public override void _ExitTree()
    {
        if (sizeSource != null) { sizeSource.SizeChanged -= QueueResize; sizeSource = null; }
        UiScale.Changed -= QueueResize;
        if (instance == this) instance = null;
    }

    void QueueResize() => CallDeferred(MethodName.Resized);

    void Resized()
    {
        if (c is not { IsClosed: false } || !IsInsideTree() || !IsInstanceValid(Movie)) return;
        Movie.Relayout(ScreenMode.PixelSize(GetWindow()));
        Look();
    }

    /// <summary>A page for a phone is laid out for one screen and one size of text.</summary>
    void Look()
    {
        since = 0;
        var set = PhoneArt();
        if (page == null ? set != null : set == null || !set.Metrics.Same(page.M) || pageScale != UiScale.For(ScreenMode.PixelSize(GetWindow()))) Replace();
    }

    public override void _Process(double delta)
    {
        since += delta;
        if (since >= LookSeconds && IsViewShown) Look();
    }

    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } || !IsViewShown || !MessageBoxQueue.IsIdle) return;
        var viewport = GetViewport();
        Cancel();
        if (IsInstanceValid(viewport)) viewport.SetInputAsHandled();
    }
}
