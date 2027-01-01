namespace Ms2.Ui.Hud;

/// <summary>
/// The clock of a talk's gamble box: it fades in, stands until the server's answer opens it, and then one after another brings in what
/// came out. The dialog keeps it, so a window that is drawn anew in its other form goes on where it was. The frames were measured on the
/// running movie.
/// </summary>
public sealed class GambleFilm
{
    public const int Fps = 60;
    /// <summary>The window's clip runs to where the client's movie would fade out, which nothing ever asks for.</summary>
    public const int BodyLast = 129;
    public const int BoxLast = 149;
    /// <summary>The box's frame at which what came out appears; so many frames after the answer.</summary>
    public const int ResultAt = 99;
    /// <summary>What the opening box asks for, and the box's frame at which it does.</summary>
    public const string Sound = "Gamble_BoxOpen";
    public const int SoundAt = 58;
    /// <summary>An item runs through so many frames, the next one begins so many later.</summary>
    public const int ItemFrames = 90, ItemStep = 15;
    const int Last = ResultAt + (GambleDialogController.MaxResults - 1) * ItemStep + ItemFrames - 1;

    double part;
    int since;      // frames since the answer, 0 while the box is closed

    /// <summary>What came out appears: once for each time the box opens.</summary>
    public Action Shown = static () => { };

    /// <summary>The frame of the whole window's clip.</summary>
    public int Body { get; private set; }
    /// <summary>The frame of the box.</summary>
    public int Box => Math.Min(since, BoxLast);
    /// <summary>Frames since what came out appeared, -1 before.</summary>
    public int Since => since - ResultAt;
    public bool Opened => since > 0;
    public bool ShowsResult => since >= ResultAt;
    /// <summary>All its frames so far: what goes round for ever goes by it.</summary>
    public int Ran { get; private set; }
    /// <summary>Something still moves that ends by itself.</summary>
    public bool Counts => Body < BodyLast || since > 0 && since < Last;

    /// <summary>The frame of an item, -1 before its turn.</summary>
    public int ItemAt(int index) => Since < index * ItemStep ? -1 : Math.Min(Since - index * ItemStep, ItemFrames - 1);

    /// <summary>How often the box opened so far.</summary>
    public int Times { get; private set; }

    /// <summary>The answer came: the box opens, from its beginning also when it is open already.</summary>
    public void Open() => (since, Times) = (1, Times + 1);

    /// <summary>Everything stands as it does at the end.</summary>
    public void Finish()
    {
        Body = BodyLast;
        if (since > 0) since = Last;
    }

    /// <summary>Whether a frame passed.</summary>
    public bool Advance(double dt)
    {
        part += Math.Max(0, dt) * Fps;
        int steps = (int)part;
        if (steps == 0) return false;
        part -= steps;
        for (; steps > 0; steps--)
        {
            Ran++;
            if (Body < BodyLast) Body++;
            if (since is 0 or Last) continue;
            since++;
            if (since == SoundAt) UiSound.Play(Sound);
            else if (since == ResultAt) Shown();
        }
        return true;
    }
}
