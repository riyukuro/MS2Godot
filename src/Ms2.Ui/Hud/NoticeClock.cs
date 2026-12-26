namespace Ms2.Ui.Hud;

/// <summary>The frames the notices' movies make between two pictures. After a stall they go on where they were.</summary>
struct NoticeClock(uint now)
{
    public const double FrameMs = 1000.0 / 60;
    /// <summary>The most frames one picture catches up.</summary>
    const int Most = 4;

    uint at = now;
    double behind;

    public int Frames(uint now)
    {
        behind = Math.Min(behind + unchecked(now - at), Most * FrameMs);
        at = now;
        int frames = (int)((behind + .5) / FrameMs);
        behind -= frames * FrameMs;
        return frames;
    }

    /// <summary>Nothing runs: the next notice begins with a whole frame.</summary>
    public void Rest(uint now) => (at, behind) = (now, 0);
}
