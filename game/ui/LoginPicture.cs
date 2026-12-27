using System.Threading.Tasks;
using Godot;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Ui;

/// <summary>
/// The moving picture behind the server list and the login form, read once for both: laid out on a worker, its atlases read there too, and
/// kept until the login screen is gone.
/// </summary>
sealed class LoginPicture
{
    readonly UiAssets assets;
    public readonly string Movie;
    Task<PictureFilm> read;
    UiAssets.AtlasReads reads;
    // the pages stay while one screen gives way to the next
    readonly List<Texture2D> pages = new();

    /// <summary>What the title tells its screen, and in which frame (<see cref="Ms2.Ui.LoginTitleEvents"/>).</summary>
    public List<(int Frame, string Event)> Events { get; private set; } = new();

    LoginPicture(UiAssets assets, string movie)
    {
        (this.assets, Movie) = (assets, movie);
        if (!OptionArt.MovieChosen) Read();
    }

    Task<PictureFilm> Read()
    {
        if (read != null) return read;
        Task.Run(static () => CodeAhead.Compile(typeof(PictureFilmView), typeof(LoginBackdrop), typeof(LoginBackground)));
        return read = Task.Run(() =>
        {
            var film = NativePictures.FilmOf(assets, Movie);
            if (film.Broken != null) return film;
            reads = assets.ReadAtlases(film.Files(), Movie);
            Events = Ms2.Ui.LoginTitleEvents.Find(assets.Movies.Abc(Movie).Select(a => a.Abc), film.TitleClass);
            UiAssets.WaitRead(reads);
            return film;
        });
    }

    static LoginPicture kept;

    /// <summary>The picture, begun now unless it is there already; null without a name.</summary>
    public static LoginPicture Of(UiAssets assets, string movie)
    {
        if (string.IsNullOrEmpty(movie)) return null;
        if (kept != null && kept.Movie == movie && kept.assets.Packs == assets.Packs) return kept;
        LetGo();
        return kept = new LoginPicture(assets, movie);
    }

    /// <summary>A screen that shows it goes: it is let go unless another one that does comes next.</summary>
    public static void KeepForNext(SceneTree tree)
    {
        if (kept != null) tree.Connect(SceneTree.SignalName.SceneChanged, Callable.From(() =>
        {
            if (tree.CurrentScene is not (LoginScene or LauncherScene)) LetGo();
        }), (uint)GodotObject.ConnectFlags.OneShot);
    }

    static void LetGo()
    {
        var gone = kept;
        kept = null;
        if (gone == null) return;
        gone.pages.Clear();
        gone.read?.ContinueWith(_ => UiAssets.DropAtlasReads(gone.reads));
    }

    /// <summary>Whether it can be shown now, without waiting.</summary>
    public bool Ready => OptionArt.MovieChosen || Read().IsCompleted;
    public Task Wait() => OptionArt.MovieChosen ? Task.CompletedTask : Read();

    /// <summary>A new view of it, null when the packs lack a part. Waits when it is not <see cref="Ready"/>. On the main thread.</summary>
    public PictureFilmView View()
    {
        PictureFilm film;
        try { film = Read().GetAwaiter().GetResult(); }
        catch (Exception e) { Refuse(e.Message); return null; }
        if (film.Broken == null)
        {
            var view = new PictureFilmView(film, assets);
            UiAssets.DropAtlasReads(reads);
            reads = null;
            if (film.Broken == null)
            {
                pages.Clear();
                foreach (var f in film.Files()) pages.Add(assets.Atlas(f));
                return view;
            }
            view.Free();
        }
        Refuse(film.Broken);
        return null;
    }

    bool told;
    void Refuse(string what)
    {
        if (!told) GD.PushWarning($"{Movie}: its own clips are shown, the UI packs lack a part of the new way ({what})");
        told = true;
    }
}

