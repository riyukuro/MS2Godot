using System;

namespace Ms2.Ui.Hud;

/// <summary>
/// Where the closing photo has its cards, in units of the stage from the photo's left top corner, and the parts of a card, in the card's own
/// units. On a PC these are the movie's places (FUN_140e10010, <see cref="DungeonClosingPhotoDialogController.SlotLayout"/>); a phone's
/// screen asks for a least size of its letters and of what a finger presses, which a small card reaches by larger parts.
/// </summary>
public sealed class ClosingPhotoLayout
{
    public const double Width = 1920, Height = 1080, CardWidth = 424, CardHeight = 614;
    /// <summary>The add friend button's picture and its place on the card in the movie.</summary>
    public const double AskX = 129, AskY = 495, AskWidth = 168, AskHeight = 54;
    /// <summary>The record line's field in the movie, from the left top corner of the card.</summary>
    public const double RecordX = 10, RecordY = 548, RecordWidth = 410, RecordHeight = 66;
    /// <summary>The letters of the name and of the record line in the movie.</summary>
    public const double NameSize = 30, RecordSize = 24;
    /// <summary>The larger name still stands clear of the job's icon.</summary>
    const double MostName = 1.25;
    /// <summary>Where the character's hair begins in the movie's picture, on the card, and how far down it is free: there the movie's button begins,
    /// over the tip of the front foot.</summary>
    public const double HeadY = 105, FeetY = 495;
    const double RecordEnd = 608, LineHeight = 1.25, AskGap = 6, MostAsk = 1.6;

    public readonly int Count;
    /// <summary>The cards' size: 1 up to four members, .8 above.</summary>
    public readonly double Scale;
    public readonly double NameScale, RecordScale;
    /// <summary>What a press of the add friend button may hit, on the card.</summary>
    public readonly (double X, double Y, double Width, double Height) Ask;
    /// <summary>How much larger the button's picture is; it stands in the middle of <see cref="Ask"/>.</summary>
    public readonly double AskScale;
    /// <summary>The character's size against the movie's: a larger button starts higher, and hides no more of the feet than the movie's.</summary>
    public readonly double FigureScale;
    /// <summary>The place of the record line: one line in the movie's field, up to two larger ones on a phone.</summary>
    public readonly (double X, double Y, double Width, double Height) Record;

    /// <param name="count">The members shown.</param>
    /// <param name="leastText">The smallest letters the screen can have, in units of the stage; 0 for the movie's own.</param>
    /// <param name="leastTap">The smallest thing a finger hits, the same.</param>
    public ClosingPhotoLayout(int count, double leastText = 0, double leastTap = 0)
    {
        Count = count;
        Scale = DungeonClosingPhotoDialogController.SlotLayout(1, Math.Max(1, count)).Scale / 100.0;
        double text = leastText / Scale, tap = leastTap / Scale;
        NameScale = Math.Clamp(text / NameSize, 1, MostName);
        RecordScale = Math.Max(1, text / RecordSize);
        Record = (RecordX, RecordY, RecordWidth, RecordHeight);
        Ask = (AskX, AskY, AskWidth, AskHeight);
        AskScale = FigureScale = 1;
        if (leastText <= 0 && leastTap <= 0) return;
        double lines = RecordScale > 1 ? 2 * LineHeight * RecordSize * RecordScale : RecordHeight;
        Record = (RecordX, RecordEnd - lines, RecordWidth, lines);
        double height = Math.Max(AskHeight, tap), width = Math.Max(AskWidth, tap);
        AskScale = Math.Clamp(height / AskHeight, 1, MostAsk);
        width = Math.Max(width, AskWidth * AskScale);
        Ask = ((CardWidth - width) / 2, Math.Min(AskY, Record.Y - AskGap - height), width, height);
        FigureScale = (Ask.Y - HeadY) / (FeetY - HeadY);
    }

    /// <summary>The smallest stage with every card of <paramref name="count"/> members on it, the cards around its middle.</summary>
    public static (float W, float H) LeastStage(int count)
    {
        double w = 0, h = 0;
        for (int slot = 1; slot <= count; slot++)
        {
            var (x, y, percent) = DungeonClosingPhotoDialogController.SlotLayout(slot, count);
            w = Math.Max(w, Math.Max(-x, x + CardWidth * percent / 100));
            h = Math.Max(h, Math.Max(-y, y + CardHeight * percent / 100));
        }
        return ((float)(2 * w), (float)(2 * h));
    }

    /// <summary>The left top corner of the card of member <paramref name="index"/> (from 0).</summary>
    public (double X, double Y) CardAt(int index)
    {
        var (x, y, _) = DungeonClosingPhotoDialogController.SlotLayout(index + 1, Count);
        return (Width / 2 + x, Height / 2 + y);
    }
}
