namespace Ms2.Ui.Hud;

/// <summary>A guide balloon's drawn box on the UI screen: the movie clip's place and size, arrow included.</summary>
public readonly record struct BalloonBox(double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;

    /// <summary>The boxes share area; boxes that only touch do not overlap.</summary>
    public bool Overlaps(BalloonBox o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;
}

/// <summary>
/// The guide text balloons' screen fit and one-at-a-time rule (Godot-free).
/// DEVIATION from the client: UIGuideEventArrow (uiguideeventarrow.cpp:519-600) and CGuideManager's UpdateEntities
/// (guideentity_1b.cpp:350-440) hand every open event its arrow at once, and the movie (GuideTextArrow.setData,
/// GuideArrow.calcTargetPos) places each one at its target with no screen clamp and no queue. A character whose guide
/// record is empty (a level set by a GM) opens the menu buttons' "mouse over" events together, so the client's own
/// rule draws them over each other and past the screen's right edge. We keep every balloon fully on the screen and
/// show one of the balloons that would overlap; the open and close rules of the events stay the client's, so a
/// hidden balloon still closes (and clears its event) on its own condition.
/// </summary>
public static class GuideBalloonLayout
{
    /// <summary>The shift that brings a span [pos, pos + size] inside [0, screen]; a span wider than the screen
    /// starts at the screen's start.</summary>
    public static double ShiftIn(double pos, double size, double screen)
    {
        if (screen <= 0) return 0;
        if (size >= screen) return -pos;
        if (pos < 0) return -pos;
        if (pos + size > screen) return screen - size - pos;
        return 0;
    }

    /// <summary>The (dx, dy) that keeps the whole box on a screen of the given size.</summary>
    public static (double Dx, double Dy) KeepOnScreen(BalloonBox box, double screenW, double screenH) =>
        (ShiftIn(box.X, box.W, screenW), ShiftIn(box.Y, box.H, screenH));

    /// <summary>
    /// Where the balloon's arrow sits along the balloon's body after the whole balloon moved by <paramref name="shift"/>:
    /// the arrow moves back by the shift so its tip stays on the target, as far as the body's span lets it
    /// (the body spans [0, bodyLen] in the balloon, the arrow is arrowLen long).
    /// </summary>
    public static double ArrowAfterShift(double arrowPos, double shift, double bodyLen, double arrowLen)
    {
        double max = Math.Max(0, bodyLen - arrowLen);
        return Math.Clamp(arrowPos - shift, 0, max);
    }

    /// <summary>
    /// The balloons to show: the ones already showing keep their place first, then the rest by event id; a balloon
    /// that overlaps one already chosen waits (queue by id) until that one is gone.
    /// </summary>
    public static HashSet<int> ChooseShown(IReadOnlyList<(int Id, BalloonBox Box)> candidates, ISet<int> showing)
    {
        var order = candidates.OrderBy(c => showing.Contains(c.Id) ? 0 : 1).ThenBy(c => c.Id).ToList();
        var chosen = new List<(int Id, BalloonBox Box)>();
        foreach (var c in order)
        {
            bool free = true;
            foreach (var o in chosen)
                if (c.Box.Overlaps(o.Box)) { free = false; break; }
            if (free) chosen.Add(c);
        }
        return chosen.Select(c => c.Id).ToHashSet();
    }
}
