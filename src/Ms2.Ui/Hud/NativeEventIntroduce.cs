using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// What introduces a round and shows its result, without its movie (ours): one picture in the middle of the screen that comes in, stands for
/// the time the server gives, and goes. <see cref="EventIntroduceController"/> says which; the next one takes the place of the last.
/// </summary>
public sealed class NativeEventIntroduce(UiHost host, AsDisplayObject clip, Func<uint> now) : NativeShow(host, clip, now)
{
    /// <summary>The clips of the movie, by what they introduce.</summary>
    public const string Round = "UIEventIntroduce_movie_round", FinalRound = "UIEventIntroduce_movie_final_round", Fight = "UIEventIntroduce_movie_fight",
        Result = "UIEventIntroduce_movie_result";
    /// <summary>The frame a round's digits begin on, and how far a number of two moves the whole to the left.</summary>
    const int DigitFrame = 9, TwoDigits = 60;

    int last;
    uint until;

    /// <summary>The first frame on its way out.</summary>
    public int Goes { get; private set; }

    public string Clip { get; private set; } = "";
    /// <summary>How a result stands: win, lose, draw or perfect.</summary>
    public string Look { get; private set; }
    /// <summary>The number of the round; it has two digits at the most.</summary>
    public int Number { get; private set; }
    /// <summary>The frames since it came: the lights in it go on while it stands.</summary>
    public int Age { get; private set; }
    /// <summary>The frame of the digits' own clip, below 0 before they come.</summary>
    public int DigitAge => Age - DigitFrame;
    public double Left => Clip == Round && Number > 9 ? -TwoDigits : 0;

    public static NativePartHost NewHost(EventIntroduceController c) => new(c, NativeSystemText.StageW, NativeSystemText.StageH);

    /// <summary>Shows what a call of the movie says for so many milliseconds.</summary>
    internal void Show(string call, int number, int ms)
    {
        // the last frame is empty
        (Clip, Look, Goes, last) = call switch
        {
            "onRound" => (Round, null, 30, 34),
            "onFinalRound" => (FinalRound, null, 55, 59),
            "onFight" => (Fight, null, 34, 39),
            _ => (Result, call[2..].ToLowerInvariant(), 56, 60),
        };
        (Number, Age) = (Math.Clamp(number, 0, 99), 0);
        until = Now() + (uint)Math.Max(0, ms);
        Shows(true);
        Begin();
    }

    /// <summary>It is gone at once.</summary>
    internal void Reset()
    {
        if (Frame < 0) return;
        Frame = -1;
        Shows(false);
        MarkAll();
    }

    protected override void Turn()
    {
        if (Frame < 0) return;
        Mark();
        Age++;
        if (Frame < Goes && unchecked((int)(Now() - until)) >= 0) Frame = Goes;
        if (Frame != Goes - 1) Frame++;
        if (Frame < last) return;
        Frame = -1;
        Shows(false);
    }
}
