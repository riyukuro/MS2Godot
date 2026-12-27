namespace Ms2.Ui.Hud;

/// <summary>The film of the character creation: which one plays, and the way out, taken once.</summary>
public sealed class GuideMovieView : WindowView
{
    public const string CloseCall = "onCloseDialog";
    public Action Moved = static () => { };
    /// <summary>The film's path in the archive, "" for none.</summary>
    public string Film { get; private set; } = "";
    /// <summary>The key of the film's caption now, "" for none.</summary>
    public string Caption { get; private set; } = "";
    /// <summary>Another caption shows: the film itself stands as it does.</summary>
    public Action Captioned = static () => { };
    /// <summary>The stage at the window's own scale.</summary>
    public (double Width, double Height) Stage { get; private set; } = (GuideMovieWindow.StageWidth, GuideMovieWindow.StageHeight);
    bool gone;

    public void Play(string film)
    {
        if (Film == film) return;
        Film = film;
        Moved();
    }

    public void Say(string caption)
    {
        caption ??= "";
        if (Caption == caption) return;
        Caption = caption;
        Captioned();
    }

    /// <summary>The caption in the player's language. A data set may lack a caption's text: then nothing shows, not its key.</summary>
    public string Words(Func<string, string> translate) => Caption.Length > 0 && translate(Caption) is { } s && s != Caption ? s : "";

    public void SetStage(double width, double height)
    {
        if (Stage == (width, height)) return;
        Stage = (width, height);
        Moved();
    }

    public void Leave()
    {
        if (gone) return;
        gone = true;
        Tell(CloseCall);
    }
}
