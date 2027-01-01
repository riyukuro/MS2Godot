using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>The pane of a cut scene film without its movie (<see cref="NativeCutSceneFilm"/>). The pane's own pictures are made with the
/// others of the HUD; those of a film when it is asked for, on a worker, and it begins with the frame they are read in. A film that
/// lacks a part, and every usm, is shown by the movie.</summary>
public partial class HudScene
{
    Native.NativeWindowArt cutSceneFilmPaneArt, cutSceneFilmArt;
    Task<Native.NativeWindowArt> cutSceneFilmPaneArtStarted, cutSceneFilmArtStarted;
    bool cutSceneFilmPaneArtBroken;
    string cutSceneFilmRefused;         // the film whose own pictures lack a part
    ((int, int, int, int, int) Layout, int Text, double Width, double Height, bool Phone) cutSceneFilmScreen;

    void PrepareCutSceneFilmArt()
    {
        if (!Settings.OriginalInventory && cutSceneFilmPaneArt == null && cutSceneFilmPaneArtStarted == null && !cutSceneFilmPaneArtBroken)
            cutSceneFilmPaneArtStarted = Native.NativeWindowArt.Start(assets, Native.CutSceneFilmCanvas.Movie, Native.CutSceneFilmCanvas.Ask);
    }

    Native.NativeWindowArt CutSceneFilmPaneArt() =>
        PartArt(ref cutSceneFilmPaneArt, ref cutSceneFilmPaneArtStarted, ref cutSceneFilmPaneArtBroken, Native.CutSceneFilmCanvas.Movie, Native.CutSceneFilmCanvas.Ask, "cut scene film");

    static string CutSceneFilmName(string path) => System.IO.Path.GetFileNameWithoutExtension(path);

    bool CutSceneFilmIsOurs(string path) => !CutSceneMovie.IsUsm(path) && path != cutSceneFilmRefused && CutSceneFilmPaneArt() != null;

    /// <summary>The dialog of the pane: without a movie, or the movie.</summary>
    MovieDialog NewCutSceneSwf(CutSceneMovieController c, string path)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        LetGoCutSceneFilm();
        if (!CutSceneFilmIsOurs(path)) return new MovieDialog(assets, c, hudModel, window);
        var dialog = new MovieDialog(assets, c, hudModel, window, native: NativeCutSceneFilm.NewHost(c));
        if (c.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.CutSceneFilmCanvas(part, assets, cutSceneFilmPaneArt, () => cutSceneFilmArt, dialog.View.ResolveImage, what => RefuseCutSceneFilm(path, what)));
        cutSceneFilmScreen = default;
        // a film that is not shipped leaves the pane black until it is left, as the movie does
        string film = CutSceneFilmName(path);
        if (assets.Packs.FindByFileName("Resource/Gfx", film + ".gfx") != null)
            cutSceneFilmArtStarted = Native.NativeWindowArt.StartPart(assets, film, Native.CutSceneFilmCanvas.AskFilm);
        return dialog;
    }

    void RefuseCutSceneFilm(string path, string what)
    {
        if (cutSceneFilmPaneArt?.Pictures.Broken != null) RefusePart(ref cutSceneFilmPaneArt, ref cutSceneFilmPaneArtBroken, "cut scene film", what);
        else
        {
            GD.PushWarning($"cut scene film {path}: the original one is shown, it lacks a part ({what})");
            cutSceneFilmRefused = path;
        }
        if (IsInsideTree()) ShowCutSceneFilm();
    }

    /// <summary>The option was switched, or the pictures are missing: the film goes on in the other form.</summary>
    void ShowCutSceneFilm()
    {
        if (cutSceneSwfMovie == null || cutSceneSwfPane is not { Hiding: false } c || cutSceneSwfPath is not { } path || !IsInstanceValid(cutSceneSwfMovie)) return;
        if (CutSceneFilmIsOurs(path) == (c.PartHost != null)) return;
        cutSceneSwfMovie = cutSceneSwfMovie.ReplacedBy(() => NewCutSceneSwf(c, path));
    }

    /// <summary>Per frame, before the film's step: its pictures when they are read; on a phone the prompt keeps clear of the cut-out, and a
    /// finger meets it.</summary>
    void TickNativeCutSceneFilm()
    {
        if (cutSceneSwfPane?.Native is not { } part || cutSceneSwfMovie is not { View: not null } m) return;
        // a film that was left before its pictures were read does not begin any more
        if (!cutSceneSwfPane.Hiding && cutSceneFilmArtStarted is { } made && Native.NativeWindowArt.AtlasesTaken(made, assets)) TakeCutSceneFilm(part, made);
        bool phone = PhoneHelps;
        var screen = (phone ? PhoneUi.ScreenOf(GetWindow()).Layout : default, Settings.TextSize, part.Width, part.Height, phone);
        if (!screen.Equals(cutSceneFilmScreen))
        {
            cutSceneFilmScreen = screen;
            if (!phone) part.SetPhone(null, 1);
            else
            {
                var metrics = PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth);
                double unit = Math.Abs(m.View.GetGlobalTransformWithCanvas().Scale.X);
                double larger = unit <= 0 ? 1 : Math.Max(LettersOverLeast * metrics.Least / (NativeCutSceneFilm.PromptLetter * unit), metrics.Tap / (NativeCutSceneFilm.PromptPress * unit));
                part.SetPhone(SafeRoomOf(m), Math.Max(1, Math.Ceiling(larger * 20) / 20));
            }
        }
        part.ShowKey(!phone || !Ms2.Formats.World.TouchWords.On);
    }

    void TakeCutSceneFilm(NativeCutSceneFilm part, Task<Native.NativeWindowArt> made)
    {
        cutSceneFilmArtStarted = null;
        string what;
        try
        {
            cutSceneFilmArt = Native.NativeWindowArt.Finish(made, assets, CutSceneFilmName(cutSceneSwfPath), Native.CutSceneFilmCanvas.AskFilm);
            what = cutSceneFilmArt.Pictures.Broken;
        }
        catch (Exception e) { what = e.Message; }
        if (what != null) { RefuseCutSceneFilm(cutSceneSwfPath, what); return; }
        if (cutSceneSwfPane.SwfFrameRate <= 0) cutSceneSwfPane.SwfFrameRate = cutSceneFilmArt.Pictures.Rate;
        part.FilmReady(cutSceneFilmArt.Pictures.Timeline(Native.NativeArt.Stage).Frames);
    }

    /// <summary>The pictures of the film go: what its canvas took, it lets go itself.</summary>
    void LetGoCutSceneFilm()
    {
        cutSceneFilmArtStarted?.ContinueWith(static t =>
        {
            if (!t.IsCompletedSuccessfully) { _ = t.Exception; return; }
            lock (EngineCalls.Gate) if (!EngineCalls.Closed) t.Result.EndReads();      // its atlases read ahead are let go
        }, TaskScheduler.Default);
        cutSceneFilmArtStarted = null;
        cutSceneFilmArt?.EndReads();
        cutSceneFilmArt = null;
    }
}
