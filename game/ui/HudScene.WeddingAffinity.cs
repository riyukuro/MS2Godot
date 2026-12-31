using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The affinity (married life exp) history window: UIWeddingAffinityDialog (0x4f95, movie uiweddingaffinitydialog), opened by the
/// couple's window info button (the movie's onInfo) and closed by the same button again; its C++ side is
/// <see cref="WeddingAffinityDialogController"/> over WeddingManager's proxy.
/// </summary>
public partial class HudScene
{
    WeddingAffinityDialogController weddingAffinitySide;
    MovieDialog weddingAffinityMovie;

    void ToggleWeddingAffinity()
    {
        if (weddingAffinitySide != null && !weddingAffinitySide.IsClosed && weddingAffinityMovie != null) { weddingAffinitySide.Close(); return; }
        if (Wedding() is not { } world) { GD.Print("wedding: no game server, the affinity window needs the wedding proxy"); return; }
        if (weddingAffinityMovie != null) { weddingAffinityMovie.Host.Unload(); weddingAffinityMovie.QueueFree(); weddingAffinityMovie = null; }
        var side = new WeddingAffinityDialogController
        {
            ProxyOf = () => world.Manager.Proxy,
            Now = world.Now,
            Wedding = world.Table,
        };
        side.Unloaded += () =>
        {
            weddingAffinityMovie?.Host.Unload();
            weddingAffinityMovie?.QueueFree();
            weddingAffinityMovie = null;
        };
        weddingAffinitySide = side;
        weddingAffinityMovie = new MovieDialog(assets, side, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(weddingAffinityMovie);
    }
}
