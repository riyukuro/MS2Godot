using Ms2.Ui.Hud;

namespace Ms2.Ui.Launch;

/// <summary>
/// What of the window moves by itself: the chosen server's own words, which scroll by whole lines where they are longer than their
/// place, and the tip of the picture that a server with other rates than 1x has in its row.
/// </summary>
public sealed partial class ServerWindow
{
    /// <summary>Something wants the time from now on (<see cref="Counting"/>).</summary>
    public Action Started;

    /// <summary>Time for a held arrow of a scroll bar, the tip and the end of an event.</summary>
    public void Advance(double dt)
    {
        Scroll.Advance(dt);
        Words.Advance(dt);
        if (endsIn > 0 && (endsIn -= dt) <= 0) { Followed(); return; }
        if (tipId == null) return;
        if (!TipShown)
        {
            if ((tipWait -= dt) > 0) return;
            TipShown = true;
            tipLeft = List.RatesLeft(TipRow);
            Mark();
        }
        else if (List.RatesLeft(TipRow) != tipLeft)       // also an end that came, or went, with a new answer
        {
            tipLeft = List.RatesLeft(TipRow);
            FollowTip();
            Mark();
        }
    }

    public bool Counting => Scroll.Repeating || Words.Repeating || endsIn > 0 || tipId != null && (!TipShown || tipLeft != null);

    // ---- the server's own words

    /// <summary>The lines of the chosen server's words: they have one size, and what does not fit is scrolled.</summary>
    public readonly ListScroll Words = new() { MinThumb = 25 };
    public const double WordsArrow = 25;
    public ServerBox WordsBox { get; private set; }
    public bool HasWordsBar => Wide && Words.Last > 0;
    int? wordsOf;
    bool sizing;

    /// <summary>Said by who draws the words, while it draws: their place, how many lines they have and how many of them fit.</summary>
    public void SizeWords(ServerBox place, int lines, int fit)
    {
        sizing = true;
        WordsBox = place;
        Words.Place(InfoPanel.Right - ListEdge - BarWidth, place.Y, BarWidth, WordsArrow, Math.Max(0, place.H - 2 * WordsArrow));
        Words.SetRows(lines, fit);
        sizing = false;
        if (Focus == ServerSpot.Words && !HasWordsBar) Focus = ServerSpot.Row;
    }

    void WordsMoved() { if (!sizing) Mark(); }

    /// <summary>Another server's words begin at their top.</summary>
    void FollowWords()
    {
        int? now = List.Chosen < 0 ? null : List.IdOf(List.Chosen);
        if (now == wordsOf) return;
        wordsOf = now;
        Words.MoveTo(0);
    }

    // ---- the picture of the rates and its tip

    public const double IconSize = 30, IconRoom = 8, TipGap = 4;
    /// <summary>The seconds the mouse rests on the picture before the tip shows, where the option for tips says nothing else.</summary>
    const double TipWait = 0.3;

    /// <summary>The picture stands at the same place in every row: before the words of the signal.</summary>
    public ServerBox IconBox(int shown)
    {
        var row = RowBox(shown);
        double size = Math.Min(Math.Round(IconSize * TextScale), row.H - 8);
        return new(row.Right - RowEnd - SignalWidth, row.Y + Math.Round((row.H - size) / 2), size, size);
    }

    /// <summary>The server whose tip shows, or is to show after the wait.</summary>
    public int TipRow { get; private set; } = -1;
    public bool TipShown { get; private set; }
    int? tipId, tipLeft;
    double tipWait, tipClosed = double.NegativeInfinity, endsIn;
    (double X, double Y)? mouse;

    bool InView(int row) => row >= Scroll.First && row < Math.Min(List.Count, Scroll.First + ShownRows);

    int WantedTip()
    {
        if (Asking || Scroll.Dragging || Words.Dragging || Pressed.Part != ServerSpot.None) return -1;
        if (mouse is { } at && At(at.X, at.Y) is (ServerSpot.Row, var row) && IconBox(row - Scroll.First).Has(at.X, at.Y) && List.RatesOf(row) != null) return row;
        return KeysUsed && Focus == ServerSpot.Row && InView(List.Chosen) && List.RatesOf(List.Chosen) != null ? List.Chosen : -1;
    }

    void FollowTip()
    {
        int row = WantedTip();
        int? id = row < 0 ? null : List.IdOf(row);
        TipRow = row;
        if (id == tipId) return;
        if (TipShown) { tipClosed = Clock(); Mark(); }
        (tipId, tipLeft, TipShown) = (id, null, false);
        if (id == null) return;
        tipWait = TooltipDelay.Wait(TooltipDelay.Mode, (Clock() - tipClosed) * 1000) / 1000 ?? TipWait;
        Started?.Invoke();
    }

    /// <summary>A tip of this size stands over the picture's middle, under it where there is no room, and always inside the screen.</summary>
    public ServerBox TipPlace(double w, double h)
    {
        var icon = IconBox(TipRow - Scroll.First);
        double y = icon.Y - TipGap - h;
        if (y < Screen.Y + TipGap) y = icon.Bottom + TipGap;
        return TipBox = new(Within(Math.Round(icon.X + (icon.W - w) / 2), w, Screen.X, Screen.Right), Within(Math.Round(y), h, Screen.Y, Screen.Bottom), w, h);
    }

    public ServerBox TipBox { get; private set; }

    static double Within(double at, double size, double from, double to) => Math.Max(from + TipGap, Math.Min(at, to - TipGap - size));

    /// <summary>A row loses its picture at the second its event ends.</summary>
    void FollowEnds()
    {
        endsIn = List.NextEnd() ?? 0;
        if (endsIn > 0) Started?.Invoke();
    }
}
