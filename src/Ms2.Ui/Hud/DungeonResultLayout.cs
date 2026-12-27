using System;

namespace Ms2.Ui.Hud;

/// <summary>
/// Where the reward window has its parts, in units of the stage from its left top corner. On a PC these are the movie's places
/// (<see cref="DungeonRewardDialogController"/>'s PlaceClips for the three columns, the clips' own for what is in them). A phone's screen
/// asks for a least size of its letters and of what a finger presses: larger item slots with fewer in a row, larger buttons below them.
/// </summary>
public sealed class DungeonResultLayout
{
    public const double Width = 1920, Height = 1080;
    /// <summary>The movie's stage stands this much further left than the window.</summary>
    public const double MovieX = 294;
    /// <summary>The middle of what the window shows. The movie is centred by a width that holds hidden parts too, so on a PC it stands a
    /// little left of the stage's middle; a phone's stands in the middle.</summary>
    public const double Middle = 1200 - MovieX;
    /// <summary>The columns' top, and the same three's places with a rank and the two's without (@0x140e24c50).</summary>
    public const double Top = 242, AvatarRanked = 484 - MovieX, RewardRanked = 896 - MovieX, RankX = 1516 - MovieX, AvatarAlone = 714 - MovieX, RewardAlone = 1126 - MovieX;
    /// <summary>The rewards' texts and the list, from the column's own place, once they have come in.</summary>
    public const double InfoX = -31, InfoY = -12;
    const double ListLeft = 69 + 5, ListTop = 411 + 37, PcStep = 68, PcCell = 60;
    const int PcPerRow = 7;
    const double BarLeft = 69 + 478, BarWide = 25, BarArrow = 25, BarHigh = 133.5;
    /// <summary>The bonus line and the mark that explains it.</summary>
    public const double BonusX = 97.95, BonusY = 377, BonusWidth = 372, BonusHeight = 30, MarkX = 72, MarkY = 375, MarkSize = 22;
    /// <summary>The two buttons' picture and places.</summary>
    public const double ButtonWidth = 168, ButtonHeight = 54, CloseX = 916 + 200 - MovieX, LeaveX = 916 + 376.95 - MovieX, ButtonY = 887;
    /// <summary>The end of the rank column, and the smallest stage with all of the window on it: its columns and its buttons lie around the
    /// stage's middle.</summary>
    public const double RankEnd = RankX + 508, LeastWidth = 2 * (Width / 2 - AvatarRanked) + 24, LeastHeight = 2 * (ButtonY + ButtonHeight - Height / 2) + 16;
    /// <summary>The rows of items the window shows at once.</summary>
    public const int ShownRows = 2;
    const double MostButton = 1.6, ButtonGap = 24, BandGap = 12;
    /// <summary>Between which parts of its height the button's picture is filled; the rest is its shadow.</summary>
    public const double FaceTop = 1 / 54.0, FaceEnd = 47 / 54.0;

    public readonly bool Phone;
    public readonly double AvatarX, RewardX;
    public readonly double ListX, ListY, ListHeight, Cell, StepX, StepY;
    public readonly int PerRow;
    public readonly double BarX, BarTrack;
    /// <summary>What a press of the mark hits: on a phone the line beside it too.</summary>
    public readonly (double X, double Y, double Width, double Height) Mark;
    /// <summary>How much larger the buttons' pictures are; they stand in the middle of what a press hits.</summary>
    public readonly double ButtonScale;
    public readonly (double X, double Y, double Width, double Height) Close, Leave;
    /// <summary>On a phone the line under the columns and the end of the dark band below it, which keep as far from the larger buttons on both
    /// sides; 0 for the movie's own.</summary>
    public readonly double LineY, BandEnd;
    readonly double leastText;

    /// <param name="ranked">The rank column shows.</param>
    /// <param name="party">Both buttons show.</param>
    /// <param name="leastText">The smallest letters the screen can have, in units of the stage; 0 for the movie's own.</param>
    /// <param name="leastTap">The smallest thing a finger hits, the same.</param>
    public DungeonResultLayout(bool ranked, bool party, double leastText = 0, double leastTap = 0)
    {
        this.leastText = leastText;
        Phone = leastText > 0 || leastTap > 0;
        (AvatarX, RewardX) = ranked ? (AvatarRanked, RewardRanked) : (AvatarAlone, RewardAlone);
        double x = RewardX + InfoX, y = Top + InfoY;
        (ListX, ListY) = (x + ListLeft, y + ListTop);
        PerRow = Math.Clamp(leastTap > 0 ? (int)(PcPerRow * PcStep / leastTap) : PcPerRow, 1, PcPerRow);
        StepX = PcPerRow * PcStep / PerRow;
        StepY = Math.Max(PcStep, leastTap);
        Cell = PcCell + StepY - PcStep;
        ListHeight = StepY * ShownRows;
        BarX = x + BarLeft;
        BarTrack = Math.Max(BarHigh, ListHeight - PcStep + PcCell) - 2 * BarArrow;
        Mark = (x + MarkX, y + MarkY, MarkSize, MarkSize);
        ButtonScale = 1;
        Close = (CloseX, ButtonY, ButtonWidth, ButtonHeight);
        Leave = (LeaveX, ButtonY, ButtonWidth, ButtonHeight);
        if (!Phone) return;
        double tap = Math.Max(MarkSize, leastTap);
        Mark = (x + MarkX + MarkSize / 2 - tap / 2, y + MarkY + MarkSize / 2 - tap / 2, tap / 2 + BonusWidth, tap);
        double height = Math.Max(ButtonHeight, leastTap);
        ButtonScale = Math.Clamp(height / ButtonHeight, 1, MostButton);
        double width = Math.Max(leastTap, ButtonWidth * ButtonScale), top = ListY + ListHeight - StepY + Cell + 2 * BandGap;
        (LineY, BandEnd) = (top + height * FaceTop - BandGap, top + height * FaceEnd + BandGap);
        Close = (party ? Middle - ButtonGap / 2 - width : Middle - width / 2, top, width, height);
        Leave = (Middle + ButtonGap / 2, top, width, height);
    }

    /// <summary>How much larger than the movie's letters of <paramref name="size"/> are drawn.</summary>
    public double Larger(double size) => Math.Max(1, leastText / size);

    /// <summary>The least space between two objectives of a phone.</summary>
    public const double ObjectiveLeastGap = 3;
    /// <summary>The space each of a phone's <paramref name="rows"/> objectives has beside its text, <paramref name="texts"/> high together: the
    /// movie's rows where they fit, closer ones where long names take more lines. Null when they would reach the line under the columns.</summary>
    /// <param name="line">The height of one line.</param>
    public double? ObjectiveGap(double texts, int rows, double line)
    {
        double free = (LineY - BandGap - Top - DungeonRewardDialogController.LabelTop - texts) / Math.Max(1, rows);
        return free < ObjectiveLeastGap ? null : Math.Clamp(DungeonRewardDialogController.LabelStep - line, ObjectiveLeastGap, free);
    }

    public (double Wide, double Arrow) Bar => (BarWide, BarArrow);
}
