namespace Ms2.Ui.Hud;

/// <summary>
/// The digits of the movies' clocks (the timers' and the guild battle's), which turn over when they change: 60 frames a second, as
/// measured on the running movies. A second that comes while a digit still turns is shown after the turn instead of being lost, as it
/// is in the movies.
/// </summary>
public sealed class ClockDigits
{
    /// <summary>One digit: <see cref="Frame"/> 0 = at rest on <see cref="New"/>, else the frame of the turn from <see cref="Old"/>.</summary>
    public struct Digit
    {
        public char Old, New;
        public int Frame;
        internal char Next;
    }

    public const int TurnFrames = 20;
    readonly Digit[] digits;

    public ClockDigits(int count)
    {
        digits = new Digit[count];
        foreach (ref var d in digits.AsSpan()) (d.Old, d.New, d.Next) = ('0', '0', '0');
    }

    public int Count => digits.Length;
    public ref readonly Digit this[int i] => ref digits[i];

    /// <summary>What the clock shows or is turning to.</summary>
    public string Text => string.Create(digits.Length, digits, static (to, d) => { for (int i = 0; i < d.Length; i++) to[i] = d[i].Next; });

    public bool Turning
    {
        get
        {
            foreach (ref readonly var d in digits.AsSpan()) if (d.Frame > 0) return true;
            return false;
        }
    }

    /// <summary>The digits stand on these at once.</summary>
    public void Stand(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < digits.Length; i++) digits[i] = new() { Old = text[i], New = text[i], Next = text[i] };
    }

    /// <summary>Each digit that changes turns over.</summary>
    public void Set(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < digits.Length; i++)
        {
            ref var d = ref digits[i];
            d.Next = text[i];
            if (d.Frame == 0 && d.New != d.Next) Turn(ref d);
        }
    }

    static void Turn(ref Digit d) => (d.Old, d.New, d.Frame) = (d.New, d.Next, 1);

    /// <summary>One frame of the turns; true when a digit's letters changed (the canvas writes them again).</summary>
    public bool Tick()
    {
        bool letters = false;
        foreach (ref var d in digits.AsSpan())
        {
            if (d.Frame == 0) continue;
            if (d.Frame < TurnFrames) { d.Frame++; continue; }
            (d.Old, d.Frame) = (d.New, 0);
            if (d.New != d.Next) Turn(ref d);
            letters = true;
        }
        return letters;
    }
}
