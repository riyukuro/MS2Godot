using Ms2.Net;

namespace Ms2.Ui.Launch;

/// <summary>
/// Which login servers took passwords over https at any time (server extension WebLogin). A later hello without that may be the server's
/// own change, or somebody else's on the way, so the player is asked before a password goes out in a game packet (<see cref="PasswordConsent"/>).
/// The entries of the server list keep it (<see cref="ServerEntry.WebLogin"/>); a server without an entry is known for this run only.
/// All of it on the game's own thread.
/// </summary>
public static class WebLoginMemory
{
    static readonly HashSet<(string Host, int Port)> run = new();
    static (string, int) Key(string host, int port) => ((host ?? "").ToLowerInvariant(), port);

    /// <summary>What the server list's file says of an address, and how an entry of it learns; null = there is no list.</summary>
    public static Func<string, int, bool> Kept;
    public static Action<string, int> Keep;

    public static bool Has(string host, int port) => run.Contains(Key(host, port)) || Kept?.Invoke(host, port) == true;

    /// <summary>The server offers it now. <paramref name="keep"/> false: the caller has the server list open and keeps it there itself.</summary>
    public static void Learn(string host, int port, bool keep = true)
    {
        run.Add(Key(host, port));
        if (keep && Keep != null && Kept?.Invoke(host, port) != true) Keep(host, port);
    }

    /// <summary>The player says so in the server page, or its entry has another address now.</summary>
    public static void Forget(string host, int port) => run.Remove(Key(host, port));

    /// <summary>For the tests: nothing is known.</summary>
    internal static void Reset() { run.Clear(); Kept = null; Keep = null; }
}

/// <summary>
/// The player's word for one login or one request for an account. A password held back (<see cref="PasswordHeldException"/>) is asked about;
/// yes sends it on a new connection and counts until this login is through, no leaves the exception to the caller. The next login asks again.
/// </summary>
public sealed class PasswordConsent(Func<Task<bool>> ask)
{
    bool given;

    /// <param name="known">The server took passwords over https before.</param>
    /// <param name="send">Connects and sends; told whether the password is held back when it would not go over https.</param>
    public async Task<T> Run<T>(bool known, Func<bool, Task<T>> send)
    {
        try { return await send(known && !given); }
        catch (PasswordHeldException) when (ask != null) { }
        if (!await ask()) throw new PasswordHeldException();
        given = true;
        return await send(false);
    }
}
