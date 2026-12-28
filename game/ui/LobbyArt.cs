using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>What a dialog before the field is drawn with: the engine's window, the phone's page, or the client's movie.</summary>
enum LobbyForm { Movie, Window, Phone }

/// <summary>A dialog of the character list or the creation that the engine can draw.</summary>
/// <param name="Movie">The client's movie, whose pictures the window takes.</param>
/// <param name="PhoneWidth">The width the phone's page needs at the reference height.</param>
sealed record LobbyLook(string Movie, Action<NativePictures> Ask, int PhoneWidth,
    Func<UiController, LobbyDraw, NativeWindowHost> Window, Func<UiController, PhoneKit, (PhoneWindowHost Host, PhoneWindow Page)> Phone);

/// <summary>What the canvas of a window is made with, and where it puts itself (<see cref="Show"/>).</summary>
sealed class LobbyDraw
{
    public Func<Func<string, Texture2D>, Action<string>, INativeContent> Show;
    public UiAssets Assets;
    public NativeWindowArt Art;
}

/// <summary>
/// The pictures of the dialogs before the field, kept from one scene of the lobby to the next: every pick of a character loads the scene
/// again, and its list must stand in the first frame. The field lets go of them (<see cref="Release"/>). Main thread.
/// </summary>
static class LobbyArt
{
    sealed class Entry
    {
        public NativeWindowArt Art;
        public Task<NativeWindowArt> Started;
        public bool Broken;
    }

    static UiAssets source;
    static readonly Dictionary<string, Entry> entries = new();
    static bool phoneBroken;

    static LobbyLook[] Lobby => [CharacterListScene.WindowLook, CharacterListScene.NoticeLook, Create.CharacterCreateScene.JobLook, Create.CharacterCreateScene.LookPage, Create.CharacterCreateScene.GuideLook];

    /// <summary>The one art of the lobby's scenes for these packs and the language in use.</summary>
    public static UiAssets Assets(PackSet packs)
    {
        if (source != null && source.Packs == packs && source.Language == GameOptions.StringLanguage) return source;
        Release();
        return source = new UiAssets(packs);
    }

    /// <summary>Whether these are the pictures of the scenes between the login and the field.</summary>
    public static bool Has(UiAssets assets) => assets != null && assets == source;

    static LobbyForm Chosen(Window window) => OptionArt.MovieChosen ? LobbyForm.Movie : !phoneBroken && PhoneUi.Chosen(window) ? LobbyForm.Phone : LobbyForm.Window;

    /// <summary>Lays the pictures of the list and the creation out on workers, while the login screen or the list is up.</summary>
    public static void Prepare(PackSet packs, Window window)
    {
        var form = Chosen(window);
        if (form == LobbyForm.Movie || packs == null) return;
        var assets = Assets(packs);
        assets.ReadTextFonts();
        foreach (var look in Lobby)
        {
            if (form == LobbyForm.Phone) { PhoneUi.Start(assets, window, look.PhoneWidth); continue; }
            var e = EntryOf(look.Movie);
            if (e.Art == null && e.Started == null && !e.Broken) e.Started = NativeWindowArt.StartPage(assets, look.Movie, look.Ask);
        }
    }

    static Entry EntryOf(string movie) => entries.TryGetValue(movie, out var e) ? e : entries[movie] = new Entry();

    /// <summary>Null when the movie is to open.</summary>
    static NativeWindowArt Finish(LobbyLook look)
    {
        var e = EntryOf(look.Movie);
        if (e.Broken) return null;
        if (e.Art != null) return e.Art;
        try
        {
            e.Art = NativeWindowArt.Finish(e.Started ?? NativeWindowArt.StartPage(source, look.Movie, look.Ask), source, look.Movie, look.Ask);
            e.Art.Opened();         // its atlases stay from scene to scene, until Release
        }
        catch (Exception x) { Refuse(look.Movie, x.Message); return null; }
        e.Started = null;
        if (e.Art.Pictures.Broken is { } what) Refuse(look.Movie, what);
        return e.Art;
    }

    static void Refuse(string movie, string what)
    {
        GD.PushWarning($"{movie}: the original window opens, the UI packs lack a part of the new one ({what})");
        var e = EntryOf(movie);
        Close(e);
        e.Broken = true;
    }

    static void Close(Entry e)
    {
        if (e.Art is { } art) art.Closed();
        else e.Started?.ContinueWith(static t =>
        {
            if (!t.IsCompletedSuccessfully) { _ = t.Exception; return; }
            lock (EngineCalls.Gate) if (!EngineCalls.Closed) t.Result.EndReads();      // its atlases read ahead are let go
        }, TaskScheduler.Default);
        (e.Art, e.Started) = (null, null);
    }

    /// <summary>The field is entered, or the packs or the language are others.</summary>
    public static void Release()
    {
        foreach (var e in entries.Values) Close(e);
        entries.Clear();
        source?.ReleaseKeptAtlases();
        source = null;
        phoneBroken = false;
    }

    // ---- a dialog on the screen

    /// <summary>The dialog of <paramref name="controller"/> as the player's options and screen want it.</summary>
    /// <param name="again">Makes the open dialog anew: a picture turned out to be missing when it was drawn.</param>
    public static MovieDialog Open(LobbyLook look, UiAssets assets, UiController controller, UiModel model, Vector2 size, Window window, Action again)
    {
        bool ours = assets == source;
        var form = ours ? Chosen(window) : LobbyForm.Movie;
        if (form == LobbyForm.Phone)
        {
            if (PhoneUi.For(assets, window, look.PhoneWidth) is { } set) return OpenPhone(look, set, assets, controller, model, size, again);
            form = LobbyForm.Window;
        }
        if (form == LobbyForm.Window && Finish(look) is { } art)
        {
            var draw = new LobbyDraw { Assets = assets, Art = art };
            var host = look.Window(controller, draw);
            var m = new MovieDialog(assets, controller, model, size, native: host);
            m.View?.ShowNative(draw.Show(m.View.ResolveImage, what => { Refuse(look.Movie, what); Again(again); }));
            return m;
        }
        if (!UiCode.Load(Settings.DataDir)) GD.PushWarning($"UI code is not built for this data: {look.Movie} runs interpreted");
        return new MovieDialog(assets, controller, model, size);
    }

    static MovieDialog OpenPhone(LobbyLook look, PhoneSet set, UiAssets assets, UiController controller, UiModel model, Vector2 size, Action again)
    {
        var (host, page) = look.Phone(controller, set.Kit());
        var m = new MovieDialog(assets, controller, model, size, native: host);
        m.View?.ShowNative(new PhonePageCanvas(look.Movie, host, page, assets, set, m.View.ResolveImage, what =>
        {
            GD.PushWarning($"{look.Movie}: the desktop's window opens, the phone's lacks {what}");
            phoneBroken = true;
            Again(again);
        }));
        return m;
    }

    static void Again(Action again) { if (again != null) Callable.From(again).CallDeferred(); }

    /// <summary>Whether the open dialog is another one than the options and the screen ask for now.</summary>
    public static bool Outdated(MovieDialog open, LobbyLook look, Window window)
    {
        if (open?.View == null) return false;
        var page = (open.View.Native as PhonePageCanvas)?.Page;
        var now = page != null ? LobbyForm.Phone : open.View.Native != null ? LobbyForm.Window : LobbyForm.Movie;
        var want = Chosen(window);
        if (want == LobbyForm.Window && EntryOf(look.Movie).Broken) want = LobbyForm.Movie;
        return now != want || page != null && !PhoneUi.MetricsFor(window, look.PhoneWidth).Same(page.M);
    }
}