/// <summary>That picture on a screen: played by the graphics card, or by the movie's own clips with the option "Original windows" and
/// when the packs lack a part.</summary>
sealed partial class LoginBackdrop : Control
{
    readonly LoginPicture picture;
    readonly PictureFilmView film;
    readonly MovieClipNode movie;
    readonly LoginBackground.Measure size;
    readonly List<(int Frame, string Event)> events;
    int next;
    Action<string, int> tell;

    /// <summary>Whether the movie's clips show it.</summary>
    public bool ByMovie => movie != null;
    /// <summary>The film, null with the movie's clips (checks).</summary>
    internal PictureFilmView Film => film;

    LoginBackdrop(LoginPicture picture, PictureFilmView film, UiAssets assets)
    {
        (this.picture, this.film) = (picture, film);
        Name = "LoginBackdrop";
        MouseFilter = MouseFilterEnum.Ignore;
        events = picture.Events;
        if (film != null) { AddChild(film); return; }
        movie = new UiMovie(assets, picture.Movie).BuildRoot();
        size = LoginBackground.Measured(movie);
        AddChild(movie);
        if (events.Count == 0) events = Ms2.Ui.LoginTitleEvents.Find(assets.Movies.Abc(picture.Movie).Select(a => a.Abc), LoginBackground.Title(movie)?.ClassName);
    }

    /// <summary>The picture as the options want it, not playing yet; null when there is none at all.</summary>
    public static LoginBackdrop Of(LoginPicture picture, UiAssets assets)
    {
        try
        {
            var made = new LoginBackdrop(picture, OptionArt.MovieChosen ? null : picture.View(), assets);
            if (made.events.Count == 0) GD.PushWarning($"login backdrop {picture.Movie}: no title events in its title's frame scripts");
            made.SetProcess(false);
            return made;
        }
        catch (Exception e) { GD.PushWarning($"login backdrop {picture.Movie}: {e.Message}"); return null; }
    }

    public void Fit(Vector2 window)
    {
        if (film != null) LoginBackground.Fit(film, window);
        else LoginBackground.Fit(movie, window, size);
    }

    /// <summary>Plays the opening and what goes on after it; <paramref name="tell"/> gets the title's events and their frames.
    /// <paramref name="settled"/> (shots) puts it on the opening's end, where it stands still.</summary>
    public void Play(bool settled, Action<string, int> tell)
    {
        this.tell = tell;
        if (movie != null)
        {
            LoginBackground.Play(movie, settled);
            SetProcess(events.Count > 0);
            return;
        }
        if (settled) film.Stand(film.Film.Frames - 1);
        else film.Play();
        if (settled) { while (next < events.Count) Tell(); return; }
        // no look at the frame in every frame: the engine's timers bring them
        foreach (var e in events)
            film.CreateTween().TweenCallback(Callable.From(Tell)).SetDelay(e.Frame / film.Film.Fps);
    }

    void Tell()
    {
        if (next < events.Count) tell?.Invoke(events[next].Event, events[next++].Frame);
    }

    // the engine runs every node that has a _Process once it stands in the tree, whatever was said before
    public override void _Ready() { if (movie == null) SetProcess(false); }

    public override void _Process(double delta)
    {
        if (movie == null || tell == null) return;
        int frame = LoginBackground.Title(movie)?.Frame ?? int.MaxValue;
        while (next < events.Count && events[next].Frame <= frame) Tell();
        if (next >= events.Count) SetProcess(false);
    }

    /// <summary>The opening is over; what goes on after it runs or stands.</summary>
    public void Rest(bool runs)
    {
        if (movie != null) LoginBackground.Rest(movie, runs);
        else if (runs) film.Play(film.Film.Frames);
        else film.Stand(film.Film.Frames - 1);
    }

    /// <summary><see cref="LoginBackground.GotoAndPlay"/>; the film is of a movie without other labels, so its title plays on.</summary>
    public bool GotoAndPlay(string label) => movie == null || LoginBackground.GotoAndPlay(movie, label);
}
