using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// The pane of a cut scene film, drawn from <see cref="NativeCutSceneFilm"/>: black over the whole window, the film, and the prompt that
/// leaves it. A film is a movie file of its own: its whole timeline is one clip (<see cref="NoticeFilm"/>), whose pictures are read
/// before it begins and let go with the pane.
/// </summary>
public sealed partial class CutSceneFilmCanvas : NativeWindowCanvas
{
    public const string Movie = "uicutscenemovie";
    const string Prompt = "cutscenemovie_exit";
    /// <summary>From the prompt to the right and the lower edge of the stage.</summary>
    const double PromptRight = 20, PromptBelow = 19.95;
    static readonly StringName NodeName = "CutSceneFilm";
    static readonly NoticeFilm.Rules FilmRules = new() { Cuts = true, CutsShapes = true, Flashes = true };

    readonly NativeCutSceneFilm part;
    readonly Func<NativeWindowArt> filmArt;

    /// <param name="filmArt">The film's own pictures, asked for when the part says that they are there.</param>
    public CutSceneFilmCanvas(NativeCutSceneFilm part, UiAssets assets, NativeWindowArt art, Func<NativeWindowArt> filmArt, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, null, part, assets, art, image, missing)
    {
        (this.part, this.filmArt) = (part, filmArt);
        Name = NodeName;
    }

    /// <summary>The pictures of the pane.</summary>
    public static void Ask(NativePictures pics) => SkipPrompt.Ask(pics, Prompt);

    /// <summary>The pictures of a film, by its own file's name.</summary>
    public static void AskFilm(NativePictures film) => NoticeFilm.Ask(film, NativeArt.Stage, FilmRules);

    DrawLayer ground, picture, corner;
    SkipPrompt skip;
    NativeWindowArt taken;
    NoticeFilm film;

    protected override void Make()
    {
        ground = NewLayer();
        picture = NewLayer();
        corner = NewLayer();
    }

    protected override void Fill()
    {
        bool anew = part.TakeAnew();
        if (anew)
        {
            ground.Clear();
            RenderingServer.CanvasItemAddRect(ground.Id, new Rect2(0, 0, (float)part.Width, (float)part.Height), Colors.Black);
        }
        Light(ground, part.PaneLight);
        FillFilm(anew);
        FillPrompt(anew);
        part.Drawn();
    }

    protected override bool GrowsByWrapping(PictureText t) => t.Style.Wrap;

    static void Light(DrawLayer l, double light) => RenderingServer.CanvasItemSetModulate(l.Id, new Color(1, 1, 1, (float)light));

    void FillFilm(bool anew)
    {
        if (part.FilmFrames == 0) return;
        bool first = film == null;
        if (first)
        {
            if (filmArt() is not { } art) return;
            taken = art;
            art.Opened();
            film = new NoticeFilm(this, art.Pictures, picture, NativeArt.Stage, FilmRules);
        }
        if (first || anew)
        {
            var (x, y, scale) = part.Place;
            Put(picture, new Transform2D(new Vector2((float)scale, 0), new Vector2(0, (float)scale), new Vector2((float)x, (float)y)));
            film.Renew();
        }
        Light(picture, part.FilmLight);
        film.Show(part.Frame);
        // a text of a film is the name of its line, and a line is read with its marks (FontTranslator::Translate, SetResultHtml)
        if (first || anew) foreach (var w in film.Texts) w.Say(assets.Str(w.Field.Initial));
        text.Zoom = (float)part.Place.Scale;       // the letters are read as large as the film is drawn
        film.Write(write ??= (w, _) => DrawRich(w.Layer, Roomy(w.Field), w.Text == w.Field.Initial ? Plain(w.Text) : w.Text, Vector2.Zero));
        text.Zoom = 1;
        if (first) taken.Drawn();
    }
    Action<NoticeFilm.Words, Color?> write;

    void FillPrompt(bool anew)
    {
        if (!part.PromptOn) return;
        Light(corner, part.PaneLight);
        skip ??= new SkipPrompt(this, prompt = NewLayer(corner), Prompt, roomy: true);
        if (!skip.Show(part.PromptFrame, assets.Str(part.Key), assets.Str(part.Label), part.KeyShown, anew)) return;
        double size = part.PhoneRoom == null ? 1 : part.PhoneSize;
        (PromptPlate, part.PromptBox) = skip.Stand(part.Width - PromptRight, Math.Floor(part.Height) - PromptBelow, part.Height, part.PhoneRoom, size);
        PromptLetters = (float)size * skip.Letters;
    }
    DrawLayer prompt;

    protected override string Lacks => pics.Broken ?? taken?.Pictures.Broken;

    protected override void Freed()
    {
        taken?.Closed();
        (taken, film) = (null, null);
    }

    // ---- for the checks

    /// <summary>The prompt as it stands on the stage, and the height of its smallest letters.</summary>
    internal Rect2 PromptPlate { get; private set; }
    internal float PromptLetters { get; private set; }
}
