using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The own drawing of the lapenshard window (<see cref="Native.LapenshardCanvas"/>), kept as the limit break's is, and how the
/// window is shown and replaced.</summary>
public partial class HudScene
{
    readonly DrawnLook lapenshardLook = new(Native.LapenshardCanvas.MovieName, Native.LapenshardCanvas.Ask);
    Action reopenLapenshard;

    bool LapenshardOpen => lapenshard is { IsClosed: false } && lapenshardMovie != null;

    /// <summary>The window's view: drawn natively, else the movie. <paramref name="again"/> opens it once more when a part turns out to be
    /// missing while it is drawn.</summary>
    MovieDialog NewLapenshardView(LapenshardSystemController c, Action again)
    {
        c.Native = null;
        var art = BoardArt(lapenshardLook);
        var set = art != null && !lapenshardLook.PhoneBroken ? PhoneEnchantSet() : null;
        LapenshardWindowHost native = null;
        PhoneLapenshardHost phone = null;
        if (set != null) phone = new PhoneLapenshardHost(c, set.Kit());
        else if (art != null) native = new LapenshardWindowHost(c);
        var m = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()), native: (INativeWindowHost)phone ?? native);
        if (phone != null)
            m.View.ShowNative(new Native.PhoneLapenshardCanvas(phone, assets, set, art.Pictures, m.View.ResolveImage, what =>
            {
                GD.PushWarning($"{lapenshardLook.Movie}: the desktop's window opens, the UI packs lack a part of the phone's ({what})");
                lapenshardLook.PhoneBroken = true;
                if (IsInsideTree()) again();
            }));
        else if (native != null)
            m.View.ShowNative(new Native.LapenshardCanvas(native, assets, art, m.View.ResolveImage, what =>
            {
                RefuseBoardArt(lapenshardLook, what);
                if (IsInsideTree()) again();
            }));
        return m;
    }

    PhoneLapenshardWindow PhoneLapenshard => LapenshardOpen && lapenshardMovie.View?.Native is Native.PhoneLapenshardCanvas c ? c.Window : null;

    /// <summary>Shows the window of <paramref name="c"/>; <paramref name="again"/> opens it once more with what it leaves.</summary>
    void ShowLapenshard(LapenshardSystemController c, Action<LapenshardSystemController> again)
    {
        UnloadLapenshard();
        c.Unloaded += () => { if (lapenshard == c) UnloadLapenshard(); };
        lapenshard = c;
        BindBoxAnswers();
        reopenLapenshard = () =>
        {
            if (lapenshard != c || c.IsClosed || lapenshardMovie == null) return;
            var view = lapenshardMovie;
            lapenshardMovie = null;                          // it goes once its pages are the new window's
            again(c);
            c.Close();
            view.Host.Unload();
            view.QueueFree();
        };
        lapenshardMovie = NewLapenshardView(c, () => { if (lapenshard == c) reopenLapenshard?.Invoke(); });
        uiRoot.AddChild(lapenshardMovie);
    }

    void UnloadLapenshard()
    {
        if (lapenshardMovie is not { } m) return;
        lapenshardMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }
}
