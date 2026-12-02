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
    /// that overlaps one already chosen waits (queue by id) until that one is gone. Every frame without allocation:
    /// <paramref name="candidates"/> is sorted in place into that order and <paramref name="chosen"/> is refilled.
    /// </summary>
    public static void ChooseShown(List<(int Id, BalloonBox Box)> candidates, HashSet<int> showing, HashSet<int> chosen)
    {
        chosen.Clear();
        for (int i = 1; i < candidates.Count; i++)      // insertion sort: a handful of balloons, no comparer allocation
        {
            var c = candidates[i];
            int j = i - 1;
            while (j >= 0 && Before(c, candidates[j], showing)) { candidates[j + 1] = candidates[j]; j--; }
            candidates[j + 1] = c;
        }
        for (int i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            bool free = true;
            for (int j = 0; j < i && free; j++)
                if (chosen.Contains(candidates[j].Id) && c.Box.Overlaps(candidates[j].Box)) free = false;
            if (free) chosen.Add(c.Id);
        }
    }

    /// <summary>The same choice into new collections (the tests' form).</summary>
    public static HashSet<int> ChooseShown(IReadOnlyList<(int Id, BalloonBox Box)> candidates, ISet<int> showing)
    {
        var chosen = new HashSet<int>();
        ChooseShown(new List<(int, BalloonBox)>(candidates), new HashSet<int>(showing), chosen);
        return chosen;
    }

    static bool Before((int Id, BalloonBox Box) a, (int Id, BalloonBox Box) b, HashSet<int> showing)
    {
        bool sa = showing.Contains(a.Id), sb = showing.Contains(b.Id);
        return sa != sb ? sa : a.Id < b.Id;
    }
}
