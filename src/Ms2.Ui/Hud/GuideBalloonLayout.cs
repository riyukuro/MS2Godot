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
/// rule draws them over each other and past the screen's edges. We keep the balloons on the screen (sliding along
/// the arrow's edge, and to the target's other side where its own side has no room; the arrow's tip stays on the
/// target) and show one of the balloons that would overlap; the open and close rules of the events stay the client's, so a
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

    /// <summary>
    /// The shift along the balloon's arrow edge, cut so the arrow can still move back by it inside the body and keep its
    /// tip on the target (the body spans [0, bodyLen] in the balloon, the arrow sits at arrowPos and is arrowLen long):
    /// a target nearer the screen's edge than the arrow can reach leaves that much of the balloon past the edge.
    /// The arrow's place after the shift is arrowPos - the returned shift.
    /// </summary>
    public static double ShiftKeepingTip(double shift, double arrowPos, double bodyLen, double arrowLen)
    {
        double max = Math.Max(0, bodyLen - arrowLen);
        return Math.Clamp(shift, Math.Min(0, arrowPos - max), Math.Max(0, arrowPos));
    }

    /// <summary>The direction on the target's other side: up and down (0, 2), right and left (1, 3) swap.</summary>
    public static int Mirror(int direction) => direction switch { 0 => 2, 2 => 0, 1 => 3, 3 => 1, _ => direction };

    /// <summary>The span [pos, pos + size] lies inside [margin, screen - margin] (a screen not known yet fits all).</summary>
    public static bool Fits(double pos, double size, double screen, double margin = 0) =>
        screen <= 0 || (pos >= margin && pos + size <= screen - margin);

    /// <summary>How far the balloon's own side must fit again before a flipped balloon goes back to it, so a target
    /// moving along the edge does not flip it every frame.</summary>
    public const double FlipBackMargin = 8;

    /// <summary>
    /// Whether the balloon goes to its target's other side this frame, along its pointing axis (the axis its arrow points
    /// along: y for an up or down arrow). The balloon spans [pos, pos + len] there now, around target. A balloon on its
    /// own side flips when it does not fit and its mirror image about the target does; a flipped one goes back once its
    /// own side (ownOff from the target, ownLen long, as last seen there) fits with <see cref="FlipBackMargin"/>.
    /// Neither side fitting keeps the side it has: the tip stays on the target and part of the balloon is past the edge.
    /// </summary>
    public static bool ShouldFlip(bool flipped, double pos, double len, double target, double ownOff, double ownLen, double screen)
    {
        if (flipped) return Fits(target + ownOff, ownLen, screen, FlipBackMargin);
        return !Fits(pos, len, screen) && Fits(2 * target - pos - len, len, screen);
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
