using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The film of the character creation drawn natively: the dark stage, the frame of <see cref="GuideMovieWindow"/> and the film in it.</summary>
public sealed partial class GuideMovieCanvas : PlacedCanvas
{
    public const string Movie = "uiguidemoviedialog";
    const string Dialog = "UIGuideMovieDialog_popup", Dark = "UIGuideMovieDialog_bg_black", Title = "m_title";
    static readonly StringName NodeName = "GuideMovieCanvas";
    /// <summary>The frame of the window and its title, without the way out, the film and the film's words.</summary>
    static readonly Func<string, string, bool> frame = static (n, _) => n is null or Title;

    readonly GuideMovieWindow win;
    readonly WindowFilm film;

    public GuideMovieCanvas(GuideMovieWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        Name = NodeName;
        win = host.Window;
        film = new WindowFilm(this, assets.Packs, win.View.Say);
    }

    static NativePicture Shade(NativePictures p) => p.Get(Dark, p.State(Dark, "show").End);
    static NativePicture Ground(NativePictures p) => p.Part(Dialog, "frame", frame, 0, Transform2D.Identity);

    /// <summary>The caption's field over the film.</summary>
    static NativePicture Caption(NativePictures p) => p.Part(Dialog, "caption", static (n, _) => n == "m_subtitle", 0, Transform2D.Identity);

    public static void Ask(NativePictures p)
    {
        Shade(p);
        Ground(p);
        Caption(p);
        Rests(p, Exit);
    }

    /// <summary>The film's player, null before it plays (checks).</summary>
    internal VideoPlayerNode Film => film.Player;

    protected override bool HasLight => false;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        // the dark is made for a stage of 1920 x 1080 and here covers any
        var wide = new Vector2((float)(win.Width / GuideMovieWindow.StageWidth), (float)(win.Height / GuideMovieWindow.StageHeight));
        RenderingServer.CanvasItemAddSetTransform(back.Id, Transform2D.Identity.Scaled(wide));
        DrawPicture(back, Shade(pics), Vector2.Zero);
        RenderingServer.CanvasItemAddSetTransform(back.Id, Transform2D.Identity);
        var (x, y) = win.Corner;
        var ground = Ground(pics);
        DrawPicture(back, ground, At(x, y));
        DrawText(back, Named(ground, Title), assets.Str("$s_guidemovie_title"), At(x, y), middle: true);
        film.Show(back, Box(x + GuideMovieWindow.FilmX, y + GuideMovieWindow.FilmY, GuideMovieWindow.FilmWidth, GuideMovieWindow.FilmHeight), win.View.Film);
        // the field has the height of one line: a caption that needs more, by its language or the text size, is drawn smaller
        if (win.View.Words(assets.Str) is { Length: > 0 } words) DrawRich(front, Named(Caption(pics), "m_subtitle"), Plain(words), At(x, y), shrinks: true);
    }

    protected override Face? FaceOf(in Place p) => (GuideMovieSpot)p.Part == GuideMovieSpot.Close ? new(Exit) : null;
}
