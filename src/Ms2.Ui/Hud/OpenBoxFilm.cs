namespace Ms2.Ui.Hud;

/// <summary>Where the opening of a box is.</summary>
public enum OpenBoxStage
{
    /// <summary>The box stands there.</summary>
    Rest,
    /// <summary>It opens; nothing is sent yet.</summary>
    Opening,
    /// <summary>The use of the box went out, its answer has not come.</summary>
    Waiting,
    /// <summary>What came out shows.</summary>
    Shown,
}

/// <summary>
/// The clock of a box that opens before the player's eyes, as the movies play it: a press starts the opening, at its end the box is asked
/// for once, the picture holds until the answer, and the answer plays what came out. It belongs to the dialog's controller, so a window
/// drawn anew goes on where the last one was. Frames count from 0, <see cref="Fps"/> in a second.
/// </summary>
public sealed class OpenBoxFilm
{
    public const int Fps = 60;

    /// <summary>The frames of a movie's box. <paramref name="Loop"/> to <paramref name="Send"/> repeat while the answer is awaited.</summary>
    public sealed record Times(int Rest, int Press, int Sound, int Loop, int Send, int Result, int Ready, int End);

    /// <summary>The capsule machine (uiitemgachaboxdialog): it clicks, then holds its last frame.</summary>
    public static readonly Times Capsule = new(Rest: 8, Press: 28, Sound: 78, Loop: 99, Send: 99, Result: 100, Ready: 119, End: 218);
    /// <summary>The box of the Lullu and the pet dialog.</summary>
    public static readonly Times Box = new(Rest: 0, Press: 50, Sound: -1, Loop: 80, Send: 97, Result: 99, Ready: 149, End: 149);
    /// <summary>The frames until the last thing that moves after an answer stands still: ten items come in one after another.</summary>
    public const int Settled = 3 * 10 + 90;

    /// <summary>The frames an answer may take: after them the box can be pressed again. A late answer still shows.</summary>
    public const int Patience = 10 * Fps;

    readonly Times times;
    double part;
    int waited;

    public OpenBoxFilm(Times times) => (this.times, Frame) = (times, times.Rest);

    public OpenBoxStage Stage { get; private set; }
    /// <summary>The frame of the box.</summary>
    public int Frame { get; private set; }
    /// <summary>The frames since the answer came, -1 while none shows.</summary>
    public int Since { get; private set; } = -1;
    /// <summary>The frames the clock has run: what goes round for ever takes its place from it.</summary>
    public int Ran { get; private set; }
    /// <summary>How many of them the machine's items raced by.</summary>
    public int Raced { get; private set; }
    /// <summary>The opening was seen, not skipped: the machine's items race by.</summary>
    public bool Races { get; private set; }
    /// <summary>The frame of the machine's rows of items: they race while it opens and go on where they were.</summary>
    public double RowsFrame => Races ? Raced % 450 * 2 : (Ran - Raced + 10) % 900;
    /// <summary>A press is taken.</summary>
    public bool Ready => Stage == OpenBoxStage.Rest || Stage == OpenBoxStage.Shown && Frame >= times.Ready;
    /// <summary>The clock is needed: something moves, or an answer is awaited.</summary>
    public bool Counts => Runs || Stage == OpenBoxStage.Waiting;
    /// <summary>Something of the box moves.</summary>
    public bool Runs => Stage == OpenBoxStage.Opening || Stage == OpenBoxStage.Waiting && Races && times.Loop < times.Send || Since >= 0 && (Frame < times.End || Since < Settled);

    /// <summary>The box is to be asked for: once for each press.</summary>
    public Action Send;
    /// <summary>The machine clicks.</summary>
    public Action Click;
    /// <summary>No answer came in <see cref="Patience"/>.</summary>
    public Action Lost;

    /// <summary>A press that may open the box: false while the last one is under way. <paramref name="skip"/> sends at once.</summary>
    public bool Start(bool skip)
    {
        if (!Ready) return false;
        (part, waited) = (0, 0);
        Races = !skip;
        if (skip)
        {
            Stage = OpenBoxStage.Waiting;
            Send?.Invoke();
            return true;
        }
        (Stage, Frame, Since) = (OpenBoxStage.Opening, times.Press, -1);
        return true;
    }

    /// <summary>The answer came: it shows, whatever was under way.</summary>
    public void Answer() => (Stage, Frame, Since, part) = (OpenBoxStage.Shown, times.Result, 0, 0);

    /// <summary>Nothing was sent, or what comes back is no answer: the box stands there again.</summary>
    public void Cancel() => (Stage, Frame, Since, part, Races) = (OpenBoxStage.Rest, times.Rest, -1, 0, false);

    /// <summary>The movie showed this box until now: its use is on its way, or what came out of it stands there.</summary>
    public void TakeOver(bool sent)
    {
        if (Stage != OpenBoxStage.Rest) return;
        waited = 0;
        if (sent) (Stage, Races) = (OpenBoxStage.Waiting, false);
        else (Stage, Frame, Since) = (OpenBoxStage.Shown, times.End, Settled);
    }

    /// <summary>Lets time pass; true when a frame went by.</summary>
    public bool Advance(double dt)
    {
        part += Math.Max(0, dt) * Fps;
        int steps = (int)part;
        if (steps == 0) return false;
        part -= steps;
        for (; steps > 0; steps--)
        {
            Ran++;
            if (Races) Raced++;
            if (Runs) Step();
            if (Stage != OpenBoxStage.Waiting) waited = 0;
            else if (++waited == Patience) Lost?.Invoke();
        }
        return true;
    }

    void Step()
    {
        if (Since >= 0) Since++;
        switch (Stage)
        {
            case OpenBoxStage.Opening:
                Frame++;
                if (Frame == times.Sound) Click?.Invoke();
                if (Frame < times.Send || Stage != OpenBoxStage.Opening) return;
                Stage = OpenBoxStage.Waiting;
                Send?.Invoke();
                return;
            case OpenBoxStage.Waiting when Since < 0:
                if (Races) Frame = Frame < times.Send ? Frame + 1 : times.Loop;
                return;
            case OpenBoxStage.Shown or OpenBoxStage.Waiting:        // the last result plays on while a skipped opening waits
                if (Frame < times.End && ++Frame == times.End && Stage == OpenBoxStage.Shown) Races = false;
                return;
        }
    }
}
