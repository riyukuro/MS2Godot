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
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) { GD.Print("wedding: no game server, the affinity window needs the wedding proxy"); return; }
        if (weddingAffinityMovie != null) { weddingAffinityMovie.Host.Unload(); weddingAffinityMovie.QueueFree(); weddingAffinityMovie = null; }
        var side = new WeddingAffinityDialogController
        {
            ProxyOf = () => Ms2Godot.Net.LiveSession.Instance?.Wedding.Proxy,
            Now = () => Ms2Godot.Net.LiveSession.Instance?.ServerTime ?? System.DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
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
