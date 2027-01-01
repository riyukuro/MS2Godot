using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>The ways a cut scene film ends, over the HUD (res://tests/cut_scene_film_end.tscn, with game data): left before its pictures are
/// read, its atlases named by another part, the HUD freed while it loads, a second film right behind, left at its first frame and twice.
/// Nothing may be left of the film, no picture or sound begins once it is left, and the HUD comes back. <c>--film X</c>: the film, one with
/// more atlases than are read ahead at a time.</summary>
public partial class CutSceneFilmEndCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new CutSceneFilmEndDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class CutSceneFilmEndDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly List<string> fails = new();
    static readonly string Film = MailWindowCheck.Arg("--film") ?? "KatvanIntroMovie";
    HudScene hud;
    CutSceneMovie movie;
    List<string> files = new(), second = new();

    void Check(bool ok, string what) { if (ok) return; fails.Add(what); GD.Print("cut scene film end FAIL: " + what); }
    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    async Task<bool> Until(Func<bool> reached, double seconds = 20)
    {
        for (double end = Time.GetTicksMsec() + seconds * 1000; !reached() && Time.GetTicksMsec() < end;) await Frame();
        return reached();
    }
    T Field<T>(string name) => (T)typeof(HudScene).GetField(name, Private).GetValue(hud);
    UiAssets Assets => Field<UiAssets>("assets");
    CutSceneMovieController Pane => Field<CutSceneMovieController>("cutSceneSwfPane");
    bool Gone => hud.CutSceneSwfPaneScripted().StartsWith("no pane");

    public override void _Ready() => _ = Guarded();

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { Check(false, e.ToString()); }
        GD.Print("cut scene film end: " + (fails.Count == 0 ? "OK" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    async Task HudUp()
    {
        await Until(() => GetTree().CurrentScene is HudScene && Ms2Godot.Field.LoadComplete, 240);
        hud = (HudScene)GetTree().CurrentScene;
        Check(await Until(() => (NativeWindowArt)typeof(HudScene).GetMethod("CutSceneFilmPaneArt", Private).Invoke(hud, null) != null, 60), "the pane's pictures are made");
        movie = hud.OfflineCutSceneMovie = new CutSceneMovie(static _ => { }) { Layers = MovieLayerHost.Layers };
    }

    void Begin(string film = null) { MovieLayerHost.Layers.EnterCutScene(); movie.Start((film ?? Film) + ".swf", 1); }

    /// <summary>The film was left: its pane goes, nothing of it is held, the HUD's layers show.</summary>
    async Task Over(string of)
    {
        Check(await Until(() => Gone), $"{of}: the pane goes ({hud.CutSceneSwfPaneScripted()})");
        MovieLayerHost.Layers.LeaveCutScene();
        await Frame();
        Check(!hud.CutSceneSwfSoundPlaying, $"{of}: no sound is left");
        Check(Field<NativeWindowArt>("cutSceneFilmArt") == null && Field<Task<NativeWindowArt>>("cutSceneFilmArtStarted") == null, $"{of}: the film's pictures are let go");
        Check(MovieLayerHost.Layers.IsVisible(Ms2.Ui.CommonDepth.GuideEvent), $"{of}: the HUD's layers show again");
        Check(await Until(() => Named == 0, 5), $"{of}: {Named} of the film's atlases stay named");
    }

    int Named => files.Concat(second).Count(Assets.AtlasNamed);

    /// <summary>No atlas of the film is held any more: the next one reads them all.</summary>
    async Task Cold()
    {
        Check(await Until(() =>
        {
            Assets.LetGoRecent();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return !files.Any(f => Assets.AtlasThere(f, out _));
        }), "the film's atlases are let go");
    }

    static async Task<List<string>> FilesOf(UiAssets assets, string film) => (await NativeWindowArt.StartPart(assets, film, CutSceneFilmCanvas.AskFilm)).Files.ToList();

    async Task Run()
    {
        bool original = Settings.OriginalInventory;
        if (original) { Check(false, "the original windows are chosen in this profile"); return; }
        await HudUp();
        (files, second) = (await FilesOf(Assets, Film), await FilesOf(Assets, "DestinyofMika"));
        GD.Print($"cut scene film end: {Film} has {files.Count} atlases");
        Check(files.Count > UiAssets.AtlasesWaiting, $"{Film} has more atlases than are read ahead at a time");

        // left before its pictures are read
        Begin();
        await Until(() => Pane != null);
        var part = Pane.Native;
        Check(part != null, "the engine draws the film");
        var art = Field<Task<NativeWindowArt>>("cutSceneFilmArtStarted");
        movie.StopIfCutScene(1);
        bool began = false, heard = false, waits = false;
        while (!Gone)
        {
            await Frame();
            if (Pane is { Hiding: true })
            {
                began |= part.FilmFrames > 0;
                heard |= hud.CutSceneSwfSoundPlaying;
                waits |= Field<AudioStreamPlayer>("cutSceneSwfSound") != null;
            }
        }
        Check(art is { IsCompleted: true }, "left early: its pictures were flattened while it faded (else this shows nothing)");
        Check(!began, "left early: the film does not begin while it fades out");
        Check(!heard && !waits, $"left early: no sound begins (made {waits}, heard {heard})");
        Check(Field<string>("cutSceneFilmRefused") == null, "left early: the film is not refused");
        await Over("left early");

        // left at the first frame, twice
        Begin();
        Check(await Until(() => hud.CutSceneSwfFrame() >= 0), "the film begins");
        movie.StopIfCutScene(1);
        movie.StopIfCutScene(1);
        await Over("left at the first frame");

        // the server's next film while the first one runs, and while it fades
        foreach (bool fading in new[] { false, true })
        {
            Begin();
            Check(await Until(() => hud.CutSceneSwfFrame() >= 5), "the film runs");
            if (fading) { movie.StopIfCutScene(1); await Frame(); await Frame(); Check(Pane is { Hiding: true }, "the first film fades"); }
            Begin("DestinyofMika");
            await Frame(); await Frame();
            Check(await Until(() => hud.CutSceneSwfFrame() >= 5), $"the second film runs (the first one {(fading ? "fades" : "runs")})");
            Check(Field<string>("cutSceneSwfPath") == "DestinyofMika.swf", "the pane has the second film");
            movie.StopIfCutScene(1);
            await Over("the second film");
        }

        // the window's size changes while it runs
        Begin();
        await Until(() => hud.CutSceneSwfFrame() >= 5);
        foreach (var size in new[] { new Vector2I(1720, 720), new Vector2I(1024, 768), new Vector2I(1280, 720) })
        {
            GetTree().Root.Size = size;
            for (int i = 0; i < 10; i++) await Frame();
            var canvas = Find<CutSceneFilmCanvas>(hud);
            var stage = canvas.GetGlobalTransformWithCanvas() * new Rect2(0, 0, (float)Pane.Native.Width, (float)Pane.Native.Height);
            Check(stage.Grow(1).Encloses(GetTree().Root.GetVisibleRect()), $"the ground {stage} covers a window of {size}");
        }
        movie.StopIfCutScene(1);
        await Over("the size changed");

        // its atlases were named by another part that takes none of them, the last ones first
        await Cold();
        var other = Assets.ReadAtlases(Enumerable.Reverse(files).ToList(), "other");
        Check(other != null, "the other part reads the atlases");
        Begin();
        Check(await Until(() => hud.CutSceneSwfFrame() >= 0), $"another part named its atlases: the film begins ({hud.CutSceneSwfPaneScripted()})");
        movie.StopIfCutScene(1);
        UiAssets.DropAtlasReads(other);
        await Over("another part's atlases");

        // the HUD goes while the film loads: a lost connection
        await Cold();
        Begin();
        await Until(() => Field<Task<NativeWindowArt>>("cutSceneFilmArtStarted") is { IsCompleted: true });
        await Frame();
        var assets = Assets;
        Check(files.Any(assets.AtlasNamed), "the film was reading its atlases (else this shows nothing)");
        GetTree().ChangeSceneToFile("res://ui/hud.tscn");
        var old = hud;
        Check(await Until(() => !IsInstanceValid(old), 60), "the HUD is freed");
        Check(await Until(() => !files.Any(assets.AtlasNamed), 5), $"the HUD went: {files.Count(assets.AtlasNamed)} of the film's atlases stay named");
        Check(movie.ExitButtonVisible == null, "the HUD went: the state no longer asks its pane");
        MovieLayerHost.Layers.LeaveCutScene();
        await HudUp();
        Begin();
        Check(await Until(() => hud.CutSceneSwfFrame() >= 5), "the next login's film runs");
        movie.StopIfCutScene(1);
        await Over("the next login's film");
    }

    static T Find<T>(Node of) where T : Node
    {
        if (of is T c) return c;
        for (int i = 0; i < of.GetChildCount(); i++) if (Find<T>(of.GetChild(i)) is { } found) return found;
        return null;
    }
}
