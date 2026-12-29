using Ms2.Avm2.Flash;

namespace Ms2.Ui.Hud;

/// <summary>
/// The banner of an alliance without its movie (ours): a quest of it was taken, or one was handed in and the fame there grew.
/// <see cref="FameContentsNotifyController"/> has the queue and says which; it plays once by the movie's frames.
/// </summary>
public sealed class NativeFameNotify(UiHost host, AsDisplayObject clip, Func<uint> now) : NativeShow(host, clip, now)
{
    /// <summary>What the movie's clips are named by.</summary>
    public const string Clips = "UIFameQuestNotify_", Opening = "Opening_", Ending = "Ending_";
    /// <summary>The alliances the movie has a banner for.</summary>
    public static readonly string[] Alliances = ["darkwind", "mapleunion", "lumiknight", "triaroyalguard", "greenhood"];
    /// <summary>The frames of a clip that show: on its last one it goes.</summary>
    const int OpeningFrames = 347, EndingFrames = 407;
    /// <summary>Its middle stands so far down the screen.</summary>
    public const double Down = 0.38;
    /// <summary>What it writes, from the middle: the lowest of it, and the movie's letters.</summary>
    public const double Lowest = 400, Letters = 22;

    /// <summary>The clip that plays: the opening or the ending of an alliance.</summary>
    public string Clip { get; private set; } = "";
    public string Text { get; private set; } = "";
    public string Points { get; private set; } = "";
    /// <summary>How much of the way to the next grade is done.</summary>
    public double Share { get; private set; }
    /// <summary>The banner is over.</summary>
    internal Action Gone = static () => { };

    protected override int TooltipId => -29;

    public static NativePartHost NewHost(FameContentsNotifyController c) => new(c, NativeSystemText.StageW, NativeSystemText.StageH);

    internal void Show(string clip, string text, string points, double share, int from = 0)
    {
        (Clip, Text, Points, Share) = (clip, text ?? "", points ?? "", Math.Clamp(share, 0, 1));
        Shows(true);
        Begin(from);
    }

    /// <summary>Whether the movie has a banner for an alliance.</summary>
    public static bool Has(string alliance) => Array.IndexOf(Alliances, alliance) >= 0;

    /// <summary>The ending's gauge comes in on this frame, and fills in so many.</summary>
    public const int GaugeFrom = 155, Fills = 60;
    const double Full = 368, Empty = 1, AtFirst = 2;
    /// <summary>How much of the gauge the movie shows now, in its units.</summary>
    public double Filled => AtFirst + (Math.Max(Empty, Full * Share) - AtFirst) * Math.Clamp((Frame - GaugeFrom) / (double)Fills, 0, 1);

    protected override void Turn()
    {
        if (Frame < 0) return;
        Mark();
        if (++Frame < (Clip.StartsWith(Opening, StringComparison.Ordinal) ? OpeningFrames : EndingFrames)) return;
        Frame = -1;
        Shows(false);
        Gone();
    }
}
