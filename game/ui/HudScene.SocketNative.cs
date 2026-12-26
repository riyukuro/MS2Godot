using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the gems and sockets window (<see cref="Native.SocketCanvas"/>), kept as the limit break's is.</summary>
public partial class HudScene
{
    readonly DrawnLook socketLook = new(Native.SocketCanvas.MovieName, Native.SocketCanvas.Ask);

    /// <summary>The window's view: drawn natively, else the movie. <paramref name="again"/> opens it once more when a part turns out to be
    /// missing while it is drawn.</summary>
    MovieDialog NewSocketView(ItemSocketSystemDialogController c, Action again)
    {
        c.Native = null;
        var art = BoardArt(socketLook);
        var set = art != null && !socketLook.PhoneBroken ? PhoneEnchantSet() : null;
        SocketWindowHost native = null;
        PhoneSocketHost phone = null;
        if (set != null) phone = new PhoneSocketHost(c, set.Kit());
        else if (art != null) native = new SocketWindowHost(c);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: (INativeWindowHost)phone ?? native);
        if (phone != null)
            m.View.ShowNative(new Native.PhoneSocketCanvas(phone, assets, set, art.Pictures, m.View.ResolveImage, what =>
            {
                GD.PushWarning($"{socketLook.Movie}: the desktop's window opens, the UI packs lack a part of the phone's ({what})");
                socketLook.PhoneBroken = true;
                if (IsInsideTree()) again();
            }));
        else if (native != null)
            m.View.ShowNative(new Native.SocketCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                RefuseBoardArt(socketLook, what);
                if (IsInsideTree()) again();
            }));
        return m;
    }

    PhoneSocketWindow PhoneSocket => itemSocketSystem is { IsClosed: false } && itemSocketSystemMovie?.View?.Native is Native.PhoneSocketCanvas c ? c.Window : null;
}
