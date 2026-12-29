namespace Ms2.Formats.World;

/// <summary>
/// Jobs of many owners that each run once an interval (a far figure's pose, a still owner's shadow), kept apart from each other.
/// Started or restarted on one frame they all come due on one frame, every time, and that frame carries the work of all. So each gets
/// its own place in the interval (<see cref="Next"/>), and a run counts the next interval from when it was due, not from the
/// frame that ran it (<see cref="After"/>): counted from the frame, those that one long frame made due together stay together.
/// </summary>
public static class KeepsItsPlace
{
    /// <summary>The next owner's place, [0, 1): the golden ratio's multiples spread any run of owners evenly.</summary>
    public static float Next(ref int made)
    {
        double v = made++ * 0.6180339887498949;
        return Math.Min((float)(v - Math.Floor(v)), 0.999999f);
    }

    /// <summary>The time already counted towards the next run, after one that ran when <paramref name="since"/> had passed since the
    /// last was due: what it came too late by. Whole intervals a long frame skipped are not made up for. A run that came a rounding
    /// early (<paramref name="since"/> just under the interval) counts from 0.</summary>
    public static double After(double since, double interval)
    {
        double late = since - interval;
        if (!(late > 0) || !(interval > 0)) return 0;
        return late < interval ? late : late % interval;
    }
}
