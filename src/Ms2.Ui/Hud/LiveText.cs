namespace Ms2.Ui.Hud;

/// <summary>A short text that changes many times in a fight (ours): it is written in place, so a change makes no string. A canvas
/// draws it sign by sign.</summary>
public sealed class LiveText
{
    readonly char[] signs;

    public LiveText(int most) => signs = new char[most];

    public int Length { get; private set; }
    public ReadOnlySpan<char> Text => signs.AsSpan(0, Length);

    /// <summary>True when it reads otherwise now. What has no room is cut off.</summary>
    public bool Set(ReadOnlySpan<char> text)
    {
        if (text.Length > signs.Length) text = text[..signs.Length];
        if (text.SequenceEqual(Text)) return false;
        text.CopyTo(signs);
        Length = text.Length;
        return true;
    }

    public override string ToString() => new(Text);

    /// <summary>hh:mm:ss of a run's milliseconds, the hours not wrapped (BattleRecordManager's elapsed time text).</summary>
    public bool SetClock(uint ms)
    {
        int s = (int)(ms / 1000);
        Span<char> to = stackalloc char[16];
        int n = Two(to, 0, s / 3600);
        to[n++] = ':';
        n = Two(to, n, s / 60 % 60);
        to[n++] = ':';
        return Set(to[..Two(to, n, s % 60)]);
    }

    static int Two(Span<char> to, int at, int value)
    {
        value.TryFormat(to[at..], out int n, "00", System.Globalization.CultureInfo.InvariantCulture);
        return at + n;
    }
}
