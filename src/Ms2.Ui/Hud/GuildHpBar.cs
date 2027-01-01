namespace Ms2.Ui.Hud;

/// <summary>
/// The motion of one fighter's bar in the guild battle's top window: after a hit or a rise the bar runs evenly to its new share, and only
/// then the dark bar under it, which stood at the old one, runs after it. A bar that is hit again turns at once to the newest share; the
/// one under it first ends the run it is in. A bar begins full, and keeps its value while its place is empty: the next fighter's runs from
/// there. Measured on the original window, frame by frame.
/// </summary>
public sealed class GuildHpBar
{
    /// <summary>The seconds the bar takes, and then the one under it.</summary>
    public const double FillTime = 0.1, UnderTime = 0.1;
    /// <summary>Up to this share the bar is orange.</summary>
    public const double LowShare = 0.25;

    /// <summary>One bar on its way.</summary>
    struct Way
    {
        double from, to, time, length;
        public double At;
        public readonly bool Runs => time < length;
        public void Stand(double at) => (At, from, to, time, length) = (at, at, at, 0, 0);
        public void Go(double target, double seconds) => (from, to, time, length) = (At, target, 0, seconds);
        /// <summary>Goes on, and tells what is left of the time when it has arrived.</summary>
        public double Run(double dt)
        {
            if (!Runs) return dt;
            time += dt;
            At = Runs ? from + (to - from) * (time / length) : to;
            return Math.Max(0, time - length);
        }
    }

    Way fill, under;
    /// <summary>The bar under this one has still to follow it.</summary>
    bool owes;

    public GuildHpBar() => Stand(1);

    /// <summary>Where the bar goes to, where it is, and where the one under it is, 0 to 1.</summary>
    public double Share { get; private set; }
    public double Fill => fill.At;
    public double Under => under.At;

    /// <summary>The bright line at the bar's end shows only while the bar itself runs.</summary>
    public bool Line => fill.Runs;
    public bool Moving => fill.Runs || under.Runs || owes;
    public bool Low => Share <= LowShare;
    /// <summary>A light runs over what is lost: from a change down to a low share, until one above it or until a fighter comes.</summary>
    public bool Alarm { get; private set; }

    /// <summary>The bar stands at a share: nothing moves.</summary>
    public void Stand(double share)
    {
        Share = Math.Clamp(share, 0, 1);
        fill.Stand(Share);
        under.Stand(Share);
        (owes, Alarm) = (false, false);
    }

    /// <summary>The bar ends its run at once.</summary>
    public void Settle()
    {
        bool alarm = Alarm;
        Stand(Share);
        Alarm = alarm;
    }

    /// <summary>A fighter comes: the light goes out, and the bar runs to what the fighter has. The same share again leaves it out.</summary>
    public void Come(double share)
    {
        Alarm = false;
        Set(share);
    }

    public void Set(double share)
    {
        share = Math.Clamp(share, 0, 1);
        if (share == Share) return;
        Share = share;
        Alarm = Low;
        fill.Go(share, FillTime);
        owes = true;
    }

    public void Run(double dt)
    {
        if (!Moving) return;
        double left = under.Run(dt), after = fill.Run(dt);
        if (fill.Runs || under.Runs || !owes) return;
        owes = false;
        under.Go(Share, UnderTime);
        under.Run(Math.Min(left, after));
    }
}
