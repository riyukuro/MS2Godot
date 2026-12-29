using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The banner of a mass event without its movie (ours): a band across the screen with a result, a notice, or the seconds before a start, and
/// the row of an event's rounds. <see cref="MassiveEventController"/> says what; every part plays by the movie's frames. What comes next
/// takes the place of what stands there. A notice that nobody can see yet waits, a count runs on.
/// </summary>
public sealed class NativeMassiveEvent(UiHost host, AsDisplayObject clip, Func<uint> now) : NativeShow(host, clip, now)
{
    /// <summary>The types of a banner that are a result, by the name of their clip.</summary>
    public static readonly string[] Results = ["lose", "gameover", "winner", "bonus", "draw", "success", null, "fail"];
    const int Notice = 6, Steps = 8;
    /// <summary>The band: what it says begins on one frame, it stands on the next, and on the last it is gone.</summary>
    const int BandSays = 6, BandStands = 9, BandGoes = 10, BandGone = 22;
    /// <summary>The count: it stands, goes, takes the band with it, and is gone.</summary>
    const int CountStands = 7, CountGoes = 8, CountTakesBand = 20, CountGone = 30;
    /// <summary>The frames in which lines still move; the light of a digit ends in the first of these too.</summary>
    const int Moving = 90, DigitFrames = 60;
    /// <summary>The place of the banner, of the screen's height; how high its letters are, and how far it reaches down.</summary>
    public const double Down = 0.25, Letters = 24, Reach = 230;

    /// <summary>What was called and has not begun, or stands.</summary>
    int type = -1;
    int duration;
    uint until, held, last = now();
    bool begun, ends;

    /// <summary>The clip of the result that plays, null for none, and its frame.</summary>
    public string Result { get; private set; }
    public int ResultFrame { get; private set; }
    /// <summary>The frames since the result came; and the first of its frames on the way out.</summary>
    public int ResultAge { get; private set; }
    public int ResultGoes => Result is "winner" or "success" or "bonus" ? 88 : 21;
    int ResultLast => ResultGoes == 88 ? 96 : 29;

    public string Text { get; private set; } = "";
    /// <summary>The words stand beside a count.</summary>
    public bool Counts { get; private set; }
    /// <summary>The frames since the lines came, -1 while there are none.</summary>
    public int LinesAge { get; private set; } = -1;

    /// <summary>What stands before the seconds, empty for nothing.</summary>
    public string Label { get; private set; } = "";
    /// <summary>The frame of the count, -1 for none; its digit, -1 while it is none of one figure, and how many frames that is old.</summary>
    public int CountFrame { get; private set; } = -1;
    public int Digit { get; private set; } = -1;
    public int DigitAge { get; private set; }

    /// <summary>The row of rounds: its numbers, the one that is on, and how much lower than usual it stands. None while the last is 0.</summary>
    public (int First, int Last, int Now, int Lower) Rounds { get; private set; }
    public int RoundCount => Rounds.Last == 0 ? 0 : Math.Max(0, Rounds.Last - Rounds.First + 1);
    /// <summary>More boxes than any screen has room for, and the highest number a box has room for.</summary>
    const int MostRounds = 99, HighestRound = 999;

    /// <summary>The screen in the movie's units, and how much larger than in the movie the whole is drawn.</summary>
    public (double W, double H) Screen { get; private set; }
    public double Larger { get; private set; } = 1;


    public static NativePartHost NewHost(MassiveEventController c) => new(c, NativeSystemText.StageW, NativeSystemText.StageH);

    /// <summary>A notice or a result, not a count.</summary>
    bool Waits => type >= 0 && type != Steps && CountFrame < 0;

    internal void SetScreen(double w, double h)
    {
        if (Screen == (w, h)) return;
        Screen = (w, h);
        Root.x = w / 2;
        MarkAll();
    }

    /// <summary>The whole is drawn so much larger, around its place on the screen.</summary>
    public void SetLarger(double by)
    {
        if (by == Larger) return;
        Larger = by;
        MarkAll();
    }

    /// <summary>A banner of a type for so many milliseconds, below 0 for until the next. <paramref name="label"/>: before the seconds of a
    /// count.</summary>
    internal void Show(int type, string text, int ms, string label = "")
    {
        if (type < 0 || type > Steps) { Hide(); return; }
        Clear();
        (this.type, Text, duration, Label, Counts) = (type, text ?? "", ms, label ?? "", type == Steps);
        // one that stands takes the new words at once
        if (Frame is >= BandSays and <= BandStands) Say();
        else Begin();
        Seen();
        MarkAll();
    }

