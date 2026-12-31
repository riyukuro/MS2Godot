namespace Ms2.Ui.Hud;

/// <summary>
/// The requests that are out, by what they are for. A second press sends nothing while the answer to the first is out; a request the
/// server never answers is given up after <see cref="Waits"/>, so nothing stays switched off.
/// </summary>
public sealed class OnceEach
{
    public const double Waits = 5;
    readonly Dictionary<int, long> since = new();
    public Func<long> Now = static () => Environment.TickCount64;

    public bool Any => since.Count > 0;
    public bool Out(int id) => since.ContainsKey(id);
    /// <summary>Whether the request may be sent; it is out from now on.</summary>
    public bool Begin(int id) => since.TryAdd(id, Now());
    /// <summary>The answer came.</summary>
    public bool End(int id) => since.Remove(id);
    public void Clear() => since.Clear();
    /// <summary>The answer to the requests <paramref name="which"/> names came.</summary>
    public void Clear(Func<int, bool> which)
    {
        if (since.Count == 0) return;
        foreach (int id in since.Keys.ToArray()) if (which(id)) since.Remove(id);
    }

    /// <summary>Told of each request that is given up.</summary>
    public Action<int> Gone = static _ => { };

    /// <summary>Each frame: gives up what waited too long. Whether there was any.</summary>
    public bool Expire()
    {
        if (since.Count == 0) return false;
        long now = Now();
        List<int> late = null;
        foreach (var (id, t) in since) if (now - t >= Waits * 1000) (late ??= new()).Add(id);
        if (late == null) return false;
        foreach (int id in late) { since.Remove(id); Gone(id); }
        return true;
    }
}
