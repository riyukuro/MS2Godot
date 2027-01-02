namespace Ms2.Ui.ServerWindows;

/// <summary>What a server sent that does not read or is over a limit, for the log: a line a second at most, however much it sends.</summary>
public sealed class ServerTrouble(Func<double> clock)
{
    public const double Every = 1;

    string last;
    int count;
    double said = double.NegativeInfinity;

    public void Add(string what) => (last, count) = (what, count + 1);

    /// <summary>What came since the last time, or null.</summary>
    public string Take()
    {
        if (count == 0) return null;
        double now = clock();
        if (now - said < Every) return null;
        string say = count == 1 ? last : $"{last} ({count} since the last line)";
        (last, count, said) = (null, 0, now);
        return say;
    }
}
