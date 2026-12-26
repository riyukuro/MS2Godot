using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>The notice buttons drawn natively (<see cref="Native.HighlightCanvas"/>) in place of their movie, and when the movie is
/// shown instead: with the option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    Native.NativeWindowArt highlightArt;
    Task<Native.NativeWindowArt> highlightArtStarted;
    bool highlightArtBroken;

    /// <summary>A part of the display, on the screen with the first frame: its pictures are flattened on a worker while the rest is made.</summary>
    void PrepareHighlightArt()
    {
        if (Settings.OriginalInventory || highlightArtBroken || highlightArt != null || assets == null) return;
        highlightArtStarted ??= Native.NativeWindowArt.StartPart(assets, Native.HighlightCanvas.Movie, Native.HighlightCanvas.Ask);
    }

    bool HighlightArtReady()
    {
        if (Settings.OriginalInventory || highlightArtBroken) return false;
        try { highlightArt ??= Native.NativeWindowArt.Finish(highlightArtStarted, assets, Native.HighlightCanvas.Movie, Native.HighlightCanvas.Ask); }
        catch (Exception e) { RefuseHighlightArt(e.Message); }
        highlightArtStarted = null;
        if (highlightArt?.Pictures.Broken is { } what) RefuseHighlightArt(what);
        return !highlightArtBroken;
    }

    void RefuseHighlightArt(string what)
    {
        GD.PushWarning($"notice buttons: the original ones are shown, the UI packs lack a part of the new ones ({what})");
        highlightArt?.EndReads();
        highlightArt = null;
        highlightArtBroken = true;
    }

    void HighlightPartMissing(string what)
    {
        RefuseHighlightArt(what);
        if (IsInsideTree()) ShowHighlightMenu();
    }

    MovieDialog NewHighlightView(HighlightGameMenuController c)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (!HighlightArtReady())
        {
            c.Native = null;
            return new MovieDialog(assets, c, hudModel, window);
        }
        var native = new HighlightBarHost(c);
        var m = new MovieDialog(assets, c, hudModel, window, native: native);
        m.View.ShowNative(new Native.HighlightCanvas(native, assets, highlightArt, m.View.ResolveImage, HighlightPartMissing));
        return m;
    }

    /// <summary>The cast bar over the health globe with a gap, stage units.</summary>
    const double HighlightCastRoom = 40;

    /// <summary>Under the touch controls a notice button is as large as the smallest touch button, whatever the interface's size; the
    /// client's is about 2 mm on a phone. The cast bar has its place under the row.</summary>
    void SizeHighlightMenu()
    {
        if (highlightMenu?.Native is not HighlightBarHost row || !IsInstanceValid(highlightMenuMovie) || highlightMenuMovie.View is not { } view) return;
        float unit = touchPlaced ? Mathf.Abs(view.GetGlobalTransformWithCanvas().Scale.X) : 0f;
        row.SizeFor(unit > 0f ? TouchLayout.MinOtherMm * touchLayout.PxPerMm / unit : 0, unit > 0f ? HighlightCastRoom : 0);
    }

    /// <summary>Where the notice buttons are, in the window's pixels; empty without one, and for the movie's own ones.</summary>
    Rect2 NoticeButtonsBox
    {
        get
        {
            if (highlightMenu?.Native is not HighlightBarHost { Bar: { Count: > 0 } bar } || !IsInstanceValid(highlightMenuMovie)
                || highlightMenuMovie.View is not { } view || highlightMenuMovie.Host.Entity is not Ms2.Avm2.Flash.AsDisplayObject row) return default;
            var (at, panel) = (view.GetGlobalTransformWithCanvas(), bar.Panel);
            var (x, y) = row.LocalToGlobal(panel.X, panel.Y);
            var (right, foot) = row.LocalToGlobal(panel.X + panel.W, panel.Y + panel.H);
            var from = at * new Vector2((float)x, (float)y);
            return new Rect2(from, at * new Vector2((float)right, (float)foot) - from);
        }
    }

    /// <summary>Gives the buttons to the canvas or back to the movie, by the option.</summary>
    void ShowHighlightMenu()
    {
        if (highlightMenu == null || !IsInstanceValid(highlightMenuMovie) || HighlightArtReady() == (highlightMenu.Native != null)) return;
        highlightMenuMovie = highlightMenuMovie.ReplacedBy(() => NewHighlightView(highlightMenu));
    }
}
