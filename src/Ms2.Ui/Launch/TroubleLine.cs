namespace Ms2.Ui.Launch;

/// <summary>What a server sent that does not read, for the log: a line a second at most, however much it sends.</summary>
/// <param name="clock">Seconds that only go forward.</param>
public sealed class TroubleLine(Func<double> clock)
{
    public const double Every = 1;

    string last;
    int count;
    double said = double.NegativeInfinity;

    public void Add(Exception ex) => (last, count) = (ex.Message, count + 1);

    /// <summary>The line to log now, or null.</summary>
    public string Take()
    {
        double now = clock();
        if (count == 0 || now - said < Every) return null;
        string line = count == 1 ? last : $"{last} ({count} since the last line)";
        (last, count, said) = (null, 0, now);
        return line;
    }
}