    void Clear()
    {
        (type, begun, Result, LinesAge, CountFrame, Digit, fresh) = (-1, false, null, -1, -1, -1, false);
    }

    /// <summary>What it says goes, and the band after it; a count goes on.</summary>
    internal void Hide()
    {
        (type, Result, LinesAge) = (-1, null, -1);
        LeaveBand(BandGoes);
        Seen();
        MarkAll();
    }

    /// <summary>All of it is gone at once, the row of rounds too.</summary>
    internal void Reset()
    {
        Clear();
        (Frame, Rounds) = (-1, default);
        Seen();
        MarkAll();
    }

    internal void SetRounds(int now, int last, int first, int lower)
    {
        first = Math.Clamp(first, 0, HighestRound + 1);
        Rounds = (first, Math.Clamp(last, 0, Math.Min(HighestRound, first + MostRounds - 1)), now, lower);
        Seen();
        MarkAll();
    }

    int next = -1;
    bool fresh;
    /// <summary>The next second of the count; one of more than one figure is not shown.</summary>
    internal void ShowSecond(int seconds)
    {
        (next, fresh) = (seconds is >= 0 and < 10 ? seconds : -1, true);
    }

    /// <summary>The seconds are over. They run on behind what has taken their place, and end nothing of that.</summary>
    internal void EndCount()
    {
        if (!Counts) return;
        LinesAge = -1;
        if (CountFrame >= 0) CountFrame = CountGoes;
        else if (type == Steps) Hide();         // it ended before the band stood
        Mark();
    }

    void Seen() => Shows(Frame >= 0 || CountFrame >= 0 || RoundCount > 0);

    uint Time => Now() - held;

    void Say()
    {
        begun = true;
        ends = duration >= 0;
        until = Time + (uint)Math.Max(0, duration);
        if (type == Steps) CountFrame = 0;
        if (type is Notice or Steps) LinesAge = 0;
        else (Result, ResultFrame, ResultAge) = (Results[type], 0, 0);
    }

    void LeaveBand(int from) { if (Frame is >= 0 and < BandGoes) Frame = from; }

    /// <summary>A frame of the display. <paramref name="seen"/>: false while a loading screen or the like hides it.</summary>
    public void Tick(bool seen)
    {
        uint at = Now();
        bool holds = !seen && Waits;
        if (holds) held += at - last;
        last = at;
        Step(!holds);
    }

    protected override void Turn()
    {
        if (Frame < 0 && CountFrame < 0) return;
        bool moves = Frame is not (-1 or BandStands), began = false;
        if (Frame >= 0 && Frame != BandStands && ++Frame == BandSays && type >= 0 && !begun) { Say(); began = true; }
        if (Frame == BandGone) Frame = -1;
        if (!began)
        {
            moves |= Turn(ends && begun && unchecked((int)(Time - until)) >= 0);
            if (CountFrame >= 0 && CountFrame != CountStands)
            {
                moves = true;
                CountFrame++;
                if (CountFrame == CountTakesBand) LeaveBand(BandGoes);
                if (CountFrame == CountGone) CountFrame = -1;
            }
        }
        // the digit runs before the count itself is there
        if (fresh) { (fresh, Digit, DigitAge) = (false, next, 1); moves = true; }
        else if (DigitAge < DigitFrames) { DigitAge++; moves |= CountFrame >= 0; }
        if (!moves) return;
        Seen();
        Mark();
    }

    /// <summary>The words of it go on by a frame; <paramref name="over"/>: their time is up.</summary>
    bool Turn(bool over)
    {
        if (Result != null)
        {
            ResultAge++;
            if (ResultFrame < ResultGoes && over) ResultFrame = ResultGoes;
            if (ResultFrame != ResultGoes - 1) ResultFrame++;
            if (ResultFrame <= ResultLast) return true;
            (Result, type) = (null, -1);
            LeaveBand(BandGoes);
            return true;
        }
        if (LinesAge < 0) return false;
        if (over && type == Notice)
        {
            (LinesAge, type) = (-1, -1);
            LeaveBand(BandGoes + 1);
            return true;
        }
        return ++LinesAge < Moving;
    }
}
