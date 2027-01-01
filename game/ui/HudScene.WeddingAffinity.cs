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
        if (weddingAffinitySide is { IsClosed: false } && weddingAffinityMovie != null) { weddingAffinitySide.Close(); return; }
        if (Wedding() == null) { GD.Print("wedding: no game server, the affinity window needs the wedding proxy"); return; }
        if (weddingAffinityMovie != null) { weddingAffinityMovie.Host.Unload(); weddingAffinityMovie.QueueFree(); weddingAffinityMovie = null; }
        if (weddingAffinitySide == null)
        {
            weddingAffinitySide = new WeddingAffinityDialogController { ProxyOf = () => Wedding()?.Manager.Proxy, Now = () => Wedding()?.Now() ?? 0 };
            weddingAffinitySide.Unloaded += () =>
            {
                if (formChanges) return;
                weddingAffinityMovie?.Host.Unload();
                weddingAffinityMovie?.QueueFree();
                weddingAffinityMovie = null;
            };
        }
        weddingAffinitySide.Wedding = Wedding().Table;
        weddingAffinityMovie = NewWeddingHistoryView();
        uiRoot.AddChild(weddingAffinityMovie);
    }
}
